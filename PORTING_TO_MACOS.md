# Porting ShareX to macOS (platform-agnostic ShareX)

Goal: the `my-sharex` branch builds and runs on macOS (Apple Silicon first, Intel second) from the same
source tree that still builds and runs on Windows. Not a rewrite: finish the move upstream has already
started (ShareX 22 is mostly Avalonia) and put every Windows-only call behind an interface with a
Windows and a macOS implementation.

## Status (2026-12-16)

The Mac build exists, takes screenshots, records the screen and opens nearly every tool. Everything in the first
table was checked on GitHub's Macs, an Apple silicon one (macOS 26) and an Intel one (macOS 15), by a script that starts
the app, presses keys, drags the mouse, clicks buttons and reads what came out. **Nobody has run it on a Mac with a
person in front of it yet.**

### Build and run it on a Mac

```
git pull                                  # branch my-sharex
dotnet build ShareX.Mac.slnf -c Debug     # needs the .NET 11 SDK
ShareX/bin/Debug/osx-arm64/ShareX         # osx-x64 on an Intel Mac
brew install ffmpeg                       # for GIFs, sound and pausing a recording
```

Without FFmpeg a recording is still made, by macOS's own `screencapture` tool, as a `.mov` file that cannot be
paused. A GIF needs FFmpeg.

`bash .github/scripts/macos-app.sh` makes `artifacts/macos/ShareX.app` instead: the app with its own .NET, an
icon and a signature for that Mac, and a zip of it. Every push to `my-sharex` builds the same thing on both
Macs (Actions, "Build ShareX (macOS)") and keeps the zip as the artifact `ShareX-app-macos-latest` (Apple
silicon) or `ShareX-app-macos-15-intel`. macOS refuses a downloaded copy the first time, because the
signature has no certificate behind it: allow it under Privacy & Security in System Settings, or run
`xattr -dr com.apple.quarantine ShareX.app`. A copy built on the Mac itself is not refused.

macOS ties what it has been told to allow an app, Screen Recording and Accessibility, to the app's signature.
With no certificate the signature is the build, so every new build has to be allowed again.
`bash .github/scripts/macos-signing-identity.sh`, run once on the Mac, makes a certificate there, and
`macos-app.sh` signs with it from then on. The first signing asks for the login password: choose Always
Allow. On the Apple silicon CI Mac two builds signed that way were one app to macOS.

From Windows, `dotnet build ShareX.Mac.slnf -c Debug -p:ShareXTargetOS=macos` compiles the Mac build. That
is how a change is checked before it is pushed; it proves nothing about how the app runs.

### Checked on the CI Macs

| What | Result |
| --- | --- |
| Start, welcome window, main window, menu bar icon | reached on both |
| The main window's title bar | macOS's own close, minimise and zoom buttons at the left, the theme and pin buttons at the right; the three buttons Windows gets are left out (Intel) |
| Full screen, active window, display under the mouse | written, and the same size as the system's own picture |
| Region capture | the overlay covers the menu bar and the Dock; a drag of 400 by 300 gives 401 by 301 |
| A Retina display beside an ordinary one | desktop 4480 by 1600, the Retina display 2560 by 1600, a 400 by 300 point drag on it 801 by 601, and a recording of it 800 by 600 |
| A pinned picture, the rulers and the toast on the Retina display | a picture of 801 by 601 pixels pins at its own size (425 by 325 points with its border) inside the display, both rulers open on that display and no wider, and the toast is 400 by 300 points at its bottom right, on both |
| The region capture toolbar on the Retina display | its buttons are 32 points there, as on the ordinary display; the pictures were looked at |
| The second display left of the main one | the same three results (its coordinates are negative there) |
| Hotkeys | all five registered, and pressing Control+Shift+3 took a picture |
| A second start (`ShareX -RectangleRegion`) | hands its command to the running app and ends |
| Pictures | saved under `~/Pictures/ShareX/<year>-<month>` |
| The clipboard after a capture | holds the picture, read back on both |
| Screen color picker | a click copies the color under the mouse, on both |
| Ruler and classic ruler | open over the whole screen and measure a drag; the pictures were looked at |
| Screen recording | a 400 by 300 drag gives a 400 by 300 video on both. FFmpeg 9.1 from Homebrew on Apple silicon, 6.1.1 on Intel |
| Recording as a GIF | 301 by 201, 150 frames, ten seconds, on both |
| Recording without FFmpeg | with FFmpeg's path set to one that is not there, `screencapture` recorded a 400 by 300 `.mov` and finished it when Stop was pressed, on both |
| Pause and Resume | paused after about six seconds, resumed, two parts joined into one video of about thirteen seconds with the pause left out, on both |
| Restart in a recording | Restart pressed on the bar about six seconds in: the video holds only what came after, 6.6 seconds, on both |
| Sound | the first sound input FFmpeg lists, recorded beside the screen: an H.264 video with AAC sound in two channels, on both |
| The bar and the frame of a recording | the bar sits under the area with the time, Pause, Restart, Stop and Abort, the frame around it; neither is in the recording |
| Scrolling capture | a 300 by 500 area of a long text in TextEdit came out 301 by 5109 on Apple silicon and 301 by 5097 on Intel |
| Mouse highlighter | a held click shows its ring on both, and switching it on leaves the keyboard with the app in front |
| The menu bar | the app menu reads About ShareX, Settings…, Services, Hide ShareX, Hide Others, Show All, Quit; About and Settings open, Quit ends the app and saves the settings |
| Show ShareX in the Dock, off | ShareX is not in the Dock |
| OCR | reads the text of a capture on Apple silicon. On Intel it says it is not available: ONNX Runtime has no Intel Mac build |
| The tools | OCR, Image editor, Pin to screen, History, Image history, Color picker, QR code, Hash checker, Clipboard viewer, Video converter, Image combiner and the Video trimmer each open. So do the photo editor, pixel editor, image beautifier, image effects, metadata, animated GIF trimmer, background remover, image comparer, icon converter, image splitter, image resizer, image converter, image watermark, image thumbnailer, video thumbnailer, auto capture, network monitor, actions toolbar, monitor test and image viewer, with no exception in the log, on both |
| Hotkey settings and Task settings | open from the main window, and every page of Task settings was clicked through with no exception in the log, on both |
| Display diagnostics (Debug menu) | opens, and Copy to clipboard gives its report: each display in points and in pixels, its scale, what Avalonia makes of it, the permissions and FFmpeg, on both |
| Encrypted settings | a value the uploader settings encrypt is written encrypted, its key file can be read by its owner only (`-rw-------` in a `drwx------` folder), and the next start reads the value back, on both |
| `ShareX -ExitShareX` | ends the running app, which saves its settings first, on both |
| Video trimmer | opens a recording, and its Play button plays it: the time runs and the log says the player started, on both |
| Open ShareX when you sign in to this Mac | ticking it in the settings writes the launch agent (ShareX with `-silent`), unticking it takes it away, on both |
| The packaged `ShareX.app` | builds, signs and starts on both |
| Uploads | a capture went to a custom uploader at a server on the Mac itself, which received the PNG, and its address was on the clipboard afterwards, on both |
| Printing | with Print among the tasks after a capture, the capture brings up macOS's print panel; Escape closes it and the log says the printing was cancelled, on both |

The Retina display is a virtual one the script makes for the test
([macos-virtual-display.m](.github/scripts/macos-virtual-display.m)). A real one may still differ.

Avalonia gives every screen a scaling of 1 on macOS, a Retina one too; Display diagnostics lists it as a finding.
A window's own `RenderScaling` is right. So code that needs to know how many pixels a point is on a screen asks
`ScreenPixels.GetPixelScaling` or `GetScalingAtPixel`, which ask macOS, and never reads `Screen.Scaling`. Until
it did, a pinned picture came up at twice its size on the Retina display, and the region capture toolbar, its
magnifier and its labels at half theirs.

### Written, and not checked anywhere

- The notice that Screen Recording is not allowed, and the request for Accessibility that a scrolling capture
  makes. The CI Macs have both permissions.
- ShareX actually starting at sign-in from its launch agent: no CI Mac signs in again.
- Restart from the settings (Restart now, after a change that needs one): ShareX ends and a shell started for
  the purpose opens it again.
- Clicks shown in a recording: the highlighter was checked by itself, not while recording.
- Signing with the certificate on a Mac with a person at it, where the keychain asks for the password.
- The menu bar icon's menu and the image editor on a Retina display. Their placement was moved from pixels to
  points by reasoning, not by looking. The editor opens on the main display in the check.
- The size of the custom mouse cursors (crosshair, hand) on a Retina display.
- A picture of the entire screen where a Retina display pushes another one outward. The places were checked by
  their numbers, over many layouts; no picture was taken.
- The video player window (Tools), printing to a real printer, the image editor's Print button, and Abort
  asking first when that setting is on.

### Switched off on macOS

Each of these says "… is not available on macOS yet" and does nothing: borderless window, active window
borderless and topmost, inspect window. Checking for updates is off, because an update is a Windows installer,
and so is Restart as administrator. The settings for what a click on the tray icon does are not shown: macOS
opens the menu bar icon's menu on a click and does not tell the app.

Settings that only Windows acts on are left off their pages. In Application settings: the Explorer menu, Send
To and browser extension options (Integration) and progress in the taskbar button. In Task settings: the
shadow offset, capturing the client area, hiding the taskbar and the desktop icons, HDR correction, detecting
the controls inside a window, and keeping region capture to the active monitor.

A recording covers one display: an area that lies over two is cut down to the display most of it is on. The
Mac's own sound is not an input macOS offers; it takes a loopback driver such as BlackHole, which then shows up
as a sound input in Task settings, Screen recorder, Screen recording options.

### Where the port went another way than the plan below

- **No `ShareX.Platform*` projects.** The Mac code sits in the projects that already exist. Moving upstream's
  files into new projects would make every rebase onto upstream a conflict. The seams are instead:
  - `Name.Windows.cs` and `Name.MacOS.cs`: [Directory.build.targets](Directory.build.targets) compiles one
    of the two. `obj/macos` keeps a Mac build and a Windows build of one checkout apart.
  - Mac classes that both builds compile and only the Mac calls, in
    [ShareX.HelpersLib/Native/MacOS](ShareX.HelpersLib/Native/MacOS).
  - `[SupportedOSPlatform("windows")]` on every class that is Windows only, and `OperatingSystem.IsWindows()`
    around each call to one. In the Mac build the analyzer's CA1416 is an error, so a Windows call that the
    Mac could reach stops the build. It started at 447 and is at 0.
- **`System.Drawing` was not removed.** Capture works in Skia. What is left of `System.Drawing` is behind
  the same Windows guards.
- **Capture runs `/usr/sbin/screencapture`**, not ScreenCaptureKit: there is no Swift library to build and
  sign. Displays, windows and the mouse come from CoreGraphics
  ([MacOSDesktop.cs](ShareX.HelpersLib/Native/MacOS/MacOSDesktop.cs)).
- **Recording runs FFmpeg's `avfoundation` input**
  ([MacOSScreenRecordManager.cs](ShareX/MacOSScreenRecordManager.cs)). FFmpeg records the whole display and
  cuts the area out with a filter written against the size of the frame, so it holds whether FFmpeg hands
  frames over in pixels or in points. FFmpeg is looked for beside ShareX, then where Homebrew and MacPorts
  put it. A pause ends FFmpeg and Resume starts it again into a file of its own; the files are joined at the
  end. Without FFmpeg, `screencapture -v` records instead
  ([MacOSScreenVideo.cs](ShareX.HelpersLib/Native/MacOS/MacOSScreenVideo.cs)).
- **The video player and trimmer play through AVFoundation**, an AVPlayer in a native view
  ([MacOSMediaPlayer.cs](ShareX.Tools/Controls/Media/MacOSMediaPlayer.cs)); the trimmer's thumbnails come from
  FFmpeg. On Windows both still use the Windows media player.
- **Printing goes through macOS's print panel** ([MacOSPrinting.cs](ShareX.HelpersLib/Native/MacOS/MacOSPrinting.cs)),
  the picture fitted to the page. "Print at once, without the macOS print panel" in the settings skips it.
- **The image editor has a File menu in the menu bar**
  ([MacOSFileMenu.cs](ShareX.ImageEditor/Presentation/Views/MacOSFileMenu.cs)): New, Open, Open recent, Close, Save,
  Save as, Upload, Pin and Print. Avalonia shows a window's menu only while that window is in front, so the other
  windows have the ShareX menu alone. The menu takes its shortcuts before the window sees the keys.
- **ShareX counts in pixels on macOS, as it does on Windows; macOS places windows in points.**
  [ScreenPixels.cs](ShareX.HelpersLib/Helpers/ScreenPixels.cs) is the one place that converts. A window
  belongs to one display on macOS, so region capture always opens on the display under the mouse.
  `MacOSDesktop.ArrangeDisplays` gives every display its place in pixels, with the main one at 0,0. A Retina
  display takes twice its points, so a display beyond it is moved outward to make room: no pixel is on two
  displays, and the gap that can leave between displays is black in a picture of the entire screen. A display
  that mirrors another is left out.
- **The mouse highlighter looks at the buttons instead of hooking them.** macOS tells a program of other
  programs' clicks only after the user allows it to watch all input. Looking two hundred times a second takes
  no permission. Its sizes are points on macOS, so a highlight is as large on a Retina display as elsewhere.
- **One ShareX runs for each user, not for each login session.** Every Terminal window is a session of its own on
  macOS, so a command such as `ShareX -ExitShareX` typed there found no ShareX running and started another one.
- **Scrolling capture turns the wheel under the mouse**, which takes the Accessibility permission. macOS
  drops the wheel turns of a program that is not allowed without a word, so ShareX asks first and says so.
- **Default hotkeys are Command+Shift+2 to 6**: 4 region, 3 the monitor the mouse is on, 2 active window,
  5 recording, 6 GIF. macOS keeps 3, 4 and 5 for itself until its own screenshot shortcuts are switched off in
  System Settings.
- **Secrets are not in the Keychain.** It asks for the login password after every rebuild of an app with no
  certificate. Passwords and tokens in the settings are encrypted with a key in
  `~/Library/Application Support/ShareX.Keys/settings.key`, which only the user can read. Settings are in
  `~/Library/Application Support/ShareX`.

### To check on your own Mac

1. The first capture asks for Screen Recording. Allow it in System Settings, quit ShareX and start it again.
   Until then a picture shows the desktop without other apps' windows, and ShareX should say so once.
2. Region capture on the built-in Retina display and on an external monitor: does the picture line up with
   what was dragged, at the notch and at the edges?
3. The hotkeys while another app is in front.
4. Copy a capture and paste it into another app.
5. Start at sign-in, the menu bar icon's menu, a toast's place on the screen.
6. Record a region (Control+Shift+5): is the video sharp, is the bar where you expect it, and do Pause,
   Restart and Stop do what they say? For sound, pick the microphone in Task settings, Screen recorder,
   Screen recording options.
7. A scrolling capture of a long page in Safari. macOS asks for Accessibility the first time.
8. Open a recording in the video trimmer (Tools) and in the video player, play it, trim it.
9. Print a capture (Print among the tasks after a capture, or the editor's Print button).
10. If anything sits in the wrong place: Debug, Display diagnostics, and copy what it says.

### Next

1. A recording over two displays. Region capture opens on one display at a time, so only an active window or a
   custom region that lies over two would need it: FFmpeg takes one display per input, so it means two inputs
   laid side by side.
2. `ShareX -OpenMainWindow` from a Terminal shows the window behind the app in front: macOS 15 lets an app
   come forward only when the one in front gives way.
3. The inspect window, which reads other apps' windows through Windows calls.
4. The setup bar Windows shows before a recording (sound, microphone, camera), which is built on the Windows
   recorder.

## Where the code stood before the port (measured 2026-12-15, branch `my-sharex`, ShareX 22.5.0)

The UI is already Avalonia (130+ `.axaml` files). What keeps it on Windows is underneath the UI:

| Project | Target | Windows ties |
| --- | --- | --- |
| ShareX (app) | `net11.0-windows10.0.22621.0` | 20 P/Invoke, `System.Drawing` in 20 files, registry (3), leftover `Forms/MainForm.cs` |
| ShareX.HelpersLib | `net11.0-windows` | **189 P/Invoke** (`Native/`), `System.Drawing` in 52 files, hotkeys, clipboard, tray, taskbar, print, shell links |
| ShareX.ScreenCaptureLib | `net11.0-windows` | 15 P/Invoke (BitBlt/window enumeration), `System.Drawing` in 13 files |
| ShareX.ScreenRecordingLib | `net11.0-windows10.0.22621.0` | Windows.Graphics.Capture, D3D11, Media Foundation, avifil32 |
| ShareX.Tools | `net11.0-windows` | 29 P/Invoke (mouse hook in MouseHighlighter, etc.) |
| ShareX.ImageEffectsLib | `net11.0-windows` | `System.Drawing` in 22 files |
| ShareX.UploadersLib | `net11.0-windows` | none found: only the TFM |
| ShareX.HistoryLib | `net11.0-windows` | 1 `System.Drawing` file |
| ShareX.PhotoEditor / PixelEditor | `net11.0-windows` | registry (6 / 10) |
| ShareX.ImageEditor, ShareX.Avalonia, ShareX.Icons, ShareX.OCR | `net11.0` | already cross-platform (OCR is PaddleOCR on ONNX, not Windows OCR) |
| ShareX.Steam, ShareX.Setup, ShareX.NativeMessagingHost | Windows | **out of scope**: exclude from the mac build |

P/Invoke by DLL: user32 153, gdi32 37, kernel32 21, avifil32 19, dwmapi 16, shell32 10, the rest a handful each.

Existing seams to build on: `HelpersLib/Input/IHotkeyHost.cs` (with `WindowsHotkeyHost.cs`),
`HelpersLib/Helpers/AvaloniaClipboard.cs` beside `WindowsClipboard.cs`, `ShareX.Avalonia/Integration/DesktopServices.cs`,
`ShareX/Presentation/MainWindow/TrayIconService.cs`. 29 files already branch on `OperatingSystem.Is*`.

## The approach

1. **One abstraction layer, two implementations.** A `ShareX.Platform` project (`net11.0`) holds the interfaces;
   `ShareX.Platform.Windows` (`net11.0-windows...`) and `ShareX.Platform.MacOS` (`net11.0-macos` or plain
   `net11.0` + ObjC interop) implement them. The app picks one at startup. No `#if` scattered through features.
2. **SkiaSharp replaces System.Drawing everywhere.** `System.Drawing.Common` is Windows-only since .NET 7.
   Avalonia already renders with Skia, so `Bitmap`/`Graphics`/`Image` become `SKBitmap`/`SKCanvas`/`SKImage`
   (or Avalonia `Bitmap` at UI edges). `Rectangle`/`Point`/`Size`/`Color` from `System.Drawing.Primitives`
   are fine cross-platform and can stay.
3. **Libraries go to plain `net11.0`** as soon as they have no Windows calls left. Only the platform
   project and the Windows-only extras keep a `-windows` TFM.
4. **Windows must not regress.** Every phase ends with the Windows build running as it does today.
   Use the `sharex-update` skill's build to check.

## Platform services to define

| Interface | Windows (today) | macOS |
| --- | --- | --- |
| `IScreenCapture` (full screen, monitor, region, window) | BitBlt / DWM | ScreenCaptureKit (`SCScreenshotManager`, macOS 14+); `CGWindowListCreateImage` fallback |
| `IWindowEnumerator` (window list, bounds, titles, active window) | `EnumWindows`, `GetWindowRect`, DWM frame bounds | `CGWindowListCopyWindowInfo` |
| `IHotkeyHost` (exists) | `RegisterHotKey` | Carbon `RegisterEventHotKey` (still works, no permission) or `CGEventTap` (needs Accessibility) |
| `IGlobalMouseHook` (mouse highlighter, auto-capture) | `SetWindowsHookEx` | `CGEventTap` / `NSEvent.addGlobalMonitorForEvents` |
| `IClipboard` (image, files, text) | Win32 clipboard | Avalonia clipboard + `NSPasteboard` for images/file URLs |
| `ITrayIcon` | `WindowsTrayIcon` | Avalonia `TrayIcon` (maps to `NSStatusItem`) |
| `IScreenRecorder` | Graphics Capture + Media Foundation, or FFmpeg `gdigrab`/`ddagrab` | FFmpeg `avfoundation` input first; ScreenCaptureKit + AVAssetWriter later |
| `IDisplayInfo` (monitors, DPI, scaling) | `DisplayConfigHelper`, shcore | Avalonia `Screens` + `NSScreen.backingScaleFactor` |
| `IShellIntegration` (open folder, reveal file, startup, shortcuts, file associations) | shell32, `WshShell`, registry | `open -R`, `SMAppService` login item, `Info.plist` document types |
| `ISettingsStore` replacing registry reads | registry | files under `~/Library/Application Support/ShareX` |
| `IPrintService` | `WindowsPrintInterop` | skip at first (hide the menu item) |
| `ITaskbarProgress` | `TaskbarManager` | dock badge / no-op |

## Phases

Each phase is one or more commits on `my-sharex`, Windows build green at the end of each.

### Phase 0 — Build skeleton on the Mac
- Add `Platforms` `osx-arm64` / `osx-x64` to `Directory.build.props` beside `x64`/`ARM64`, with
  `RuntimeIdentifier` set per platform. Keep the Windows `PropertyGroup`s untouched.
- A `ShareX.Mac.slnf` (solution filter) listing only the projects that should build on macOS; drop
  Steam, Setup, NativeMessagingHost.
- Make the app run on the Mac with everything Windows stubbed out (`PlatformNotSupported` stubs or
  no-ops): main window, settings, history, image editor, uploaders. This proves the Avalonia shell and
  gives a target to fill in.
- Done when: `dotnet build ShareX.Mac.slnf -c Debug` succeeds on macOS and the main window opens.

### Phase 1 — System.Drawing out
- Library order (fewest dependents first): HistoryLib → ImageEffectsLib → UploadersLib (TFM only) →
  ScreenCaptureLib → HelpersLib → Tools → app.
- Keep conversions at one edge (an `ImageHelpers` Skia set) rather than per call site.
- Image effects: watch the per-pixel code (`UnsafeBitmap` style), which becomes `SKBitmap.GetPixels()` spans.
- Done when: no `using System.Drawing;` outside `System.Drawing.Primitives` types, and those libraries target `net11.0`.

### Phase 2 — Platform layer and the P/Invoke move
- Create `ShareX.Platform` / `.Windows` / `.MacOS`. Move `HelpersLib/Native/*` into `ShareX.Platform.Windows`
  unchanged first (a pure move), then route callers through the interfaces above.
- Registry reads become `ISettingsStore` (PhotoEditor and PixelEditor are the biggest users).
- Done when: HelpersLib, Tools and ScreenCaptureLib build as `net11.0` with no `DllImport`.

### Phase 3 — macOS capture (the core of the app)
- Region / window / full-screen capture through ScreenCaptureKit. Interop options, best first:
  a small Swift dynamic library with a C ABI that the .NET side calls through `LibraryImport`; or
  `net11.0-macos` bindings; or raw `objc_msgSend` interop.
- Region selector overlay: Avalonia borderless topmost window per `NSScreen`, at the right backing scale.
  Check multi-monitor with different scale factors and the menu bar / notch area.
- Permission: Screen Recording (TCC). Detect it with `CGPreflightScreenCaptureAccess`, request with
  `CGRequestScreenCaptureAccess`, and show a dialog pointing to System Settings when denied.
- Done when: capture region → image editor → save → copy to clipboard works on the Mac.

### Phase 4 — Hotkeys, tray, clipboard, after-capture tasks
- Carbon hotkeys (no Accessibility needed). Map ShareX's key model (`InputKey`) to Carbon key codes;
  Ctrl ↔ Cmd mapping decided once in the mapper, with Print Screen defaults replaced by Cmd+Shift+number
  style defaults that do not clash with macOS's own (Cmd+Shift+3/4/5).
- Menu-bar icon via Avalonia `TrayIcon`; macOS app should be an accessory app (`LSUIElement`) with an
  optional Dock icon.
- Clipboard image + file URL through `NSPasteboard`.
- Done when: a hotkey captures and uploads with the menu-bar icon only.

### Phase 5 — Screen recording
- First pass: FFmpeg with `-f avfoundation` (screen index from `ffmpeg -f avfoundation -list_devices true -i ""`),
  region by crop filter. `FFmpegCLIManager` already drives FFmpeg; add the mac device and a mac FFmpeg download.
- GIF output works through the same FFmpeg path.
- Later: ScreenCaptureKit stream + AVAssetWriter for cursor/audio quality.
- Audio capture needs a loopback device on macOS (or ScreenCaptureKit's audio on 13+).

### Phase 6 — Packaging
- `.app` bundle: `Info.plist` (`CFBundleIdentifier`, `LSUIElement`, `NSScreenCaptureUsageDescription`,
  `NSAppleEventsUsageDescription` if needed), icon `.icns`, `dotnet publish -r osx-arm64 --self-contained`.
- Ad-hoc codesign for personal use (`codesign --force --deep -s -`); TCC remembers the permission by
  signature, so an unsigned rebuild re-asks for Screen Recording every time. A stable self-signed
  certificate avoids that.
- Settings / history / screenshots under `~/Library/Application Support/ShareX` and `~/Pictures/ShareX`.
- Optional: universal binary (`lipo`), DMG.

### Phase 7 — Keep it mergeable with upstream
- The `sharex-update` skill rebases `my-sharex` onto upstream `develop`. Keep the port in as few, as
  mechanical commits as possible, and keep feature code free of platform branches, so rebases stay cheap.
- If upstream accepts any of this (they have said Linux/macOS is a long-term goal), Phase 1 and 2 are the
  pieces worth offering as PRs.

## Out of scope for the first Mac build
Steam build, the Windows installer, Microsoft Store config, the browser native-messaging host,
printing, Windows shell context menu ("Upload with ShareX"), and DirectX-specific capture options.
Hide their settings on macOS rather than leaving dead switches.

## Testing
- Windows: build with the `sharex-update` skill's steps and run the usual capture → editor → upload path.
- macOS: needs a real Mac (the capture APIs and TCC cannot be checked from Windows). Check: Retina and a
  non-Retina external monitor together, Screen Recording permission denied then granted, hotkeys while
  another app is focused, upload to a custom uploader, history survives a restart.
- Add a headless test project for the Skia image code (effects, resize, encode) that runs on both OSes.

## Risks and open decisions
- **Interop choice for macOS APIs** (Swift shim vs `net11.0-macos` bindings vs raw ObjC). Swift shim is
  the recommendation: smallest surface, easiest to debug, no workload install.
- **Hotkey defaults** on macOS clash with system shortcuts; decide the default set.
- **System.Drawing removal is the largest single job** (~480 `Bitmap` references) and touches code upstream
  changes often, so it is also the main rebase-conflict risk.
- ScreenCaptureKit needs macOS 14 for single screenshots; decide the minimum macOS version (14 recommended).

## Prompt to start a session
> Read `PORTING_TO_MACOS.md` in the ShareX repo and carry on from "Next" in its Status section, on the
> `my-sharex` branch. Keep the Windows build at no warnings, keep the Mac build compiling
> (`-p:ShareXTargetOS=macos`), commit each step, push to `origin my-sharex` and read what the two Macs in
> Actions made of it. Update the Status section with what was measured.
