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

using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using System;
using System.Linq;

namespace ShareX.HelpersLib
{
    /// <summary>
    /// Avalonia's screens and window positions in pixels. ShareX works in pixels, the unit of a screenshot, and on Windows
    /// so does Avalonia. On macOS Avalonia reports a screen's bounds and places a window in points, and a point is two
    /// pixels wide on a Retina display, so there a pixel is converted before it is compared with either.
    /// </summary>
    public static class ScreenPixels
    {
        /// <summary>
        /// How many of the units a screen's bounds and a window's position are in make one device-independent unit of a
        /// window on that screen: the screen's scaling on Windows, and 1 on macOS.
        /// </summary>
        public static double GetUnitScaling(this Screen screen)
        {
            return OperatingSystem.IsMacOS() ? 1 : screen.Scaling;
        }

        /// <summary>The position to give a window for its corner to be on this pixel.</summary>
        public static PixelPoint ToWindowPosition(PixelPoint pixel)
        {
            if (!OperatingSystem.IsMacOS())
            {
                return pixel;
            }

            System.Drawing.Point points = MacOSDesktop.PixelsToPoints(new System.Drawing.Point(pixel.X, pixel.Y));
            return new PixelPoint(points.X, points.Y);
        }

        /// <summary>The pixel that a window position, or a point from PointToScreen, is on.</summary>
        public static PixelPoint ToPixel(PixelPoint windowPosition)
        {
            if (!OperatingSystem.IsMacOS())
            {
                return windowPosition;
            }

            System.Drawing.Point pixels = MacOSDesktop.PointsToPixels(MacOSDesktop.Displays, windowPosition.X, windowPosition.Y);
            return new PixelPoint(pixels.X, pixels.Y);
        }

        /// <summary>The screen a pixel is on, or null when it is on none.</summary>
        public static Screen ScreenFromPixel(this Screens screens, PixelPoint pixel)
        {
            if (!OperatingSystem.IsMacOS())
            {
                return screens.ScreenFromPoint(pixel);
            }

            MacOSDisplay display = MacOSDesktop.Displays.FirstOrDefault(x => x.Pixels.Contains(pixel.X, pixel.Y));
            return display == null ? null : screens.All.FirstOrDefault(x => GetDisplayID(x) == display.ID);
        }

        /// <summary>A screen's bounds in pixels.</summary>
        public static PixelRect GetPixelBounds(this Screen screen)
        {
            if (!OperatingSystem.IsMacOS())
            {
                return screen.Bounds;
            }

            uint id = GetDisplayID(screen);
            MacOSDisplay display = MacOSDesktop.Displays.FirstOrDefault(x => x.ID == id);

            if (display == null)
            {
                return new PixelRect((int)Math.Round(screen.Bounds.X * screen.Scaling), (int)Math.Round(screen.Bounds.Y * screen.Scaling),
                    (int)Math.Round(screen.Bounds.Width * screen.Scaling), (int)Math.Round(screen.Bounds.Height * screen.Scaling));
            }

            return new PixelRect(display.Pixels.X, display.Pixels.Y, display.Pixels.Width, display.Pixels.Height);
        }

        /// <summary>A screen's working area in pixels: the part the menu bar and the Dock, or the taskbar, leave free.</summary>
        public static PixelRect GetPixelWorkingArea(this Screen screen)
        {
            if (!OperatingSystem.IsMacOS() || screen.Bounds.Width <= 0 || screen.Bounds.Height <= 0)
            {
                return screen.WorkingArea;
            }

            PixelRect pixels = screen.GetPixelBounds();
            double scaleX = (double)pixels.Width / screen.Bounds.Width, scaleY = (double)pixels.Height / screen.Bounds.Height;

            return new PixelRect(pixels.X + (int)Math.Round((screen.WorkingArea.X - screen.Bounds.X) * scaleX),
                pixels.Y + (int)Math.Round((screen.WorkingArea.Y - screen.Bounds.Y) * scaleY),
                (int)Math.Round(screen.WorkingArea.Width * scaleX), (int)Math.Round(screen.WorkingArea.Height * scaleY));
        }

        // On macOS the handle of an Avalonia screen is the display's number
        private static uint GetDisplayID(Screen screen)
        {
            return unchecked((uint)(screen.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero).ToInt64());
        }
    }
}
