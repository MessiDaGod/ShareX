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

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;

namespace ShareX.HelpersLib
{
    /// <summary>A display as macOS reports it, with its place in ShareX's pixel coordinates.</summary>
    public sealed class MacOSDisplay
    {
        public uint ID { get; init; }
        /// <summary>Its place in the system's list of active displays, which is how FFmpeg names a screen.</summary>
        public int Index { get; init; }
        public bool Main { get; init; }
        /// <summary>Bounds in points, the unit macOS positions windows in. The main display starts at 0,0.</summary>
        public RectangleF Points { get; init; }
        /// <summary>Pixels per point: 2 on a Retina display.</summary>
        public double Scale { get; init; }
        /// <summary>Bounds in pixels, the unit screenshots are in.</summary>
        public Rectangle Pixels { get; init; }
    }

    /// <summary>A window of any application, as the window server lists it.</summary>
    public sealed class MacOSWindow
    {
        public uint ID { get; init; }
        public int ProcessID { get; init; }
        public string OwnerName { get; init; }
        /// <summary>Empty until the user allows Screen Recording for ShareX.</summary>
        public string Title { get; init; }
        public RectangleF Points { get; init; }
        public Rectangle Pixels { get; init; }
    }

    /// <summary>
    /// Displays, the mouse cursor and other applications' windows on macOS. Everything it returns is in pixels, as the rest
    /// of ShareX expects; macOS itself works in points. Call it only where OperatingSystem.IsMacOS() is true.
    /// </summary>
    public static class MacOSDesktop
    {
        private const int MaxDisplays = 32;
        private const int MinWindowSize = 24;

        private static readonly Lazy<IntPtr> KeyNumber = new(() => MacOSNative.CreateString("kCGWindowNumber"));
        private static readonly Lazy<IntPtr> KeyLayer = new(() => MacOSNative.CreateString("kCGWindowLayer"));
        private static readonly Lazy<IntPtr> KeyOwnerPID = new(() => MacOSNative.CreateString("kCGWindowOwnerPID"));
        private static readonly Lazy<IntPtr> KeyOwnerName = new(() => MacOSNative.CreateString("kCGWindowOwnerName"));
        private static readonly Lazy<IntPtr> KeyName = new(() => MacOSNative.CreateString("kCGWindowName"));
        private static readonly Lazy<IntPtr> KeyBounds = new(() => MacOSNative.CreateString("kCGWindowBounds"));
        private static readonly Lazy<IntPtr> KeyAlpha = new(() => MacOSNative.CreateString("kCGWindowAlpha"));

        private static MacOSDisplay[] cachedDisplays;
        private static long cachedDisplaysTime;

        /// <summary>
        /// The displays, read again at most once a second. For the conversions that run on every mouse move; a capture
        /// reads them afresh with GetDisplays.
        /// </summary>
        public static MacOSDisplay[] Displays
        {
            get
            {
                long now = Environment.TickCount64;
                MacOSDisplay[] displays = cachedDisplays;

                if (displays == null || now - cachedDisplaysTime > 1000)
                {
                    displays = GetDisplays();
                    cachedDisplays = displays;
                    cachedDisplaysTime = now;
                }

                return displays;
            }
        }

        public static MacOSDisplay[] GetDisplays()
        {
            uint mainID = MacOSNative.CGMainDisplayID();
            uint[] ids = new uint[MaxDisplays];

            if (MacOSNative.CGGetActiveDisplayList(MaxDisplays, ids, out uint count) != 0 || count == 0)
            {
                ids[0] = mainID;
                count = 1;
            }

            double mainScale = GetDisplayScale(mainID);
            List<MacOSDisplay> displays = new List<MacOSDisplay>();

            for (int i = 0; i < count; i++)
            {
                uint id = ids[i];
                MacOSNative.CGRect bounds = MacOSNative.CGDisplayBounds(id);

                if (bounds.Size.Width <= 0 || bounds.Size.Height <= 0)
                {
                    continue;
                }

                double scale = GetDisplayScale(id);

                // Each display has its own scale, so there is no single factor from points to pixels. A display to the right of
                // or below the main one starts where the main display's pixels end; one to the left or above ends where they start.
                int x = (int)Math.Round(bounds.Origin.X * (bounds.Origin.X < 0 ? scale : mainScale));
                int y = (int)Math.Round(bounds.Origin.Y * (bounds.Origin.Y < 0 ? scale : mainScale));
                int width = (int)Math.Round(bounds.Size.Width * scale);
                int height = (int)Math.Round(bounds.Size.Height * scale);

                displays.Add(new MacOSDisplay
                {
                    ID = id,
                    Index = i,
                    Main = id == mainID,
                    Points = new RectangleF((float)bounds.Origin.X, (float)bounds.Origin.Y, (float)bounds.Size.Width, (float)bounds.Size.Height),
                    Scale = scale,
                    Pixels = new Rectangle(x, y, width, height)
                });
            }

            return displays.OrderByDescending(x => x.Main).ToArray();
        }

        public static double GetDisplayScale(uint displayID)
        {
            IntPtr mode = MacOSNative.CGDisplayCopyDisplayMode(displayID);

            if (mode == IntPtr.Zero)
            {
                return 1;
            }

            try
            {
                double pixels = MacOSNative.CGDisplayModeGetPixelWidth(mode);
                double points = MacOSNative.CGDisplayModeGetWidth(mode);
                return pixels > 0 && points > 0 ? pixels / points : 1;
            }
            finally
            {
                MacOSNative.CGDisplayModeRelease(mode);
            }
        }

        public static MacOSDisplay GetDisplay(uint displayID)
        {
            return GetDisplays().FirstOrDefault(x => x.ID == displayID);
        }

        /// <summary>The display a pixel rectangle is mostly on, or the main display when it is on none.</summary>
        public static MacOSDisplay FindDisplay(MacOSDisplay[] displays, Rectangle pixels)
        {
            MacOSDisplay best = null;
            long bestArea = 0;

            foreach (MacOSDisplay display in displays)
            {
                Rectangle overlap = Rectangle.Intersect(display.Pixels, pixels);
                long area = (long)overlap.Width * overlap.Height;

                if (area > bestArea)
                {
                    best = display;
                    bestArea = area;
                }
            }

            return best ?? displays.FirstOrDefault(x => x.Pixels.Contains(pixels.Location)) ?? displays.FirstOrDefault();
        }

        /// <summary>
        /// The display a place in points is on, or the main display when it is on none. Displays never overlap in points.
        /// In pixels they can, when a Retina display sits beside another one.
        /// </summary>
        public static MacOSDisplay FindDisplayAtPoint(MacOSDisplay[] displays, double x, double y)
        {
            return displays.FirstOrDefault(d => x >= d.Points.Left && x < d.Points.Right && y >= d.Points.Top && y < d.Points.Bottom) ??
                displays.FirstOrDefault();
        }

        public static Point PointsToPixels(MacOSDisplay[] displays, double x, double y)
        {
            MacOSDisplay display = FindDisplayAtPoint(displays, x, y);

            if (display == null)
            {
                return new Point((int)Math.Round(x), (int)Math.Round(y));
            }

            return new Point(display.Pixels.X + (int)Math.Round((x - display.Points.X) * display.Scale),
                display.Pixels.Y + (int)Math.Round((y - display.Points.Y) * display.Scale));
        }

        public static Rectangle PointsToPixels(MacOSDisplay[] displays, RectangleF points)
        {
            // A window belongs to the display its centre is on, also when part of it hangs over the edge.
            double centerX = points.X + (points.Width / 2), centerY = points.Y + (points.Height / 2);
            MacOSDisplay display = displays.FirstOrDefault(d => centerX >= d.Points.Left && centerX < d.Points.Right &&
                centerY >= d.Points.Top && centerY < d.Points.Bottom) ?? displays.FirstOrDefault();

            if (display == null)
            {
                return Rectangle.Round(points);
            }

            return new Rectangle(display.Pixels.X + (int)Math.Round((points.X - display.Points.X) * display.Scale),
                display.Pixels.Y + (int)Math.Round((points.Y - display.Points.Y) * display.Scale),
                (int)Math.Round(points.Width * display.Scale), (int)Math.Round(points.Height * display.Scale));
        }

        public static RectangleF PixelsToPoints(MacOSDisplay display, Rectangle pixels)
        {
            return new RectangleF((float)(display.Points.X + ((pixels.X - display.Pixels.X) / display.Scale)),
                (float)(display.Points.Y + ((pixels.Y - display.Pixels.Y) / display.Scale)),
                (float)(pixels.Width / display.Scale), (float)(pixels.Height / display.Scale));
        }

        /// <summary>A pixel as the point macOS places a window at.</summary>
        public static Point PixelsToPoints(Point pixels)
        {
            MacOSDisplay[] displays = GetDisplays();
            MacOSDisplay display = displays.FirstOrDefault(d => d.Pixels.Contains(pixels)) ?? FindDisplay(displays, new Rectangle(pixels, new Size(1, 1)));

            if (display == null)
            {
                return pixels;
            }

            return new Point((int)Math.Round(display.Points.X + ((pixels.X - display.Pixels.X) / display.Scale)),
                (int)Math.Round(display.Points.Y + ((pixels.Y - display.Pixels.Y) / display.Scale)));
        }

        public static Point GetCursorPosition()
        {
            return GetCursorPosition(GetDisplays());
        }

        /// <summary>Where the cursor is among displays read earlier, for a caller that asks many times a second.</summary>
        public static Point GetCursorPosition(MacOSDisplay[] displays)
        {
            return TryGetCursorPoint(out MacOSNative.CGPoint location) ? PointsToPixels(displays, location.X, location.Y) : Point.Empty;
        }

        /// <summary>The display the cursor is on.</summary>
        public static MacOSDisplay GetCursorDisplay()
        {
            MacOSDisplay[] displays = GetDisplays();
            return TryGetCursorPoint(out MacOSNative.CGPoint location) ? FindDisplayAtPoint(displays, location.X, location.Y) : displays.FirstOrDefault();
        }

        private static bool TryGetCursorPoint(out MacOSNative.CGPoint location)
        {
            IntPtr eventRef = MacOSNative.CGEventCreate(IntPtr.Zero);

            if (eventRef == IntPtr.Zero)
            {
                location = default;
                return false;
            }

            try
            {
                location = MacOSNative.CGEventGetLocation(eventRef);
                return true;
            }
            finally
            {
                MacOSNative.CFRelease(eventRef);
            }
        }

        public static void SetCursorPosition(int x, int y)
        {
            MacOSDisplay[] displays = GetDisplays();
            MacOSDisplay display = displays.FirstOrDefault(d => d.Pixels.Contains(x, y)) ?? displays.FirstOrDefault();

            if (display != null)
            {
                RectangleF points = PixelsToPoints(display, new Rectangle(x, y, 0, 0));
                MacOSNative.CGWarpMouseCursorPosition(new MacOSNative.CGPoint { X = points.X, Y = points.Y });
            }
        }

        /// <summary>Ordinary windows that are on screen, front to back.</summary>
        public static MacOSWindow[] GetWindows()
        {
            return ReadWindows(MacOSNative.WindowListOnScreenOnly | MacOSNative.WindowListExcludeDesktopElements, 0, true);
        }

        public static MacOSWindow GetWindow(IntPtr handle)
        {
            uint id = unchecked((uint)handle.ToInt64());

            if (id == 0)
            {
                return null;
            }

            return ReadWindows(MacOSNative.WindowListIncludingWindow, id, false).FirstOrDefault(x => x.ID == id);
        }

        /// <summary>The frontmost ordinary window, which is the one the user is working in.</summary>
        public static MacOSWindow GetActiveWindow()
        {
            return GetWindows().FirstOrDefault();
        }

        public static IntPtr GetActiveWindowHandle()
        {
            MacOSWindow window = GetActiveWindow();
            return window == null ? IntPtr.Zero : (IntPtr)window.ID;
        }

        public static Rectangle GetWindowRectangle(IntPtr handle)
        {
            return GetWindow(handle)?.Pixels ?? Rectangle.Empty;
        }

        /// <summary>The frontmost window with this title, or failing that one whose title or application name contains it.</summary>
        public static IntPtr SearchWindow(string windowTitle)
        {
            if (string.IsNullOrEmpty(windowTitle))
            {
                return IntPtr.Zero;
            }

            MacOSWindow[] windows = GetWindows();
            MacOSWindow window = windows.FirstOrDefault(x => x.Title.Equals(windowTitle, StringComparison.OrdinalIgnoreCase)) ??
                windows.FirstOrDefault(x => x.Title.Contains(windowTitle, StringComparison.OrdinalIgnoreCase)) ??
                windows.FirstOrDefault(x => x.OwnerName.Contains(windowTitle, StringComparison.OrdinalIgnoreCase));

            return window == null ? IntPtr.Zero : (IntPtr)window.ID;
        }

        /// <summary>A window's title, or its application's name where macOS keeps the title back.</summary>
        public static string GetWindowTitle(IntPtr handle)
        {
            MacOSWindow window = GetWindow(handle);

            if (window == null)
            {
                return "";
            }

            return string.IsNullOrEmpty(window.Title) ? window.OwnerName : window.Title;
        }

        /// <summary>The process that owns a window, or null when the window or the process is gone.</summary>
        public static Process GetWindowProcess(IntPtr handle)
        {
            MacOSWindow window = GetWindow(handle);

            if (window == null || window.ProcessID <= 0)
            {
                return null;
            }

            try
            {
                return Process.GetProcessById(window.ProcessID);
            }
            catch (ArgumentException)
            {
                return null;
            }
        }

        private static MacOSWindow[] ReadWindows(uint option, uint relativeToWindow, bool ordinaryOnly)
        {
            IntPtr array = MacOSNative.CGWindowListCopyWindowInfo(option, relativeToWindow);

            if (array == IntPtr.Zero)
            {
                return Array.Empty<MacOSWindow>();
            }

            try
            {
                MacOSDisplay[] displays = GetDisplays();
                List<MacOSWindow> windows = new List<MacOSWindow>();
                nint count = MacOSNative.CFArrayGetCount(array);

                for (nint i = 0; i < count; i++)
                {
                    IntPtr info = MacOSNative.CFArrayGetValueAtIndex(array, i);

                    if (info == IntPtr.Zero || !MacOSNative.TryGetRect(info, KeyBounds.Value, out MacOSNative.CGRect bounds))
                    {
                        continue;
                    }

                    if (ordinaryOnly)
                    {
                        // Layer 0 holds application windows; the menu bar, the Dock and overlays are on other layers.
                        if (MacOSNative.GetInteger(info, KeyLayer.Value) != 0 || MacOSNative.GetDouble(info, KeyAlpha.Value, 1) <= 0 ||
                            bounds.Size.Width < MinWindowSize || bounds.Size.Height < MinWindowSize)
                        {
                            continue;
                        }
                    }

                    RectangleF points = new RectangleF((float)bounds.Origin.X, (float)bounds.Origin.Y, (float)bounds.Size.Width, (float)bounds.Size.Height);

                    windows.Add(new MacOSWindow
                    {
                        ID = unchecked((uint)MacOSNative.GetInteger(info, KeyNumber.Value)),
                        ProcessID = (int)MacOSNative.GetInteger(info, KeyOwnerPID.Value),
                        OwnerName = MacOSNative.GetString(info, KeyOwnerName.Value) ?? "",
                        Title = MacOSNative.GetString(info, KeyName.Value) ?? "",
                        Points = points,
                        Pixels = PointsToPixels(displays, points)
                    });
                }

                return windows.ToArray();
            }
            finally
            {
                MacOSNative.CFRelease(array);
            }
        }
    }
}
