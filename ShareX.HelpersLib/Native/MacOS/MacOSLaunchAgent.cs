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
using System.Security;

namespace ShareX.HelpersLib
{
    /// <summary>
    /// Starts ShareX when the user signs in to macOS: a launch agent in the user's own Library, which System Settings
    /// lists under Login Items so it can be switched off there too.
    /// </summary>
    public static class MacOSLaunchAgent
    {
        private const string Label = "com.getsharex.ShareX";

        public static string FilePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "LaunchAgents", Label + ".plist");

        public static bool Exists => File.Exists(FilePath);

        public static void Set(bool enable, string programPath, string argument)
        {
            if (!enable)
            {
                if (Exists)
                {
                    File.Delete(FilePath);
                }

                return;
            }

            string text = string.Join("\n",
                "<?xml version=\"1.0\" encoding=\"UTF-8\"?>",
                "<!DOCTYPE plist PUBLIC \"-//Apple//DTD PLIST 1.0//EN\" \"http://www.apple.com/DTDs/PropertyList-1.0.dtd\">",
                "<plist version=\"1.0\">",
                "<dict>",
                "    <key>Label</key>",
                "    <string>" + Label + "</string>",
                "    <key>ProgramArguments</key>",
                "    <array>",
                "        <string>" + SecurityElement.Escape(programPath) + "</string>",
                "        <string>" + SecurityElement.Escape(argument) + "</string>",
                "    </array>",
                "    <key>RunAtLoad</key>",
                "    <true/>",
                "    <key>ProcessType</key>",
                "    <string>Interactive</string>",
                "</dict>",
                "</plist>",
                "");

            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            File.WriteAllText(FilePath, text);
        }
    }
}
