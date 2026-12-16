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

using Avalonia.Controls;
using Avalonia.Platform;
using System;
using System.Runtime.InteropServices;

namespace ShareX.HelpersLib
{
    /// <summary>What ShareX asks of its own windows on macOS beyond what Avalonia offers. Call it on the UI thread.</summary>
    public static class MacOSWindows
    {
        private const string ObjectiveC = "/usr/lib/libobjc.A.dylib";

        // The menu bar is at 24 and the Dock at 20; menus and tooltips, the overlay's own among them, are at 101.
        private const nint OverlayLevel = 25;

        // Shown on every Space, and over an application that is in full screen.
        private const nuint CanJoinAllSpaces = 1 << 0;
        private const nuint FullScreenAuxiliary = 1 << 8;

        [DllImport(ObjectiveC, EntryPoint = "sel_registerName")]
        private static extern IntPtr GetSelector([MarshalAs(UnmanagedType.LPStr)] string name);

        [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")]
        private static extern IntPtr SendForPointer(IntPtr receiver, IntPtr selector);

        [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")]
        private static extern nint SendForInteger(IntPtr receiver, IntPtr selector);

        [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")]
        private static extern void SendInteger(IntPtr receiver, IntPtr selector, nint value);

        [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")]
        private static extern void SendUnsigned(IntPtr receiver, IntPtr selector, nuint value);

        /// <summary>The NSWindow behind an Avalonia window, or zero before it has one.</summary>
        public static IntPtr GetNativeWindow(Window window)
        {
            IPlatformHandle handle = window?.TryGetPlatformHandle();

            if (handle == null || handle.Handle == IntPtr.Zero)
            {
                return IntPtr.Zero;
            }

            return handle.HandleDescriptor switch
            {
                "NSWindow" => handle.Handle,
                "NSView" => SendForPointer(handle.Handle, GetSelector("window")),
                _ => IntPtr.Zero
            };
        }

        /// <summary>The number the window list and screenshots know a window by, or zero while it is not on screen.</summary>
        public static IntPtr GetWindowNumber(Window window)
        {
            IntPtr nativeWindow = GetNativeWindow(window);
            return nativeWindow == IntPtr.Zero ? IntPtr.Zero : SendForInteger(nativeWindow, GetSelector("windowNumber"));
        }

        /// <summary>
        /// Puts a window over the menu bar and the Dock, on whichever Space is showing. A topmost window stays under both,
        /// which leaves them live above a screenshot that is meant to cover the screen.
        /// </summary>
        public static void CoverMenuBar(Window window)
        {
            try
            {
                IntPtr nativeWindow = GetNativeWindow(window);

                if (nativeWindow != IntPtr.Zero)
                {
                    SendInteger(nativeWindow, GetSelector("setLevel:"), OverlayLevel);
                    SendUnsigned(nativeWindow, GetSelector("setCollectionBehavior:"), CanJoinAllSpaces | FullScreenAuxiliary);
                }
            }
            catch (Exception e)
            {
                DebugHelper.WriteException(e, "Could not raise the window over the menu bar.");
            }
        }
    }
}
