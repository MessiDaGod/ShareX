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
using System.IO;

namespace ShareX.HelpersLib
{
    /// <summary>Plays a sound through afplay, the player that comes with macOS.</summary>
    internal static class SoundPlayback
    {
        private const string PlayerPath = "/usr/bin/afplay";

        /// <summary>Plays the sound. afplay reads a file, so the stream is written to a temporary one first.</summary>
        public static void Play(Stream stream)
        {
            PlaySync(stream);
        }

        /// <summary>Plays the sound and returns when it has finished.</summary>
        public static void PlaySync(Stream stream)
        {
            string filePath = Path.Combine(Path.GetTempPath(), "ShareX-" + Guid.NewGuid().ToString("N") + ".wav");

            try
            {
                using (FileStream fileStream = new FileStream(filePath, FileMode.CreateNew, FileAccess.Write))
                {
                    stream.CopyTo(fileStream);
                }

                PlaySync(filePath);
            }
            finally
            {
                try
                {
                    File.Delete(filePath);
                }
                catch (IOException)
                {
                }
                catch (UnauthorizedAccessException)
                {
                }
            }
        }

        /// <summary>Plays the sound file and returns when it has finished.</summary>
        public static void PlaySync(string filePath)
        {
            ProcessStartInfo startInfo = new ProcessStartInfo(PlayerPath)
            {
                UseShellExecute = false,
                CreateNoWindow = true
            };

            startInfo.ArgumentList.Add(filePath);

            try
            {
                using (Process process = Process.Start(startInfo))
                {
                    process?.WaitForExit();
                }
            }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception || e is InvalidOperationException)
            {
                DebugHelper.WriteException(e);
            }
        }
    }
}
