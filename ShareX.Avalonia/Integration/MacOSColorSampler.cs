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
using Avalonia.Media;
using Avalonia.Threading;
using ShareX.AvaloniaUI.Windows;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace ShareX.AvaloniaUI.Integration;

/// <summary>
/// Picks a color off the screen with the magnifier macOS has for it (NSColorSampler). It needs no Screen Recording
/// permission and works on every display. Call it on the UI thread.
/// </summary>
public static class MacOSColorSampler
{
    private const string ObjectiveC = "/usr/lib/libobjc.A.dylib";
    private const string CoreGraphics = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";
    private const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    private const string SystemLibrary = "/usr/lib/libSystem.B.dylib";

    // A block that is never copied or freed
    private const int BlockIsGlobal = 1 << 28;
    private const int CombinedSessionState = 0;
    private const ulong ControlKeyDown = 0x40000;

    // What Objective-C calls a block: the function to call, wrapped as an object
    [StructLayout(LayoutKind.Sequential)]
    private struct BlockLiteral
    {
        public IntPtr Isa;
        public int Flags;
        public int Reserved;
        public IntPtr Invoke;
        public IntPtr Descriptor;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BlockDescriptor
    {
        public nuint Reserved;
        public nuint Size;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public double X;
        public double Y;
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void PickedHandler(IntPtr block, IntPtr color);

    // Held for the life of the process: macOS keeps the address
    private static readonly PickedHandler handler = OnPicked;
    private static IntPtr block;
    private static IntPtr sampler;
    private static TaskCompletionSource<ScreenColorPickerResult?>? pending;

    [DllImport(ObjectiveC, EntryPoint = "objc_getClass")]
    private static extern IntPtr GetClass([MarshalAs(UnmanagedType.LPStr)] string name);

    [DllImport(ObjectiveC, EntryPoint = "sel_registerName")]
    private static extern IntPtr GetSelector([MarshalAs(UnmanagedType.LPStr)] string name);

    [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")]
    private static extern IntPtr Send(IntPtr receiver, IntPtr selector);

    [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")]
    private static extern IntPtr Send(IntPtr receiver, IntPtr selector, IntPtr argument);

    [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")]
    private static extern double SendForNumber(IntPtr receiver, IntPtr selector);

    [DllImport(CoreGraphics)]
    private static extern ulong CGEventSourceFlagsState(int stateID);

    [DllImport(CoreGraphics)]
    private static extern IntPtr CGEventCreate(IntPtr source);

    [DllImport(CoreGraphics)]
    private static extern NativePoint CGEventGetLocation(IntPtr mouseEvent);

    [DllImport(CoreFoundation)]
    private static extern void CFRelease(IntPtr value);

    /// <summary>
    /// Shows the magnifier and gives the color that was clicked, or null when Escape was pressed. The position is
    /// where the mouse was, in points.
    /// </summary>
    public static Task<ScreenColorPickerResult?> PickAsync()
    {
        if (pending != null)
        {
            // The magnifier is already up
            return pending.Task;
        }

        TaskCompletionSource<ScreenColorPickerResult?> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);

        try
        {
            IntPtr samplerClass = GetClass("NSColorSampler");

            if (samplerClass == IntPtr.Zero)
            {
                completion.TrySetResult(null);
                return completion.Task;
            }

            sampler = Send(Send(samplerClass, GetSelector("alloc")), GetSelector("init"));
            pending = completion;
            Send(sampler, GetSelector("showSamplerWithSelectionHandler:"), GetBlock());
        }
        catch (Exception e)
        {
            Trace.WriteLine("Could not show the color magnifier: " + e);
            pending = null;
            completion.TrySetResult(null);
        }

        return completion.Task;
    }

    private static IntPtr GetBlock()
    {
        if (block == IntPtr.Zero)
        {
            IntPtr descriptor = Marshal.AllocHGlobal(Marshal.SizeOf<BlockDescriptor>());
            Marshal.StructureToPtr(new BlockDescriptor { Size = (nuint)Marshal.SizeOf<BlockLiteral>() }, descriptor, false);

            IntPtr literal = Marshal.AllocHGlobal(Marshal.SizeOf<BlockLiteral>());
            Marshal.StructureToPtr(new BlockLiteral
            {
                Isa = NativeLibrary.GetExport(NativeLibrary.Load(SystemLibrary), "_NSConcreteGlobalBlock"),
                Flags = BlockIsGlobal,
                Invoke = Marshal.GetFunctionPointerForDelegate(handler),
                Descriptor = descriptor
            }, literal, false);

            block = literal;
        }

        return block;
    }

    // Called by macOS on the main thread, with no color when the user pressed Escape
    private static void OnPicked(IntPtr blockPointer, IntPtr color)
    {
        TaskCompletionSource<ScreenColorPickerResult?>? completion = pending;
        IntPtr finished = sampler;
        ScreenColorPickerResult? result = null;
        pending = null;
        sampler = IntPtr.Zero;

        try
        {
            if (color != IntPtr.Zero)
            {
                IntPtr space = Send(GetClass("NSColorSpace"), GetSelector("sRGBColorSpace"));
                IntPtr converted = Send(color, GetSelector("colorUsingColorSpace:"), space);

                if (converted != IntPtr.Zero)
                {
                    Color picked = Color.FromRgb(ToByte(SendForNumber(converted, GetSelector("redComponent"))),
                        ToByte(SendForNumber(converted, GetSelector("greenComponent"))),
                        ToByte(SendForNumber(converted, GetSelector("blueComponent"))));
                    bool controlPressed = (CGEventSourceFlagsState(CombinedSessionState) & ControlKeyDown) != 0;
                    result = new ScreenColorPickerResult(picked, GetMouseLocation(), controlPressed);
                }
            }
        }
        catch (Exception e)
        {
            // An exception must not go back into macOS
            Trace.WriteLine("Could not read the picked color: " + e);
        }

        if (finished != IntPtr.Zero)
        {
            // Let the magnifier finish this call before it goes
            Dispatcher.UIThread.Post(() => Send(finished, GetSelector("release")));
        }

        completion?.TrySetResult(result);
    }

    private static byte ToByte(double component)
    {
        return (byte)Math.Clamp(Math.Round(component * 255), 0, 255);
    }

    private static PixelPoint GetMouseLocation()
    {
        IntPtr mouseEvent = CGEventCreate(IntPtr.Zero);

        if (mouseEvent == IntPtr.Zero)
        {
            return default;
        }

        try
        {
            NativePoint location = CGEventGetLocation(mouseEvent);
            return new PixelPoint((int)Math.Round(location.X), (int)Math.Round(location.Y));
        }
        finally
        {
            CFRelease(mouseEvent);
        }
    }
}
