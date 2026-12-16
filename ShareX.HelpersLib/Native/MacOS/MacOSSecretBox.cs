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
using System.Security.Cryptography;
using System.Text;

namespace ShareX.HelpersLib
{
    /// <summary>
    /// Encrypts settings values on macOS, where Windows uses DPAPI. The key is a file only the user can read, kept
    /// outside the settings folder, so a settings folder that is synced, backed up or sent to someone holds no
    /// readable secret. The Keychain would ask for the login password after every rebuild of an app that has no
    /// certificate, which is why the key is not there.
    /// </summary>
    public static class MacOSSecretBox
    {
        private const int KeySize = 32;
        private const int NonceSize = 12;
        private const int TagSize = 16;
        private const string KeyFileName = "settings.key";

        private static readonly object keyLock = new object();
        private static byte[] key;
        private static bool keyFailed;
        private static string keyFolder;

        /// <summary>The folder the key file is in. Set it before the first value is read or written.</summary>
        public static string KeyFolder
        {
            get
            {
                return keyFolder ??= Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile,
                    Environment.SpecialFolderOption.DoNotVerify), "Library", "Application Support", "ShareX.Keys");
            }
            set
            {
                lock (keyLock)
                {
                    keyFolder = value;
                    key = null;
                    keyFailed = false;
                }
            }
        }

        /// <summary>The value encrypted, as text. Null when there is no key to encrypt it with.</summary>
        public static string Encrypt(string text)
        {
            byte[] secret = GetKey();

            if (secret == null || text == null)
            {
                return null;
            }

            try
            {
                byte[] plain = Encoding.UTF8.GetBytes(text);
                byte[] result = new byte[NonceSize + TagSize + plain.Length];
                RandomNumberGenerator.Fill(result.AsSpan(0, NonceSize));

                using (AesGcm aes = new AesGcm(secret, TagSize))
                {
                    aes.Encrypt(result.AsSpan(0, NonceSize), plain, result.AsSpan(NonceSize + TagSize), result.AsSpan(NonceSize, TagSize));
                }

                return Convert.ToBase64String(result);
            }
            catch (Exception e)
            {
                DebugHelper.WriteException(e, "Could not encrypt a settings value.");
                return null;
            }
        }

        /// <summary>The value an earlier call encrypted. Null when it was encrypted with another key, or is not one.</summary>
        public static string Decrypt(string encrypted)
        {
            byte[] secret = GetKey();

            if (secret == null || string.IsNullOrEmpty(encrypted))
            {
                return null;
            }

            try
            {
                byte[] data = Convert.FromBase64String(encrypted);

                if (data.Length < NonceSize + TagSize)
                {
                    return null;
                }

                byte[] plain = new byte[data.Length - NonceSize - TagSize];

                using (AesGcm aes = new AesGcm(secret, TagSize))
                {
                    aes.Decrypt(data.AsSpan(0, NonceSize), data.AsSpan(NonceSize + TagSize), data.AsSpan(NonceSize, TagSize), plain);
                }

                return Encoding.UTF8.GetString(plain);
            }
            catch (Exception e)
            {
                DebugHelper.WriteException(e, "Could not decrypt a settings value.");
                return null;
            }
        }

        private static byte[] GetKey()
        {
            lock (keyLock)
            {
                if (key == null && !keyFailed)
                {
                    try
                    {
                        key = AesGcm.IsSupported ? ReadOrCreateKey() : null;
                    }
                    catch (Exception e)
                    {
                        DebugHelper.WriteException(e, "Could not read the key that settings values are encrypted with.");
                    }

                    if (key == null)
                    {
                        // Asked once: every value of every settings file comes through here
                        keyFailed = true;
                        DebugHelper.WriteLine("Settings values are kept as they are, not encrypted.");
                    }
                }

                return key;
            }
        }

        private static byte[] ReadOrCreateKey()
        {
            string folder = KeyFolder;
            string path = Path.Combine(folder, KeyFileName);

            if (!File.Exists(path))
            {
                if (OperatingSystem.IsWindows())
                {
                    Directory.CreateDirectory(folder);
                }
                else
                {
                    Directory.CreateDirectory(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                }

                FileStreamOptions options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None };

                if (!OperatingSystem.IsWindows())
                {
                    options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
                }

                try
                {
                    byte[] created = RandomNumberGenerator.GetBytes(KeySize);

                    using (FileStream stream = new FileStream(path, options))
                    {
                        stream.Write(created);
                    }

                    return created;
                }
                catch (IOException) when (File.Exists(path))
                {
                    // Another ShareX made it in the same moment: use that one
                }
            }

            byte[] stored = File.ReadAllBytes(path);
            return stored.Length == KeySize ? stored : throw new InvalidDataException("The key file is not a key: " + path);
        }
    }
}
