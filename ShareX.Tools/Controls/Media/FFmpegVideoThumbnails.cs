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

using Avalonia.Media.Imaging;
using ShareX.HelpersLib;
using System.Diagnostics;
using System.Globalization;

namespace ShareX.Tools;

/// <summary>
/// The video trimmer's filmstrip where Windows' decoder is not there to make it: one FFmpeg run for each picture.
/// </summary>
internal static class FFmpegVideoThumbnails
{
    private const int Count = 12;

    public static Task<IReadOnlyList<VideoTrimmerThumbnail>> CreateAsync(string ffmpegPath, string path, double duration,
        CancellationToken token) =>
        Task.Run<IReadOnlyList<VideoTrimmerThumbnail>>(async () =>
        {
            if (string.IsNullOrEmpty(ffmpegPath) || !File.Exists(ffmpegPath))
            {
                throw new FileNotFoundException("FFmpeg was not found.", ffmpegPath);
            }

            List<VideoTrimmerThumbnail> thumbnails = [];

            try
            {
                for (int i = 0; i < Count; i++)
                {
                    token.ThrowIfCancellationRequested();
                    double position = duration * i / Count;
                    byte[] picture = await ReadFrameAsync(ffmpegPath, path, position, token);
                    using MemoryStream stream = new(picture);
                    thumbnails.Add(new VideoTrimmerThumbnail(position, new Bitmap(stream)));
                }

                return thumbnails;
            }
            catch
            {
                foreach (VideoTrimmerThumbnail thumbnail in thumbnails) thumbnail.Image.Dispose();
                throw;
            }
        }, token);

    private static async Task<byte[]> ReadFrameAsync(string ffmpegPath, string path, double position, CancellationToken token)
    {
        ProcessStartInfo startInfo = new(ffmpegPath)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };

        foreach (string argument in new[] { "-v", "error", "-ss", position.ToString("0.###", CultureInfo.InvariantCulture), "-i", path,
            "-frames:v", "1", "-vf", "scale=160:90:force_original_aspect_ratio=decrease", "-f", "image2pipe", "-c:v", "png", "-" })
        {
            startInfo.ArgumentList.Add(argument);
        }

        using Process process = Process.Start(startInfo) ?? throw new InvalidOperationException("FFmpeg did not start.");
        using CancellationTokenRegistration registration = token.Register(() =>
        {
            try
            {
                if (!process.HasExited) process.Kill();
            }
            catch (Exception ex)
            {
                DebugHelper.WriteException(ex, "Could not stop FFmpeg.");
            }
        });

        Task<string> errors = process.StandardError.ReadToEndAsync(token);
        using MemoryStream output = new();
        await process.StandardOutput.BaseStream.CopyToAsync(output, token);
        await process.WaitForExitAsync(token);
        string error = await errors;

        if (process.ExitCode != 0 || output.Length == 0)
        {
            throw new InvalidDataException(string.IsNullOrWhiteSpace(error) ? "FFmpeg read no picture." : error.Trim());
        }

        return output.ToArray();
    }
}
