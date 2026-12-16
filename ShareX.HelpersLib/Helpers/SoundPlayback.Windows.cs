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

using System.IO;
using System.Media;

namespace ShareX.HelpersLib
{
    /// <summary>Plays a WAV sound through Windows.</summary>
    internal static class SoundPlayback
    {
        /// <summary>Starts the sound and returns at once.</summary>
        public static void Play(Stream stream)
        {
            using (SoundPlayer soundPlayer = new SoundPlayer(stream))
            {
                soundPlayer.Play();
            }
        }

        /// <summary>Plays the sound and returns when it has finished.</summary>
        public static void PlaySync(Stream stream)
        {
            using (SoundPlayer soundPlayer = new SoundPlayer(stream))
            {
                soundPlayer.PlaySync();
            }
        }

        /// <summary>Plays the sound file and returns when it has finished.</summary>
        public static void PlaySync(string filePath)
        {
            using (SoundPlayer soundPlayer = new SoundPlayer(filePath))
            {
                soundPlayer.PlaySync();
            }
        }
    }
}
