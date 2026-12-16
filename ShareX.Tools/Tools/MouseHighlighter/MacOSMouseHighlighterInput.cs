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
using System.Diagnostics;
using DrawingPoint = System.Drawing.Point;

namespace ShareX.Tools;

/// <summary>
/// Where the mouse is and what its buttons do, on macOS. Windows tells a hook of each press. macOS tells a program of
/// other programs' clicks only once the user has allowed it to watch all input, so this looks instead, many times a
/// second, which takes no permission. A click shorter than the time between two looks is still seen, because the count
/// of presses has gone up.
/// </summary>
[System.Runtime.Versioning.SupportedOSPlatform("macos")]
internal sealed class MacOSMouseHighlighterInput : IMouseHighlighterInputSource
{
    private const int ButtonCount = 3;
    private const int LookEveryMilliseconds = 5;

    private readonly MouseHighlighterInputBuffer _input;
    private readonly Thread _thread;
    private readonly ManualResetEventSlim _stop = new(false);
    private int _disposed;
    private Exception? _failure;

    public Exception? Failure => Volatile.Read(ref _failure);

    public MacOSMouseHighlighterInput(MouseHighlighterInputBuffer input)
    {
        _input = input;
        _thread = new Thread(Run) { IsBackground = true, Name = "ShareX mouse highlighter input" };
        _thread.Start();
    }

    private void Run()
    {
        try
        {
            bool[] down = new bool[ButtonCount];
            uint[] presses = new uint[ButtonCount];

            for (int button = 0; button < ButtonCount; button++)
            {
                // A button that is held as highlighting starts was not pressed for it
                down[button] = MacOSInput.IsMouseButtonDown(button);
                presses[button] = MacOSInput.GetMouseDownCount(button);
            }

            while (!_stop.Wait(LookEveryMilliseconds))
            {
                DrawingPoint position = MacOSDesktop.GetCursorPosition(MacOSDesktop.Displays);
                _input.SetPosition(position);

                for (int button = 0; button < ButtonCount; button++)
                {
                    bool isDown = MacOSInput.IsMouseButtonDown(button);
                    uint count = MacOSInput.GetMouseDownCount(button);

                    if (isDown != down[button])
                    {
                        Publish(button, isDown, position);
                    }
                    else if (!isDown && count != presses[button])
                    {
                        Publish(button, true, position);
                        Publish(button, false, position);
                    }

                    down[button] = isDown;
                    presses[button] = count;
                }
            }
        }
        catch (Exception ex)
        {
            Volatile.Write(ref _failure, ex);
        }
    }

    // The buttons are numbered alike by macOS and by MouseHighlightButton: left, right, middle
    private void Publish(int button, bool pressed, DrawingPoint position) =>
        _input.PublishButton(new MouseHighlighterButtonEvent((MouseHighlightButton)button, pressed, position, Stopwatch.GetTimestamp()));

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        _stop.Set();
        if (Thread.CurrentThread != _thread) _thread.Join();
        _stop.Dispose();
    }
}
