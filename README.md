# Fiynd Canvas

> *One application gets the stage; others wait at the edges, ready to take over.*

**Fiynd Canvas** is a Windows desktop window manager built with WPF, WinForms tray integration, and Win32/DWM APIs on **.NET 10** (`net10.0-windows`, `PerMonitorV2` DPI-aware). It keeps your active application front and center on the stage while tucking other open windows into slim, frosted-glass edge strips along the left and right sides of the screen—allowing instant switching by clicking or hovering, with smooth, zero-reflow horizontal slide animations.

---

## Table of Contents

- [How It Works](#how-it-works)
- [Features](#features)
- [Requirements](#requirements)
- [Building, Running & Publishing](#building-running--publishing)
- [Building the Installer](#building-the-installer)
- [Configuration & Settings Reference](#configuration--settings-reference)
- [Architecture & Project Structure](#architecture--project-structure)

---

## How It Works

1. **Stage & Edge-Strip Geometry (`LayoutEngine`)**
   - When only **one** eligible window is on a monitor, it receives the full monitor work area (minus `VerticalPaddingPx`).
   - When **two or more** windows are present, the active window occupies the center stage (`ActiveWidthPercent`, clamped `50%–95%`, default `90%`). The remaining width (`SecondaryVisibilityPercent`, clamped `5%–50%`, default `10%`, minimum `48 px` strip budget) is divided into exposed strips along the left and/or right edges, separated from the stage by `WindowGapPx`.
   - Inactive windows are kept at the **exact same width as the active stage** and positioned partially off-screen so that switching focus is a pure horizontal slide with zero layout reflow or flicker.
   - Edge-strip windows receive a Win32 region clip (`SetWindowRgn`) to their exposed strip bounds and atomic Z-order placement (`BeginDeferWindowPos` / `DeferWindowPos` / `EndDeferWindowPos`) so they never bleed behind or across neighboring monitors.

2. **Frosted Glass Strip Overlays (`StripOverlayManager`)**
   - Renders lightweight, non-activating (`WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW`) topmost glass overlays over each exposed edge strip, displaying the window's application icon (with a two-letter monogram fallback) and dark-themed tooltip.
   - Automatically hides during slide animations, when an unmanaged/system overlay takes focus, or when a fullscreen/borderless-fullscreen app is active on that monitor.

3. **DWM-Accurate Bounds (`WindowHelper`)**
   - Queries `DWMWA_EXTENDED_FRAME_BOUNDS` to compute exact visual insets (`GetDwmInsets`) and maps visual target rectangles back to raw Win32 coordinates (`VisualToRawRect`), eliminating invisible Windows 10/11 border gaps.

4. **Frame-Synced Animations (`TransitionAnimator`)**
   - Hooks WPF's `CompositionTarget.Rendering` to interpolate window positions on every display refresh frame using `CubicOut`, `QuintOut`, `EaseInOut`, or `Linear` easing (`0–1000 ms`, instant when `<= 16 ms`).
   - Applies target size only on the first/final frame, uses `SWP_NOSIZE | SWP_NOACTIVATE | SWP_ASYNCWINDOWPOS` on intermediate frames to prevent resize jitter, and automatically restores (`SW_RESTORE`) maximized windows before tiling.

5. **Hover Switching with Anti-Cascade Lock (`HoverSwitchController`)**
   - Polls cursor coordinates every `25 ms` on `DispatcherPriority.Input` and checks foreground fullscreen state every ~250 ms.
   - When the cursor rests inside an inactive window's exposed edge strip for at least `HoverDelayMs` (minimum `100 ms`, default `200 ms`), Fiynd Canvas activates that window.
   - After a hover switch, an **anti-cascade lock** requires the cursor to enter the active center stage before another hover switch can arm.

6. **Smart Window Eligibility & Automatic Rescanning (`WindowHelper` & `OpenCanvasManager`)**
   - Recognizes both standard-chrome windows (`WS_THICKFRAME` / `WS_CAPTION`) and modern custom-chrome/borderless app windows (`WS_MAXIMIZEBOX`, `WS_MINIMIZEBOX`, `WS_SYSMENU`), including Fiynd Canvas itself.
   - Resolves UWP / Store child processes hosted inside `ApplicationFrameHost` (`ApplicationFrameWindow`), waiting until the child process attaches so excluded UWP apps (such as Calculator) are never prematurely tiled.
   - Keeps small-window utilities (`SnippingTool`, `CalculatorApp`, `StickyNotes`, etc.) floating in their default windows until the user maximizes them.
   - Excludes fullscreen and borderless-fullscreen apps/games and automatically resumes tiling and strip overlays when they close.
   - Runs a lightweight background rescan every `1.5 s` (`DispatcherPriority.Background`) when active to pick up newly opened windows, sync minimized/monitor changes, and prune closed windows without manual rescanning.

---

## Features

- **Stage & Edge-Strip Tiling**: Configurable stage width (`50%–95%`), secondary strip visibility (`5%–50%`), gap (`0–32 px`), vertical padding (`0–40 px`), and max managed windows per monitor and virtual desktop.
- **Positioning Strategies**:
  - `AlternatingLeftRight` *(default)*: Balances left and right edge counts (up to `ceil(N/2)` per side), preserves existing strip sides, and moves the outgoing active window into the vacated side.
  - `KeepSide`: Keeps each window on its previous or pinned side.
  - `RightOnly` / `LeftOnly`: Places all secondary strips on a single edge.
- **Interactive Desktop Preview & Drag-and-Drop**: Per-display / per-virtual-desktop preview showing live window tiles with application icons (or monogram fallbacks). Drag and drop tiles—or reorder rows in the managed list—to pin windows to **Left**, **Center (Main)**, **Right**, or **Auto**.
- **Immediate "Set & Activate" Snap**: Clicking **Set & Activate** applies settings, rescans, and immediately snaps all non-minimized eligible windows into the layout.
- **Multi-Monitor & Virtual Desktop Filtering**: Enable or disable management per physical monitor and per Windows Virtual Desktop, plus a `CurrentVirtualDesktopOnly` toggle.
- **Administrator Elevation**: Requests `requireAdministrator` in `app.manifest` so elevated applications can also be managed cleanly.
- **System Tray & Clean Restoration**: Tray icon indicates active vs. paused state (with a paused badge overlay), supports **Enable/Pause**, **Rescan Windows**, **Settings**, and **Exit & Restore Windows**.

---

## Requirements

- **OS**: Windows 10 or Windows 11 (x64)
- **SDK**: [.NET 10 SDK](https://dotnet.microsoft.com/download) (`net10.0-windows`)
- **Installer (optional)**: [Inno Setup 7](https://jrsoftware.org/isinfo.php) to compile `installer/FiyndCanvasSetup.iss`

---

## Building, Running & Publishing

From the repository root (`fiynd_canvas`):

```powershell
# Build Release
dotnet build WindowsOpenCanvas.csproj -c Release

# Run interactively (opens Settings window + system tray icon)
dotnet run --project WindowsOpenCanvas.csproj

# Run minimized directly to the system tray
dotnet run --project WindowsOpenCanvas.csproj -- --minimized
```

### Publishing

```powershell
dotnet publish WindowsOpenCanvas.csproj -c Release -o publish --no-build
```

The output executable is `FiyndCanvas.exe` (`<AssemblyName>FiyndCanvas</AssemblyName>` in `WindowsOpenCanvas.csproj`).

---

## Building the Installer

1. Build and publish a Release build to `publish/` using the commands above.
2. Compile `installer/FiyndCanvasSetup.iss` with Inno Setup 7:
   ```powershell
   & "C:\Program Files\Inno Setup 7\ISCC.exe" "installer\FiyndCanvasSetup.iss"
   ```
3. The installer is generated at `dist/FiyndCanvasSetup.exe` (`PrivilegesRequired=lowest`, installs to `{autopf}\Fiynd Canvas`, LZMA2 compression, optional Desktop shortcut and Windows startup task).

---

## Configuration & Settings Reference

Settings are persisted as indented JSON (with enum names serialized as strings) at:

```text
%AppData%\WindowsOpenCanvas\settings.json
```

If the file is missing or corrupt, Fiynd Canvas automatically regenerates defaults.

| Key | Type | Default | Description |
| :--- | :--- | :--- | :--- |
| `Enabled` | `bool` | `true` | Enables or pauses window management |
| `ActiveWidthPercent` | `double` | `90.0` | Stage window width percentage (`50–95`) |
| `SecondaryVisibilityPercent` | `double` | `10.0` | Width percentage reserved for edge strips (`5–50`) |
| `ActivationMode` | `SwitchMode` | `HoverAndClick` | `ClickOnly`, `HoverOnly`, or `HoverAndClick` |
| `HoverDelayMs` | `int` | `200` | Hover dwell time in ms before switching (`>= 100`) |
| `AnimationDurationMs` | `int` | `220` | Slide animation duration in ms (`0–1000`) |
| `EasingMode` | `EasingType` | `CubicOut` | `CubicOut`, `QuintOut`, `EaseInOut`, or `Linear` |
| `PositioningStrategy` | `PositioningMode` | `AlternatingLeftRight` | `AlternatingLeftRight`, `KeepSide`, `RightOnly`, `LeftOnly` |
| `MaxManagedWindows` | `int` | `6` | Maximum non-minimized managed windows per monitor/desktop |
| `WindowGapPx` | `int` | `4` | Horizontal gap between stage and edge strips (`0–32`) |
| `VerticalPaddingPx` | `int` | `0` | Top/bottom padding inside the work area (`0–40`) |
| `AutoManageNewWindows` | `bool` | `true` | Automatically tile newly opened eligible windows |
| `CurrentVirtualDesktopOnly` | `bool` | `true` | Restrict management to the active virtual desktop |
| `MinimizeToTrayOnClose` | `bool` | `true` | Hide to tray on `X` instead of exiting & restoring |
| `StartWithWindows` | `bool` | `false` | Syncs with `HKCU\...\Run\FiyndCanvas` (`--minimized`) |
| `EnabledMonitorIds` | `List<string>` | `[]` | Empty = all monitors enabled; `["__NONE__"]` = none |
| `EnabledVirtualDesktopIds` | `List<Guid>` | `[]` | Empty = all virtual desktops enabled |
| `ExcludedProcesses` | `List<string>` | *21 default procs* | Process names ignored by the manager |

**Default `ExcludedProcesses`**:
- System/shell overlays: `Taskmgr`, `ScreenClippingHost`, `SearchHost`, `ShellExperienceHost`, `StartMenuExperienceHost`, `LockApp`, `TextInputHost`, `SystemSettings`
- Small-window utilities *(remain floating until maximized)*: `SnippingTool`, `CalculatorApp`, `Calculator`, `StickyNotes`, `Microsoft.Notes`, `Time`, `Charmap`, `Magnify`, `osk`, `SoundRecorder`, `VoiceRecorder`, `QuickAssist`, `PowerToys.ColorPickerUI`

---

## Architecture & Project Structure

```text
fiynd_canvas/
├── Assets/
│   ├── fiynd_canvas.ico             # Application & tray icon
│   └── fiynd_canvas_logo.png        # Brand logo
├── Configuration/
│   ├── AppSettings.cs               # Settings model & enums
│   └── SettingsService.cs           # JSON persistence + HKCU Run registry sync
├── Core/
│   ├── HoverSwitchController.cs     # 25 ms cursor poller, fullscreen check & anti-cascade lock
│   ├── LayoutEngine.cs              # Stage/strip geometry, Z-order & balanced side assignment
│   ├── ManagedWindow.cs             # Tracked window state, sequence ID, app icon & pin side
│   ├── OpenCanvasManager.cs         # Central coordinator, auto-rescan & WinEvent dispatcher
│   └── TransitionAnimator.cs        # CompositionTarget.Rendering frame animator & DeferWindowPos
├── Platform/
│   ├── MonitorService.cs            # Multi-monitor work area & neighbor detection
│   ├── NativeMethods.cs             # Win32 / DWM P/Invoke declarations
│   ├── VirtualDesktopHelper.cs      # Windows Virtual Desktop ID resolution
│   ├── WindowHelper.cs              # Eligibility, UWP child resolution, icons, fullscreen & clips
│   └── WinEventListener.cs          # SetWinEventHook foreground/show/move events
├── UI/
│   ├── StripOverlayManager.cs       # Frosted-glass topmost edge-strip overlays & icon pills
│   └── TrayIconManager.cs           # NotifyIcon, context menu & paused badge
├── installer/
│   └── FiyndCanvasSetup.iss         # Inno Setup 7 installer script
├── App.xaml(.cs)                    # Entry point, dark tooltip style, single-instance mutex & lifecycle
├── MainWindow.xaml(.cs)             # Settings, drag-and-drop Desktop Preview & exclusions UI
├── app.manifest                     # PerMonitorV2 DPI & requireAdministrator UAC manifest
└── WindowsOpenCanvas.csproj         # .NET 10 WPF + WinForms project definition
```
