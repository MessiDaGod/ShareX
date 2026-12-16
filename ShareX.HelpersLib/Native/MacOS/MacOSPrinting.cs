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
using System.IO;
using System.Runtime.InteropServices;

namespace ShareX.HelpersLib
{
    /// <summary>
    /// Prints a picture on macOS through the system's own print panel, with its preview, its printers and Save as PDF.
    /// The picture is fitted to the page and centered on it. Runs on the main thread, and returns when the panel has
    /// closed.
    /// </summary>
    [System.Runtime.Versioning.SupportedOSPlatform("macos")]
    public static class MacOSPrinting
    {
        private const string ObjectiveC = "/usr/lib/libobjc.A.dylib";

        // NSImageScaleProportionallyUpOrDown, NSPrintingPaginationModeFit, NSPaperOrientationLandscape
        private const nint ScaleProportionallyUpOrDown = 3;
        private const nuint PaginationFit = 1;
        private const nint OrientationLandscape = 1;

        /// <param name="encodedImage">The picture as a PNG or another format macOS reads.</param>
        /// <param name="width">Its width in pixels, printed as points before the fit to the page.</param>
        /// <param name="height">Its height in pixels.</param>
        /// <param name="showPrintPanel">False prints at once, to <paramref name="printerName"/> or the default printer.</param>
        /// <param name="printerName">The printer to print to without the panel. Empty or unknown means the default one.</param>
        /// <returns>True when the picture was sent to a printer or saved, false when the panel was cancelled.</returns>
        public static bool PrintImage(byte[] encodedImage, int width, int height, bool showPrintPanel, string printerName)
        {
            if (encodedImage == null || encodedImage.Length == 0 || width <= 0 || height <= 0)
            {
                throw new ArgumentException("There is no picture to print.");
            }

            IntPtr pool = AutoreleasePoolPush();
            IntPtr image = IntPtr.Zero, view = IntPtr.Zero, info = IntPtr.Zero;

            try
            {
                IntPtr data = SendBytesForPointer(GetClass("NSData"), Selector("dataWithBytes:length:"), encodedImage, (nuint)encodedImage.Length);
                image = data == IntPtr.Zero ? IntPtr.Zero : SendPointerForPointer(SendForPointer(GetClass("NSImage"), Selector("alloc")), Selector("initWithData:"), data);

                if (image == IntPtr.Zero)
                {
                    throw new InvalidDataException("macOS could not read the picture to print it.");
                }

                view = SendRectForPointer(SendForPointer(GetClass("NSImageView"), Selector("alloc")), Selector("initWithFrame:"),
                    new NSRect { Width = width, Height = height });
                SendInteger(view, Selector("setImageScaling:"), ScaleProportionallyUpOrDown);
                SendPointer(view, Selector("setImage:"), image);

                info = SendForPointer(SendForPointer(GetClass("NSPrintInfo"), Selector("sharedPrintInfo")), Selector("copy"));
                SendUnsigned(info, Selector("setHorizontalPagination:"), PaginationFit);
                SendUnsigned(info, Selector("setVerticalPagination:"), PaginationFit);
                SendInteger(info, Selector("setHorizontallyCentered:"), 1);
                SendInteger(info, Selector("setVerticallyCentered:"), 1);

                if (width > height)
                {
                    SendInteger(info, Selector("setOrientation:"), OrientationLandscape);
                }

                if (!showPrintPanel && !string.IsNullOrWhiteSpace(printerName))
                {
                    IntPtr printer = SendPointerForPointer(GetClass("NSPrinter"), Selector("printerWithName:"), CreateString(printerName.Trim()));

                    if (printer != IntPtr.Zero)
                    {
                        SendPointer(info, Selector("setPrinter:"), printer);
                    }
                    else
                    {
                        DebugHelper.WriteLine($"Printer not found, so the default one is used: {printerName}");
                    }
                }

                IntPtr operation = SendTwoPointersForPointer(GetClass("NSPrintOperation"), Selector("printOperationWithView:printInfo:"), view, info);

                if (operation == IntPtr.Zero)
                {
                    throw new InvalidOperationException("macOS could not start printing.");
                }

                SendInteger(operation, Selector("setShowsPrintPanel:"), showPrintPanel ? 1 : 0);
                SendInteger(operation, Selector("setShowsProgressPanel:"), 1);
                SendPointer(operation, Selector("setJobTitle:"), CreateString("ShareX"));

                // Modal: the panel runs its own loop and this returns when it is done
                bool printed = SendForBool(operation, Selector("runOperation"));
                DebugHelper.WriteLine(printed ? "The picture was printed." : "Printing was cancelled.");
                return printed;
            }
            finally
            {
                Release(view);
                Release(info);
                Release(image);
                AutoreleasePoolPop(pool);
            }
        }

        private static IntPtr CreateString(string text) => SendStringForPointer(GetClass("NSString"), Selector("stringWithUTF8String:"), text);

        private static void Release(IntPtr value)
        {
            if (value != IntPtr.Zero)
            {
                Send(value, Selector("release"));
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NSRect
        {
            public double X;
            public double Y;
            public double Width;
            public double Height;
        }

        [DllImport(ObjectiveC, EntryPoint = "sel_registerName")]
        private static extern IntPtr Selector([MarshalAs(UnmanagedType.LPStr)] string name);

        [DllImport(ObjectiveC, EntryPoint = "objc_getClass")]
        private static extern IntPtr GetClass([MarshalAs(UnmanagedType.LPStr)] string name);

        [DllImport(ObjectiveC, EntryPoint = "objc_autoreleasePoolPush")]
        private static extern IntPtr AutoreleasePoolPush();

        [DllImport(ObjectiveC, EntryPoint = "objc_autoreleasePoolPop")]
        private static extern void AutoreleasePoolPop(IntPtr pool);

        [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")]
        private static extern void Send(IntPtr receiver, IntPtr selector);

        [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")]
        private static extern IntPtr SendForPointer(IntPtr receiver, IntPtr selector);

        [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")]
        [return: MarshalAs(UnmanagedType.I1)]
        private static extern bool SendForBool(IntPtr receiver, IntPtr selector);

        [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")]
        private static extern void SendInteger(IntPtr receiver, IntPtr selector, nint value);

        [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")]
        private static extern void SendUnsigned(IntPtr receiver, IntPtr selector, nuint value);

        [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")]
        private static extern void SendPointer(IntPtr receiver, IntPtr selector, IntPtr value);

        [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")]
        private static extern IntPtr SendPointerForPointer(IntPtr receiver, IntPtr selector, IntPtr value);

        [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")]
        private static extern IntPtr SendTwoPointersForPointer(IntPtr receiver, IntPtr selector, IntPtr first, IntPtr second);

        [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")]
        private static extern IntPtr SendStringForPointer(IntPtr receiver, IntPtr selector, [MarshalAs(UnmanagedType.LPUTF8Str)] string value);

        [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")]
        private static extern IntPtr SendBytesForPointer(IntPtr receiver, IntPtr selector, byte[] bytes, nuint length);

        [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")]
        private static extern IntPtr SendRectForPointer(IntPtr receiver, IntPtr selector, NSRect rect);
    }
}
