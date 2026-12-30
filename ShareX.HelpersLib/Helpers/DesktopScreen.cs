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

using ShareX.AvaloniaUI.Integration;
using System;
using System.Drawing;
using System.Linq;

namespace ShareX.HelpersLib;

/// <summary>A display snapshot in physical pixels, matching screenshot coordinates.</summary>
public sealed class DesktopScreen
{
    public Rectangle Bounds { get; }
    public Rectangle WorkingArea { get; }
    public bool Primary { get; }
    /// <summary>Windows device name, such as \\.\DISPLAY2; null on other platforms.</summary>
    public string DeviceName { get; }
    /// <summary>Monitor model name; several monitors can share it.</summary>
    public string DisplayName { get; }

    private DesktopScreen(Avalonia.Platform.Screen screen)
    {
        Bounds = new Rectangle(screen.Bounds.X, screen.Bounds.Y, screen.Bounds.Width, screen.Bounds.Height);
        WorkingArea = new Rectangle(screen.WorkingArea.X, screen.WorkingArea.Y, screen.WorkingArea.Width, screen.WorkingArea.Height);
        Primary = screen.IsPrimary;
        DeviceName = GetDeviceName(screen);
        DisplayName = screen.DisplayName;
    }

    // macOS: the bounds come from the system in pixels. Avalonia reports a screen in its own unit there, so only the
    // share of the screen that the menu bar and the Dock take is read from it.
    private DesktopScreen(MacOSDisplay display, Avalonia.Platform.Screen screen)
    {
        Bounds = display.Pixels;
        WorkingArea = display.Pixels;
        Primary = display.Main;
        DisplayName = screen?.DisplayName ?? "Display " + display.ID;

        if (screen != null && screen.Bounds.Width > 0 && screen.Bounds.Height > 0)
        {
            double scaleX = (double)display.Pixels.Width / screen.Bounds.Width, scaleY = (double)display.Pixels.Height / screen.Bounds.Height;
            WorkingArea = Rectangle.Intersect(display.Pixels, new Rectangle(
                display.Pixels.X + (int)Math.Round((screen.WorkingArea.X - screen.Bounds.X) * scaleX),
                display.Pixels.Y + (int)Math.Round((screen.WorkingArea.Y - screen.Bounds.Y) * scaleY),
                (int)Math.Round(screen.WorkingArea.Width * scaleX), (int)Math.Round(screen.WorkingArea.Height * scaleY)));
        }
    }

    public static string GetDeviceName(Avalonia.Platform.Screen screen) =>
        OperatingSystem.IsWindows() ? NativeMethods.GetMonitorDeviceName(screen.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero) : null;

    public static DesktopScreen[] AllScreens => !OperatingSystem.IsWindows() ? GetMacOSScreens() : DesktopServices.Run(() =>
        DesktopServices.GetWindow().Screens.All.Select(x => new DesktopScreen(x)).ToArray());

    private static DesktopScreen[] GetMacOSScreens()
    {
        Avalonia.Platform.Screen[] screens = DesktopServices.Run(() => DesktopServices.GetWindow().Screens.All.ToArray());

        return MacOSDesktop.GetDisplays().Select(display => new DesktopScreen(display, screens.FirstOrDefault(screen =>
            unchecked((uint)(screen.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero).ToInt64()) == display.ID))).ToArray();
    }

    private static DesktopScreen FindScreen(Rectangle bounds)
    {
        DesktopScreen[] screens = AllScreens;
        DesktopScreen best = null;
        long bestArea = 0;

        foreach (DesktopScreen screen in screens)
        {
            Rectangle overlap = Rectangle.Intersect(screen.Bounds, bounds);
            long area = (long)overlap.Width * overlap.Height;

            if (area > bestArea)
            {
                best = screen;
                bestArea = area;
            }
        }

        return best ?? screens.FirstOrDefault(x => x.Bounds.Contains(bounds.Location)) ?? screens.FirstOrDefault(x => x.Primary) ?? screens.FirstOrDefault();
    }

    public static DesktopScreen PrimaryScreen => AllScreens.FirstOrDefault(x => x.Primary) ?? AllScreens.FirstOrDefault();

    public static DesktopScreen FromPoint(Point point) => !OperatingSystem.IsWindows() ? FindScreen(new Rectangle(point, Size.Empty)) : DesktopServices.Run(() =>
    {
        var screens = DesktopServices.GetWindow().Screens;
        var screen = screens.ScreenFromPoint(new Avalonia.PixelPoint(point.X, point.Y)) ?? screens.Primary;
        return screen == null ? null : new DesktopScreen(screen);
    });

    /// <summary>The screen the mouse cursor is on.</summary>
    public static DesktopScreen FromCursor()
    {
        if (OperatingSystem.IsWindows()) return FromPoint(CaptureHelpers.GetCursorPosition());

        // Not by the cursor's pixel: that one can be on two displays, which overlap in pixels when their scales differ
        MacOSDisplay display = MacOSDesktop.GetCursorDisplay();
        return AllScreens.FirstOrDefault(x => x.Bounds == display?.Pixels) ?? PrimaryScreen;
    }

    public static DesktopScreen FromRectangle(Rectangle bounds) => !OperatingSystem.IsWindows() ? FindScreen(bounds) : DesktopServices.Run(() =>
    {
        var screens = DesktopServices.GetWindow().Screens;
        var screen = screens.ScreenFromBounds(new Avalonia.PixelRect(bounds.X, bounds.Y, bounds.Width, bounds.Height)) ?? screens.Primary;
        return screen == null ? null : new DesktopScreen(screen);
    });

    public static DesktopScreen FromHandle(IntPtr handle) =>
        OperatingSystem.IsWindows() ? FromRectangle(NativeMethods.GetWindowRect(handle)) : PrimaryScreen;
}
