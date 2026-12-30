#region License Information (GPL v3)

/*
    ShareX - A program that allows you to take screenshots and share any file type
    Copyright (c) 2007-2026 ShareX Team

    This program is free software; you can redistribute it and/or
    modify it under the terms of the GNU General Public License
    as published by the Free Software Foundation; either version 2
    of the License, or (at your option) any later version.

    This program is distributed in the hope that it will be useful,
    but WITHOUT ANY WARRANTY; without even the implied warranty of
    MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
    GNU General Public License for more details.

    You should have received a copy of the GNU General Public License
    along with this program; if not, write to the Free Software
    Foundation, Inc., 51 Franklin Street, Fifth Floor, Boston, MA  02110-1301, USA.

    Optionally you can also view the license at <http://www.gnu.org/licenses/>.
*/

#endregion License Information (GPL v3)

using SkiaSharp;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace ShareX.HelpersLib
{
    /// <summary>
    /// Screenshots on macOS, taken with the system's own screencapture tool. Rectangles are in pixels and the image that
    /// comes back has one pixel for each. Call it only where OperatingSystem.IsMacOS() is true.
    /// </summary>
    public static class MacOSScreenCapture
    {
        private const string ToolPath = "/usr/sbin/screencapture";
        private const int ToolTimeout = 20000;

        private static bool accessRequested;

        /// <summary>Raised once per run, on the thread that took the picture, when Screen Recording is not allowed.</summary>
        public static event Action AccessMissing;

        /// <summary>True when the user has allowed Screen Recording. Without it other applications' windows are left out.</summary>
        public static bool HasAccess()
        {
            try
            {
                return MacOSNative.CGPreflightScreenCaptureAccess();
            }
            catch (Exception e)
            {
                DebugHelper.WriteException(e);
                return true;
            }
        }

        /// <summary>Has macOS ask the user for Screen Recording once per run. The answer applies from the next start.</summary>
        public static void RequestAccess()
        {
            if (accessRequested || HasAccess())
            {
                return;
            }

            accessRequested = true;

            try
            {
                DebugHelper.WriteLine("Screen Recording is not allowed for ShareX yet; asking macOS to request it.");
                MacOSNative.CGRequestScreenCaptureAccess();
            }
            catch (Exception e)
            {
                DebugHelper.WriteException(e);
            }

            try
            {
                AccessMissing?.Invoke();
            }
            catch (Exception e)
            {
                DebugHelper.WriteException(e);
            }
        }

        public static SKBitmap CaptureRectangle(Rectangle rect, bool captureCursor)
        {
            if (rect.Width <= 0 || rect.Height <= 0)
            {
                return null;
            }

            RequestAccess();

            MacOSDisplay[] displays = MacOSDesktop.GetDisplays();

            // One whole display: nothing of another one that overlaps it in pixels belongs in the picture.
            if (displays.FirstOrDefault(x => x.Pixels == rect) is MacOSDisplay whole)
            {
                displays = [whole];
            }

            SKBitmap result = null;
            SKCanvas canvas = null;

            try
            {
                // One run of the tool for each display the rectangle touches: each has its own scale.
                foreach (MacOSDisplay display in displays)
                {
                    Rectangle part = Rectangle.Intersect(display.Pixels, rect);

                    if (part.Width <= 0 || part.Height <= 0)
                    {
                        continue;
                    }

                    // The tool takes whole points, and on a Retina display a point is two pixels. Ask for the points that
                    // cover the pixels and cut the pixels out of what comes back, so nothing is scaled.
                    RectangleF points = MacOSDesktop.PixelsToPoints(display, part);
                    int left = (int)Math.Floor(points.Left + 0.001), top = (int)Math.Floor(points.Top + 0.001);
                    int right = (int)Math.Ceiling(points.Right - 0.001), bottom = (int)Math.Ceiling(points.Bottom - 0.001);

                    using (SKBitmap piece = Run(captureCursor, "-R" + string.Format(CultureInfo.InvariantCulture, "{0},{1},{2},{3}",
                        left, top, right - left, bottom - top)))
                    {
                        if (piece == null)
                        {
                            continue;
                        }

                        double pixelsPerPointX = (double)piece.Width / (right - left), pixelsPerPointY = (double)piece.Height / (bottom - top);
                        SKRect source = SKRect.Create((float)((points.Left - left) * pixelsPerPointX), (float)((points.Top - top) * pixelsPerPointY),
                            (float)(points.Width * pixelsPerPointX), (float)(points.Height * pixelsPerPointY));
                        bool exact = Math.Abs(source.Width - part.Width) < 0.01 && Math.Abs(source.Height - part.Height) < 0.01;

                        if (exact && part == rect && piece.Width == rect.Width && piece.Height == rect.Height)
                        {
                            // The usual case: the whole rectangle is on one display and came back pixel for pixel.
                            result?.Dispose();
                            return piece.Copy();
                        }

                        if (result == null)
                        {
                            result = CreateBitmap(rect.Width, rect.Height);
                            canvas = new SKCanvas(result);
                            canvas.Clear(SKColors.Black);
                        }

                        using (SKPaint paint = new SKPaint { BlendMode = SKBlendMode.Src })
                        using (SKImage image = SKImage.FromBitmap(piece))
                        {
                            SKRect destination = SKRect.Create(part.X - rect.X, part.Y - rect.Y, part.Width, part.Height);
                            canvas.DrawImage(image, source, destination, new SKSamplingOptions(exact ? SKFilterMode.Nearest : SKFilterMode.Linear), paint);
                        }
                    }
                }

                canvas?.Flush();
                return result;
            }
            finally
            {
                canvas?.Dispose();
            }
        }

        /// <summary>A window by itself, with the rounded corners transparent and, when asked for, its shadow.</summary>
        public static SKBitmap CaptureWindow(IntPtr handle, bool captureCursor, bool captureShadow)
        {
            uint id = unchecked((uint)handle.ToInt64());

            if (id == 0)
            {
                return null;
            }

            RequestAccess();

            List<string> arguments = new List<string>();

            if (!captureShadow)
            {
                arguments.Add("-o");
            }

            arguments.Add("-l" + id.ToString(CultureInfo.InvariantCulture));

            return Run(captureCursor, arguments.ToArray());
        }

        public static Color GetPixelColor(int x, int y)
        {
            using (SKBitmap bitmap = CaptureRectangle(new Rectangle(x, y, 1, 1), false))
            {
                if (bitmap == null)
                {
                    return Color.Empty;
                }

                SKColor color = bitmap.GetPixel(0, 0);
                return Color.FromArgb(color.Red, color.Green, color.Blue);
            }
        }

        private static SKBitmap CreateBitmap(int width, int height)
        {
            return new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Unpremul));
        }

        private static SKBitmap Run(bool captureCursor, params string[] arguments)
        {
            // Not under the ShareX temp folder: that one is emptied while the application starts.
            string filePath = Path.Combine(Path.GetTempPath(), $"ShareX-capture-{Guid.NewGuid():N}.png");

            try
            {
                ProcessStartInfo startInfo = new ProcessStartInfo(ToolPath)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardError = true
                };

                startInfo.ArgumentList.Add("-x");
                startInfo.ArgumentList.Add("-tpng");

                if (captureCursor)
                {
                    startInfo.ArgumentList.Add("-C");
                }

                foreach (string argument in arguments)
                {
                    startInfo.ArgumentList.Add(argument);
                }

                startInfo.ArgumentList.Add(filePath);

                using (Process process = Process.Start(startInfo))
                {
                    Task<string> error = process.StandardError.ReadToEndAsync();

                    if (!process.WaitForExit(ToolTimeout))
                    {
                        process.Kill();
                        DebugHelper.WriteLine("screencapture did not finish: " + string.Join(" ", arguments));
                        return null;
                    }

                    if (!File.Exists(filePath))
                    {
                        DebugHelper.WriteLine($"screencapture wrote no image (exit code {process.ExitCode}): {error.Result.Trim()}");
                        return null;
                    }
                }

                return Decode(filePath);
            }
            catch (Exception e)
            {
                DebugHelper.WriteException(e);
                return null;
            }
            finally
            {
                try
                {
                    File.Delete(filePath);
                }
                catch (Exception e)
                {
                    DebugHelper.WriteException(e);
                }
            }
        }

        // The file carries the display's color profile. Decoding into sRGB keeps the colors right in an image that is saved
        // or uploaded without one, which is what the rest of ShareX produces.
        private static SKBitmap Decode(string filePath)
        {
            using (SKCodec codec = SKCodec.Create(filePath))
            {
                if (codec == null)
                {
                    return null;
                }

                SKBitmap bitmap = CreateBitmap(codec.Info.Width, codec.Info.Height);
                SKImageInfo info = bitmap.Info.WithColorSpace(SKColorSpace.CreateSrgb());
                SKCodecResult result = codec.GetPixels(info, bitmap.GetPixels());

                if (result != SKCodecResult.Success && result != SKCodecResult.IncompleteInput)
                {
                    DebugHelper.WriteLine("Could not read the screenshot: " + result);
                    bitmap.Dispose();
                    return null;
                }

                return bitmap;
            }
        }
    }
}
