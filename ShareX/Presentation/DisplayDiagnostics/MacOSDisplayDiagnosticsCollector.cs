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

using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using ShareX.HelpersLib;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Point = System.Drawing.Point;

namespace ShareX;

/// <summary>
/// The display report on macOS: what macOS says of each display, what Avalonia makes of it, and what macOS lets ShareX
/// do. Like the Windows report it stays in English, for whoever reads a bug report. It names no other application and
/// no window title.
/// </summary>
[System.Runtime.Versioning.SupportedOSPlatform("macos")]
internal static class MacOSDisplayDiagnosticsCollector
{
    private const int LabelWidth = 30;

    public static DisplayDiagnosticsResult Collect(Window owner)
    {
        StringBuilder report = new();
        List<string> findings = [];
        List<DisplayDiagnosticsMonitor> monitors = [];
        MacOSDisplay[] displays = MacOSDesktop.GetDisplays();
        Point cursor = MacOSDesktop.GetCursorPosition();

        report.AppendLine("ShareX display diagnostics");
        report.AppendLine(new string('=', 26));
        Line(report, "Generated", DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture));
        report.AppendLine();
        int findingsInsertIndex = report.Length;

        report.AppendLine("ShareX");
        Line(report, "Version", ApplicationInfo.VersionText);
        Line(report, "Build", ApplicationInfo.Build.ToString());
        Line(report, ".NET", RuntimeInformation.FrameworkDescription);
        Line(report, "Avalonia", typeof(Window).Assembly.GetName().Version?.ToString() ?? "Unknown");
        Line(report, "Process architecture", RuntimeInformation.ProcessArchitecture.ToString());
        Line(report, "Language", CultureInfo.CurrentUICulture.Name);
        report.AppendLine();

        AppendSystem(report, findings);

        Rectangle desktop = Rectangle.Empty;
        foreach (MacOSDisplay display in displays)
        {
            desktop = desktop.IsEmpty ? display.Pixels : Rectangle.Union(desktop, display.Pixels);
        }

        report.AppendLine("Desktop");
        Line(report, "Displays", displays.Length.ToString(CultureInfo.InvariantCulture));
        Line(report, "All of them, in pixels", Format(desktop));
        Line(report, "Avalonia screens", owner.Screens.ScreenCount.ToString(CultureInfo.InvariantCulture));
        report.AppendLine();

        if (displays.Length != owner.Screens.ScreenCount)
        {
            findings.Add($"macOS lists {displays.Length} displays and Avalonia {owner.Screens.ScreenCount} screens.");
        }

        for (int i = 0; i < displays.Length; i++)
        {
            MacOSDisplay display = displays[i];
            int number = i + 1;
            int percent = (int)Math.Round(display.Scale * 100);
            Rectangle workingArea = display.Pixels;

            // macOS works in points and a capture is in pixels. A display of two pixels to a point has a scale of 2
            report.AppendLine($"Display {number}{(display.Main ? " (main)" : "")}");
            Line(report, "ID", display.ID.ToString(CultureInfo.InvariantCulture));
            Line(report, "In points", Format(display.Points));
            Line(report, "In pixels", Format(display.Pixels));
            Line(report, "Scale", $"{display.Scale.ToString("0.###", CultureInfo.InvariantCulture)} ({percent}%)");
            Line(report, "FFmpeg records it as", $"Capture screen {display.Index}");

            Screen? screen = owner.Screens.ScreenFromPixel(new PixelPoint(display.Pixels.X + (display.Pixels.Width / 2),
                display.Pixels.Y + (display.Pixels.Height / 2)));

            if (screen == null)
            {
                findings.Add($"Display {number} has no Avalonia screen.");
            }
            else
            {
                PixelRect pixelBounds = screen.GetPixelBounds();
                PixelRect pixelWorkingArea = screen.GetPixelWorkingArea();
                workingArea = new Rectangle(pixelWorkingArea.X, pixelWorkingArea.Y, pixelWorkingArea.Width, pixelWorkingArea.Height);

                Line(report, "Avalonia name", screen.DisplayName ?? "Unknown");
                Line(report, "Avalonia bounds", Format(screen.Bounds));
                Line(report, "Avalonia working area", Format(screen.WorkingArea));
                Line(report, "Avalonia scaling", screen.Scaling.ToString("0.###", CultureInfo.InvariantCulture));
                Line(report, "Bounds in pixels", Format(pixelBounds));
                Line(report, "Working area in pixels", Format(pixelWorkingArea));

                if (pixelBounds.X != display.Pixels.X || pixelBounds.Y != display.Pixels.Y ||
                    pixelBounds.Width != display.Pixels.Width || pixelBounds.Height != display.Pixels.Height)
                {
                    findings.Add($"Display {number}: ShareX takes it to be at {Format(pixelBounds)} and macOS has it at {Format(display.Pixels)}. " +
                        "Region capture and window placement will be off on it.");
                }

                if (Math.Abs(screen.Scaling - display.Scale) > 0.01)
                {
                    findings.Add($"Display {number}: Avalonia's scaling is {screen.Scaling.ToString("0.###", CultureInfo.InvariantCulture)} " +
                        $"and macOS gives {display.Scale.ToString("0.###", CultureInfo.InvariantCulture)} pixels to a point.");
                }
            }

            report.AppendLine();

            monitors.Add(new DisplayDiagnosticsMonitor
            {
                Number = number,
                DeviceName = display.ID.ToString(CultureInfo.InvariantCulture),
                Name = screen?.DisplayName ?? $"Display {number}",
                Primary = display.Main,
                Bounds = display.Pixels,
                WorkingArea = workingArea,
                ScalePercent = percent
            });
        }

        report.AppendLine("Mouse");
        int under = Array.FindIndex(displays, display => display.Pixels.Contains(cursor));
        Line(report, "In pixels", $"X={cursor.X} Y={cursor.Y}");
        Line(report, "On display", under >= 0 ? (under + 1).ToString(CultureInfo.InvariantCulture) : "None");
        report.AppendLine();

        report.AppendLine("This window");
        PixelPoint corner = ScreenPixels.ToPixel(owner.Position);
        Line(report, "Position, as macOS places it", $"X={owner.Position.X} Y={owner.Position.Y}");
        Line(report, "Position in pixels", $"X={corner.X} Y={corner.Y}");
        Line(report, "Size in points", $"W={owner.Bounds.Width.ToString("0.#", CultureInfo.InvariantCulture)} H={owner.Bounds.Height.ToString("0.#", CultureInfo.InvariantCulture)}");
        Line(report, "Render scaling", owner.RenderScaling.ToString("0.###", CultureInfo.InvariantCulture));
        report.AppendLine();

        report.AppendLine("Other applications");
        Line(report, "Windows on screen", MacOSDesktop.GetWindows().Length.ToString(CultureInfo.InvariantCulture));
        report.AppendLine();

        StringBuilder findingsText = new();
        findingsText.AppendLine("Findings");

        if (findings.Count == 0)
        {
            findingsText.AppendLine("  - Nothing unusual detected.");
        }
        else
        {
            foreach (string finding in findings)
            {
                findingsText.Append("  - ").AppendLine(finding);
            }
        }

        findingsText.AppendLine();
        report.Insert(findingsInsertIndex, findingsText.ToString());

        return new DisplayDiagnosticsResult
        {
            Monitors = monitors,
            Findings = findings,
            CursorPosition = cursor,
            Text = report.ToString().TrimEnd() + Environment.NewLine
        };
    }

    private static void AppendSystem(StringBuilder report, List<string> findings)
    {
        bool screenRecording = MacOSScreenCapture.HasAccess();
        bool accessibility = MacOSInput.CanSend(false);
        string ffmpeg = ApplicationState.DefaultTaskSettings?.CaptureSettings?.FFmpegOptions?.FFmpegPath ?? string.Empty;
        bool hasFFmpeg = !string.IsNullOrEmpty(ffmpeg) && File.Exists(ffmpeg);

        report.AppendLine("macOS");
        Line(report, "Version", Environment.OSVersion.Version.ToString());
        Line(report, "Description", RuntimeInformation.OSDescription);
        Line(report, "Screen Recording allowed", screenRecording ? "Yes" : "No");
        Line(report, "Accessibility allowed", accessibility ? "Yes" : "No");
        Line(report, "FFmpeg", hasFFmpeg ? ffmpeg : "Not found");
        report.AppendLine();

        if (!screenRecording)
        {
            findings.Add("Screen Recording is not allowed for ShareX, so a capture shows the desktop without other applications' windows. " +
                "Allow it under System Settings, Privacy & Security, Screen & System Audio Recording, then quit ShareX and start it again.");
        }

        if (!accessibility)
        {
            findings.Add("Accessibility is not allowed for ShareX, so a scrolling capture cannot scroll another application. " +
                "It is asked for when a scrolling capture is started.");
        }

        if (!hasFFmpeg)
        {
            findings.Add("FFmpeg was not found, and screen recording needs it. Install it with Homebrew (brew install ffmpeg), or put the ffmpeg program beside ShareX.");
        }
    }

    private static void Line(StringBuilder report, string label, string value)
    {
        report.Append("  ").Append((label + ":").PadRight(LabelWidth)).AppendLine(value);
    }

    private static string Format(Rectangle rectangle) =>
        $"X={rectangle.X} Y={rectangle.Y} W={rectangle.Width} H={rectangle.Height}";

    private static string Format(PixelRect rectangle) =>
        $"X={rectangle.X} Y={rectangle.Y} W={rectangle.Width} H={rectangle.Height}";

    private static string Format(RectangleF rectangle) => string.Format(CultureInfo.InvariantCulture,
        "X={0:0.##} Y={1:0.##} W={2:0.##} H={3:0.##}", rectangle.X, rectangle.Y, rectangle.Width, rectangle.Height);
}
