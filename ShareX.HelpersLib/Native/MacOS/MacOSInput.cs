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

namespace ShareX.HelpersLib
{
    /// <summary>
    /// Key presses and wheel turns sent to whichever application has the keyboard or is under the mouse. macOS drops them
    /// unless the user has allowed ShareX under Privacy &amp; Security, Accessibility, and it drops them without a word, so
    /// ask CanSend first. Call it only where OperatingSystem.IsMacOS() is true.
    /// </summary>
    public static class MacOSInput
    {
        public const ushort KeyHome = 0x73;
        public const ushort KeyPageDown = 0x79;
        public const ushort KeyDownArrow = 0x7D;

        // Where events from the keyboard and the mouse themselves come in
        private const uint HIDEventTap = 0;
        private const uint ScrollUnitPixel = 0;

        /// <summary>
        /// Whether macOS lets ShareX send keys and wheel turns. With ask, a ShareX that is not allowed has macOS show its
        /// own prompt, which it does once; the answer is still no until the user has allowed it.
        /// </summary>
        public static bool CanSend(bool ask)
        {
            try
            {
                if (MacOSNative.CGPreflightPostEventAccess())
                {
                    return true;
                }

                if (ask)
                {
                    MacOSNative.CGRequestPostEventAccess();
                }
            }
            catch (Exception e)
            {
                DebugHelper.WriteException(e, "Could not ask whether ShareX may send keys.");
            }

            return false;
        }

        public static void KeyPress(ushort key)
        {
            Post(MacOSNative.CGEventCreateKeyboardEvent(IntPtr.Zero, key, true));
            Post(MacOSNative.CGEventCreateKeyboardEvent(IntPtr.Zero, key, false));
        }

        /// <summary>Turns the wheel under the mouse so that what is shown moves up by this many points.</summary>
        public static void ScrollDown(int points)
        {
            // Down is negative
            Post(MacOSNative.CGEventCreateScrollWheelEvent2(IntPtr.Zero, ScrollUnitPixel, 1, -points, 0, 0));
        }

        private static void Post(IntPtr eventRef)
        {
            if (eventRef != IntPtr.Zero)
            {
                try
                {
                    MacOSNative.CGEventPost(HIDEventTap, eventRef);
                }
                finally
                {
                    MacOSNative.CFRelease(eventRef);
                }
            }
        }
    }
}
