using System.Windows.Threading;
using WindowsOpenCanvas.Configuration;
using WindowsOpenCanvas.Platform;

namespace WindowsOpenCanvas.Core;

internal sealed class HoverSwitchController : IDisposable
{
    private readonly DispatcherTimer _pollTimer;
    private readonly Func<bool> _isBusyOrCoolingDown;
    private readonly Func<IReadOnlyList<ManagedWindow>> _getManagedWindows;
    private readonly Func<IntPtr> _getActiveHwnd;
    private readonly Func<AppSettings> _getSettings;

    private IntPtr _candidateHwnd;
    private DateTime _hoverStartedUtc;
    private bool _requireEnterActiveStage;
    private int _tickCount;

    public event Action<IntPtr>? HoverSwitchRequested;
    public event Action? FullscreenCheckRequested;

    public HoverSwitchController(
        Dispatcher dispatcher,
        Func<bool> isBusyOrCoolingDown,
        Func<IReadOnlyList<ManagedWindow>> getManagedWindows,
        Func<IntPtr> getActiveHwnd,
        Func<AppSettings> getSettings)
    {
        _isBusyOrCoolingDown = isBusyOrCoolingDown;
        _getManagedWindows = getManagedWindows;
        _getActiveHwnd = getActiveHwnd;
        _getSettings = getSettings;

        _pollTimer = new DispatcherTimer(DispatcherPriority.Input, dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(25)
        };
        _pollTimer.Tick += OnPollTick;
    }

    public void Start() => _pollTimer.Start();

    public void Stop()
    {
        _pollTimer.Stop();
        ResetCandidate();
        _requireEnterActiveStage = false;
    }

    private void OnPollTick(object? sender, EventArgs e)
    {
        var settings = _getSettings();
        if (!settings.Enabled)
        {
            ResetCandidate();
            _requireEnterActiveStage = false;
            return;
        }

        if (++_tickCount % 10 == 0)
        {
            FullscreenCheckRequested?.Invoke();
        }

        if (!settings.IsHoverEnabled)
        {
            ResetCandidate();
            _requireEnterActiveStage = false;
            return;
        }

        if (_isBusyOrCoolingDown())
        {
            ResetCandidate();
            return;
        }

        if (!NativeMethods.GetCursorPos(out var cursor))
            return;

        var windows = _getManagedWindows();
        IntPtr activeHwnd = _getActiveHwnd();

        var activeWindow = windows.FirstOrDefault(w => w.IsManaged && w.Hwnd == activeHwnd);
        if (activeWindow == null)
        {
            ResetCandidate();
            return;
        }

        // Anti-cascade lock: after a hover switch, require the cursor to actually move
        // into the active 70-90% stage before another hover switch can arm.
        if (_requireEnterActiveStage)
        {
            if (activeWindow.ExposedStripRect.Contains(cursor))
            {
                _requireEnterActiveStage = false;
            }
            return;
        }

        ManagedWindow? hoveredStrip = null;
        foreach (var w in windows)
        {
            if (!w.IsManaged || w.IsMinimized || w.Hwnd == activeHwnd)
                continue;

            if (!VirtualDesktopHelper.IsOnCurrentVirtualDesktop(w.Hwnd))
                continue;

            if (w.ExposedStripRect.Contains(cursor))
            {
                hoveredStrip = w;
                break;
            }
        }

        if (hoveredStrip == null)
        {
            ResetCandidate();
            return;
        }

        if (hoveredStrip.Hwnd != _candidateHwnd)
        {
            _candidateHwnd = hoveredStrip.Hwnd;
            _hoverStartedUtc = DateTime.UtcNow;
            return;
        }

        double hoveredMs = (DateTime.UtcNow - _hoverStartedUtc).TotalMilliseconds;
        if (hoveredMs >= Math.Max(100, settings.HoverDelayMs))
        {
            _requireEnterActiveStage = true;
            IntPtr target = _candidateHwnd;
            ResetCandidate();
            HoverSwitchRequested?.Invoke(target);
        }
    }

    private void ResetCandidate()
    {
        _candidateHwnd = IntPtr.Zero;
    }

    public void Dispose()
    {
        _pollTimer.Stop();
    }
}
