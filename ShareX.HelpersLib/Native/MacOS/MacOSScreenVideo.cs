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
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace ShareX.HelpersLib
{
    /// <summary>
    /// A screen recording made with the system's own screencapture tool, for a Mac without FFmpeg. The tool records an
    /// area of one display into a QuickTime movie, with sound from the default input when asked, until it reads a
    /// character, is interrupted or reaches its fixed length. Rectangles are in pixels, as everywhere in ShareX.
    /// </summary>
    [SupportedOSPlatform("macos")]
    public sealed class MacOSScreenVideo
    {
        private const string ToolPath = "/usr/sbin/screencapture";
        private const int SIGINT = 2;

        private readonly object processLock = new object();
        private Process process;
        private volatile bool stopping;

        /// <summary>The tool has started. Raised on the thread that called Record.</summary>
        public event Action RecordingStarted;

        public static bool IsAvailable => File.Exists(ToolPath);

        [DllImport("libc", SetLastError = true)]
        private static extern int kill(int pid, int sig);

        /// <summary>
        /// Records until Stop is called, the fixed length is reached or the tool fails, and says whether a movie was
        /// written. A duration of 0 has no fixed length.
        /// </summary>
        public bool Record(string path, MacOSDisplay display, Rectangle area, bool showCursor, bool sound, float duration)
        {
            // The tool takes whole points, so the movie covers the points the pixels are in
            RectangleF points = MacOSDesktop.PixelsToPoints(display, area);
            int left = (int)Math.Floor(points.Left + 0.001), top = (int)Math.Floor(points.Top + 0.001);
            int right = (int)Math.Ceiling(points.Right - 0.001), bottom = (int)Math.Ceiling(points.Bottom - 0.001);

            ProcessStartInfo startInfo = new ProcessStartInfo(ToolPath)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            startInfo.ArgumentList.Add("-v");
            startInfo.ArgumentList.Add("-x");
            startInfo.ArgumentList.Add("-R" + string.Format(CultureInfo.InvariantCulture, "{0},{1},{2},{3}", left, top, right - left, bottom - top));

            if (showCursor)
            {
                startInfo.ArgumentList.Add("-C");
            }

            if (sound)
            {
                startInfo.ArgumentList.Add("-g");
            }

            if (duration > 0)
            {
                startInfo.ArgumentList.Add("-V");
                startInfo.ArgumentList.Add(((int)Math.Ceiling(duration)).ToString(CultureInfo.InvariantCulture));
            }

            startInfo.ArgumentList.Add(path);

            DebugHelper.WriteLine("Recording the screen with screencapture: " + string.Join(" ", startInfo.ArgumentList));

            using (Process started = Process.Start(startInfo))
            {
                System.Threading.Tasks.Task<string> output = started.StandardOutput.ReadToEndAsync();
                System.Threading.Tasks.Task<string> error = started.StandardError.ReadToEndAsync();

                bool stopNow;

                lock (processLock)
                {
                    process = started;

                    // Stop was called before there was a tool to tell
                    stopNow = stopping;
                }

                RecordingStarted?.Invoke();

                if (stopNow)
                {
                    SendStop(started);
                }

                Stopwatch sinceStop = null;
                bool interrupted = false;

                while (!started.WaitForExit(200))
                {
                    if (!stopping)
                    {
                        continue;
                    }

                    sinceStop ??= Stopwatch.StartNew();

                    // The tool finishes the movie when it reads a character. Should it not, it is interrupted as Control+C
                    // would, and at last ended, which leaves no movie
                    if (!interrupted && sinceStop.ElapsedMilliseconds > 5000)
                    {
                        DebugHelper.WriteLine("screencapture went on after it was told to stop; interrupting it.");
                        kill(started.Id, SIGINT);
                        interrupted = true;
                    }
                    else if (sinceStop.ElapsedMilliseconds > 15000)
                    {
                        DebugHelper.WriteLine("screencapture did not stop; ending it.");
                        started.Kill();
                        started.WaitForExit();
                        break;
                    }
                }

                lock (processLock)
                {
                    process = null;
                }

                string said = (output.Result + " " + error.Result).Trim();
                DebugHelper.WriteLine($"screencapture ended the recording (exit code {started.ExitCode})" + (said.Length > 0 ? ": " + said : "."));
            }

            return File.Exists(path) && new FileInfo(path).Length > 0;
        }

        /// <summary>Ends the recording. The movie is finished first, so what was recorded is kept.</summary>
        public void Stop()
        {
            Process running;

            lock (processLock)
            {
                if (stopping)
                {
                    return;
                }

                stopping = true;
                running = process;
            }

            if (running != null)
            {
                SendStop(running);
            }
        }

        private static void SendStop(Process running)
        {
            try
            {
                running.StandardInput.Write('q');
                running.StandardInput.Flush();
                running.StandardInput.Close();
            }
            catch (Exception e)
            {
                DebugHelper.WriteException(e);
            }
        }
    }
}
