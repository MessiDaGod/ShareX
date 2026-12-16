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

using Avalonia.Threading;
using ShareX.AvaloniaUI;
using ShareX.HelpersLib;
using System;
using System.Diagnostics;

namespace ShareX;

/// <summary>
/// Tells the user, once per run, that macOS has not allowed ShareX to record the screen. macOS itself asks only the
/// first time, and after that a picture just comes out without the windows of other applications.
/// </summary>
internal static class ScreenRecordingAccessNotice
{
    private const string SettingsUrl = "x-apple.systempreferences:com.apple.preference.security?Privacy_ScreenCapture";

    // Long enough for the picture that found the permission missing to be taken without this question in it
    private static readonly TimeSpan Delay = TimeSpan.FromSeconds(4);

    internal static void Attach()
    {
        MacOSScreenCapture.AccessMissing += () => Dispatcher.UIThread.Post(() => DispatcherTimer.RunOnce(Ask, Delay));
    }

    private static void Ask()
    {
        try
        {
            DialogResult result = MessageBox.Show("macOS has not allowed ShareX to record the screen, so a picture shows the desktop " +
                "without the windows of other applications.\r\n\r\nAllow ShareX under Privacy & Security > Screen & System Audio Recording " +
                "in System Settings, then quit ShareX and start it again.\r\n\r\nOpen System Settings now?",
                "ShareX", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);

            if (result == DialogResult.Yes)
            {
                using Process? process = Process.Start(new ProcessStartInfo("/usr/bin/open") { ArgumentList = { SettingsUrl }, UseShellExecute = false });
            }
        }
        catch (Exception e)
        {
            DebugHelper.WriteException(e, "Could not ask about Screen Recording.");
        }
    }
}
