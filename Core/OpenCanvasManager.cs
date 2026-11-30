using System.Windows.Threading;
using WindowsOpenCanvas.Configuration;
using WindowsOpenCanvas.Platform;
using WindowsOpenCanvas.UI;

namespace WindowsOpenCanvas.Core;

internal sealed class OpenCanvasManager : IDisposable
{
    private readonly Dispatcher _dispatcher;
    private readonly SettingsService _settingsService;
    private readonly WinEventListener _winEvents;
    private readonly LayoutEngine _layoutEngine;
    private readonly TransitionAnimator _animator;
    private readonly HoverSwitchController _hoverController;
    private readonly StripOverlayManager _stripOverlays;
    private readonly DispatcherTimer _autoRescanTimer;
    private readonly uint _currentPid;

    private readonly Dictionary<IntPtr, ManagedWindow> _windows = new();
    private readonly Dictionary<IntPtr, IntPtr> _activePerMonitor = new();
    private int _nextSequenceId;
    private Guid? _lastDesktopId;
    private bool _engineActive;
    private bool _hiddenForFullscreen;
    private DateTime _suppressForegroundUntilUtc = DateTime.MinValue;

    public AppSettings Settings { get; private set; }
    public event Action? StateChanged;

    public OpenCanvasManager(Dispatcher dispatcher, SettingsService settingsService)
    {
        _dispatcher = dispatcher;
        _settingsService = settingsService;
        Settings = _settingsService.Load();
        _currentPid = (uint)Environment.ProcessId;

        _winEvents = new WinEventListener();
        _layoutEngine = new LayoutEngine();
        _animator = new TransitionAnimator(_dispatcher);
        _hoverController = new HoverSwitchController(
            _dispatcher,
            () => _animator.IsInCooldown,
            () => _windows.Values.ToList(),
            () => NativeMethods.GetForegroundWindow(),
            () => Settings);
        _stripOverlays = new StripOverlayManager(hwnd => RunOnUi(() => ActivateWindow(hwnd)));
        _autoRescanTimer = new DispatcherTimer(DispatcherPriority.Background, _dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(1500)
        };
        _autoRescanTimer.Tick += (_, _) =>
        {
            if (_engineActive && Settings.Enabled && Settings.AutoManageNewWindows && !_animator.IsAnimating)
            {
                ScanEligibleWindows(relayoutIfEnabled: true, notifyOnlyIfChanged: true);
            }
        };

        WireEvents();
    }

    private void WireEvents()
    {
        _winEvents.ForegroundChanged += hwnd => RunOnUi(() => OnForegroundChanged(hwnd));
        _winEvents.WindowShownOrCreated += hwnd => RunOnUi(() => OnWindowShown(hwnd));
        _winEvents.WindowDestroyedOrHidden += hwnd => RunOnUi(() => OnWindowClosedOrHidden(hwnd));
        _winEvents.WindowMinimized += hwnd => RunOnUi(() => OnWindowMinimized(hwnd, true));
        _winEvents.WindowRestored += hwnd => RunOnUi(() => OnWindowMinimized(hwnd, false));
        _winEvents.WindowMoveSizeEnded += hwnd => RunOnUi(() => OnWindowMoveSizeEnded(hwnd));
        _winEvents.WindowTitleChanged += hwnd => RunOnUi(() => OnWindowTitleChanged(hwnd));

        _hoverController.HoverSwitchRequested += hwnd => RunOnUi(() => ActivateWindow(hwnd));
        _hoverController.FullscreenCheckRequested += CheckFullscreenOverlayVisibility;
        _animator.AnimationStarted += () => _stripOverlays.HideAll();
        _animator.AnimationCompleted += RefreshStripOverlays;
    }

    public void Start()
    {
        _winEvents.Start();
        ScanEligibleWindows(relayoutIfEnabled: false);
        _engineActive = Settings.Enabled;

        if (_engineActive)
        {
            _hoverController.Start();
            _autoRescanTimer.Start();
            RelayoutAllMonitors();
        }
    }

    public bool IsMonitorEnabled(MonitorBounds mon) =>
        Settings.EnabledMonitorIds.Count == 0 ||
        Settings.EnabledMonitorIds.Contains(mon.DeviceName, StringComparer.OrdinalIgnoreCase);

    public bool IsCurrentVirtualDesktopEnabled()
    {
        if (Settings.EnabledVirtualDesktopIds.Count == 0)
            return true;

        var current = VirtualDesktopHelper.GetCurrentDesktopId();
        return current == null || Settings.EnabledVirtualDesktopIds.Contains(current.Value);
    }

    public void UpdateSettings(AppSettings updated)
    {
        bool wasActive = _engineActive;
        Settings = updated;
        _settingsService.Save(Settings);

        if (wasActive && !Settings.Enabled)
        {
            _engineActive = false;
            _hoverController.Stop();
            _autoRescanTimer.Stop();
            RestoreAllWindows();
        }
        else if (!wasActive && Settings.Enabled)
        {
            _engineActive = true;
            ScanEligibleWindows(relayoutIfEnabled: false);
            _hoverController.Start();
            _autoRescanTimer.Start();
            RelayoutAllMonitors();
        }
        else if (Settings.Enabled)
        {
            RestoreDisabledMonitorWindows();
            ScanEligibleWindows(relayoutIfEnabled: false);
            EnforceMaxManagedWindows();
            RelayoutAllMonitors();
        }

        StateChanged?.Invoke();
    }

    public void SetEnabled(bool enabled)
    {
        if (_engineActive == enabled && Settings.Enabled == enabled) return;
        Settings.Enabled = enabled;
        _settingsService.Save(Settings);

        if (enabled)
        {
            _engineActive = true;
            ScanEligibleWindows(relayoutIfEnabled: false);
            _hoverController.Start();
            _autoRescanTimer.Start();
            EnforceMaxManagedWindows();
            RelayoutAllMonitors();
        }
        else
        {
            _engineActive = false;
            _hoverController.Stop();
            _autoRescanTimer.Stop();
            RestoreAllWindows();
        }

        StateChanged?.Invoke();
    }

    public void ActivateAndRelayout()
    {
        if (!Settings.Enabled)
        {
            Settings.Enabled = true;
            _settingsService.Save(Settings);
        }

        _engineActive = true;
        _hoverController.Start();
        _autoRescanTimer.Start();
        ScanEligibleWindows(relayoutIfEnabled: false);
        EnforceMaxManagedWindows();
        RelayoutAllMonitors();
        StateChanged?.Invoke();
    }

    public void ResetToDefaults()
    {
        if (_engineActive)
        {
            _hoverController.Stop();
            _autoRescanTimer.Stop();
            _engineActive = false;
            RestoreAllWindows();
        }

        foreach (var win in _windows.Values)
        {
            win.PinnedSide = null;
            win.CustomOrder = 0;
        }

        Settings = new AppSettings();
        _settingsService.Save(Settings);
        ScanEligibleWindows(relayoutIfEnabled: false);

        if (Settings.Enabled)
        {
            _engineActive = true;
            _hoverController.Start();
            _autoRescanTimer.Start();
            RelayoutAllMonitors();
        }

        StateChanged?.Invoke();
    }

    public IReadOnlyList<ManagedWindow> GetManagedWindows() =>
        _windows.Values
            .OrderBy(w => w.CustomOrder)
            .ThenByDescending(w => w.LastActiveUtc)
            .ToList();

    public bool IsWindowActive(ManagedWindow win) =>
        _activePerMonitor.TryGetValue(win.MonitorHandle, out var activeHwnd) && activeHwnd == win.Hwnd;

    public void MoveWindowOrder(IntPtr hwnd, int delta)
    {
        var list = GetManagedWindows().ToList();
        int idx = list.FindIndex(w => w.Hwnd == hwnd);
        if (idx < 0) return;

        int newIdx = Math.Clamp(idx + delta, 0, list.Count - 1);
        if (newIdx == idx) return;

        var item = list[idx];
        list.RemoveAt(idx);
        list.Insert(newIdx, item);

        for (int i = 0; i < list.Count; i++)
        {
            list[i].CustomOrder = i;
        }

        if (Settings.Enabled)
            RelayoutAllMonitors();
        StateChanged?.Invoke();
    }

    private void EnforceMaxManagedWindows()
    {
        int max = Math.Max(1, Settings.MaxManagedWindows);
        var groups = _windows.Values
            .Where(w => w.IsManaged && !w.IsMinimized)
            .GroupBy(w => (w.MonitorHandle, w.VirtualDesktopId))
            .ToList();

        foreach (var group in groups)
        {
            var ordered = group
                .OrderByDescending(IsWindowActive)
                .ThenByDescending(w => w.LastActiveUtc)
                .ToList();

            for (int i = max; i < ordered.Count; i++)
            {
                var excess = ordered[i];
                RestoreSingleWindow(excess);
                _windows.Remove(excess.Hwnd);
            }
        }
    }

    public void ReorderWindow(IntPtr sourceHwnd, IntPtr targetHwnd, EdgeSide? targetSide = null)
    {
        if (!_windows.TryGetValue(sourceHwnd, out var source)) return;

        if (targetSide.HasValue)
        {
            source.PinnedSide = targetSide.Value;
        }

        if (sourceHwnd != targetHwnd)
        {
            var list = GetManagedWindows().ToList();
            int oldIdx = list.FindIndex(w => w.Hwnd == sourceHwnd);
            int targetIdx = list.FindIndex(w => w.Hwnd == targetHwnd);
            if (oldIdx >= 0 && targetIdx >= 0)
            {
                list.RemoveAt(oldIdx);
                list.Insert(targetIdx, source);
                for (int i = 0; i < list.Count; i++)
                {
                    list[i].CustomOrder = i;
                }
            }
        }

        if (Settings.Enabled && VirtualDesktopHelper.IsOnCurrentVirtualDesktop(sourceHwnd))
            RelayoutAllMonitors();
        StateChanged?.Invoke();
    }

    public void ScanEligibleWindows(bool relayoutIfEnabled = true, bool notifyOnlyIfChanged = false)
    {
        var monitors = MonitorService.GetAllMonitors();
        var discovered = new List<IntPtr>();
        bool changed = false;

        NativeMethods.EnumWindows((hwnd, _) =>
        {
            discovered.Add(hwnd);
            return true;
        }, IntPtr.Zero);

        foreach (var dead in _windows.Keys.Where(h => !NativeMethods.IsWindow(h) || !NativeMethods.IsWindowVisible(h)).ToList())
        {
            if (_windows.TryGetValue(dead, out var deadWin) &&
                _activePerMonitor.TryGetValue(deadWin.MonitorHandle, out var activeHwnd) &&
                activeHwnd == dead)
            {
                _activePerMonitor.Remove(deadWin.MonitorHandle);
            }
            _windows.Remove(dead);
            changed = true;
        }

        foreach (var hwnd in discovered)
        {
            if (_windows.TryGetValue(hwnd, out var existing))
            {
                bool nowMinimized = NativeMethods.IsIconic(hwnd);
                if (existing.IsMinimized != nowMinimized)
                {
                    existing.IsMinimized = nowMinimized;
                    if (nowMinimized)
                    {
                        existing.ExposedStripRect = default;
                        if (existing.HasRegionClip)
                        {
                            WindowHelper.ClearRegionClip(hwnd);
                            existing.HasRegionClip = false;
                        }
                    }
                    changed = true;
                }

                var currentMon = MonitorService.GetMonitorForWindow(hwnd, monitors);
                if (currentMon != null && WindowHelper.IsFullscreenOnMonitor(hwnd, currentMon))
                {
                    if (_activePerMonitor.TryGetValue(existing.MonitorHandle, out var activeHwnd) && activeHwnd == hwnd)
                        _activePerMonitor.Remove(existing.MonitorHandle);
                    _windows.Remove(hwnd);
                    changed = true;
                    continue;
                }

                if (currentMon != null && existing.MonitorHandle != currentMon.Handle && IsMonitorEnabled(currentMon))
                {
                    existing.MonitorHandle = currentMon.Handle;
                    changed = true;
                }

                var currentDesktopId = VirtualDesktopHelper.GetWindowDesktopId(hwnd);
                if (currentDesktopId.HasValue && existing.VirtualDesktopId != currentDesktopId)
                {
                    existing.VirtualDesktopId = currentDesktopId;
                    changed = true;
                }
                continue;
            }

            if (TryTrackWindow(hwnd, monitors, respectMaxLimit: true))
                changed = true;
        }

        var fg = NativeMethods.GetForegroundWindow();
        if (_windows.TryGetValue(fg, out var fgWin))
        {
            if (!_activePerMonitor.TryGetValue(fgWin.MonitorHandle, out var curActive) || curActive != fgWin.Hwnd)
            {
                fgWin.LastActiveUtc = DateTime.UtcNow;
                _activePerMonitor[fgWin.MonitorHandle] = fgWin.Hwnd;
            }
        }

        if (relayoutIfEnabled && changed && Settings.Enabled)
        {
            EnforceMaxManagedWindows();
            RelayoutAllMonitors();
        }

        if (!notifyOnlyIfChanged || changed)
        {
            StateChanged?.Invoke();
        }
    }

    public void ActivateWindow(IntPtr hwnd)
    {
        if (!_windows.TryGetValue(hwnd, out var target)) return;
        if (!IsCurrentVirtualDesktopEnabled() || !VirtualDesktopHelper.IsOnCurrentVirtualDesktop(hwnd))
            return;

        if (!NativeMethods.IsWindow(hwnd))
        {
            _windows.Remove(hwnd);
            RelayoutAllMonitors();
            StateChanged?.Invoke();
            return;
        }

        _suppressForegroundUntilUtc = DateTime.UtcNow.AddMilliseconds(Math.Max(300, Settings.AnimationDurationMs + 200));
        WindowHelper.ForceForegroundWindow(hwnd);

        PromoteWindow(target);
    }

    public void SetWindowSide(IntPtr hwnd, EdgeSide? side)
    {
        if (!_windows.TryGetValue(hwnd, out var win)) return;
        win.PinnedSide = side;
        if (Settings.Enabled && VirtualDesktopHelper.IsOnCurrentVirtualDesktop(hwnd))
            RelayoutAllMonitors();
        StateChanged?.Invoke();
    }

    public void SetMainWindowForDesktop(IntPtr hwnd)
    {
        if (!_windows.TryGetValue(hwnd, out var win)) return;
        win.PinnedSide = null;
        win.LastActiveUtc = DateTime.UtcNow;
        _activePerMonitor[win.MonitorHandle] = win.Hwnd;

        if (Settings.Enabled && VirtualDesktopHelper.IsOnCurrentVirtualDesktop(hwnd))
        {
            ActivateWindow(hwnd);
        }
        else
        {
            StateChanged?.Invoke();
        }
    }

    public IReadOnlyList<WindowLayoutPlan> GetPreviewLayout(MonitorBounds monitor, Guid? virtualDesktopId)
    {
        var onDesktop = _windows.Values
            .Where(w => w.MonitorHandle == monitor.Handle && w.IsManaged && !w.IsMinimized && NativeMethods.IsWindow(w.Hwnd))
            .Where(w => virtualDesktopId == null || w.VirtualDesktopId == null || w.VirtualDesktopId == virtualDesktopId)
            .ToList();

        if (onDesktop.Count == 0)
            return Array.Empty<WindowLayoutPlan>();

        ManagedWindow? active = null;
        if (_activePerMonitor.TryGetValue(monitor.Handle, out var activeHwnd))
        {
            active = onDesktop.FirstOrDefault(w => w.Hwnd == activeHwnd);
        }
        active ??= onDesktop.OrderByDescending(w => w.LastActiveUtc).First();

        return _layoutEngine.ComputeLayout(monitor, onDesktop, active, null, Settings);
    }

    public void RemoveWindow(IntPtr hwnd)
    {
        if (!_windows.TryGetValue(hwnd, out var win)) return;
        RestoreSingleWindow(win);
        win.IsManaged = false;
        _windows.Remove(hwnd);
        if (Settings.Enabled)
            RelayoutAllMonitors();
        StateChanged?.Invoke();
    }

    public void ExcludeProcess(string processName)
    {
        if (string.IsNullOrWhiteSpace(processName)) return;
        if (!Settings.ExcludedProcesses.Any(p => string.Equals(p, processName, StringComparison.OrdinalIgnoreCase)))
        {
            Settings.ExcludedProcesses.Add(processName);
            _settingsService.Save(Settings);
        }

        var toRemove = _windows.Values
            .Where(w => string.Equals(w.ProcessName, processName, StringComparison.OrdinalIgnoreCase))
            .Select(w => w.Hwnd)
            .ToList();

        foreach (var hwnd in toRemove)
        {
            if (_windows.TryGetValue(hwnd, out var w))
            {
                RestoreSingleWindow(w);
                _windows.Remove(hwnd);
            }
        }

        if (Settings.Enabled)
            RelayoutAllMonitors();
        StateChanged?.Invoke();
    }

    public void RemoveExclusion(string processName)
    {
        Settings.ExcludedProcesses.RemoveAll(p => string.Equals(p, processName, StringComparison.OrdinalIgnoreCase));
        _settingsService.Save(Settings);
        ScanEligibleWindows();
        if (Settings.Enabled)
            RelayoutAllMonitors();
        StateChanged?.Invoke();
    }

    public void RestoreAllWindows()
    {
        _animator.Stop();
        _stripOverlays.HideAll();
        // Restore least-recent first so the most-recent active window ends up on top
        foreach (var win in _windows.Values.OrderBy(w => w.LastActiveUtc))
        {
            RestoreSingleWindow(win);
        }
    }

    private void RestoreDisabledMonitorWindows()
    {
        var monitors = MonitorService.GetAllMonitors();
        var enabledHandles = monitors.Where(IsMonitorEnabled).Select(m => m.Handle).ToHashSet();

        foreach (var kvp in _windows.ToList())
        {
            if (!enabledHandles.Contains(kvp.Value.MonitorHandle))
            {
                RestoreSingleWindow(kvp.Value);
                _windows.Remove(kvp.Key);
            }
        }
    }

    private static void RestoreSingleWindow(ManagedWindow win)
    {
        if (!NativeMethods.IsWindow(win.Hwnd)) return;

        if (win.HasRegionClip)
        {
            WindowHelper.ClearRegionClip(win.Hwnd);
            win.HasRegionClip = false;
        }

        if (win.IsMinimized) return;

        var insets = WindowHelper.GetDwmInsets(win.Hwnd);
        var raw = WindowHelper.VisualToRawRect(win.OriginalRect, insets);
        NativeMethods.SetWindowPos(
            win.Hwnd,
            IntPtr.Zero,
            raw.Left,
            raw.Top,
            Math.Max(100, raw.Width),
            Math.Max(100, raw.Height),
            NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE);

        if (win.WasMaximized)
        {
            NativeMethods.ShowWindow(win.Hwnd, NativeMethods.SW_MAXIMIZE);
        }
    }

    private void OnForegroundChanged(IntPtr hwnd)
    {
        if (!Settings.Enabled || DateTime.UtcNow < _suppressForegroundUntilUtc) return;

        var currentDesktop = VirtualDesktopHelper.GetCurrentDesktopId();
        if (currentDesktop != _lastDesktopId)
        {
            _lastDesktopId = currentDesktop;
            foreach (var w in _windows.Values)
            {
                w.ExposedStripRect = default;
            }

            if (!IsCurrentVirtualDesktopEnabled())
            {
                _stripOverlays.HideAll();
                StateChanged?.Invoke();
                return;
            }

            ScanEligibleWindows();
        }

        if (!IsCurrentVirtualDesktopEnabled()) return;

        if (!_windows.TryGetValue(hwnd, out var win))
        {
            if (Settings.AutoManageNewWindows)
            {
                var monitors = MonitorService.GetAllMonitors();
                if (TryTrackWindow(hwnd, monitors, respectMaxLimit: true))
                {
                    win = _windows[hwnd];
                }
            }
        }

        if (win == null)
        {
            // Hide topmost strip overlays when Start Menu, Alt+Tab, or an unmanaged window takes focus
            _stripOverlays.HideAll();
            return;
        }

        if (_activePerMonitor.TryGetValue(win.MonitorHandle, out var currentActive))
        {
            if (currentActive == hwnd)
            {
                RefreshStripOverlays();
                return;
            }
            if (!Settings.IsClickEnabled) return;
        }

        PromoteWindow(win);
    }

    private void PromoteWindow(ManagedWindow target)
    {
        if (!IsCurrentVirtualDesktopEnabled())
            return;

        if (Settings.CurrentVirtualDesktopOnly && !VirtualDesktopHelper.IsOnCurrentVirtualDesktop(target.Hwnd))
            return;

        var monitors = MonitorService.GetAllMonitors();
        var mon = MonitorService.GetMonitorForWindow(target.Hwnd, monitors);
        if (mon == null || !IsMonitorEnabled(mon)) return;

        if (WindowHelper.IsD3DFullscreenActive() || WindowHelper.IsFullscreenOnMonitor(target.Hwnd, mon))
            return;

        EdgeSide? incomingSide = target.AssignedSide;
        target.MonitorHandle = mon.Handle;
        target.IsMinimized = NativeMethods.IsIconic(target.Hwnd);
        target.LastActiveUtc = DateTime.UtcNow;
        _activePerMonitor[mon.Handle] = target.Hwnd;

        RelayoutMonitor(mon, target, incomingSide);
        StateChanged?.Invoke();
    }

    private void OnWindowShown(IntPtr hwnd)
    {
        if (!Settings.Enabled || !Settings.AutoManageNewWindows) return;
        if (_windows.ContainsKey(hwnd)) return;

        var monitors = MonitorService.GetAllMonitors();
        if (TryTrackWindow(hwnd, monitors, respectMaxLimit: true))
        {
            // Promote if it is already the foreground window; otherwise let OnForegroundChanged promote it
            // so newly opened apps aren't pushed into an edge strip before receiving focus.
            if (NativeMethods.GetForegroundWindow() == hwnd && _windows.TryGetValue(hwnd, out var win))
            {
                PromoteWindow(win);
            }
            StateChanged?.Invoke();
        }
    }

    private void OnWindowClosedOrHidden(IntPtr hwnd)
    {
        if (!_windows.TryGetValue(hwnd, out var closedWin)) return;
        if (NativeMethods.IsWindow(hwnd) && NativeMethods.IsWindowVisible(hwnd)) return;

        if (_activePerMonitor.TryGetValue(closedWin.MonitorHandle, out var activeHwnd) && activeHwnd == hwnd)
        {
            _activePerMonitor.Remove(closedWin.MonitorHandle);
        }

        _windows.Remove(hwnd);
        if (Settings.Enabled)
            RelayoutAllMonitors();
        StateChanged?.Invoke();
    }

    private void OnWindowMinimized(IntPtr hwnd, bool minimized)
    {
        if (!_windows.TryGetValue(hwnd, out var win)) return;
        win.IsMinimized = minimized;
        if (minimized)
        {
            win.ExposedStripRect = default;
            if (win.HasRegionClip)
            {
                WindowHelper.ClearRegionClip(win.Hwnd);
                win.HasRegionClip = false;
            }
        }
        else
        {
            win.LastActiveUtc = DateTime.UtcNow;
            _activePerMonitor[win.MonitorHandle] = win.Hwnd;
            EnforceMaxManagedWindows();
        }

        if (Settings.Enabled)
            RelayoutAllMonitors();
        StateChanged?.Invoke();
    }

    private void OnWindowMoveSizeEnded(IntPtr hwnd)
    {
        if (!Settings.Enabled || _animator.IsAnimating) return;
        if (!_windows.TryGetValue(hwnd, out var win)) return;

        var monitors = MonitorService.GetAllMonitors();
        var mon = MonitorService.GetMonitorForWindow(hwnd, monitors);
        if (mon != null)
        {
            if (!IsMonitorEnabled(mon))
            {
                RemoveWindow(hwnd);
                return;
            }

            win.MonitorHandle = mon.Handle;
            if (_activePerMonitor.TryGetValue(mon.Handle, out var activeHwnd) && activeHwnd == hwnd)
            {
                RelayoutMonitor(mon, win, null);
            }
        }
    }

    private void OnWindowTitleChanged(IntPtr hwnd)
    {
        if (_windows.TryGetValue(hwnd, out var win))
        {
            string title = WindowHelper.GetWindowTitle(hwnd);
            if (!string.IsNullOrWhiteSpace(title) && title != win.Title)
            {
                win.Title = title;
                StateChanged?.Invoke();
            }
        }
    }

    private bool TryTrackWindow(IntPtr hwnd, IReadOnlyList<MonitorBounds> monitors, bool respectMaxLimit)
    {
        if (!WindowHelper.IsEligibleWindow(hwnd, _currentPid, Settings.ExcludedProcesses, out string proc, out string title))
            return false;

        var desktops = VirtualDesktopHelper.GetVirtualDesktops();
        Guid? desktopId = VirtualDesktopHelper.GetWindowDesktopId(hwnd);
        string desktopName = desktops.FirstOrDefault(d => d.Id == desktopId)?.Name ?? "Desktop 1";

        var mon = MonitorService.GetMonitorForWindow(hwnd, monitors);
        if (mon == null || !IsMonitorEnabled(mon)) return false;

        if (respectMaxLimit)
        {
            int countOnMonitorDesktop = _windows.Values.Count(w =>
                w.MonitorHandle == mon.Handle &&
                w.VirtualDesktopId == desktopId &&
                !w.IsMinimized);
            if (countOnMonitorDesktop >= Settings.MaxManagedWindows)
                return false;
        }

        if (WindowHelper.IsD3DFullscreenActive() || WindowHelper.IsFullscreenOnMonitor(hwnd, mon))
            return false;

        var visualRect = WindowHelper.GetVisualRect(hwnd);
        bool wasMax = NativeMethods.IsZoomed(hwnd);

        var managed = new ManagedWindow(hwnd, proc, title, mon.Handle, visualRect, wasMax)
        {
            SequenceId = ++_nextSequenceId,
            IsMinimized = NativeMethods.IsIconic(hwnd),
            VirtualDesktopId = desktopId,
            VirtualDesktopName = desktopName
        };

        _windows[hwnd] = managed;
        return true;
    }

    private void RelayoutAllMonitors()
    {
        if (!Settings.Enabled || !IsCurrentVirtualDesktopEnabled() || WindowHelper.IsD3DFullscreenActive()) return;

        var monitors = MonitorService.GetAllMonitors();
        var allPlans = new List<WindowLayoutPlan>();

        foreach (var mon in monitors)
        {
            if (!IsMonitorEnabled(mon)) continue;

            var onMon = _windows.Values
                .Where(w => w.MonitorHandle == mon.Handle && w.IsManaged && !w.IsMinimized && NativeMethods.IsWindow(w.Hwnd))
                .Where(w => !Settings.CurrentVirtualDesktopOnly || VirtualDesktopHelper.IsOnCurrentVirtualDesktop(w.Hwnd))
                .ToList();

            if (onMon.Count == 0) continue;

            ManagedWindow? active = null;
            if (_activePerMonitor.TryGetValue(mon.Handle, out var activeHwnd))
            {
                active = onMon.FirstOrDefault(w => w.Hwnd == activeHwnd);
            }
            active ??= onMon.OrderByDescending(w => w.LastActiveUtc).First();

            if (WindowHelper.IsFullscreenOnMonitor(active.Hwnd, mon))
                continue;

            _activePerMonitor[mon.Handle] = active.Hwnd;

            var plans = _layoutEngine.ComputeLayout(mon, onMon, active, null, Settings);
            allPlans.AddRange(plans);
        }

        if (allPlans.Count == 0)
        {
            _stripOverlays.HideAll();
            return;
        }

        _animator.AnimateTo(allPlans, Settings);
    }

    private void RelayoutMonitor(MonitorBounds mon, ManagedWindow active, EdgeSide? incomingSide)
    {
        if (!Settings.Enabled || !IsMonitorEnabled(mon)) return;

        var onMon = _windows.Values
            .Where(w => w.MonitorHandle == mon.Handle && w.IsManaged && !w.IsMinimized && NativeMethods.IsWindow(w.Hwnd))
            .Where(w => !Settings.CurrentVirtualDesktopOnly || VirtualDesktopHelper.IsOnCurrentVirtualDesktop(w.Hwnd))
            .ToList();

        var plans = _layoutEngine.ComputeLayout(mon, onMon, active, incomingSide, Settings);
        _animator.AnimateTo(plans, Settings);
    }

    private void RunOnUi(Action action)
    {
        if (_dispatcher.CheckAccess())
            action();
        else
            _dispatcher.BeginInvoke(action);
    }

    private void CheckFullscreenOverlayVisibility()
    {
        if (!_engineActive || !Settings.Enabled || _animator.IsAnimating)
            return;

        bool isFullscreen = IsForegroundFullscreen();
        if (isFullscreen)
        {
            if (!_hiddenForFullscreen)
            {
                _hiddenForFullscreen = true;
                _stripOverlays.HideAll();
            }
        }
        else if (_hiddenForFullscreen)
        {
            _hiddenForFullscreen = false;
            ScanEligibleWindows(relayoutIfEnabled: false, notifyOnlyIfChanged: true);
            RelayoutAllMonitors();
        }
    }

    private static bool IsForegroundFullscreen()
    {
        if (WindowHelper.IsD3DFullscreenActive())
            return true;

        IntPtr fg = NativeMethods.GetForegroundWindow();
        if (fg == IntPtr.Zero) return false;

        var monitors = MonitorService.GetAllMonitors();
        var mon = MonitorService.GetMonitorForWindow(fg, monitors);
        return mon != null && WindowHelper.IsFullscreenOnMonitor(fg, mon);
    }

    private void RefreshStripOverlays()
    {
        if (!_engineActive || !Settings.Enabled || !IsCurrentVirtualDesktopEnabled() || WindowHelper.IsD3DFullscreenActive())
        {
            _stripOverlays.HideAll();
            return;
        }

        IntPtr fg = NativeMethods.GetForegroundWindow();
        var monitors = MonitorService.GetAllMonitors();
        var fgMon = fg != IntPtr.Zero ? MonitorService.GetMonitorForWindow(fg, monitors) : null;
        IntPtr fullscreenMonitorHandle = (fgMon != null && WindowHelper.IsFullscreenOnMonitor(fg, fgMon))
            ? fgMon.Handle
            : IntPtr.Zero;

        _hiddenForFullscreen = fullscreenMonitorHandle != IntPtr.Zero;

        var inactiveStrips = _windows.Values
            .Where(w => w.IsManaged && !w.IsMinimized && !IsWindowActive(w) && NativeMethods.IsWindow(w.Hwnd))
            .Where(w => w.MonitorHandle != fullscreenMonitorHandle)
            .Where(w => !Settings.CurrentVirtualDesktopOnly || VirtualDesktopHelper.IsOnCurrentVirtualDesktop(w.Hwnd))
            .ToList();

        _stripOverlays.UpdateOverlays(inactiveStrips);
    }

    public void Dispose()
    {
        _autoRescanTimer.Stop();
        _stripOverlays.Dispose();
        _hoverController.Dispose();
        _winEvents.Dispose();
        _animator.Dispose();
    }
}
