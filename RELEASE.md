# Fiynd Canvas v1.0.0 — Release Notes

> *One application gets the stage; others wait at the edges, ready to take over.*

**Fiynd Canvas** is a lightweight Windows desktop window manager that keeps your active application front and center on the "stage" while tucking your other open windows into slim, accessible strips along the left and right edges of the screen. Switch between apps effortlessly by clicking or hovering over an edge strip, with smooth, zero-reflow horizontal slide animations.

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
- **Permissions**: No administrator privileges required (per-user installation)

---

## Installation

### Option 1: Windows Installer (`FiyndCanvasSetup.exe`) — Recommended
1. Download and run **`FiyndCanvasSetup.exe`**.
2. Follow the setup wizard. By default, Fiynd Canvas installs to your user AppData Programs folder (`Fiynd Canvas`) without requiring admin rights.
3. During setup, you can optionally enable:
   - **Create a desktop icon**
   - **Start Fiynd Canvas automatically when Windows starts** (launches minimized in the system tray)
4. Click **Finish** to launch Fiynd Canvas.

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
2. **Active Stage & Edge Strips**: Your focused window automatically takes the center stage (`90%` width by default), while other windows slide to the left and/or right edges (`10%` total strip width).
3. **Switch Windows**:
   - **Click** any exposed edge strip to bring that window to the center stage, or
   - **Hover** your mouse over an edge strip for `300 ms` (configurable) to slide it onto the stage automatically.
   - To prevent accidental rapid switching, Fiynd Canvas waits until your cursor enters the center stage before arming the next hover switch.
4. **System Tray**: Look for the **Fiynd Canvas** icon in your Windows system tray (near the clock) to pause/resume, rescan windows, reopen Settings, or exit and restore all windows.

---

## What's Included in v1.0.0

- **Zero-Reflow Stage & Edge-Strip Layout**: Keeps inactive windows at the same width as the center stage and slides them horizontally, avoiding sluggish window-resize reflows and flicker.
- **Multi-Monitor Support & Edge Clipping**: Manage all monitors or select specific displays. Off-screen portions of edge-strip windows are automatically clipped so they never bleed onto adjacent monitors.
- **Windows Virtual Desktop Support**: Choose which Virtual Desktops Fiynd Canvas manages, or restrict management to the currently active Virtual Desktop.
- **Smooth Frame-Synced Animations**: Configurable animation duration (`0–1000 ms`, default `220 ms`) and easing curves (`CubicOut`, `QuintOut`, `EaseInOut`, `Linear`).
- **Desktop Preview & Window Arrangement**: Inspect managed windows per display and virtual desktop, and pin any window to **`Main`** (center stage), **`L`** (left edge), **`R`** (right edge), or **`Auto`**.
- **Positioning Strategies**:
  - `AlternatingLeftRight` *(default)* — 2 windows alternate Left ↔ Center ↔ Right; 3+ windows keep other strips in place and fill the vacated side.
  - `KeepSide` — Keeps windows on their last or pinned side.
  - `RightOnly` / `LeftOnly` — Docks all secondary strips on one side.
- **Process Exclusion List**: Automatically skips Windows system overlays and utilities (`Taskmgr`, `ScreenClippingHost`, `SnippingTool`, `SearchHost`, `ShellExperienceHost`, `StartMenuExperienceHost`, `LockApp`, `TextInputHost`, `SystemSettings`), with UI controls to add or remove exclusions.
- **Clean Window Restoration**: Exiting via **Exit & Restore Windows** (or closing the Settings window when *Minimize to Tray on Close* is off) cleanly removes edge clipping and restores every managed window to its original position and size.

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
| **Hover Activation Delay** | `300 ms` | How long the cursor must rest on a strip before switching (`100 ms` minimum). |
| **Animation Duration** | `220 ms` | Slide transition duration (`0–1000 ms`; `<= 16 ms` is instant). |
| **Animation Easing** | `CubicOut` | Motion curve: `CubicOut`, `QuintOut`, `EaseInOut`, or `Linear`. |
| **Positioning Strategy** | `AlternatingLeftRight` | How secondary windows are distributed across left/right edges. |
| **Max Managed Windows** | `6` | Maximum number of windows managed per monitor. |
| **Gap Between Stage & Strips** | `4 px` | Horizontal spacing between the center stage and edge strips (`0–32 px`). |
| **Top / Bottom Padding** | `0 px` | Vertical margin inside the monitor work area (`0–40 px`). |
| **Minimize to Tray on Close** | `Off` | When off, closing Settings exits and restores windows; when on, it hides to tray. |
| **Start with Windows** | `Off` | Launches `FiyndCanvas.exe --minimized` automatically at sign-in. |

Settings are saved automatically to:
```text
%AppData%\WindowsOpenCanvas\settings.json
```

---

## Troubleshooting & FAQ

- **The app doesn't start after installing**: Ensure the [.NET 10 Windows Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) (`10.0.0`, x64) is installed.
- **A specific window isn't being tiled**: Fiynd Canvas intentionally skips non-resizable dialogs, tool windows, windows smaller than `120×100 px`, and processes listed under **Excluded Processes**. Check Settings to verify the monitor, Virtual Desktop, and process exclusions.
- **Hover switching feels too sensitive or too slow**: Adjust **Hover Activation Delay** in Settings, or switch **Window Switch Mode** to `ClickOnly`.
- **Resetting all settings**: Delete `%AppData%\WindowsOpenCanvas\settings.json` and restart Fiynd Canvas to regenerate default settings.

---

## Uninstalling

- Open **Windows Settings → Apps → Installed apps** and uninstall **Fiynd Canvas**, **or**
- Run **Uninstall Fiynd Canvas** from the **Fiynd Canvas** Start Menu folder.
- *(Optional)* To remove saved configuration files, delete `%AppData%\WindowsOpenCanvas\`.
