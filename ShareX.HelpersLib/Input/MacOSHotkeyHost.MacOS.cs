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

namespace ShareX.HelpersLib;

/// <summary>Hotkey host for macOS. It registers nothing yet, so every hotkey stays not configured.</summary>
public sealed class MacOSHotkeyHost : IHotkeyHost
{
#pragma warning disable CS0067 // Raised once hotkeys are registered with the system
    public event HotkeyEventHandler HotkeyPress;
    public event EventHandler<NativeWindowMessageEventArgs> NativeMessageReceived;
#pragma warning restore CS0067
    public event EventHandler Closed;

    public IntPtr Handle => IntPtr.Zero;
    public bool IsDisposed { get; private set; }
    public int HotkeyRepeatLimit { get; set; } = 1000;

    public void Initialize()
    {
    }

    public void RegisterHotkey(HotkeyInfo hotkeyInfo)
    {
        if (hotkeyInfo != null)
        {
            hotkeyInfo.Status = HotkeyStatus.NotConfigured;
        }
    }

    public bool UnregisterHotkey(HotkeyInfo hotkeyInfo)
    {
        if (hotkeyInfo != null)
        {
            hotkeyInfo.ID = 0;
            hotkeyInfo.Status = HotkeyStatus.NotConfigured;
        }

        return true;
    }

    public void Close()
    {
        if (IsDisposed) return;

        try
        {
            Closed?.Invoke(this, EventArgs.Empty);
        }
        finally
        {
            IsDisposed = true;
        }
    }

    public void Dispose() => Close();
}
