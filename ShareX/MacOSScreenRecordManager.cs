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
using System.Collections.Generic;
using System.Diagnostics;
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
    /// Screen recording on macOS. FFmpeg records the display the area is on and cuts the area out of it. A pause ends
    /// FFmpeg, Resume starts it again into a file of its own, and the files are joined when the recording ends, as on
    /// Windows. Restart throws the parts away and starts again. Without FFmpeg a video is recorded with the system's own
    /// screencapture tool into a QuickTime movie, which cannot be paused; a GIF needs FFmpeg. What ScreenRecordManager
    /// does on Windows and this does not yet: the options bar before a recording.
    /// </summary>
    [System.Runtime.Versioning.SupportedOSPlatform("macos")]
    public static class MacOSScreenRecordManager
    {
        public static bool IsRecording { get; private set; }

        private static readonly ManualResetEventSlim stopSignal = new ManualResetEventSlim(false);
        private static ScreenRecorder screenRecorder;

        // Stops what is recording the current part: FFmpeg, or the system's screencapture tool
        private static Action stopCapture;

        // False when the recording is made without FFmpeg, whose single movie cannot be paused
        private static volatile bool pauseAvailable;
        private static volatile bool stopRequested;
        private static volatile bool abortRequested;
        private static volatile bool pauseRequested;
        private static volatile bool restartRequested;

        // FFmpeg is recording a part of the recording; and the recording is paused between two parts
        private static volatile bool capturing;
        private static volatile bool paused;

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
                stopCapture?.Invoke();
            }
        }

        /// <summary>
        /// Pauses a recording that is running and resumes one that is paused. Before FFmpeg has started there is nothing
        /// to pause, and the second pass that makes a GIF cannot be paused.
        /// </summary>
        public static void PauseResumeRecording()
        {
            if (!IsRecording || recorded || stopRequested || !pauseAvailable)
            {
                return;
            }

            if (paused)
            {
                paused = false;
                stopSignal.Set();
            }
            else if (capturing && !pauseRequested)
            {
                pauseRequested = true;
                stopCapture?.Invoke();
            }
        }

        /// <summary>
        /// Throws away what has been recorded and starts again, as Windows' Restart does. Before FFmpeg has started there
        /// is nothing to throw away, and the second pass cannot be restarted.
        /// </summary>
        public static void RestartRecording()
        {
            if (!IsRecording || recorded || stopRequested || restartRequested)
            {
                return;
            }

            if (paused)
            {
                restartRequested = true;
                paused = false;
                stopSignal.Set();
            }
            else if (capturing)
            {
                restartRequested = true;
                stopCapture?.Invoke();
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

            // Without FFmpeg a video is recorded with the system's own tool, which has nothing to set; a GIF needs FFmpeg
            bool useFFmpeg = ffmpegOptions.IsAnimatedImage || File.Exists(ffmpegOptions.FFmpegPath) || !MacOSScreenVideo.IsAvailable;

            // An animated picture is made from a recording that lost nothing, in a second pass
            bool twoPass = useFFmpeg && (settings.ScreenRecordTwoPassEncoding || ffmpegOptions.IsAnimatedImage);
            int fps = ffmpegOptions.VideoCodec == FFmpegVideoCodec.gif ? settings.GIFFPS : settings.ScreenRecordFPS;

            if (useFFmpeg)
            {
                DebugHelper.WriteLine("Starting screen recording. Video encoder: \"{0}\", FPS: {1}", ffmpegOptions.VideoCodec.GetDescription(), fps);

                if (!TaskHelpers.CheckFFmpeg(taskSettings))
                {
                    return;
                }
            }
            else
            {
                DebugHelper.WriteLine("Starting screen recording. FFmpeg was not found, so the system's screencapture tool records it.");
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
            pauseRequested = false;
            restartRequested = false;
            capturing = false;
            paused = false;
            recorded = false;
            pauseAvailable = useFFmpeg;
            stopSignal.Reset();
            ApplicationState.Settings.ScreenRecordRegion = area;

            MacOSRegionFrame frame = new MacOSRegionFrame(area, Avalonia.Media.Colors.Goldenrod);
            frame.Show();

            MacOSScreenRecordBar bar = new MacOSScreenRecordBar(area);
            bar.PauseAvailable = useFFmpeg;
            bar.PauseRequested += PauseResumeRecording;
            bar.RestartRequested += RestartRecording;
            bar.AskConfirmationOnAbort = settings.ScreenRecordAskConfirmationOnAbort;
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

                path = await Task.Run(() => Record(taskSettings, metadata, area, display, useFFmpeg, fps, twoPass, bar, frame));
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
        private static string Record(TaskSettings taskSettings, TaskMetadata metadata, Rectangle area, MacOSDisplay display, bool useFFmpeg,
            int fps, bool twoPass, MacOSScreenRecordBar bar, MacOSRegionFrame frame)
        {
            TaskSettingsCapture settings = taskSettings.CaptureSettings;
            FFmpegOptions ffmpegOptions = settings.FFmpegOptions;

            string extension = !useFFmpeg ? "mov" : twoPass ? "mp4" : ffmpegOptions.Extension;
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

            float duration = settings.ScreenRecordFixedDuration ? settings.ScreenRecordDuration : 0;
            Stopwatch recordedTime = new Stopwatch();
            List<string> parts = new List<string>();
            List<ScreenRecorder> recorders = new List<ScreenRecorder>();
            ScreenRecorder recorder = null;

            try
            {
                while (!stopRequested)
                {
                    // Each part goes into a file of its own: the first into the recording's own file, the next beside it
                    string partPath = parts.Count == 0 ? path : FileHelpers.AppendTextToFileName(path, "-part" + (parts.Count + 1));
                    FileHelpers.DeleteFile(partPath);

                    // A fixed length is the length of the whole recording, pauses left out
                    float partDuration = duration > 0 ? Math.Max(0.1f, duration - (float)recordedTime.Elapsed.TotalSeconds) : 0;

                    if (!useFFmpeg)
                    {
                        MacOSScreenVideo video = new MacOSScreenVideo();
                        video.RecordingStarted += () =>
                        {
                            capturing = true;
                            recordedTime.Start();
                            bar.ShowRecording();
                            frame.SetColor(Avalonia.Media.Colors.Red);

                            if (stopRequested || restartRequested)
                            {
                                video.Stop();
                            }
                        };
                        stopCapture = video.Stop;

                        // Returns when the tool has ended
                        video.Record(partPath, display, area, settings.ScreenRecordShowCursor, ffmpegOptions.IsAudioSourceSelected, partDuration);
                    }
                    else
                    {
                        ScreenRecordingOptions options = new ScreenRecordingOptions()
                        {
                            IsRecording = true,
                            IsLossless = twoPass,
                            FFmpeg = ffmpegOptions,
                            FPS = fps,
                            Duration = partDuration,
                            OutputPath = partPath,
                            CaptureArea = area,
                            DrawCursor = settings.ScreenRecordShowCursor
                        };

                        ScreenRecorder part = new ScreenRecorder(ScreenRecordOutput.FFmpeg, options, null, area);
                        part.RecordingStarted += () =>
                        {
                            // The recorder says this for the second pass as well, which starts FFmpeg again
                            if (recorded)
                            {
                                return;
                            }

                            capturing = true;
                            recordedTime.Start();
                            bar.ShowRecording();
                            frame.SetColor(Avalonia.Media.Colors.Red);

                            // Asked to stop, pause or restart while FFmpeg was still starting, when there was nothing yet to tell
                            if (stopRequested || pauseRequested || restartRequested)
                            {
                                part.StopRecording();
                            }
                        };
                        part.EncodingProgressChanged += bar.ShowEncoding;
                        recorders.Add(part);
                        recorder = part;
                        screenRecorder = part;
                        stopCapture = part.StopRecording;

                        // Returns when FFmpeg has ended
                        part.StartRecording();
                    }

                    capturing = false;
                    recordedTime.Stop();

                    if (File.Exists(partPath) && new FileInfo(partPath).Length > 0)
                    {
                        parts.Add(partPath);
                    }
                    else
                    {
                        FileHelpers.DeleteFile(partPath);
                    }

                    bool pause = pauseRequested;
                    pauseRequested = false;

                    if (!restartRequested)
                    {
                        // FFmpeg ended by itself: the fixed length was reached, or it failed
                        if (!pause || stopRequested || abortRequested || (duration > 0 && recordedTime.Elapsed.TotalSeconds >= duration - 0.1))
                        {
                            break;
                        }

                        stopSignal.Reset();
                        paused = true;
                        bar.ShowPaused();
                        frame.SetColor(Avalonia.Media.Colors.Goldenrod);
                        DebugHelper.WriteLine($"Screen recording paused after {recordedTime.Elapsed.TotalSeconds:0.0} seconds.");

                        while (paused && !stopRequested)
                        {
                            stopSignal.Wait(500);
                        }

                        paused = false;

                        // Restart, pressed while paused, goes on below
                        if (!restartRequested)
                        {
                            if (!stopRequested)
                            {
                                DebugHelper.WriteLine("Screen recording resumed.");
                            }

                            continue;
                        }
                    }

                    restartRequested = false;

                    if (stopRequested || abortRequested)
                    {
                        break;
                    }

                    // Everything recorded so far is thrown away, and the recording starts again as it first did
                    foreach (string recordedPart in parts)
                    {
                        FileHelpers.DeleteFile(recordedPart);
                    }

                    parts.Clear();
                    recordedTime.Reset();
                    bar.ShowRestarting();
                    frame.SetColor(Avalonia.Media.Colors.Goldenrod);
                    DebugHelper.WriteLine("Screen recording restarted.");

                    if (delay > 0)
                    {
                        stopSignal.Reset();
                        bar.ShowCountdown(delay);
                        stopSignal.Wait(delay);
                    }
                }
            }
            finally
            {
                recorded = true;
                capturing = false;
                paused = false;
                stopCapture = null;

                foreach (ScreenRecorder part in recorders)
                {
                    if (part != recorder)
                    {
                        part.Dispose();
                    }
                }
            }

            if (abortRequested || parts.Count == 0)
            {
                foreach (string part in parts)
                {
                    FileHelpers.DeleteFile(part);
                }

                FileHelpers.DeleteFile(path);
                return null;
            }

            if (parts.Count > 1 && !JoinParts(parts, path, ffmpegOptions))
            {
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

        // The parts of a paused recording joined into the first part's file, without encoding them again. False when that failed,
        // and then the parts are left where they are
        private static bool JoinParts(List<string> parts, string path, FFmpegOptions ffmpegOptions)
        {
            string joined = FileHelpers.AppendTextToFileName(path, "-joined");
            FileHelpers.DeleteFile(joined);

            using (FFmpegCLIManager ffmpeg = new FFmpegCLIManager(ffmpegOptions.FFmpegPath))
            {
                ffmpeg.ShowError = true;
                ffmpeg.ConcatenateVideos(parts.ToArray(), joined, true);
            }

            if (!File.Exists(joined))
            {
                DebugHelper.WriteLine($"Screen recording: the {parts.Count} parts could not be joined.");
                return false;
            }

            File.Move(joined, path, true);
            DebugHelper.WriteLine($"Screen recording: {parts.Count} parts joined.");
            return true;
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
