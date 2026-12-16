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
using ShareX.ScreenCaptureLib;
using System;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MessageBox = ShareX.AvaloniaUI.MessageBox;
using MessageBoxButtons = ShareX.AvaloniaUI.MessageBoxButtons;
using MessageBoxIcon = ShareX.AvaloniaUI.MessageBoxIcon;

namespace ShareX
{
    /// <summary>
    /// Screen recording on macOS. FFmpeg records the display the area is on and cuts the area out of it. What
    /// ScreenRecordManager does on Windows and this does not yet: sound, pause and restart, the options bar before a
    /// recording, the frame around the recorded area, and recording without FFmpeg.
    /// </summary>
    [System.Runtime.Versioning.SupportedOSPlatform("macos")]
    public static class MacOSScreenRecordManager
    {
        public static bool IsRecording { get; private set; }

        private static readonly ManualResetEventSlim stopSignal = new ManualResetEventSlim(false);
        private static ScreenRecorder screenRecorder;
        private static volatile bool stopRequested;
        private static volatile bool abortRequested;

        // Set once FFmpeg has ended the recording itself. What follows is the second pass, which runs FFmpeg again and
        // is not to be stopped: a stop there cuts the file short
        private static volatile bool recorded;

        public static async void StartStopRecording(ScreenRecordOutput outputType, ScreenRecordStartMethod startMethod, TaskSettings taskSettings)
        {
            if (IsRecording)
            {
                StopRecording();
                return;
            }

            try
            {
                await StartRecording(outputType, startMethod, taskSettings);
            }
            catch (Exception e)
            {
                IsRecording = false;
                DebugHelper.WriteException(e);
                MessageBox.Show(e.Message, "ShareX", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        public static void StopRecording()
        {
            if (IsRecording && !recorded)
            {
                stopRequested = true;
                stopSignal.Set();
                screenRecorder?.StopRecording();
            }
        }

        public static void AbortRecording()
        {
            if (IsRecording && !recorded)
            {
                abortRequested = true;
                StopRecording();
            }
        }

        private static async Task StartRecording(ScreenRecordOutput outputType, ScreenRecordStartMethod startMethod, TaskSettings taskSettings)
        {
            TaskSettingsCapture settings = taskSettings.CaptureSettings;
            FFmpegOptions ffmpegOptions = settings.FFmpegOptions;

            if (outputType == ScreenRecordOutput.GIF)
            {
                ffmpegOptions.VideoCodec = FFmpegVideoCodec.gif;
            }

            // An animated picture is made from a recording that lost nothing, in a second pass
            bool twoPass = settings.ScreenRecordTwoPassEncoding || ffmpegOptions.IsAnimatedImage;
            int fps = ffmpegOptions.VideoCodec == FFmpegVideoCodec.gif ? settings.GIFFPS : settings.ScreenRecordFPS;

            DebugHelper.WriteLine("Starting screen recording. Video encoder: \"{0}\", FPS: {1}", ffmpegOptions.VideoCodec.GetDescription(), fps);

            if (!TaskHelpers.CheckFFmpeg(taskSettings))
            {
                return;
            }

            // A recording made without Screen Recording shows the desktop and none of the windows on it. The user is told
            // once, as for a picture; a recording that starts from a region has asked already, with its first picture
            MacOSScreenCapture.RequestAccess();

            if (taskSettings.GeneralSettings.ToastWindowAutoHide)
            {
                await NotificationWindow.CloseActiveWindowAsync();
            }

            Rectangle area = Rectangle.Empty;
            TaskMetadata metadata = new TaskMetadata();

            switch (startMethod)
            {
                case ScreenRecordStartMethod.Region:
                    var selection = await RegionCaptureTasks.GetRectangleRegionAsync(settings.RegionCaptureOptions);
                    if (selection != null)
                    {
                        area = selection.Value.Rectangle;
                        metadata.UpdateInfo(selection.Value.WindowInfo);
                    }
                    break;
                case ScreenRecordStartMethod.ActiveWindow:
                    area = CaptureHelpers.GetActiveWindowRectangle();
                    metadata.UpdateInfo(new WindowInfo(CaptureHelpers.GetActiveWindowHandle()));
                    break;
                case ScreenRecordStartMethod.CustomRegion:
                    area = settings.CaptureCustomRegion;
                    break;
                case ScreenRecordStartMethod.LastRegion:
                    area = ApplicationState.Settings.ScreenRecordRegion;
                    break;
            }

            // One display at a time can be recorded, so an area that lies over two is cut down to the one most of it is on
            MacOSDisplay display = area.IsValid() ? MacOSDesktop.FindDisplay(MacOSDesktop.GetDisplays(), area) : null;

            if (display == null)
            {
                return;
            }

            area = Rectangle.Intersect(area, display.Pixels);

            if (ffmpegOptions.IsEvenSizeRequired)
            {
                area = CaptureHelpers.EvenRectangleSize(area);
            }

            if (IsRecording || !area.IsValid())
            {
                return;
            }

            IsRecording = true;
            stopRequested = false;
            abortRequested = false;
            recorded = false;
            stopSignal.Reset();
            ApplicationState.Settings.ScreenRecordRegion = area;

            MacOSRegionFrame frame = new MacOSRegionFrame(area, Avalonia.Media.Colors.Goldenrod);
            frame.Show();

            MacOSScreenRecordBar bar = new MacOSScreenRecordBar(area);
            bar.StopRequested += StopRecording;
            bar.AbortRequested += AbortRecording;
            bar.Show();

            string path = null;
            IDisposable highlighter = null;

            try
            {
                if (settings.ScreenRecordMouseHighlighter)
                {
                    // Clicks are shown for as long as the recording runs
                    highlighter = await ShareX.Tools.MouseHighlighterManager.BeginRecordingAsync(taskSettings.ToolsSettingsReference.MouseHighlighterOptions);
                }

                path = await Task.Run(() => Record(taskSettings, metadata, area, fps, twoPass, bar, frame));
            }
            catch (Exception e)
            {
                DebugHelper.WriteException(e);
                MessageBox.Show(e.Message, "ShareX", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                highlighter?.Dispose();
                bar.CloseBar();
                frame.CloseFrame();
                screenRecorder?.Dispose();
                screenRecorder = null;
            }

            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                DebugHelper.WriteLine("Screen recording ended with no file.");
                IsRecording = false;
                return;
            }

            DebugHelper.WriteLine("Screen recording saved: " + path);

            TaskHelpers.ShowAfterCaptureWindow(taskSettings, result =>
            {
                if (result.Accepted)
                {
                    string customFileName = result.FileName;

                    if (!string.IsNullOrEmpty(customFileName) &&
                        !Path.GetFileNameWithoutExtension(path).Equals(customFileName, StringComparison.OrdinalIgnoreCase))
                    {
                        path = FileHelpers.RenameFile(path, customFileName + Path.GetExtension(path));
                    }

                    WorkerTask task = WorkerTask.CreateFileJobTask(path, metadata, taskSettings, customFileName);
                    TaskManager.Start(task);
                }

                IsRecording = false;
            }, null, path);
        }

        // Runs off the UI thread, and returns the file the recording is in, or null when there is none
        private static string Record(TaskSettings taskSettings, TaskMetadata metadata, Rectangle area, int fps, bool twoPass,
            MacOSScreenRecordBar bar, MacOSRegionFrame frame)
        {
            TaskSettingsCapture settings = taskSettings.CaptureSettings;
            FFmpegOptions ffmpegOptions = settings.FFmpegOptions;

            string extension = twoPass ? "mp4" : ffmpegOptions.Extension;
            string folder = TaskHelpers.GetScreenshotsFolder(taskSettings, metadata);
            string path = TaskHelpers.HandleExistsFile(Path.Combine(folder, TaskHelpers.GetFileName(taskSettings, extension, metadata)), taskSettings);

            if (string.IsNullOrEmpty(path))
            {
                return null;
            }

            int delay = settings.ScreenRecordStartDelayEnabled ? (int)(settings.ScreenRecordStartDelay * 1000) : 0;

            if (delay > 0)
            {
                bar.ShowCountdown(delay);
                stopSignal.Wait(delay);
            }

            if (stopRequested)
            {
                return null;
            }

            ScreenRecordingOptions options = new ScreenRecordingOptions()
            {
                IsRecording = true,
                IsLossless = twoPass,
                FFmpeg = ffmpegOptions,
                FPS = fps,
                Duration = settings.ScreenRecordFixedDuration ? settings.ScreenRecordDuration : 0,
                OutputPath = path,
                CaptureArea = area,
                DrawCursor = settings.ScreenRecordShowCursor
            };

            ScreenRecorder recorder = new ScreenRecorder(ScreenRecordOutput.FFmpeg, options, null, area);
            recorder.RecordingStarted += () =>
            {
                // The recorder says this for the second pass as well, which starts FFmpeg again
                if (recorded)
                {
                    return;
                }

                bar.ShowRecording();
                frame.SetColor(Avalonia.Media.Colors.Red);

                // Asked to stop while FFmpeg was still starting, when there was nothing yet to tell
                if (stopRequested)
                {
                    recorder.StopRecording();
                }
            };
            recorder.EncodingProgressChanged += bar.ShowEncoding;
            screenRecorder = recorder;

            if (!stopRequested)
            {
                // Returns when FFmpeg has ended
                recorder.StartRecording();
            }

            recorded = true;

            if (abortRequested || !File.Exists(path))
            {
                FileHelpers.DeleteFile(path);
                return null;
            }

            TaskHelpers.PlayNotificationSoundAsync(NotificationSound.ActionCompleted, taskSettings);

            if (twoPass)
            {
                frame.CloseFrame();
                bar.ShowEncoding(-1);
                path = Encode(recorder, path, metadata, taskSettings);
            }

            return path;
        }

        private static string Encode(ScreenRecorder recorder, string input, TaskMetadata metadata, TaskSettings taskSettings)
        {
            FFmpegOptions ffmpegOptions = taskSettings.CaptureSettings.FFmpegOptions;
            string folder = TaskHelpers.GetScreenshotsFolder(taskSettings, metadata);
            string output = Path.Combine(folder, TaskHelpers.GetFileName(taskSettings, ffmpegOptions.Extension, metadata));

            try
            {
                if (ffmpegOptions.VideoCodec == FFmpegVideoCodec.gif)
                {
                    recorder.FFmpegEncodeAsGIF(input, output);
                }
                else
                {
                    recorder.FFmpegEncodeVideo(input, output);
                }
            }
            finally
            {
                if (!input.Equals(output, StringComparison.OrdinalIgnoreCase) && File.Exists(input))
                {
                    File.Delete(input);
                }
            }

            return output;
        }
    }
}
