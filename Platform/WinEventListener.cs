namespace WindowsOpenCanvas.Platform;

internal sealed class WinEventListener : IDisposable
{
    private readonly List<IntPtr> _hooks = new();
    private readonly NativeMethods.WinEventDelegate _callback;

    public event Action<IntPtr>? ForegroundChanged;
    public event Action<IntPtr>? WindowShownOrCreated;
    public event Action<IntPtr>? WindowDestroyedOrHidden;
    public event Action<IntPtr>? WindowMinimized;
    public event Action<IntPtr>? WindowRestored;
    public event Action<IntPtr>? WindowMoveSizeEnded;
    public event Action<IntPtr>? WindowTitleChanged;

    public WinEventListener()
    {
        _callback = OnWinEvent;
    }

    public void Start()
    {
        if (_hooks.Count > 0) return;

        uint flags = NativeMethods.WINEVENT_OUTOFCONTEXT | NativeMethods.WINEVENT_SKIPOWNPROCESS;

        AddHook(NativeMethods.EVENT_SYSTEM_FOREGROUND, NativeMethods.EVENT_SYSTEM_FOREGROUND, flags);
        AddHook(NativeMethods.EVENT_SYSTEM_MOVESIZEEND, NativeMethods.EVENT_SYSTEM_MOVESIZEEND, flags);
        AddHook(NativeMethods.EVENT_SYSTEM_MINIMIZESTART, NativeMethods.EVENT_SYSTEM_MINIMIZEEND, flags);
        AddHook(NativeMethods.EVENT_OBJECT_CREATE, NativeMethods.EVENT_OBJECT_HIDE, flags);
        AddHook(NativeMethods.EVENT_OBJECT_NAMECHANGE, NativeMethods.EVENT_OBJECT_NAMECHANGE, flags);
    }

    private void AddHook(uint min, uint max, uint flags)
    {
        var hook = NativeMethods.SetWinEventHook(min, max, IntPtr.Zero, _callback, 0, 0, flags);
        if (hook != IntPtr.Zero)
        {
            _hooks.Add(hook);
        }
    }

    private void OnWinEvent(
        IntPtr hWinEventHook,
        uint eventType,
        IntPtr hwnd,
        int idObject,
        int idChild,
        uint dwEventThread,
        uint dwmsEventTime)
    {
        if (hwnd == IntPtr.Zero || idObject != NativeMethods.OBJID_WINDOW || idChild != 0)
            return;

        switch (eventType)
        {
            case NativeMethods.EVENT_SYSTEM_FOREGROUND:
                ForegroundChanged?.Invoke(hwnd);
                break;
            case NativeMethods.EVENT_OBJECT_CREATE:
            case NativeMethods.EVENT_OBJECT_SHOW:
                WindowShownOrCreated?.Invoke(hwnd);
                break;
            case NativeMethods.EVENT_OBJECT_DESTROY:
            case NativeMethods.EVENT_OBJECT_HIDE:
                WindowDestroyedOrHidden?.Invoke(hwnd);
                break;
            case NativeMethods.EVENT_SYSTEM_MINIMIZESTART:
                WindowMinimized?.Invoke(hwnd);
                break;
            case NativeMethods.EVENT_SYSTEM_MINIMIZEEND:
                WindowRestored?.Invoke(hwnd);
                break;
            case NativeMethods.EVENT_SYSTEM_MOVESIZEEND:
                WindowMoveSizeEnded?.Invoke(hwnd);
                break;
            case NativeMethods.EVENT_OBJECT_NAMECHANGE:
                WindowTitleChanged?.Invoke(hwnd);
                break;
        }
    }

    public void Dispose()
    {
        foreach (var hook in _hooks)
        {
            NativeMethods.UnhookWinEvent(hook);
        }
        _hooks.Clear();
    }
}
