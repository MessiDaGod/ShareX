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

namespace ShareX.Tools;

/// <summary>
/// What the video player and the video trimmer ask of the control that shows the video: WindowsMediaPlayer on Windows,
/// MacOSMediaPlayer on macOS. Every member is used on the UI thread.
/// </summary>
public interface IMediaPlayerView : IDisposable
{
    event Action<double>? PositionChanged;
    event Action<bool>? IsPlayingChanged;
    event Action<Exception>? PlaybackFailed;
    event Action? VideoClicked;

    /// <summary>Includes a play request waiting for a pending seek or frame step to finish.</summary>
    bool IsPlaybackRequested { get; }

    double Volume { get; set; }

    bool IsMuted { get; set; }

    Task<VideoPlaybackInfo> LoadAsync(string path, CancellationToken token = default);

    void Unload();

    void Seek(double seconds);

    void Play();

    void Pause();

    void StepFrame(bool forward);
}

public static class MediaPlayerViews
{
    /// <summary>The control for this system. It is an Avalonia control as well.</summary>
    public static IMediaPlayerView Create()
    {
        if (OperatingSystem.IsMacOS())
        {
            return new MacOSMediaPlayer();
        }

        if (OperatingSystem.IsWindows())
        {
            return new WindowsMediaPlayer();
        }

        throw new PlatformNotSupportedException();
    }
}
