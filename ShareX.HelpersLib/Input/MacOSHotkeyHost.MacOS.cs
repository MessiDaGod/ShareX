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

using Avalonia.Threading;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;

namespace ShareX.HelpersLib;

/// <summary>
/// Global hotkeys on macOS. They are registered with the system through Carbon, which asks the user for no permission
/// and delivers a press on the application's main thread.
/// </summary>
public sealed unsafe class MacOSHotkeyHost : IHotkeyHost
{
    private const string Carbon = "/System/Library/Frameworks/Carbon.framework/Carbon";

    private const uint EventClassKeyboard = 0x6B657962; // 'keyb'
    private const uint EventHotKeyPressed = 5;
    private const uint EventParamDirectObject = 0x2D2D2D2D; // '----'
    private const uint TypeEventHotKeyID = 0x686B6964; // 'hkid'
    private const uint HotKeySignature = 0x53685258; // 'ShRX'

    private const uint CommandKey = 0x0100;
    private const uint ShiftKey = 0x0200;
    private const uint OptionKey = 0x0800;
    private const uint ControlKey = 0x1000;

    [StructLayout(LayoutKind.Sequential)]
    private struct EventTypeSpec
    {
        public uint EventClass;
        public uint EventKind;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct EventHotKeyID
    {
        public uint Signature;
        public uint ID;
    }

    [DllImport(Carbon)]
    private static extern IntPtr GetApplicationEventTarget();

    [DllImport(Carbon)]
    private static extern int InstallEventHandler(IntPtr target, delegate* unmanaged<IntPtr, IntPtr, IntPtr, int> handler, nuint typeCount,
        EventTypeSpec* types, IntPtr userData, out IntPtr handlerRef);

    [DllImport(Carbon)]
    private static extern int RemoveEventHandler(IntPtr handlerRef);

    [DllImport(Carbon)]
    private static extern int RegisterEventHotKey(uint keyCode, uint modifiers, EventHotKeyID id, IntPtr target, uint options, out IntPtr hotKeyRef);

    [DllImport(Carbon)]
    private static extern int UnregisterEventHotKey(IntPtr hotKeyRef);

    [DllImport(Carbon)]
    private static extern int GetEventParameter(IntPtr eventRef, uint name, uint type, IntPtr actualType, nuint bufferSize, IntPtr actualSize,
        EventHotKeyID* data);

    // The system calls back into a static method, which has to find the host that is running.
    private static MacOSHotkeyHost current;

    private readonly int threadId = Environment.CurrentManagedThreadId;
    private readonly Stopwatch repeatLimitTimer = Stopwatch.StartNew();
    private readonly Dictionary<ushort, (HotkeyInfo Info, IntPtr Reference)> registeredHotkeys = new();
    private IntPtr handler;
    private ushort lastID;
    private bool closing;

    public event HotkeyEventHandler HotkeyPress;
    public event EventHandler Closed;
#pragma warning disable CS0067 // macOS sends no window messages
    public event EventHandler<NativeWindowMessageEventArgs> NativeMessageReceived;
#pragma warning restore CS0067

    public IntPtr Handle => IntPtr.Zero;
    public bool IsDisposed { get; private set; }
    public int HotkeyRepeatLimit { get; set; } = 1000;

    public void Initialize()
    {
        VerifyAccess();
        ObjectDisposedException.ThrowIf(IsDisposed, this);

        if (handler != IntPtr.Zero)
        {
            return;
        }

        EventTypeSpec type = new EventTypeSpec { EventClass = EventClassKeyboard, EventKind = EventHotKeyPressed };
        int status = InstallEventHandler(GetApplicationEventTarget(), &OnHotKeyEvent, 1, &type, IntPtr.Zero, out handler);

        if (status != 0)
        {
            handler = IntPtr.Zero;
            DebugHelper.WriteLine("Unable to listen for hotkeys. macOS status: " + status);
            return;
        }

        current = this;
    }

    public void RegisterHotkey(HotkeyInfo hotkeyInfo)
    {
        VerifyAccess();
        ObjectDisposedException.ThrowIf(IsDisposed || closing, this);
        if (hotkeyInfo == null || hotkeyInfo.Status == HotkeyStatus.Registered) return;

        if (!hotkeyInfo.IsValidHotkey)
        {
            hotkeyInfo.Status = HotkeyStatus.NotConfigured;
            return;
        }

        Initialize();

        if (handler == IntPtr.Zero || !MacOSKeyCodes.TryGetKeyCode(hotkeyInfo.KeyCode, out uint keyCode))
        {
            DebugHelper.WriteLine("Unable to register hotkey, macOS has no such key: " + hotkeyInfo);
            hotkeyInfo.Status = HotkeyStatus.Failed;
            return;
        }

        ushort id = NextID();
        int status = RegisterEventHotKey(keyCode, GetModifiers(hotkeyInfo.ModifiersEnum), new EventHotKeyID { Signature = HotKeySignature, ID = id },
            GetApplicationEventTarget(), 0, out IntPtr reference);

        if (status != 0 || reference == IntPtr.Zero)
        {
            DebugHelper.WriteLine($"Unable to register hotkey: {hotkeyInfo}. macOS status: {status}");
            hotkeyInfo.ID = 0;
            hotkeyInfo.Status = HotkeyStatus.Failed;
            return;
        }

        registeredHotkeys[id] = (hotkeyInfo, reference);
        hotkeyInfo.ID = id;
        hotkeyInfo.Status = HotkeyStatus.Registered;
    }

    public bool UnregisterHotkey(HotkeyInfo hotkeyInfo)
    {
        VerifyAccess();
        ObjectDisposedException.ThrowIf(IsDisposed, this);
        if (hotkeyInfo == null) return false;

        if (hotkeyInfo.ID > 0 && registeredHotkeys.Remove(hotkeyInfo.ID, out (HotkeyInfo Info, IntPtr Reference) entry))
        {
            UnregisterEventHotKey(entry.Reference);
            hotkeyInfo.ID = 0;
            hotkeyInfo.Status = HotkeyStatus.NotConfigured;
            return true;
        }

        hotkeyInfo.Status = HotkeyStatus.Failed;
        return false;
    }

    private static uint GetModifiers(Modifiers modifiers)
    {
        uint result = 0;

        // The Windows key of a hotkey is the Command key here, and Alt is Option.
        if (modifiers.HasFlag(Modifiers.Win)) result |= CommandKey;
        if (modifiers.HasFlag(Modifiers.Shift)) result |= ShiftKey;
        if (modifiers.HasFlag(Modifiers.Alt)) result |= OptionKey;
        if (modifiers.HasFlag(Modifiers.Control)) result |= ControlKey;

        return result;
    }

    private ushort NextID()
    {
        do
        {
            lastID++;
        }
        while (lastID == 0 || registeredHotkeys.ContainsKey(lastID));

        return lastID;
    }

    [UnmanagedCallersOnly]
    private static int OnHotKeyEvent(IntPtr callRef, IntPtr eventRef, IntPtr userData)
    {
        try
        {
            EventHotKeyID id;

            if (GetEventParameter(eventRef, EventParamDirectObject, TypeEventHotKeyID, IntPtr.Zero, (nuint)sizeof(EventHotKeyID), IntPtr.Zero, &id) == 0 &&
                id.Signature == HotKeySignature)
            {
                current?.OnHotkeyPressed((ushort)id.ID);
            }
        }
        catch (Exception exception)
        {
            // Never let a managed exception unwind into the system. Avalonia's dispatcher routes it through the
            // application's error handler.
            Dispatcher.UIThread.Post(ExceptionDispatchInfo.Capture(exception).Throw);
        }

        return 0;
    }

    private void OnHotkeyPressed(ushort id)
    {
        if (IsDisposed || closing || !registeredHotkeys.TryGetValue(id, out (HotkeyInfo Info, IntPtr Reference) entry) || !CheckRepeatLimitTime())
        {
            return;
        }

        HotkeyPress?.Invoke(id, entry.Info.KeyCode, entry.Info.ModifiersEnum);
    }

    private bool CheckRepeatLimitTime()
    {
        if (HotkeyRepeatLimit > 0)
        {
            if (repeatLimitTimer.ElapsedMilliseconds < HotkeyRepeatLimit) return false;
            repeatLimitTimer.Restart();
        }

        return true;
    }

    public void Close()
    {
        VerifyAccess();
        if (IsDisposed || closing) return;
        closing = true;

        try
        {
            Closed?.Invoke(this, EventArgs.Empty);
        }
        finally
        {
            foreach ((HotkeyInfo Info, IntPtr Reference) entry in registeredHotkeys.Values.ToArray())
            {
                UnregisterEventHotKey(entry.Reference);
                entry.Info.ID = 0;
                entry.Info.Status = HotkeyStatus.NotConfigured;
            }

            registeredHotkeys.Clear();

            if (handler != IntPtr.Zero)
            {
                RemoveEventHandler(handler);
                handler = IntPtr.Zero;
            }

            if (current == this)
            {
                current = null;
            }

            IsDisposed = true;
            closing = false;
        }
    }

    public void Dispose() => Close();

    private void VerifyAccess()
    {
        if (Environment.CurrentManagedThreadId != threadId)
            throw new InvalidOperationException("The hotkey host must be accessed on the thread that created it.");
    }
}
