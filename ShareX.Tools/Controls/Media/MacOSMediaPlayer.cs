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
using Avalonia.Input;
using Avalonia.Platform;
using Avalonia.Rendering;
using Avalonia.Threading;
using ShareX.HelpersLib;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace ShareX.Tools;

/// <summary>
/// The video player on macOS: AVFoundation's AVPlayer, drawn by an AVPlayerLayer in a view of its own, so macOS decodes
/// and synchronizes the video and its sound. It does what WindowsMediaPlayer does, and raises the same events. Every
/// public member runs on the UI thread, which on macOS is the thread AppKit runs on.
/// </summary>
[System.Runtime.Versioning.SupportedOSPlatform("macos")]
public sealed class MacOSMediaPlayer : NativeControlHost, IMediaPlayerView, ICustomHitTest
{
    private const string ObjectiveC = "/usr/lib/libobjc.A.dylib";
    private const string AVFoundationPath = "/System/Library/Frameworks/AVFoundation.framework/AVFoundation";
    private const string ViewClassName = "ShareXVideoView";

    // AVPlayerItemStatus
    private const nint StatusReadyToPlay = 1;
    private const nint StatusFailed = 2;

    // CMTimeFlags: valid; and positive infinity, negative infinity, indefinite
    private const uint TimeValid = 1;
    private const uint TimeNotFinite = 4 | 8 | 16;

    private static readonly TimeSpan LoadTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan SizeTimeout = TimeSpan.FromSeconds(2);

    private readonly DispatcherTimer _timer;
    private TaskCompletionSource<VideoPlaybackInfo>? _loadCompletion;
    private IntPtr _player, _layer, _item, _view;
    private double _duration, _videoAspectRatio, _lastPosition = -1;
    private double _volume = 1;
    private bool _isMuted, _playWhenReady, _reportedPlaying, _pressed, _disposed;
    private DateTime _loadStarted;
    private DateTime? _readyAt;

    public event Action<double>? PositionChanged;
    public event Action<bool>? IsPlayingChanged;
    public event Action<Exception>? PlaybackFailed;
    public event Action? VideoClicked;

    public bool IsPlaybackRequested => _playWhenReady;

    public double Volume
    {
        get => _volume;
        set
        {
            Dispatcher.UIThread.VerifyAccess();
            if (!double.IsFinite(value)) return;
            _volume = Math.Clamp(value, 0, 1);
            if (_player != IntPtr.Zero) SendFloat(_player, Selector("setVolume:"), (float)_volume);
        }
    }

    public bool IsMuted
    {
        get => _isMuted;
        set
        {
            Dispatcher.UIThread.VerifyAccess();
            _isMuted = value;
            if (_player != IntPtr.Zero) SendInteger(_player, Selector("setMuted:"), _isMuted ? 1 : 0);
        }
    }

    public MacOSMediaPlayer()
    {
        Focusable = false;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
        _timer.Tick += (_, _) => OnTick();
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (_videoAspectRatio <= 0) return base.MeasureOverride(availableSize);
        double width = Math.Min(availableSize.Width, availableSize.Height * _videoAspectRatio);
        return double.IsFinite(width) ? new Size(width, width / _videoAspectRatio) : base.MeasureOverride(availableSize);
    }

    protected override IPlatformHandle CreateNativeControlCore(IPlatformHandle parent)
    {
        if (!OperatingSystem.IsMacOS() || parent.HandleDescriptor != "NSView" || _disposed)
        {
            return base.CreateNativeControlCore(parent);
        }

        EnsurePlayer();
        IntPtr pool = AutoreleasePoolPush();

        try
        {
            IntPtr view = SendForPointer(SendForPointer(GetViewClass(), Selector("alloc")), Selector("init"));

            if (view == IntPtr.Zero)
            {
                return base.CreateNativeControlCore(parent);
            }

            // The player layer is the view's own layer, so it is always the size of the view and AVFoundation fits the
            // picture into it
            SendPointer(view, Selector("setLayer:"), _layer);
            SendInteger(view, Selector("setWantsLayer:"), 1);
            _view = view;
            return new PlatformHandle(view, "NSView");
        }
        finally
        {
            AutoreleasePoolPop(pool);
        }
    }

    protected override void DestroyNativeControlCore(IPlatformHandle control)
    {
        if (_view == IntPtr.Zero || control.Handle != _view)
        {
            base.DestroyNativeControlCore(control);
            return;
        }

        // A layer belongs to one view: free it for the next view, which Avalonia makes when the control is moved
        SendPointer(_view, Selector("setLayer:"), IntPtr.Zero);
        Release(_view);
        _view = IntPtr.Zero;
    }

    public async Task<VideoPlaybackInfo> LoadAsync(string path, CancellationToken token = default)
    {
        Dispatcher.UIThread.VerifyAccess();
        ObjectDisposedException.ThrowIf(_disposed, this);
        CloseMedia();
        EnsurePlayer();

        TaskCompletionSource<VideoPlaybackInfo> load = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _loadCompletion = load;
        IntPtr pool = AutoreleasePoolPush();

        try
        {
            IntPtr text = SendStringForPointer(GetClass("NSString"), Selector("stringWithUTF8String:"), Path.GetFullPath(path));
            IntPtr url = SendPointerForPointer(GetClass("NSURL"), Selector("fileURLWithPath:"), text);
            IntPtr item = url == IntPtr.Zero ? IntPtr.Zero : SendPointerForPointer(GetClass("AVPlayerItem"), Selector("playerItemWithURL:"), url);

            if (item == IntPtr.Zero)
            {
                throw new InvalidDataException(Localization.Strings.VideoTrimmer_InvalidVideo);
            }

            _item = Retain(item);
            SendPointer(_player, Selector("replaceCurrentItemWithPlayerItem:"), _item);
        }
        catch
        {
            CloseMedia();
            throw;
        }
        finally
        {
            AutoreleasePoolPop(pool);
        }

        _loadStarted = DateTime.UtcNow;
        _readyAt = null;
        _timer.Start();

        using (token.Register(() => load.TrySetCanceled(token)))
        {
            try
            {
                return await load.Task;
            }
            catch
            {
                if (ReferenceEquals(load, _loadCompletion)) CloseMedia();
                throw;
            }
        }
    }

    public void Unload()
    {
        Dispatcher.UIThread.VerifyAccess();
        CloseMedia();
    }

    public void Seek(double seconds)
    {
        Dispatcher.UIThread.VerifyAccess();
        if (_item == IntPtr.Zero || _duration <= 0 || !double.IsFinite(seconds)) return;
        Pause();
        // Seeking exactly to the end has no picture. Keep the last frame on screen
        double target = Math.Clamp(seconds, 0, Math.Max(0, _duration - 0.000001));
        SeekTo(target);
        _lastPosition = target;
        PositionChanged?.Invoke(target);
    }

    public void Play()
    {
        Dispatcher.UIThread.VerifyAccess();
        if (_item == IntPtr.Zero || _duration <= 0) return;

        if (GetPosition() >= _duration - 0.01)
        {
            SeekTo(0);
        }

        _playWhenReady = true;
        Send(_player, Selector("play"));
        _timer.Start();
    }

    public void Pause()
    {
        Dispatcher.UIThread.VerifyAccess();
        _playWhenReady = false;
        if (_player != IntPtr.Zero) Send(_player, Selector("pause"));
        _reportedPlaying = false;
        IsPlayingChanged?.Invoke(false);
    }

    public void StepFrame(bool forward)
    {
        Dispatcher.UIThread.VerifyAccess();
        if (_item == IntPtr.Zero || _duration <= 0) return;
        Pause();
        SendInteger(_item, Selector("stepByCount:"), forward ? 1 : -1);
        _timer.Start();
    }

    public void Dispose()
    {
        Dispatcher.UIThread.VerifyAccess();
        if (_disposed) return;
        _disposed = true;
        CloseMedia();

        if (_layer != IntPtr.Zero)
        {
            Release(_layer);
            _layer = IntPtr.Zero;
        }

        if (_player != IntPtr.Zero)
        {
            Release(_player);
            _player = IntPtr.Zero;
        }
    }

    bool ICustomHitTest.HitTest(Point point) => _duration > 0 && new Rect(Bounds.Size).Contains(point);

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);

        if (_duration > 0 && VideoClicked != null && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            _pressed = true;
            e.Pointer.Capture(this);
            e.Handled = true;
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);

        if (!_pressed) return;
        _pressed = false;
        e.Pointer.Capture(null);

        if (new Rect(Bounds.Size).Contains(e.GetPosition(this)))
        {
            e.Handled = true;
            Dispatcher.UIThread.Post(() =>
            {
                if (!_disposed && _duration > 0) VideoClicked?.Invoke();
            });
        }
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _pressed = false;
    }

    private void OnTick()
    {
        if (_item == IntPtr.Zero || _player == IntPtr.Zero)
        {
            _timer.Stop();
            return;
        }

        IntPtr pool = AutoreleasePoolPush();

        try
        {
            nint status = SendForInteger(_item, Selector("status"));
            TaskCompletionSource<VideoPlaybackInfo>? load = _loadCompletion;

            if (load is { Task.IsCompleted: false })
            {
                CheckLoad(load, status);
                return;
            }

            if (status == StatusFailed)
            {
                Exception failure = GetItemError();
                CloseMedia();
                PlaybackFailed?.Invoke(failure);
                return;
            }

            bool playing = SendForFloat(_player, Selector("rate")) != 0;

            if (playing != _reportedPlaying)
            {
                _reportedPlaying = playing;

                // Stopped by itself: the end was reached
                if (!playing) _playWhenReady = false;

                DebugHelper.WriteLine(playing ? "The video player started playing." : "The video player stopped.");
                IsPlayingChanged?.Invoke(playing);
            }

            PublishPosition(false);

            // Kept going while the picture moves; a step or a seek moves it once more after it was asked for
            if (!playing && !_playWhenReady && Math.Abs(GetPosition() - _lastPosition) < 0.0001)
            {
                _timer.Stop();
            }
        }
        catch (Exception ex)
        {
            DebugHelper.WriteException(ex, "The video player could not read the playback state.");
            CloseMedia();
            PlaybackFailed?.Invoke(ex);
        }
        finally
        {
            AutoreleasePoolPop(pool);
        }
    }

    private void CheckLoad(TaskCompletionSource<VideoPlaybackInfo> load, nint status)
    {
        if (status == StatusFailed)
        {
            load.TrySetException(GetItemError());
            return;
        }

        if (status != StatusReadyToPlay)
        {
            if (DateTime.UtcNow - _loadStarted > LoadTimeout)
            {
                load.TrySetException(new TimeoutException(Localization.Strings.VideoTrimmer_InvalidVideo));
            }

            return;
        }

        _readyAt ??= DateTime.UtcNow;
        double duration = GetSeconds(_item, "duration");
        CGSize size = GetSize(_item, "presentationSize");

        // The size of the picture comes a moment after the rest; a file with no video has none
        if (size.Width <= 0 || size.Height <= 0)
        {
            if (DateTime.UtcNow - _readyAt.Value > SizeTimeout)
            {
                load.TrySetException(new InvalidDataException(Localization.Strings.VideoTrimmer_InvalidVideo));
            }

            return;
        }

        if (!double.IsFinite(duration) || duration <= 0)
        {
            load.TrySetException(new InvalidDataException(Localization.Strings.VideoTrimmer_InvalidVideo));
            return;
        }

        _duration = duration;
        _videoAspectRatio = size.Width / size.Height;
        InvalidateMeasure();
        load.TrySetResult(new VideoPlaybackInfo(duration, (int)Math.Round(size.Width), (int)Math.Round(size.Height)));
        PublishPosition(true);
    }

    private void PublishPosition(bool always)
    {
        if (_item == IntPtr.Zero || _duration <= 0) return;
        double position = GetPosition();

        if (always || Math.Abs(position - _lastPosition) >= 0.0001)
        {
            _lastPosition = position;
            PositionChanged?.Invoke(position);
        }
    }

    private double GetPosition()
    {
        if (_player == IntPtr.Zero || _duration <= 0) return 0;
        double position = GetSeconds(_player, "currentTime");
        return double.IsFinite(position) ? Math.Clamp(position, 0, _duration) : 0;
    }

    private void SeekTo(double seconds)
    {
        CMTime zero = new CMTime { Value = 0, Timescale = 1, Flags = TimeValid };
        CMTime time = new CMTime { Value = (long)Math.Round(seconds * 90000), Timescale = 90000, Flags = TimeValid };
        // No tolerance: the frame at that time, not the key frame before it
        SendSeek(_player, Selector("seekToTime:toleranceBefore:toleranceAfter:"), time, zero, zero);
        _timer.Start();
    }

    private void CloseMedia()
    {
        _timer.Stop();
        _loadCompletion?.TrySetCanceled();
        _loadCompletion = null;
        _duration = 0;
        _videoAspectRatio = 0;
        _lastPosition = -1;
        _playWhenReady = false;
        _pressed = false;
        InvalidateMeasure();

        bool wasPlaying = _reportedPlaying;
        _reportedPlaying = false;

        if (_player != IntPtr.Zero)
        {
            Send(_player, Selector("pause"));
            SendPointer(_player, Selector("replaceCurrentItemWithPlayerItem:"), IntPtr.Zero);
        }

        if (_item != IntPtr.Zero)
        {
            Release(_item);
            _item = IntPtr.Zero;
        }

        if (wasPlaying) IsPlayingChanged?.Invoke(false);
    }

    private void EnsurePlayer()
    {
        if (_player != IntPtr.Zero) return;

        if (!NativeLibrary.TryLoad(AVFoundationPath, out _))
        {
            throw new PlatformNotSupportedException("AVFoundation could not be loaded.");
        }

        IntPtr pool = AutoreleasePoolPush();

        try
        {
            IntPtr player = SendForPointer(SendForPointer(GetClass("AVPlayer"), Selector("alloc")), Selector("init"));

            if (player == IntPtr.Zero)
            {
                throw new PlatformNotSupportedException("AVFoundation could not make a player.");
            }

            _player = player;
            _layer = Retain(SendPointerForPointer(GetClass("AVPlayerLayer"), Selector("playerLayerWithPlayer:"), player));
            SendFloat(_player, Selector("setVolume:"), (float)_volume);
            SendInteger(_player, Selector("setMuted:"), _isMuted ? 1 : 0);
        }
        finally
        {
            AutoreleasePoolPop(pool);
        }
    }

    private Exception GetItemError()
    {
        string? text = null;

        if (_item != IntPtr.Zero)
        {
            IntPtr error = SendForPointer(_item, Selector("error"));

            if (error != IntPtr.Zero)
            {
                text = GetString(SendForPointer(error, Selector("localizedDescription")));
            }
        }

        return new InvalidDataException(string.IsNullOrEmpty(text) ? Localization.Strings.VideoTrimmer_InvalidVideo : text);
    }

    // A time or a size is read through key-value coding, which hands it over boxed: no structure comes back from a
    // message, which Intel and Apple silicon return in different ways
    private static unsafe double GetSeconds(IntPtr receiver, string key)
    {
        IntPtr value = SendPointerForPointer(receiver, Selector("valueForKey:"), CreateString(key));
        if (value == IntPtr.Zero) return double.NaN;
        CMTime time;
        SendGetValue(value, Selector("getValue:size:"), &time, (nuint)sizeof(CMTime));
        if ((time.Flags & TimeValid) == 0 || (time.Flags & TimeNotFinite) != 0 || time.Timescale <= 0) return double.NaN;
        return (double)time.Value / time.Timescale;
    }

    private static unsafe CGSize GetSize(IntPtr receiver, string key)
    {
        IntPtr value = SendPointerForPointer(receiver, Selector("valueForKey:"), CreateString(key));
        if (value == IntPtr.Zero) return default;
        CGSize size;
        SendGetValue(value, Selector("getValue:size:"), &size, (nuint)sizeof(CGSize));
        return size;
    }

    private static IntPtr CreateString(string text) => SendStringForPointer(GetClass("NSString"), Selector("stringWithUTF8String:"), text);

    private static string? GetString(IntPtr text) =>
        text == IntPtr.Zero ? null : Marshal.PtrToStringUTF8(SendForPointer(text, Selector("UTF8String")));

    private static IntPtr Retain(IntPtr value) => value == IntPtr.Zero ? IntPtr.Zero : SendForPointer(value, Selector("retain"));

    private static void Release(IntPtr value)
    {
        if (value != IntPtr.Zero) Send(value, Selector("release"));
    }

    // A view that lets every click through to Avalonia, which then hands it to this control
    private static unsafe IntPtr GetViewClass()
    {
        IntPtr viewClass = GetClass(ViewClassName);

        if (viewClass == IntPtr.Zero)
        {
            viewClass = AllocateClassPair(GetClass("NSView"), ViewClassName, 0);
            delegate* unmanaged<IntPtr, IntPtr, CGPoint, IntPtr> hitTest = &HitTestNothing;
            AddMethod(viewClass, Selector("hitTest:"), (IntPtr)hitTest, "@@:{CGPoint=dd}");
            RegisterClassPair(viewClass);
        }

        return viewClass;
    }

    [UnmanagedCallersOnly]
    private static IntPtr HitTestNothing(IntPtr self, IntPtr selector, CGPoint point) => IntPtr.Zero;

    [StructLayout(LayoutKind.Sequential)]
    private struct CMTime
    {
        public long Value;
        public int Timescale;
        public uint Flags;
        public long Epoch;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CGSize
    {
        public double Width;
        public double Height;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CGPoint
    {
        public double X;
        public double Y;
    }

    [DllImport(ObjectiveC, EntryPoint = "sel_registerName")]
    private static extern IntPtr Selector([MarshalAs(UnmanagedType.LPStr)] string name);

    [DllImport(ObjectiveC, EntryPoint = "objc_getClass")]
    private static extern IntPtr GetClass([MarshalAs(UnmanagedType.LPStr)] string name);

    [DllImport(ObjectiveC, EntryPoint = "objc_allocateClassPair")]
    private static extern IntPtr AllocateClassPair(IntPtr superclass, [MarshalAs(UnmanagedType.LPStr)] string name, nuint extraBytes);

    [DllImport(ObjectiveC, EntryPoint = "objc_registerClassPair")]
    private static extern void RegisterClassPair(IntPtr cls);

    [DllImport(ObjectiveC, EntryPoint = "class_addMethod")]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool AddMethod(IntPtr cls, IntPtr selector, IntPtr implementation, [MarshalAs(UnmanagedType.LPStr)] string types);

    [DllImport(ObjectiveC, EntryPoint = "objc_autoreleasePoolPush")]
    private static extern IntPtr AutoreleasePoolPush();

    [DllImport(ObjectiveC, EntryPoint = "objc_autoreleasePoolPop")]
    private static extern void AutoreleasePoolPop(IntPtr pool);

    [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")]
    private static extern void Send(IntPtr receiver, IntPtr selector);

    [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")]
    private static extern IntPtr SendForPointer(IntPtr receiver, IntPtr selector);

    [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")]
    private static extern nint SendForInteger(IntPtr receiver, IntPtr selector);

    [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")]
    private static extern float SendForFloat(IntPtr receiver, IntPtr selector);

    [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")]
    private static extern void SendInteger(IntPtr receiver, IntPtr selector, nint value);

    [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")]
    private static extern void SendFloat(IntPtr receiver, IntPtr selector, float value);

    [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")]
    private static extern void SendPointer(IntPtr receiver, IntPtr selector, IntPtr value);

    [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")]
    private static extern IntPtr SendPointerForPointer(IntPtr receiver, IntPtr selector, IntPtr value);

    [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")]
    private static extern IntPtr SendStringForPointer(IntPtr receiver, IntPtr selector, [MarshalAs(UnmanagedType.LPUTF8Str)] string value);

    [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")]
    private static extern unsafe void SendGetValue(IntPtr receiver, IntPtr selector, void* buffer, nuint size);

    // Three times passed by value: the compiler's calling convention for each system places them, as it does in C
    [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")]
    private static extern void SendSeek(IntPtr receiver, IntPtr selector, CMTime time, CMTime toleranceBefore, CMTime toleranceAfter);
}
