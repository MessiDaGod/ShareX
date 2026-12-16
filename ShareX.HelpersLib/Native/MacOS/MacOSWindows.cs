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
using Avalonia.Platform;
using Avalonia.Threading;
using System;
using System.IO;
using System.Linq;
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

        [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")]
        private static extern IntPtr SendIntForPointer(IntPtr receiver, IntPtr selector, int value);

        [DllImport(ObjectiveC, EntryPoint = "objc_getClass")]
        private static extern IntPtr GetClass([MarshalAs(UnmanagedType.LPStr)] string name);

        // An NSPoint is two doubles, and is passed as two doubles are
        [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")]
        private static extern void SendPoint(IntPtr receiver, IntPtr selector, double x, double y);

        [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")]
        private static extern IntPtr SendPointerForPointer(IntPtr receiver, IntPtr selector, IntPtr value);

        [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")]
        private static extern IntPtr SendBytesForPointer(IntPtr receiver, IntPtr selector, byte[] bytes, nuint length);

        [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")]
        private static extern IntPtr SendTextForPointer(IntPtr receiver, IntPtr selector, [MarshalAs(UnmanagedType.LPUTF8Str)] string text);

        [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")]
        [return: MarshalAs(UnmanagedType.I1)]
        private static extern bool SendTwoPointersAndUnsigned(IntPtr receiver, IntPtr selector, IntPtr first, IntPtr second, nuint value);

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
        /// Puts a window's top left corner on a pixel of the desktop. macOS moves a window down to clear the menu bar as
        /// it is shown, which leaves an overlay that is meant to cover a display one menu bar low.
        /// </summary>
        public static void MoveTo(Window window, int pixelX, int pixelY)
        {
            try
            {
                IntPtr nativeWindow = GetNativeWindow(window);
                MacOSDisplay main = MacOSDesktop.Displays.FirstOrDefault(display => display.Main);

                if (nativeWindow == IntPtr.Zero || main == null)
                {
                    return;
                }

                System.Drawing.Point points = MacOSDesktop.PixelsToPoints(new System.Drawing.Point(pixelX, pixelY));

                // AppKit measures up from the bottom of the main display
                SendPoint(nativeWindow, GetSelector("setFrameTopLeftPoint:"), points.X, main.Points.Height - points.Y);

                Dispatcher.UIThread.Post(() =>
                {
                    try
                    {
                        PixelPoint position = window.Position;

                        if (position.X != points.X || position.Y != points.Y)
                        {
                            DebugHelper.WriteLine($"Window asked to be at {points.X}, {points.Y} is at {position.X}, {position.Y}.");
                        }
                    }
                    catch (Exception e)
                    {
                        DebugHelper.WriteException(e, "Could not read where the window is.");
                    }
                }, DispatcherPriority.Background);
            }
            catch (Exception e)
            {
                DebugHelper.WriteException(e, "Could not move the window.");
            }
        }

        /// <summary>
        /// Makes a window something to look at only: clicks go to whatever is under it, and it casts no shadow. For a
        /// frame drawn around part of the screen.
        /// </summary>
        public static void LetMouseThrough(Window window)
        {
            try
            {
                IntPtr nativeWindow = GetNativeWindow(window);

                if (nativeWindow != IntPtr.Zero)
                {
                    SendInteger(nativeWindow, GetSelector("setIgnoresMouseEvents:"), 1);
                    SendInteger(nativeWindow, GetSelector("setHasShadow:"), 0);
                }
            }
            catch (Exception e)
            {
                DebugHelper.WriteException(e, "Could not let the mouse through the window.");
            }
        }

        /// <summary>
        /// Gives ShareX its logo when it was started as a bare program, as a Debug build is, rather than from ShareX.app:
        /// in the Dock, and on the program file, which is what Login Items and Finder show. Inside ShareX.app the bundle's
        /// icon is used and nothing is changed.
        /// </summary>
        public static void ApplyApplicationIcon()
        {
            string programPath = Environment.ProcessPath;

            if (string.IsNullOrEmpty(programPath) || programPath.Contains(".app/Contents/MacOS/", StringComparison.Ordinal))
            {
                return;
            }

            try
            {
                byte[] logo = Properties.Resources.ShareX_Logo;
                IntPtr data = SendBytesForPointer(GetClass("NSData"), GetSelector("dataWithBytes:length:"), logo, (nuint)logo.Length);
                IntPtr image = SendPointerForPointer(SendForPointer(GetClass("NSImage"), GetSelector("alloc")), GetSelector("initWithData:"), data);

                if (image == IntPtr.Zero)
                {
                    return;
                }

                IntPtr application = SendForPointer(GetClass("NSApplication"), GetSelector("sharedApplication"));

                if (application != IntPtr.Zero)
                {
                    SendPointerForPointer(application, GetSelector("setApplicationIconImage:"), image);
                }

                // Only ShareX's own program, not the dotnet host when ShareX.dll is started through it
                if (string.Equals(Path.GetDirectoryName(programPath), Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory), StringComparison.Ordinal))
                {
                    IntPtr workspace = SendForPointer(GetClass("NSWorkspace"), GetSelector("sharedWorkspace"));
                    IntPtr path = SendTextForPointer(GetClass("NSString"), GetSelector("stringWithUTF8String:"), programPath);

                    if (!SendTwoPointersAndUnsigned(workspace, GetSelector("setIcon:forFile:options:"), image, path, 0))
                    {
                        DebugHelper.WriteLine("Could not put the ShareX logo on " + programPath);
                    }
                }

                SendForPointer(image, GetSelector("release"));
            }
            catch (Exception e)
            {
                DebugHelper.WriteException(e, "Could not set the ShareX icon.");
            }
        }

        /// <summary>
        /// Shows ShareX in the Dock and with a menu bar of its own, as an ordinary app, or keeps it out of both, as an app
        /// that lives in the menu bar does. Bringing it forward after the change keeps its windows in front of the user.
        /// </summary>
        public static void ShowInDock(bool show, bool activate)
        {
            try
            {
                IntPtr application = SendForPointer(GetClass("NSApplication"), GetSelector("sharedApplication"));

                if (application == IntPtr.Zero)
                {
                    return;
                }

                // NSApplicationActivationPolicyRegular, or NSApplicationActivationPolicyAccessory
                nint policy = show ? 0 : 1;

                if (SendForInteger(application, GetSelector("activationPolicy")) == policy)
                {
                    return;
                }

                SendInteger(application, GetSelector("setActivationPolicy:"), policy);

                if (activate)
                {
                    SendInteger(application, GetSelector("activateIgnoringOtherApps:"), 1);
                }
            }
            catch (Exception e)
            {
                DebugHelper.WriteException(e, "Could not change whether ShareX is in the Dock.");
            }
        }

        /// <summary>
        /// Brings another application forward, so that it gets the keys. Which of its windows comes to the front is the
        /// application's choice: picking one takes the accessibility permission.
        /// </summary>
        public static void ActivateApplication(int processID)
        {
            try
            {
                IntPtr application = processID > 0 ?
                    SendIntForPointer(GetClass("NSRunningApplication"), GetSelector("runningApplicationWithProcessIdentifier:"), processID) : IntPtr.Zero;

                if (application != IntPtr.Zero)
                {
                    // NSApplicationActivateIgnoringOtherApps, which newer versions of macOS ignore and older ones need
                    SendUnsigned(application, GetSelector("activateWithOptions:"), 1 << 1);
                }
            }
            catch (Exception e)
            {
                DebugHelper.WriteException(e, "Could not bring the application forward.");
            }
        }

        /// <summary>
        /// Asks macOS to leave a window out of pictures and recordings of the screen, or to put it back in them. Newer
        /// versions of macOS no longer honor it for every way of capturing, so nothing may depend on it.
        /// </summary>
        public static void HideFromCapture(Window window, bool hide = true)
        {
            try
            {
                IntPtr nativeWindow = GetNativeWindow(window);

                if (nativeWindow != IntPtr.Zero)
                {
                    // NSWindowSharingNone, or NSWindowSharingReadOnly, which is what a window starts with
                    SendUnsigned(nativeWindow, GetSelector("setSharingType:"), hide ? 0u : 1u);
                }
            }
            catch (Exception e)
            {
                DebugHelper.WriteException(e, "Could not hide the window from screen capture.");
            }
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
