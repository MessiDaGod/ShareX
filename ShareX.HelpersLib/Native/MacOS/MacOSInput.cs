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

        // The mouse itself and every program that posts for it, taken together
        private const int CombinedSessionState = 0;

        // kCGEventLeftMouseDown, kCGEventRightMouseDown and kCGEventOtherMouseDown, by button
        private static readonly uint[] MouseDownEvents = { 1, 3, 25 };

        /// <summary>
        /// Whether a mouse button is held now: 0 is the left button, 1 the right, 2 the middle. Unlike sending, looking
        /// takes no permission.
        /// </summary>
        public static bool IsMouseButtonDown(int button)
        {
            return MacOSNative.CGEventSourceButtonState(CombinedSessionState, (uint)button);
        }

        /// <summary>
        /// How many times a mouse button has gone down. Two readings that differ show a click that came and went between
        /// two looks at IsMouseButtonDown.
        /// </summary>
        public static uint GetMouseDownCount(int button)
        {
            return MacOSNative.CGEventSourceCounterForEventType(CombinedSessionState, MouseDownEvents[button]);
        }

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
