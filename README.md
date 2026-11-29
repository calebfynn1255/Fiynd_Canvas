# Fiynd Canvas

> *One application gets the stage; others wait at the edges, ready to take over.*

Fiynd Canvas is a Windows desktop window manager built with WPF, WinForms tray integration, and Win32/DWM APIs on **.NET 10** (`net10.0-windows`, `PerMonitorV2` DPI-aware). It keeps your active application front and center on the stage while tucking other open windows into slim, accessible strips along the left and right edges of the screen—allowing instant switching by clicking or hovering, with smooth, zero-reflow horizontal slide animations.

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
   - On multi-monitor setups (`HasLeftNeighbor` / `HasRightNeighbor`), Win32 region clipping (`SetWindowRgn`) is applied to off-screen portions of edge-strip windows so they never bleed onto adjacent monitors.

2. **DWM-Accurate Bounds (`WindowHelper`)**
   - Windows 10/11 windows have invisible resize borders and drop-shadow insets. Fiynd Canvas queries `DWMWA_EXTENDED_FRAME_BOUNDS` to compute exact visual insets (`GetDwmInsets`) and maps visual target rectangles back to raw Win32 coordinates (`VisualToRawRect`).

3. **Frame-Synced Animations (`TransitionAnimator`)**
   - Hooks WPF's `CompositionTarget.Rendering` to interpolate window positions on every display refresh frame using `CubicOut`, `QuintOut`, `EaseInOut`, or `Linear` easing (`0–1000 ms`, instant when `<= 16 ms`).
   - Applies target size only on the first/final frame and uses `SWP_NOSIZE | SWP_NOACTIVATE | SWP_ASYNCWINDOWPOS` on intermediate frames to avoid resize jitter.
   - Automatically restores (`SW_RESTORE`) maximized windows before tiling and enforces a `450 ms` post-animation cooldown.

4. **Hover Switching with Anti-Cascade Lock (`HoverSwitchController`)**
   - Polls cursor coordinates every `25 ms` on `DispatcherPriority.Input`.
   - When the cursor rests inside an inactive window's exposed edge strip for at least `HoverDelayMs` (minimum `100 ms`, default `400 ms`), Fiynd Canvas activates that window.
   - After a hover switch, an **anti-cascade lock** requires the cursor to enter the active center stage before another hover switch can arm, preventing accidental rapid-fire switching.

5. **Window Eligibility Filtering (`WindowHelper.IsEligibleWindow`)**
   - Manages only visible, top-level root (`GA_ROOT`), resizable (`WS_THICKFRAME`) windows with a caption or `WS_EX_APPWINDOW`, minimum size `120×100 px`, excluding child/tool/no-activate windows, owned popups, shell classes (`Progman`, `WorkerW`, `Shell_TrayWnd`, `MultitaskingViewFrame`, etc.), and processes in `ExcludedProcesses`.
   - Properly recognizes windows cloaked on other Windows Virtual Desktops (`DWM_CLOAKED_SHELL`) without mistaking them for hidden background UWP windows.

---

## Features

- **Stage & Edge-Strip Tiling**: Configurable stage width (`50%–95%`), secondary strip visibility (`5%–50%`), gap (`0–32 px`), vertical padding (`0–40 px`), and max managed windows per monitor.
- **Positioning Strategies**:
  - `AlternatingLeftRight`: 2-window setups alternate Left ↔ Center ↔ Right; 3+ windows preserve other strips' sides while filling the vacated side.
  - `KeepSide`: Keeps each window on its previous or pinned side.
  - `RightOnly` / `LeftOnly`: Places all secondary strips on a single edge.
- **Desktop Preview & Window Arrangement**: Interactive per-display / per-virtual-desktop preview in Settings allowing you to set any window to `Main` (center stage), `L` (pin left), `Auto`, or `R` (pin right).
- **Multi-Monitor & Virtual Desktop Filtering**: Enable or disable management per physical monitor and per Windows Virtual Desktop, plus a `CurrentVirtualDesktopOnly` toggle.
- **System Tray & Clean Restoration**: Tray icon indicates active vs. paused state (with a paused badge overlay), supports **Rescan Windows**, **Enable/Pause**, **Settings**, and **Exit & Restore Windows** (which clears region clips and restores all managed windows to their pre-canvas bounds).
- **Single-Instance & Auto-Start**: Uses `WindowsOpenCanvas_SingleInstance_Mutex` to prevent duplicate instances and supports `HKCU\SOFTWARE\Microsoft\Windows\CurrentVersion\Run` startup with `--minimized`.

---

## Requirements

- **OS**: Windows 10 or Windows 11 (x64)
- **SDK**: [.NET 10 SDK](https://dotnet.microsoft.com/download) (`net10.0-windows`)
- **Installer (optional)**: [Inno Setup 6](https://jrsoftware.org/isinfo.php) to compile `installer/FiyndCanvasSetup.iss`

---

## Building, Running & Publishing

From the repository root (`fiynd_canvas`):

```powershell
# Restore & build
dotnet build WindowsOpenCanvas.csproj

# Run interactively (opens Settings window + system tray icon)
dotnet run --project WindowsOpenCanvas.csproj

# Run minimized directly to the system tray
dotnet run --project WindowsOpenCanvas.csproj -- --minimized
```

### Publishing

```powershell
dotnet publish WindowsOpenCanvas.csproj -c Release -o publish
```

The output assembly is `FiyndCanvas.exe` (`<AssemblyName>FiyndCanvas</AssemblyName>` in `WindowsOpenCanvas.csproj`).

---

## Building the Installer

1. Publish a Release build to `publish/` using the command above.
2. Compile `installer/FiyndCanvasSetup.iss` with Inno Setup 6 (GUI or `iscc installer\FiyndCanvasSetup.iss`).
3. The installer is generated at `dist/FiyndCanvasSetup.exe` (`PrivilegesRequired=lowest`, per-user install to `{autopf}\Fiynd Canvas`, LZMA2 compression, optional Desktop shortcut and Windows startup task).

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
| `HoverDelayMs` | `int` | `400` | Hover dwell time in ms before switching (`>= 100`) |
| `AnimationDurationMs` | `int` | `220` | Slide animation duration in ms (`0–1000`) |
| `EasingMode` | `EasingType` | `CubicOut` | `CubicOut`, `QuintOut`, `EaseInOut`, or `Linear` |
| `PositioningStrategy` | `PositioningMode` | `AlternatingLeftRight` | `AlternatingLeftRight`, `KeepSide`, `RightOnly`, `LeftOnly` |
| `MaxManagedWindows` | `int` | `6` | Maximum managed windows per monitor |
| `WindowGapPx` | `int` | `4` | Horizontal gap between stage and edge strips (`0–32`) |
| `VerticalPaddingPx` | `int` | `0` | Top/bottom padding inside the work area (`0–40`) |
| `AutoManageNewWindows` | `bool` | `true` | Automatically tile newly opened eligible windows |
| `CurrentVirtualDesktopOnly` | `bool` | `true` | Restrict management to the active virtual desktop |
| `MinimizeToTrayOnClose` | `bool` | `false` | Hide to tray on `X` instead of exiting & restoring |
| `StartWithWindows` | `bool` | `false` | Syncs with `HKCU\...\Run\FiyndCanvas` (`--minimized`) |
| `EnabledMonitorIds` | `List<string>` | `[]` | Empty = all monitors enabled; `["__NONE__"]` = none |
| `EnabledVirtualDesktopIds` | `List<Guid>` | `[]` | Empty = all virtual desktops enabled |
| `ExcludedProcesses` | `List<string>` | *9 system procs* | Process names ignored by the manager |

**Default `ExcludedProcesses`**: `Taskmgr`, `ScreenClippingHost`, `SnippingTool`, `SearchHost`, `ShellExperienceHost`, `StartMenuExperienceHost`, `LockApp`, `TextInputHost`, `SystemSettings`.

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
│   ├── HoverSwitchController.cs     # 25 ms cursor poller & anti-cascade lock
│   ├── LayoutEngine.cs              # Stage/strip geometry & side assignment
│   ├── ManagedWindow.cs             # Tracked window state, bounds & pin side
│   ├── OpenCanvasManager.cs         # Central coordinator & WinEvent dispatcher
│   └── TransitionAnimator.cs        # CompositionTarget.Rendering frame animator
├── Platform/
│   ├── MonitorService.cs            # Multi-monitor work area & neighbor detection
│   ├── NativeMethods.cs             # Win32 / DWM P/Invoke declarations
│   ├── VirtualDesktopHelper.cs      # Windows Virtual Desktop ID resolution
│   ├── WindowHelper.cs              # Eligibility filtering, DWM insets, region clips
│   └── WinEventListener.cs          # SetWinEventHook foreground/show/move events
├── UI/
│   └── TrayIconManager.cs           # NotifyIcon, context menu & paused badge
├── installer/
│   └── FiyndCanvasSetup.iss         # Inno Setup 6 installer script
├── App.xaml(.cs)                    # Entry point, single-instance mutex & lifecycle
├── MainWindow.xaml(.cs)             # Settings, Desktop Preview & exclusions UI
├── app.manifest                     # PerMonitorV2 DPI & Windows manifest
└── WindowsOpenCanvas.csproj         # .NET 10 WPF + WinForms project definition
```
