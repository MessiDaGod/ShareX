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
using System.Runtime.InteropServices;

namespace ShareX.HelpersLib
{
    /// <summary>macOS system calls. Call them only where OperatingSystem.IsMacOS() is true.</summary>
    internal static class MacOSNative
    {
        private const string CoreGraphics = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";
        private const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";

        public const uint WindowListOnScreenOnly = 1;
        public const uint WindowListIncludingWindow = 8;
        public const uint WindowListExcludeDesktopElements = 16;

        private const uint StringEncodingUTF8 = 0x08000100;
        private const nint NumberSInt64Type = 4;
        private const nint NumberFloat64Type = 6;

        [StructLayout(LayoutKind.Sequential)]
        public struct CGPoint
        {
            public double X;
            public double Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct CGSize
        {
            public double Width;
            public double Height;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct CGRect
        {
            public CGPoint Origin;
            public CGSize Size;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct CFRange
        {
            public nint Location;
            public nint Length;
        }

        [DllImport(CoreGraphics)]
        public static extern uint CGMainDisplayID();

        [DllImport(CoreGraphics)]
        public static extern int CGGetActiveDisplayList(uint maxDisplays, [Out] uint[] activeDisplays, out uint displayCount);

        [DllImport(CoreGraphics)]
        public static extern CGRect CGDisplayBounds(uint display);

        [DllImport(CoreGraphics)]
        public static extern IntPtr CGDisplayCopyDisplayMode(uint display);

        [DllImport(CoreGraphics)]
        public static extern nuint CGDisplayModeGetPixelWidth(IntPtr mode);

        [DllImport(CoreGraphics)]
        public static extern nuint CGDisplayModeGetWidth(IntPtr mode);

        [DllImport(CoreGraphics)]
        public static extern void CGDisplayModeRelease(IntPtr mode);

        [DllImport(CoreGraphics)]
        public static extern IntPtr CGEventCreate(IntPtr source);

        [DllImport(CoreGraphics)]
        public static extern CGPoint CGEventGetLocation(IntPtr eventRef);

        [DllImport(CoreGraphics)]
        public static extern int CGWarpMouseCursorPosition(CGPoint position);

        [DllImport(CoreGraphics)]
        [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool CGPreflightScreenCaptureAccess();

        [DllImport(CoreGraphics)]
        [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool CGRequestScreenCaptureAccess();

        [DllImport(CoreGraphics)]
        [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool CGPreflightPostEventAccess();

        [DllImport(CoreGraphics)]
        [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool CGRequestPostEventAccess();

        // What a mouse button is doing, and how many events of a kind there have been. Neither takes a permission
        [DllImport(CoreGraphics)]
        [return: MarshalAs(UnmanagedType.I1)]
        public static extern bool CGEventSourceButtonState(int stateID, uint button);

        [DllImport(CoreGraphics)]
        public static extern uint CGEventSourceCounterForEventType(int stateID, uint eventType);

        // Not CGEventCreateScrollWheelEvent: that one takes its wheels as variable arguments, which Apple silicon passes
        // on the stack, where a call from .NET does not put them.
        [DllImport(CoreGraphics)]
        public static extern IntPtr CGEventCreateScrollWheelEvent2(IntPtr source, uint units, uint wheelCount, int wheel1, int wheel2, int wheel3);

        [DllImport(CoreGraphics)]
        public static extern IntPtr CGEventCreateKeyboardEvent(IntPtr source, ushort virtualKey, [MarshalAs(UnmanagedType.I1)] bool keyDown);

        [DllImport(CoreGraphics)]
        public static extern void CGEventPost(uint tap, IntPtr eventRef);

        [DllImport(CoreGraphics)]
        public static extern IntPtr CGWindowListCopyWindowInfo(uint option, uint relativeToWindow);

        [DllImport(CoreGraphics)]
        [return: MarshalAs(UnmanagedType.I1)]
        private static extern bool CGRectMakeWithDictionaryRepresentation(IntPtr dictionary, out CGRect rect);

        [DllImport(CoreFoundation)]
        public static extern void CFRelease(IntPtr value);

        [DllImport(CoreFoundation)]
        public static extern nint CFArrayGetCount(IntPtr array);

        [DllImport(CoreFoundation)]
        public static extern IntPtr CFArrayGetValueAtIndex(IntPtr array, nint index);

        [DllImport(CoreFoundation)]
        private static extern IntPtr CFDictionaryGetValue(IntPtr dictionary, IntPtr key);

        [DllImport(CoreFoundation)]
        private static extern IntPtr CFStringCreateWithCString(IntPtr allocator, [MarshalAs(UnmanagedType.LPUTF8Str)] string value, uint encoding);

        [DllImport(CoreFoundation)]
        private static extern nint CFStringGetLength(IntPtr value);

        [DllImport(CoreFoundation)]
        private static extern void CFStringGetCharacters(IntPtr value, CFRange range, [Out] ushort[] buffer);

        [DllImport(CoreFoundation)]
        private static extern nuint CFGetTypeID(IntPtr value);

        [DllImport(CoreFoundation)]
        private static extern nuint CFStringGetTypeID();

        [DllImport(CoreFoundation)]
        private static extern nuint CFNumberGetTypeID();

        [DllImport(CoreFoundation)]
        private static extern nuint CFDictionaryGetTypeID();

        [DllImport(CoreFoundation)]
        [return: MarshalAs(UnmanagedType.I1)]
        private static extern bool CFNumberGetValue(IntPtr number, nint type, out long value);

        [DllImport(CoreFoundation)]
        [return: MarshalAs(UnmanagedType.I1)]
        private static extern bool CFNumberGetValue(IntPtr number, nint type, out double value);

        /// <summary>A string the system owns from then on; the few keys this is used for are never released.</summary>
        public static IntPtr CreateString(string value)
        {
            return CFStringCreateWithCString(IntPtr.Zero, value, StringEncodingUTF8);
        }

        public static string GetString(IntPtr dictionary, IntPtr key)
        {
            IntPtr value = CFDictionaryGetValue(dictionary, key);

            if (value == IntPtr.Zero || CFGetTypeID(value) != CFStringGetTypeID())
            {
                return null;
            }

            nint length = CFStringGetLength(value);

            if (length <= 0)
            {
                return "";
            }

            ushort[] buffer = new ushort[length];
            CFStringGetCharacters(value, new CFRange { Location = 0, Length = length }, buffer);
            return string.Create((int)length, buffer, (span, source) =>
            {
                for (int i = 0; i < span.Length; i++)
                {
                    span[i] = (char)source[i];
                }
            });
        }

        public static long GetInteger(IntPtr dictionary, IntPtr key, long defaultValue = 0)
        {
            IntPtr value = CFDictionaryGetValue(dictionary, key);

            if (value != IntPtr.Zero && CFGetTypeID(value) == CFNumberGetTypeID() && CFNumberGetValue(value, NumberSInt64Type, out long result))
            {
                return result;
            }

            return defaultValue;
        }

        public static double GetDouble(IntPtr dictionary, IntPtr key, double defaultValue = 0)
        {
            IntPtr value = CFDictionaryGetValue(dictionary, key);

            if (value != IntPtr.Zero && CFGetTypeID(value) == CFNumberGetTypeID() && CFNumberGetValue(value, NumberFloat64Type, out double result))
            {
                return result;
            }

            return defaultValue;
        }

        public static bool TryGetRect(IntPtr dictionary, IntPtr key, out CGRect rect)
        {
            IntPtr value = CFDictionaryGetValue(dictionary, key);

            if (value != IntPtr.Zero && CFGetTypeID(value) == CFDictionaryGetTypeID())
            {
                return CGRectMakeWithDictionaryRepresentation(value, out rect);
            }

            rect = default;
            return false;
        }
    }
}
