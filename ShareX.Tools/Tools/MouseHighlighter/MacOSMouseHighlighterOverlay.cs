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
using Avalonia.Media;
using Avalonia.Media.Immutable;
using ShareX.HelpersLib;
using DrawingColor = System.Drawing.Color;
using DrawingPoint = System.Drawing.Point;
using DrawingRectangle = System.Drawing.Rectangle;

namespace ShareX.Tools;

/// <summary>
/// What the mouse highlighter draws on, on macOS: a clear window over one display that shows the highlights and lets
/// every click through. Windows moves a small layered window to wherever there is something to draw; a window moved
/// sixty times a second stutters on macOS, and one that is clear and still costs nothing there.
/// The sizes in the options are taken as points, so a highlight is as large on a Retina display as on any other.
/// </summary>
[System.Runtime.Versioning.SupportedOSPlatform("macos")]
internal sealed class MacOSMouseHighlighterOverlay : Window, IMouseHighlighterOverlay
{
    public const string WindowTitle = "ShareX - Mouse highlighter overlay";

    private readonly MouseHighlighterService _service;
    private readonly DrawingRectangle _pixels;
    private readonly double _scale;
    private readonly Surface _surface;
    private DrawingPoint _drawnCursor;
    private bool _drawn;
    private bool _closed;

    public MacOSMouseHighlighterOverlay(MouseHighlighterService service, MacOSDisplay display)
    {
        _service = service;
        _pixels = display.Pixels;
        _scale = display.Scale > 0 ? display.Scale : 1;

        Title = WindowTitle;
        WindowDecorations = WindowDecorations.None;
        CanResize = false;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Focusable = false;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        Background = Brushes.Transparent;
        Width = display.Points.Width;
        Height = display.Points.Height;
        Position = new PixelPoint((int)Math.Round(display.Points.X), (int)Math.Round(display.Points.Y));
        Content = _surface = new Surface(this);
        Opened += OnOpened;
        Show();
    }

    private void OnOpened(object? sender, EventArgs e)
    {
        MacOSWindows.LetMouseThrough(this);
        // Over the menu bar and the Dock, where a click is to be shown as well, and on whichever Space is showing
        MacOSWindows.CoverMenuBar(this);
        // macOS moves a window that reaches over the menu bar down as it is shown
        Helpers.EnsureWindowPosition(this, _pixels.X, _pixels.Y);
        DebugHelper.WriteLine($"Mouse highlighter overlay over the display at {_pixels.X}, {_pixels.Y}, {_pixels.Width} by {_pixels.Height} pixels.");
    }

    protected override void OnClosed(EventArgs e)
    {
        _closed = true;
        base.OnClosed(e);
    }

    public void Refresh()
    {
        if (_closed) return;

        MouseHighlighterOptions options = _service.Options;
        int reach = (int)Math.Ceiling((Math.Max(options.Radius, options.RippleSize / 2) + 16) * _scale);
        bool highlights = false;

        foreach (MouseHighlight highlight in _service.Highlights)
        {
            if (options.GetColor(highlight.Button).A > 0 && IsNear(highlight.Position, reach))
            {
                highlights = true;
                break;
            }
        }

        bool circle = options.Mode == MouseHighlightMode.Circle && options.AlwaysColor.A > 0 && IsNear(_service.CursorPosition, reach);
        bool draws = highlights || circle;

        // Drawn again while a highlight grows or fades or the circle moves, and once more after the last, to clear
        if (highlights || draws != _drawn || (circle && _service.CursorPosition != _drawnCursor))
        {
            _drawn = draws;
            _drawnCursor = _service.CursorPosition;
            _surface.InvalidateVisual();
        }
    }

    private bool IsNear(DrawingPoint pixel, int reach) =>
        pixel.X >= _pixels.Left - reach && pixel.X < _pixels.Right + reach && pixel.Y >= _pixels.Top - reach && pixel.Y < _pixels.Bottom + reach;

    private Point ToLocal(DrawingPoint pixel) => new((pixel.X - _pixels.X) / _scale, (pixel.Y - _pixels.Y) / _scale);

    private void Draw(DrawingContext context)
    {
        MouseHighlighterOptions options = _service.Options;
        double time = _service.Time;

        if (options.Mode == MouseHighlightMode.Circle && options.AlwaysColor.A > 0)
        {
            context.DrawEllipse(Brush(options.AlwaysColor), null, ToLocal(_service.CursorPosition), options.Radius, options.Radius);
        }

        foreach (MouseHighlight highlight in _service.Highlights)
        {
            DrawingColor color = options.GetColor(highlight.Button);
            if (color.A == 0) continue;
            Point center = ToLocal(highlight.Position);

            if (options.Mode == MouseHighlightMode.Circle)
            {
                context.DrawEllipse(Brush(color, FadeOpacity(highlight, options, time)), null, center, options.Radius, options.Radius);
                continue;
            }

            double progress = Math.Clamp((time - highlight.Started) / options.RippleDuration, 0, 1);
            double fade = highlight.Released.HasValue
                ? 1 - Math.Clamp((time - highlight.Released.Value) / options.RippleDuration, 0, 1) : 1;
            double radius = options.RippleSize / 2d * (0.35 + 0.65 * progress);
            ImmutablePen ring = new(Brush(color, fade * options.RippleIntensity), 3 * options.RippleIntensity);

            if (highlight.Crosshairs)
            {
                double gap = radius * 0.4;
                context.DrawLine(ring, new Point(center.X - radius, center.Y), new Point(center.X - gap, center.Y));
                context.DrawLine(ring, new Point(center.X + gap, center.Y), new Point(center.X + radius, center.Y));
                context.DrawLine(ring, new Point(center.X, center.Y - radius), new Point(center.X, center.Y - gap));
                context.DrawLine(ring, new Point(center.X, center.Y + gap), new Point(center.X, center.Y + radius));
            }
            else
            {
                // Windows softens the edge of the fill as well, which under the ring does not show
                context.DrawEllipse(Brush(color, fade * options.RippleIntensity * 0.3), ring, center, radius, radius);
            }
        }
    }

    private static double FadeOpacity(MouseHighlight highlight, MouseHighlighterOptions options, double time)
    {
        if (!highlight.Released.HasValue) return 1;
        double age = time - highlight.Released.Value - options.FadeDelay;
        if (age < 0) return 1;
        return options.FadeDuration == 0 ? 0 : Math.Clamp(1 - age / options.FadeDuration, 0, 1);
    }

    private static ImmutableSolidColorBrush Brush(DrawingColor color, double opacity = 1) =>
        new(Color.FromArgb((byte)Math.Clamp(Math.Round(color.A * opacity), 0, 255), color.R, color.G, color.B));

    public void Dispose()
    {
        if (!_closed) Close();
    }

    private sealed class Surface : Control
    {
        private readonly MacOSMouseHighlighterOverlay _owner;

        public Surface(MacOSMouseHighlighterOverlay owner)
        {
            _owner = owner;
            IsHitTestVisible = false;
        }

        public override void Render(DrawingContext context) => _owner.Draw(context);
    }
}
