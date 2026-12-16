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
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;
using ShareX.AvaloniaUI.Theming;
using ShareX.HelpersLib;
using ShareX.ScreenCaptureLib.Localization;
using System;
using System.Diagnostics;
using DrawingRectangle = System.Drawing.Rectangle;

namespace ShareX.ScreenCaptureLib;

/// <summary>
/// The bar that stays up while ShareX records the screen on macOS: a timer, Pause, Restart, Stop and Abort. It sits under the recorded
/// area, or over it, and only when neither has room inside it. The window ScreenRecordWindow draws on Windows, with its
/// frame around the area, is built on Win32 and has no counterpart here yet.
/// </summary>
[System.Runtime.Versioning.SupportedOSPlatform("macos")]
public sealed class MacOSScreenRecordBar : Window
{
    public const string WindowTitle = "ShareX - Screen recording";

    // Units between the bar and the recorded area
    private const double Gap = 8;

    public event Action? PauseRequested;
    public event Action? RestartRequested;
    public event Action? StopRequested;
    public event Action? AbortRequested;

    private readonly DrawingRectangle _area;
    private readonly Stopwatch _clock = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly Border _dot;
    private readonly TextBlock _text;
    private readonly Button _pauseButton;
    private readonly Button _restartButton;
    private readonly Button _stopButton;
    private readonly Button _abortButton;
    private TimeSpan _countdown;
    private DateTime _abortAskedUntil;
    private bool _closed;
    private bool _movedByUser;
    private bool _started;

    /// <param name="area">The recorded area, in pixels.</param>
    public MacOSScreenRecordBar(DrawingRectangle area)
    {
        _area = area;

        Title = WindowTitle;
        WindowDecorations = WindowDecorations.None;
        CanResize = false;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        SizeToContent = SizeToContent.WidthAndHeight;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        Background = Brushes.Transparent;
        RequestedThemeVariant = ThemeManager.GetCurrentTheme();

        _dot = new Border
        {
            Width = 11,
            Height = 11,
            CornerRadius = new CornerRadius(6),
            Background = Brushes.Goldenrod,
            VerticalAlignment = VerticalAlignment.Center
        };

        _text = new TextBlock
        {
            Text = Strings.ScreenRecordForm_StartRecording_Waiting___,
            FontSize = 14,
            MinWidth = 58,
            VerticalAlignment = VerticalAlignment.Center
        };

        // Only once FFmpeg is recording: there is nothing to pause before that
        _pauseButton = new Button { Content = Strings.Pause, IsEnabled = false, VerticalAlignment = VerticalAlignment.Center };
        _pauseButton.Click += (_, _) => PauseRequested?.Invoke();

        _restartButton = new Button { Content = Strings.ScreenRecordWindow_Restart, IsEnabled = false, VerticalAlignment = VerticalAlignment.Center };
        _restartButton.Click += (_, _) => RestartRequested?.Invoke();

        _stopButton = new Button { Content = Strings.ScreenRecordForm_Stop, VerticalAlignment = VerticalAlignment.Center };
        _stopButton.Click += (_, _) => StopRequested?.Invoke();

        _abortButton = new Button { Content = Strings.ScreenRecordWindow_Abort, VerticalAlignment = VerticalAlignment.Center };
        _abortButton.Click += (_, _) => RequestAbort();

        StackPanel panel = new()
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10
        };
        panel.Children.Add(_dot);
        panel.Children.Add(_text);
        panel.Children.Add(_pauseButton);
        panel.Children.Add(_restartButton);
        panel.Children.Add(_stopButton);
        panel.Children.Add(_abortButton);

        Border bar = new()
        {
            Padding = new Thickness(12, 6),
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Child = panel
        };
        bar.Bind(Border.BackgroundProperty, this.GetResourceObservable("ShareX.Brush.Background.Toolbar"));
        bar.Bind(Border.BorderBrushProperty, this.GetResourceObservable("ShareX.Brush.Border"));

        // The bar can be dragged out of the way by any part that is not a button
        bar.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            {
                _movedByUser = true;
                BeginMoveDrag(e);
            }
        };

        Content = bar;

        _timer.Tick += (_, _) => UpdateText();
        // macOS opens the window at a size of its own and fits it to the bar a moment later, and the bar grows and
        // shrinks with its text, so it is placed again whenever its size changes
        Opened += (_, _) => Place();
        SizeChanged += (_, _) => Place();
    }

    /// <summary>Abort then asks first: the timer's place says what a second press would do, for a few seconds.</summary>
    public bool AskConfirmationOnAbort { get; set; }

    /// <summary>False leaves Pause off the bar, for a recording that cannot be paused. Set it before the bar is shown.</summary>
    public bool PauseAvailable
    {
        get => _pauseButton.IsVisible;
        set => _pauseButton.IsVisible = value;
    }

    /// <summary>Counts down to the start of the recording.</summary>
    public void ShowCountdown(int milliseconds)
    {
        Post(() =>
        {
            _countdown = TimeSpan.FromMilliseconds(milliseconds);
            _clock.Restart();
            _timer.Start();
            UpdateText();
        });
    }

    /// <summary>The recording has started, or goes on after a pause: the dot turns red and the timer counts up from where it was.</summary>
    public void ShowRecording()
    {
        Post(() =>
        {
            _countdown = TimeSpan.Zero;
            _dot.Background = Brushes.Red;

            if (_started)
            {
                _clock.Start();
            }
            else
            {
                _started = true;
                _clock.Restart();
            }

            _pauseButton.Content = Strings.Pause;
            _pauseButton.IsEnabled = true;
            _restartButton.IsEnabled = true;
            _timer.Start();
            UpdateText();
        });
    }

    /// <summary>What was recorded is thrown away and the recording starts again: the timer goes back to nothing.</summary>
    public void ShowRestarting()
    {
        Post(() =>
        {
            _started = false;
            _countdown = TimeSpan.Zero;
            _timer.Stop();
            _clock.Reset();
            _dot.Background = Brushes.Goldenrod;
            _pauseButton.Content = Strings.Pause;
            _pauseButton.IsEnabled = false;
            _restartButton.IsEnabled = false;
            _text.Text = Strings.ScreenRecordForm_StartRecording_Waiting___;
        });
    }

    /// <summary>The recording is paused: the timer stops where it is, and Pause becomes Resume.</summary>
    public void ShowPaused()
    {
        Post(() =>
        {
            _timer.Stop();
            _clock.Stop();
            _dot.Background = Brushes.Goldenrod;
            _pauseButton.Content = Strings.Resume;
            _pauseButton.IsEnabled = true;
            UpdateText();
        });
    }

    /// <summary>The recording is over and is being encoded, which cannot be stopped. Progress is a percentage, or less than zero when unknown.</summary>
    public void ShowEncoding(int progress)
    {
        Post(() =>
        {
            _timer.Stop();
            _clock.Stop();
            _dot.Background = Brushes.Goldenrod;
            _pauseButton.IsEnabled = false;
            _restartButton.IsEnabled = false;
            _stopButton.IsEnabled = false;
            _abortButton.IsEnabled = false;
            string encoding = Strings.ScreenRecordForm_StartRecording_Encoding___;
            _text.Text = progress >= 0 ? $"{encoding} {progress}%" : encoding;
        });
    }

    public void CloseBar()
    {
        Post(() =>
        {
            if (!_closed)
            {
                _closed = true;
                _timer.Stop();
                Close();
            }
        });
    }

    protected override void OnClosed(EventArgs e)
    {
        _closed = true;
        _timer.Stop();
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

    private void RequestAbort()
    {
        if (AskConfirmationOnAbort && DateTime.UtcNow > _abortAskedUntil)
        {
            _abortAskedUntil = DateTime.UtcNow.AddSeconds(4);
            _text.Text = Strings.ScreenRecordWindow_Abort_this_recording;
            DispatcherTimer.RunOnce(() =>
            {
                if (!_closed && _abortButton.IsEnabled) UpdateText();
            }, TimeSpan.FromSeconds(4.1));
            return;
        }

        _abortAskedUntil = DateTime.MinValue;
        AbortRequested?.Invoke();
    }

    private void UpdateText()
    {
        if (DateTime.UtcNow < _abortAskedUntil)
        {
            return;
        }

        TimeSpan value = _clock.Elapsed;

        if (_countdown > TimeSpan.Zero)
        {
            value = _countdown - value;

            if (value < TimeSpan.Zero)
            {
                value = TimeSpan.Zero;
            }
        }

        _text.Text = value.ToString(value.TotalHours >= 1 ? "h\\:mm\\:ss" : "mm\\:ss");
    }

    private void Place()
    {
        if (_closed || _movedByUser || !IsVisible)
        {
            return;
        }

        try
        {
            MacOSDisplay? display = MacOSDesktop.FindDisplay(MacOSDesktop.GetDisplays(), _area);

            if (display == null)
            {
                return;
            }

            // The bar's size is in points, and everything it is placed against is in pixels
            int width = (int)Math.Ceiling(Bounds.Width * display.Scale), height = (int)Math.Ceiling(Bounds.Height * display.Scale);
            int gap = (int)Math.Round(Gap * display.Scale);
            DrawingRectangle free = display.Pixels;
            Screen? screen = Screens.ScreenFromPixel(new PixelPoint(free.X + (free.Width / 2), free.Y + (free.Height / 2)));

            if (screen != null)
            {
                // Without the menu bar and the Dock
                PixelRect working = screen.GetPixelWorkingArea();
                free = new DrawingRectangle(working.X, working.Y, working.Width, working.Height);
            }

            DrawingRectangle bar = GetBarPlace(_area, free, width, height, gap);
            Position = ScreenPixels.ToWindowPosition(new PixelPoint(bar.X, bar.Y));
            DebugHelper.WriteLine($"Screen recording bar at {bar.X}, {bar.Y}, {bar.Width} by {bar.Height} pixels, for the area {_area}.");

            // Kept out of the recording only where there was no room for it outside the area. Said again at each placing:
            // the first comes before the bar has its size, when the size macOS opened it with can reach into the area
            MacOSWindows.HideFromCapture(this, bar.IntersectsWith(_area));
        }
        catch (Exception ex)
        {
            DebugHelper.WriteException(ex, "Could not place the screen recording bar.");
        }
    }

    /// <summary>
    /// Where the bar goes, all in pixels: centered under the recorded area, or over it when there is no room under, or
    /// along the bottom of the free part of the display when there is room for neither, which puts it in the recording.
    /// </summary>
    public static DrawingRectangle GetBarPlace(DrawingRectangle area, DrawingRectangle free, int width, int height, int gap)
    {
        int x = area.X + ((area.Width - width) / 2);
        x = Math.Max(free.X, Math.Min(x, free.Right - width));

        int y;

        if (area.Bottom + gap + height <= free.Bottom)
        {
            y = Math.Max(area.Bottom + gap, free.Y);
        }
        else if (area.Y - gap - height >= free.Y)
        {
            y = Math.Min(area.Y - gap - height, free.Bottom - height);
        }
        else
        {
            y = Math.Max(free.Y, free.Bottom - gap - height);
        }

        return new DrawingRectangle(x, y, width, height);
    }
}
