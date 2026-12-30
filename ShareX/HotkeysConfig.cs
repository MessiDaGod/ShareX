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

using ShareX.HelpersLib;
using System.Collections.Generic;

namespace ShareX
{
    public class HotkeysConfig : SettingsBase<HotkeysConfig>
    {
        public List<HotkeySettings> Hotkeys = HotkeyManager.GetDefaultHotkeyList();

        /// <summary>
        /// Command + Shift + 3 on macOS captured every monitor in one picture at first. Set once it has been changed to the
        /// monitor the mouse is on, so that a user who goes back to the entire screen keeps it.
        /// </summary>
        public bool MacOSMonitorHotkeyApplied = false;

        /// <summary>Changes the saved Command + Shift + 3 to the monitor the mouse is on, the first time only.</summary>
        public void ApplyMacOSMonitorHotkey()
        {
            if (MacOSMonitorHotkeyApplied) return;

            MacOSMonitorHotkeyApplied = true;

            foreach (HotkeySettings hotkey in Hotkeys)
            {
                if (hotkey.HotkeyInfo is { Win: true, Hotkey: InputKey.Shift | InputKey.D3 } && hotkey.TaskSettings?.Job == HotkeyType.PrintScreen)
                {
                    hotkey.TaskSettings.Job = HotkeyType.ActiveMonitor;
                }
            }
        }
    }
}