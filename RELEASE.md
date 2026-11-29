# Fiynd Canvas v1.0.0 — Release Notes

> *One application gets the stage; others wait at the edges, ready to take over.*

**Fiynd Canvas** is a lightweight Windows desktop window manager that keeps your active application front and center on the "stage" while tucking your other open windows into slim, frosted-glass edge strips along the left and right sides of the screen. Switch between apps effortlessly by clicking or hovering over an edge strip, with smooth, zero-reflow horizontal slide animations.

---

## Table of Contents

- [System Requirements](#system-requirements)
- [Installation](#installation)
- [Getting Started](#getting-started)
- [What's Included in v1.0.0](#whats-included-in-v100)
- [Settings & Controls Guide](#settings--controls-guide)
- [Troubleshooting & FAQ](#troubleshooting--faq)
- [Uninstalling](#uninstalling)

---

## System Requirements

- **Operating System**: Windows 10 or Windows 11 (x64)
- **Runtime**: [.NET 10 Windows Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) (`Microsoft.WindowsDesktop.App` `10.0.0`)
- **Permissions**: Requests Administrator elevation (`requireAdministrator`) at launch so both standard and elevated windows can be managed seamlessly

---

## Installation

### Option 1: Windows Installer (`FiyndCanvasSetup.exe`) — Recommended
1. Download and run **`FiyndCanvasSetup.exe`**.
2. Follow the setup wizard. By default, Fiynd Canvas installs to your user AppData Programs folder (`Fiynd Canvas`).
3. During setup, you can optionally enable:
   - **Create a desktop icon**
   - **Start Fiynd Canvas automatically when Windows starts** (launches minimized in the system tray)
4. Click **Finish** to launch Fiynd Canvas (accept the UAC elevation prompt when launched).

### Option 2: Portable / Manual Run (`publish/` folder)
1. Extract the release `publish` folder to any directory.
2. Run **`FiyndCanvas.exe`** to open the Settings window and start managing windows.
3. To start silently in the system tray, run:
   ```powershell
   FiyndCanvas.exe --minimized
   ```

> **Note:** Fiynd Canvas enforces a single running instance. If it is already running in the system tray, launching it again will notify you rather than opening a duplicate instance.

---

## Getting Started

1. **Open a few application windows** on your desktop (for example, a browser, code editor, and terminal).
2. **Active Stage & Edge Strips**: Your focused window automatically takes the center stage (`90%` width by default), while other windows slide to the left and/or right edges (`10%` total strip width) with frosted-glass overlays showing each app's icon.
3. **Switch Windows**:
   - **Click** any exposed edge strip (or its glass icon pill) to bring that window to the center stage, or
   - **Hover** your mouse over an edge strip for `200 ms` (configurable) to slide it onto the stage automatically.
   - To prevent accidental rapid switching, Fiynd Canvas waits until your cursor enters the center stage before arming the next hover switch.
4. **System Tray**: Look for the **Fiynd Canvas** icon in your Windows system tray (near the clock) to pause/resume, rescan windows, reopen Settings, or exit and restore all windows.

---

## What's Included in v1.0.0

- **Zero-Reflow Stage & Edge-Strip Layout**: Keeps inactive windows at the same width as the center stage and slides them horizontally, avoiding sluggish window-resize reflows and flicker.
- **Frosted Glass Strip Overlays**: Displays sleek, non-activating glass overlays with application icons (or monogram fallbacks) and dark-mode tooltips over exposed edge strips.
- **Automatic Rescanning & Instant Snap**: Automatically detects newly opened or closed windows every `1.5 s`, and clicking **Set & Activate** immediately snaps all non-minimized eligible windows into the layout.
- **Interactive Desktop Preview & Drag-and-Drop**: View per-display and per-virtual-desktop window tiles with app icons, and drag-and-drop tiles (or managed list rows) to rearrange order or pin windows to **`Main`**, **`L`**, **`R`**, or **`Auto`**.
- **Balanced Positioning Strategies**:
  - `AlternatingLeftRight` *(default)* — Balances left and right edge counts cleanly, keeps existing strips in place, and moves the outgoing active window into the vacated side.
  - `KeepSide` — Keeps windows on their last or pinned side.
  - `RightOnly` / `LeftOnly` — Docks all secondary strips on one side.
- **Smart App, Utility & Fullscreen Filtering**:
  - Supports both standard-frame and custom-chrome/borderless desktop apps (including Fiynd Canvas itself) as well as UWP/Store apps hosted by `ApplicationFrameHost`.
  - Small utilities (`CalculatorApp`, `SnippingTool`, `StickyNotes`, `Time`, `Charmap`, `Magnify`, `osk`, `SoundRecorder`, `QuickAssist`, etc.) stay in their default floating windows until you maximize them.
  - Automatically excludes fullscreen and borderless-fullscreen apps/games and hides strip overlays while they run, resuming your layout when they close.
- **Multi-Monitor & Virtual Desktop Support**: Manage all monitors or select specific displays and Windows Virtual Desktops, with automatic edge clipping so strips never bleed across monitors.
- **Clean Window Restoration**: Exiting via **Exit & Restore Windows** (or toggling **Disable** / **Restore All**) cleanly removes edge clipping, hides overlays, and restores every managed window to its original position and size.

---

## Settings & Controls Guide

### System Tray Menu
Right-click the **Fiynd Canvas** tray icon (or double-click to open Settings):
- **Fiynd Canvas: Enabled / Paused** — Toggle tiling on or off at any time (a red pause badge appears on the tray icon when paused).
- **Rescan Windows** — Re-evaluates open windows and reapplies the layout.
- **Settings...** — Opens the Fiynd Canvas configuration window.
- **Exit & Restore Windows** — Restores all managed windows and closes Fiynd Canvas.

### Key Settings
| Setting | Default | Description |
| :--- | :--- | :--- |
| **Active Window Width** | `90%` | Percentage of monitor width given to the focused stage window (`50%–95%`). |
| **Secondary Strip Visibility** | `10%` | Percentage of monitor width reserved for exposed edge strips (`5%–50%`). |
| **Window Switch Mode** | `HoverAndClick` | Choose between `ClickOnly`, `HoverOnly`, or `HoverAndClick`. |
| **Hover Activation Delay** | `200 ms` | How long the cursor must rest on a strip before switching (`100 ms` minimum). |
| **Animation Duration** | `220 ms` | Slide transition duration (`0–1000 ms`; `<= 16 ms` is instant). |
| **Animation Easing** | `CubicOut` | Motion curve: `CubicOut`, `QuintOut`, `EaseInOut`, or `Linear`. |
| **Positioning Strategy** | `AlternatingLeftRight` | How secondary windows are distributed across left/right edges. |
| **Max Managed Windows** | `6` | Maximum non-minimized windows managed per monitor and virtual desktop. |
| **Gap Between Stage & Strips** | `4 px` | Horizontal spacing between the center stage and edge strips (`0–32 px`). |
| **Top / Bottom Padding** | `0 px` | Vertical margin inside the monitor work area (`0–40 px`). |
| **Minimize to Tray on Close** | `On` | When on, closing Settings hides to tray; when off, it exits and restores windows. |
| **Start with Windows** | `Off` | Launches `FiyndCanvas.exe --minimized` automatically at sign-in. |

Settings are saved automatically to:
```text
%AppData%\WindowsOpenCanvas\settings.json
```

---

## Troubleshooting & FAQ

- **The app doesn't start after installing**: Ensure the [.NET 10 Windows Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) (`10.0.0`, x64) is installed.
- **A specific window isn't being tiled**: Fiynd Canvas intentionally skips non-resizable dialogs, tool windows, windows smaller than `120×100 px`, fullscreen/borderless games, and processes in **Excluded Processes** (small utilities like Calculator and Snipping Tool remain floating unless maximized). Check Settings to verify the monitor, Virtual Desktop, `MaxManagedWindows`, and process exclusions.
- **Hover switching feels too sensitive or too slow**: Adjust **Hover Activation Delay** in Settings, or switch **Window Switch Mode** to `ClickOnly`.
- **Resetting all settings**: Click **Reset to Defaults** in Settings, or delete `%AppData%\WindowsOpenCanvas\settings.json` and restart Fiynd Canvas.

---

## Uninstalling

- Open **Windows Settings → Apps → Installed apps** and uninstall **Fiynd Canvas**, **or**
- Run **Uninstall Fiynd Canvas** from the **Fiynd Canvas** Start Menu folder.
- *(Optional)* To remove saved configuration files, delete `%AppData%\WindowsOpenCanvas\`.
