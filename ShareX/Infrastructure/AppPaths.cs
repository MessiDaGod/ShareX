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

#nullable enable

using ShareX.HelpersLib;
using System;
using System.IO;

namespace ShareX;

internal static class AppPaths
{
    internal const string HistoryFileName = "History.db";
    internal const string HistoryFileNameOld = "History.json";
    internal const string LogsFolderName = "Logs";

    // macOS asks the user before an app may read Documents, so settings go under Application Support there.
    internal static readonly string DefaultPersonalFolder = Path.Combine(Environment.GetFolderPath(
        OperatingSystem.IsMacOS() ? Environment.SpecialFolder.ApplicationData : Environment.SpecialFolder.MyDocuments), ApplicationInfo.Name);
    internal static readonly string PortablePersonalFolder = FileHelpers.GetAbsolutePath(ApplicationInfo.Name);
    internal static readonly string PortableCheckFilePath = FileHelpers.GetAbsolutePath("Portable");
    internal static readonly string SteamInAppFilePath = FileHelpers.GetAbsolutePath("Steam");

    internal static string PersonalFolder => string.IsNullOrEmpty(PersonalPathManager.CustomPersonalPath)
        ? DefaultPersonalFolder
        : FileHelpers.ExpandFolderVariables(PersonalPathManager.CustomPersonalPath);

    internal static string? HistoryFilePath => StartupOptions.Sandbox ? null : Path.Combine(PersonalFolder, HistoryFileName);
    internal static string? HistoryFilePathOld => StartupOptions.Sandbox ? null : Path.Combine(PersonalFolder, HistoryFileNameOld);
    internal static string LogsFolder => Path.Combine(PersonalFolder, LogsFolderName);

    internal static string? LogsFilePath
    {
        get
        {
            if (SystemOptions.DisableLogging)
            {
                return null;
            }

            string fileName = $"ShareX-Log-{DateTime.Now:yyyy-MM}.txt";
            return Path.Combine(LogsFolder, fileName);
        }
    }

    internal static string ScreenshotsParentFolder
    {
        get
        {
            if (ApplicationState.SettingsOrNull is { UseCustomScreenshotsPath: true } settings)
            {
                string primaryPath = settings.CustomScreenshotsPath;
                string fallbackPath = settings.CustomScreenshotsPath2;

                if (!string.IsNullOrEmpty(primaryPath))
                {
                    primaryPath = FileHelpers.ExpandFolderVariables(primaryPath);
                    if (string.IsNullOrEmpty(fallbackPath) || Directory.Exists(primaryPath))
                    {
                        return primaryPath;
                    }
                }

                if (!string.IsNullOrEmpty(fallbackPath))
                {
                    fallbackPath = FileHelpers.ExpandFolderVariables(fallbackPath);
                    if (Directory.Exists(fallbackPath))
                    {
                        return fallbackPath;
                    }
                }
            }

            if (OperatingSystem.IsMacOS() && string.IsNullOrEmpty(PersonalPathManager.CustomPersonalPath))
            {
                return Path.Combine(MacOSPicturesFolder, ApplicationInfo.Name);
            }

            return Path.Combine(PersonalFolder, "Screenshots");
        }
    }

    // The system gives no Pictures folder until one exists, and a path built on nothing lands beside the app.
    private static string MacOSPicturesFolder
    {
        get
        {
            string pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures, Environment.SpecialFolderOption.DoNotVerify);

            if (string.IsNullOrEmpty(pictures))
            {
                string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile, Environment.SpecialFolderOption.DoNotVerify);

                if (string.IsNullOrEmpty(home))
                {
                    home = Environment.GetEnvironmentVariable("HOME") ?? "";
                }

                pictures = string.IsNullOrEmpty(home) ? PersonalFolder : Path.Combine(home, "Pictures");
            }

            return pictures;
        }
    }

    internal static string ImageEffectsFolder => Path.Combine(PersonalFolder, "ImageEffects");
    internal static string ModelsFolder => Path.Combine(PersonalFolder, "Models");
}
