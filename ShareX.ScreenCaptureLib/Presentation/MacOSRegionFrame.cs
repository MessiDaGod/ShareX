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

#nullable enable

using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using ShareX.HelpersLib;
using System;
using DrawingRectangle = System.Drawing.Rectangle;

namespace ShareX.ScreenCaptureLib;

/// <summary>
/// A line around part of the screen on macOS, to show what is being recorded or captured. It lies outside the area, so it
/// is in no picture of it, and clicks go through it. On Windows ScreenRecordWindow and ScrollingCaptureRegionWindow draw
/// theirs by cutting a hole in a window, which macOS has no call for.
/// </summary>
[System.Runtime.Versioning.SupportedOSPlatform("macos")]
public sealed class MacOSRegionFrame : Window
{
    public const string WindowTitle = "ShareX - Region frame";

    private readonly Border _line;
    private readonly PixelPoint _corner;
    private bool _closed;

    /// <param name="area">The area to draw around, in pixels.</param>
    /// <param name="thickness">The width of the line, in points.</param>
    public MacOSRegionFrame(DrawingRectangle area, Color color, int thickness = 2)
    {
        DrawingRectangle frame = GetFrame(area, MacOSDesktop.FindDisplay(MacOSDesktop.GetDisplays(), area), thickness, out _corner);

        Title = WindowTitle;
        WindowDecorations = WindowDecorations.None;
        CanResize = false;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Focusable = false;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        Background = Brushes.Transparent;
        Width = frame.Width;
        Height = frame.Height;
        Position = new PixelPoint(frame.X, frame.Y);

        _line = new Border
        {
            BorderBrush = new SolidColorBrush(color),
            BorderThickness = new Thickness(thickness),
            Background = Brushes.Transparent,
            IsHitTestVisible = false
        };

        Content = _line;
        Opened += OnOpened;
    }

    public void SetColor(Color color)
    {
        Post(() => _line.BorderBrush = new SolidColorBrush(color));
    }

    public void CloseFrame()
    {
        Post(Close);
    }

    protected override void OnClosed(EventArgs e)
    {
        _closed = true;
        base.OnClosed(e);
    }

    private void Post(Action action)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            if (!_closed)
            {
                action();
            }
        }
        else
        {
            Dispatcher.UIThread.Post(() =>
            {
                if (!_closed)
                {
                    action();
                }
            });
        }
    }

    private void OnOpened(object? sender, EventArgs e)
    {
        MacOSWindows.LetMouseThrough(this);
        // macOS moves a window that reaches over the menu bar down as it is shown, which would put the line in the area
        Helpers.EnsureWindowPosition(this, _corner.X, _corner.Y);
    }

    /// <summary>
    /// The frame's place and size in points, as macOS places a window, and its corner in pixels. A window sits on whole
    /// points and a point can be two pixels, so each side is moved outward to the next whole point: the line may stand a
    /// pixel off the area, and is never in it.
    /// </summary>
    public static DrawingRectangle GetFrame(DrawingRectangle area, MacOSDisplay? display, int thickness, out PixelPoint corner)
    {
        double scale = display != null && display.Scale > 0 ? display.Scale : 1;
        DrawingRectangle pixels = display?.Pixels ?? DrawingRectangle.Empty;
        double pointsX = display?.Points.X ?? 0, pointsY = display?.Points.Y ?? 0;

        int left = (int)Math.Floor((area.Left - pixels.X) / scale) - thickness;
        int top = (int)Math.Floor((area.Top - pixels.Y) / scale) - thickness;
        int right = (int)Math.Ceiling((area.Right - pixels.X) / scale) + thickness;
        int bottom = (int)Math.Ceiling((area.Bottom - pixels.Y) / scale) + thickness;

        corner = new PixelPoint(pixels.X + (int)Math.Round(left * scale), pixels.Y + (int)Math.Round(top * scale));

        return new DrawingRectangle((int)Math.Round(pointsX) + left, (int)Math.Round(pointsY) + top, right - left, bottom - top);
    }
}
