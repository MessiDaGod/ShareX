# Porting ShareX to macOS (platform-agnostic ShareX)

Goal: the `my-sharex` branch builds and runs on macOS (Apple Silicon first, Intel second) from the same
source tree that still builds and runs on Windows. Not a rewrite: finish the move upstream has already
started (ShareX 22 is mostly Avalonia) and put every Windows-only call behind an interface with a
Windows and a macOS implementation.

## Status (2026-12-15)

The Mac build exists, takes screenshots and records the screen. Everything in the first table was checked on
GitHub's Macs, an Apple silicon one and an Intel one, both macOS 15, by a script that starts the app, presses
keys, drags the mouse and reads what came out. **Nobody has run it on a Mac with a person in front of it yet.**

### Build and run it on a Mac

```
git pull                                  # branch my-sharex
dotnet build ShareX.Mac.slnf -c Debug     # needs the .NET 11 SDK
ShareX/bin/Debug/osx-arm64/ShareX         # osx-x64 on an Intel Mac
brew install ffmpeg                       # for screen recording only
```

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
| Full screen, active window, display under the mouse | written, and the same size as the system's own picture |
| Region capture | the overlay covers the menu bar and the Dock; a drag of 400 by 300 gives 401 by 301 |
| A Retina display beside an ordinary one | desktop 4480 by 1600, the Retina display 2560 by 1600, a 400 by 300 point drag on it 801 by 601 |
| The second display left of the main one | the same three results (its coordinates are negative there) |
| Hotkeys | all five registered, and pressing Control+Shift+3 took a picture |
| A second start (`ShareX -RectangleRegion`) | hands its command to the running app and ends |
| Pictures | saved under `~/Pictures/ShareX/<year>-<month>` |
| The clipboard after a capture | holds the picture, read back on both |
| Screen color picker | a click copies the color under the mouse, on both |
| Ruler and classic ruler | open over the whole screen and measure a drag; the pictures were looked at |
| Screen recording | a 400 by 300 drag gives a 400 by 300 video of ten seconds on both, and 800 by 600 on the Retina display. FFmpeg 9.1 from Homebrew on Apple silicon, 6.1.1 on Intel |
| Recording as a GIF | written on Apple silicon. On Intel it came out empty; the cause is mended and not run again yet |
| The bar and the frame of a recording | the bar sits under the area with the time, Stop and Abort, the frame around it; neither is in the recording |
| Scrolling capture | a 300 by 500 area of a long text in TextEdit came out 301 by 5330 on Apple silicon. On Intel the failed GIF's error window was in the way |
| Mouse highlighter | a held click shows its ring on both, and switching it on leaves the keyboard with the app in front |
| The packaged `ShareX.app` | builds, signs and starts on both |

The Retina display is a virtual one the script makes for the test
([macos-virtual-display.m](.github/scripts/macos-virtual-display.m)). A real one may still differ.

### Written, and not checked anywhere

- The notice that Screen Recording is not allowed, and the request for Accessibility that a scrolling capture
  makes. The CI Macs have both permissions.
- Start at sign-in (a launch agent in `~/Library/LaunchAgents`).
- Encrypted settings values. The encryption itself was tested on Windows; the file permissions were not.
- Display diagnostics (Debug menu). It compiles and has never been opened on a Mac.
- Clicks shown in a recording: the highlighter was checked by itself, not while recording.
- Signing with the certificate on a Mac with a person at it, where the keychain asks for the password.
- Toasts, the tray menu, pinned pictures and the editor on a Retina display. Their placement was moved from
  pixels to points by reasoning, not by looking.
- Uploads, history, OCR and the image editor beyond opening. The check now opens each and keeps a picture of
  it; those pictures have not been looked at yet.

### Switched off on macOS

Each of these says "… is not available on macOS yet" and does nothing: video player, video trimmer (both
are built on the Windows media player), borderless window, active window borderless and topmost, inspect
window, printing. Checking for updates is off, because an update is a Windows installer.

A recording on macOS has no sound, cannot be paused, has no options bar before it starts, and covers one
display: an area that lies over two is cut down to the display most of it is on.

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
  put it.
- **ShareX counts in pixels on macOS, as it does on Windows; macOS places windows in points.**
  [ScreenPixels.cs](ShareX.HelpersLib/Helpers/ScreenPixels.cs) is the one place that converts. A window
  belongs to one display on macOS, so region capture always opens on the display under the mouse.
- **The mouse highlighter looks at the buttons instead of hooking them.** macOS tells a program of other
  programs' clicks only after the user allows it to watch all input. Looking two hundred times a second takes
  no permission. Its sizes are points on macOS, so a highlight is as large on a Retina display as elsewhere.
- **Scrolling capture turns the wheel under the mouse**, which takes the Accessibility permission. macOS
  drops the wheel turns of a program that is not allowed without a word, so ShareX asks first and says so.
- **Default hotkeys are Control+Shift+2 to 6**: 4 region, 3 full screen, 2 active window, 5 recording, 6 GIF.
  macOS keeps Command+Shift+3, 4 and 5 for itself.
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
6. Record a region (Control+Shift+5, after `brew install ffmpeg`): is the video sharp, is the bar where you
   expect it, and does Stop end it?
7. A scrolling capture of a long page in Safari. macOS asks for Accessibility the first time.
8. If anything sits in the wrong place: Debug, Display diagnostics, and copy what it says.

### Next

1. Sound in a recording. A microphone comes through `avfoundation`; the Mac's own sound needs a loopback
   driver such as BlackHole.
2. The video player and the video trimmer, which are built on the Windows media player.
3. An accessory app with no Dock icon (`LSUIElement`), as an option.
4. Pause in a recording, and the options bar before one.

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
