using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WindowsOpenCanvas.Platform;

internal readonly record struct WindowInsets(int Left, int Top, int Right, int Bottom);

internal static class WindowHelper
{
    private static readonly HashSet<string> IgnoredClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Progman",
        "WorkerW",
        "Shell_TrayWnd",
        "Shell_SecondaryTrayWnd",
        "NotifyIconOverflowWindow",
        "Windows.UI.Core.CoreWindow",
        "ForegroundStaging",
        "ApplicationManager_DesktopShellWindow",
        "MultitaskingViewFrame",
        "TaskListThumbnailWnd",
        "Xaml_WindowedPopupClass",
        "XamlExplorerHostIslandWindow",
        "EdgeUiInputTopWndClass",
        "EdgeUiInputWndClass"
    };

    private static readonly HashSet<string> SmallWindowUtilities = new(StringComparer.OrdinalIgnoreCase)
    {
        "SnippingTool",
        "CalculatorApp",
        "Calculator",
        "StickyNotes",
        "Microsoft.Notes",
        "Time",
        "Charmap",
        "Magnify",
        "osk",
        "SoundRecorder",
        "VoiceRecorder",
        "QuickAssist",
        "PowerToys.ColorPickerUI"
    };

    public static bool IsEligibleWindow(IntPtr hwnd, uint currentProcessId, IReadOnlyCollection<string> excludedProcesses, out string processName, out string title)
    {
        processName = string.Empty;
        title = string.Empty;

        if (hwnd == IntPtr.Zero || !NativeMethods.IsWindow(hwnd) || !NativeMethods.IsWindowVisible(hwnd))
            return false;

        // Only top-level root windows
        if (NativeMethods.GetAncestor(hwnd, NativeMethods.GA_ROOT) != hwnd)
            return false;

        // Ignore cloaked windows (hidden UWP/app windows), EXCEPT windows on other Virtual Desktops (DWM_CLOAKED_SHELL = 2)
        if (NativeMethods.DwmGetWindowAttribute(hwnd, NativeMethods.DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0)
        {
            const int DWM_CLOAKED_SHELL = 0x00000002;
            if ((cloaked & DWM_CLOAKED_SHELL) == 0 || VirtualDesktopHelper.GetWindowDesktopId(hwnd) == null)
                return false;
        }

        long style = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_STYLE).ToInt64();
        long exStyle = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE).ToInt64();

        if ((style & NativeMethods.WS_CHILD) != 0)
            return false;

        if ((exStyle & NativeMethods.WS_EX_TOOLWINDOW) != 0)
            return false;

        if ((exStyle & NativeMethods.WS_EX_NOACTIVATE) != 0)
            return false;

        // Must be resizable or maximizable (skip small fixed-size utilities/dialogs) and have a caption, window controls, or app-window flag
        if ((style & (NativeMethods.WS_THICKFRAME | NativeMethods.WS_MAXIMIZEBOX)) == 0)
            return false;

        bool hasCaption = (style & NativeMethods.WS_CAPTION) == NativeMethods.WS_CAPTION;
        bool isAppWindow = (exStyle & NativeMethods.WS_EX_APPWINDOW) != 0;
        bool hasWindowControls = (style & (NativeMethods.WS_MINIMIZEBOX | NativeMethods.WS_MAXIMIZEBOX | NativeMethods.WS_SYSMENU)) != 0;
        if (!hasCaption && !isAppWindow && !hasWindowControls)
            return false;

        // Owned popup dialogs (unless explicitly WS_EX_APPWINDOW) are skipped
        if (NativeMethods.GetWindow(hwnd, NativeMethods.GW_OWNER) != IntPtr.Zero && !isAppWindow)
            return false;

        var className = GetClassName(hwnd);
        if (IgnoredClasses.Contains(className))
            return false;

        title = GetWindowTitle(hwnd);
        if (string.IsNullOrWhiteSpace(title))
            return false;

        // Check bounds (skip zero-size or tiny helper windows)
        if (!NativeMethods.GetWindowRect(hwnd, out var rect) || rect.Width < 120 || rect.Height < 100)
            return false;

        NativeMethods.GetWindowThreadProcessId(hwnd, out uint pid);
        if (pid == 0 || pid == currentProcessId)
            return false;

        string procName = GetEffectiveProcessName(hwnd, pid, className);
        if (string.IsNullOrEmpty(procName) ||
            string.Equals(procName, "ApplicationFrameHost", StringComparison.OrdinalIgnoreCase))
            return false;

        if (excludedProcesses.Any(e => string.Equals(e, procName, StringComparison.OrdinalIgnoreCase)))
        {
            // Small-window utilities stay in their default floating windows until maximized.
            if (!SmallWindowUtilities.Contains(procName) || !NativeMethods.IsZoomed(hwnd))
                return false;
        }

        processName = procName;
        return true;
    }

    public static string GetWindowTitle(IntPtr hwnd)
    {
        int len = NativeMethods.GetWindowTextLength(hwnd);
        if (len <= 0) return string.Empty;
        var sb = new StringBuilder(len + 1);
        NativeMethods.GetWindowText(hwnd, sb, sb.Capacity);
        return sb.ToString();
    }

    public static string GetClassName(IntPtr hwnd)
    {
        var sb = new StringBuilder(256);
        NativeMethods.GetClassName(hwnd, sb, sb.Capacity);
        return sb.ToString();
    }

    private static string GetEffectiveProcessName(IntPtr hwnd, uint pid, string className)
    {
        string procName = GetProcessNameSafe(pid);
        if (!string.Equals(procName, "ApplicationFrameHost", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(className, "ApplicationFrameWindow", StringComparison.OrdinalIgnoreCase))
        {
            return procName;
        }

        uint childPid = 0;
        NativeMethods.EnumChildWindows(hwnd, (child, _) =>
        {
            NativeMethods.GetWindowThreadProcessId(child, out uint cPid);
            if (cPid != 0 && cPid != pid)
            {
                childPid = cPid;
                return false;
            }
            return true;
        }, IntPtr.Zero);

        if (childPid != 0)
        {
            string childName = GetProcessNameSafe(childPid);
            if (!string.IsNullOrEmpty(childName))
                return childName;
        }

        return procName;
    }

    public static string GetProcessNameSafe(uint pid)
    {
        try
        {
            using var proc = Process.GetProcessById((int)pid);
            return proc.ProcessName;
        }
        catch
        {
            return string.Empty;
        }
    }

    public static WindowInsets GetDwmInsets(IntPtr hwnd)
    {
        if (!NativeMethods.GetWindowRect(hwnd, out var raw))
            return default;

        if (NativeMethods.DwmGetWindowAttribute(hwnd, NativeMethods.DWMWA_EXTENDED_FRAME_BOUNDS, out NativeMethods.RECT frame, Marshal.SizeOf<NativeMethods.RECT>()) != 0)
            return default;

        return new WindowInsets(
            Left: Math.Max(0, frame.Left - raw.Left),
            Top: Math.Max(0, frame.Top - raw.Top),
            Right: Math.Max(0, raw.Right - frame.Right),
            Bottom: Math.Max(0, raw.Bottom - frame.Bottom));
    }

    public static NativeMethods.RECT GetVisualRect(IntPtr hwnd)
    {
        if (NativeMethods.DwmGetWindowAttribute(hwnd, NativeMethods.DWMWA_EXTENDED_FRAME_BOUNDS, out NativeMethods.RECT frame, Marshal.SizeOf<NativeMethods.RECT>()) == 0)
            return frame;

        NativeMethods.GetWindowRect(hwnd, out var raw);
        return raw;
    }

    public static NativeMethods.RECT VisualToRawRect(NativeMethods.RECT visualRect, WindowInsets insets) =>
        new()
        {
            Left = visualRect.Left - insets.Left,
            Top = visualRect.Top - insets.Top,
            Right = visualRect.Right + insets.Right,
            Bottom = visualRect.Bottom + insets.Bottom
        };

    public static bool IsFullscreenOnMonitor(IntPtr hwnd, MonitorBounds monitor)
    {
        if (hwnd == IntPtr.Zero || !NativeMethods.IsWindow(hwnd))
            return false;

        var rect = GetVisualRect(hwnd);
        bool coversMonitor = rect.Left <= monitor.MonitorRect.Left + 2 &&
                             rect.Top <= monitor.MonitorRect.Top + 2 &&
                             rect.Right >= monitor.MonitorRect.Right - 2 &&
                             rect.Bottom >= monitor.MonitorRect.Bottom - 2;
        if (!coversMonitor)
            return false;

        long style = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_STYLE).ToInt64();
        bool borderless = (style & NativeMethods.WS_CAPTION) == 0;
        if (borderless)
            return true;

        if (NativeMethods.IsZoomed(hwnd))
        {
            // Normal maximized windows stop at WorkArea; fullscreen windows cover the taskbar too.
            return monitor.MonitorRect.Height > monitor.WorkArea.Height + 4 ||
                   monitor.MonitorRect.Width > monitor.WorkArea.Width + 4;
        }

        return monitor.MonitorRect.Height > monitor.WorkArea.Height + 4 ||
               monitor.MonitorRect.Width > monitor.WorkArea.Width + 4;
    }

    public static bool IsD3DFullscreenActive()
    {
        if (NativeMethods.SHQueryUserNotificationState(out int state) == 0)
        {
            // 2 = QUNS_BUSY, 3 = QUNS_RUNNING_D3D_FULL_SCREEN, 4 = QUNS_PRESENTATION_MODE
            return state is 2 or 3 or 4;
        }
        return false;
    }

    public static void ForceForegroundWindow(IntPtr targetHwnd)
    {
        if (!NativeMethods.IsWindow(targetHwnd)) return;

        if (NativeMethods.IsIconic(targetHwnd))
        {
            NativeMethods.ShowWindow(targetHwnd, NativeMethods.SW_RESTORE);
        }

        IntPtr foregroundHwnd = NativeMethods.GetForegroundWindow();
        if (foregroundHwnd == targetHwnd) return;

        uint currentThread = NativeMethods.GetCurrentThreadId();
        uint foregroundThread = foregroundHwnd != IntPtr.Zero
            ? NativeMethods.GetWindowThreadProcessId(foregroundHwnd, out _)
            : 0;
        uint targetThread = NativeMethods.GetWindowThreadProcessId(targetHwnd, out _);

        bool attachedForeground = false;
        bool attachedTarget = false;

        try
        {
            if (foregroundThread != 0 && foregroundThread != currentThread)
                attachedForeground = NativeMethods.AttachThreadInput(currentThread, foregroundThread, true);

            if (targetThread != 0 && targetThread != currentThread)
                attachedTarget = NativeMethods.AttachThreadInput(currentThread, targetThread, true);

            NativeMethods.BringWindowToTop(targetHwnd);
            if (!NativeMethods.SetForegroundWindow(targetHwnd))
            {
                // Fallback: synthetic Alt key tap to satisfy foreground lock when permitted
                var inputs = new NativeMethods.INPUT[]
                {
                    new()
                    {
                        type = NativeMethods.INPUT_KEYBOARD,
                        U = new NativeMethods.InputUnion
                        {
                            ki = new NativeMethods.KEYBDINPUT { wVk = NativeMethods.VK_MENU }
                        }
                    },
                    new()
                    {
                        type = NativeMethods.INPUT_KEYBOARD,
                        U = new NativeMethods.InputUnion
                        {
                            ki = new NativeMethods.KEYBDINPUT { wVk = NativeMethods.VK_MENU, dwFlags = NativeMethods.KEYEVENTF_KEYUP }
                        }
                    }
                };
                NativeMethods.SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<NativeMethods.INPUT>());
                NativeMethods.BringWindowToTop(targetHwnd);
                NativeMethods.SetForegroundWindow(targetHwnd);
            }
        }
        finally
        {
            if (attachedTarget)
                NativeMethods.AttachThreadInput(currentThread, targetThread, false);
            if (attachedForeground)
                NativeMethods.AttachThreadInput(currentThread, foregroundThread, false);
        }
    }

    public static void ApplyRegionClip(IntPtr hwnd, NativeMethods.RECT rawTarget, NativeMethods.RECT allowedVisualClip)
    {
        int left = Math.Max(0, allowedVisualClip.Left - rawTarget.Left);
        int top = Math.Max(0, allowedVisualClip.Top - rawTarget.Top);
        int right = Math.Max(left + 1, allowedVisualClip.Right - rawTarget.Left);
        int bottom = Math.Max(top + 1, allowedVisualClip.Bottom - rawTarget.Top);

        IntPtr rgn = NativeMethods.CreateRectRgn(left, top, right, bottom);
        if (rgn != IntPtr.Zero)
        {
            // System owns rgn after SetWindowRgn succeeds
            if (NativeMethods.SetWindowRgn(hwnd, rgn, true) == 0)
            {
                // Only delete if failed (rare)
            }
        }
    }

    public static void ClearRegionClip(IntPtr hwnd)
    {
        if (NativeMethods.IsWindow(hwnd))
        {
            NativeMethods.SetWindowRgn(hwnd, IntPtr.Zero, true);
        }
    }

    public static ImageSource? GetWindowIcon(IntPtr hwnd)
    {
        if (!NativeMethods.IsWindow(hwnd)) return null;

        IntPtr hIcon = IntPtr.Zero;
        foreach (int iconType in new[] { NativeMethods.ICON_BIG, NativeMethods.ICON_SMALL2, NativeMethods.ICON_SMALL })
        {
            if (NativeMethods.SendMessageTimeout(
                    hwnd,
                    NativeMethods.WM_GETICON,
                    (IntPtr)iconType,
                    IntPtr.Zero,
                    NativeMethods.SMTO_ABORTIFHUNG,
                    50,
                    out IntPtr result) != IntPtr.Zero && result != IntPtr.Zero)
            {
                hIcon = result;
                break;
            }
        }

        if (hIcon == IntPtr.Zero)
            hIcon = NativeMethods.GetClassLongPtr(hwnd, NativeMethods.GCLP_HICON);
        if (hIcon == IntPtr.Zero)
            hIcon = NativeMethods.GetClassLongPtr(hwnd, NativeMethods.GCLP_HICONSM);

        if (hIcon != IntPtr.Zero)
        {
            try
            {
                var src = Imaging.CreateBitmapSourceFromHIcon(
                    hIcon,
                    Int32Rect.Empty,
                    BitmapSizeOptions.FromEmptyOptions());
                src.Freeze();
                return src;
            }
            catch
            {
                // Fall back to process executable icon
            }
        }

        try
        {
            NativeMethods.GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid != 0)
            {
                string? exe = GetProcessExePath(pid);
                if (!string.IsNullOrEmpty(exe))
                {
                    using var assoc = Icon.ExtractAssociatedIcon(exe);
                    if (assoc != null)
                    {
                        var src = Imaging.CreateBitmapSourceFromHIcon(
                            assoc.Handle,
                            Int32Rect.Empty,
                            BitmapSizeOptions.FromEmptyOptions());
                        src.Freeze();
                        return src;
                    }
                }
            }
        }
        catch
        {
            // Ignore access-denied on protected/elevated processes
        }

        return null;
    }

    private static string? GetProcessExePath(uint pid)
    {
        IntPtr hProc = NativeMethods.OpenProcess(NativeMethods.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (hProc != IntPtr.Zero)
        {
            try
            {
                var sb = new StringBuilder(1024);
                uint size = (uint)sb.Capacity;
                if (NativeMethods.QueryFullProcessImageName(hProc, 0, sb, ref size))
                    return sb.ToString();
            }
            finally
            {
                NativeMethods.CloseHandle(hProc);
            }
        }

        try
        {
            using var proc = Process.GetProcessById((int)pid);
            return proc.MainModule?.FileName;
        }
        catch
        {
            return null;
        }
    }
}
