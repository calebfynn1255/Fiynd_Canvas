using System.Windows.Media;
using WindowsOpenCanvas.Platform;

namespace WindowsOpenCanvas.Core;

internal enum EdgeSide
{
    Left,
    Right
}

internal sealed class ManagedWindow
{
    public IntPtr Hwnd { get; }
    public string ProcessName { get; set; }
    public string Title { get; set; }
    public IntPtr MonitorHandle { get; set; }
    public NativeMethods.RECT OriginalRect { get; set; }
    public bool WasMaximized { get; set; }
    public NativeMethods.RECT CurrentVisualRect { get; set; }
    public NativeMethods.RECT TargetVisualRect { get; set; }
    public NativeMethods.RECT ExposedStripRect { get; set; }
    public EdgeSide? AssignedSide { get; set; }
    public EdgeSide? LastSide { get; set; }
    public EdgeSide? PinnedSide { get; set; }
    public int CustomOrder { get; set; }
    public int SequenceId { get; init; }
    public Guid? VirtualDesktopId { get; set; }
    public string VirtualDesktopName { get; set; } = "Desktop 1";
    public DateTime LastActiveUtc { get; set; } = DateTime.UtcNow;
    public bool IsMinimized { get; set; }
    public bool IsManaged { get; set; } = true;
    public bool HasRegionClip { get; set; }
    public ImageSource? AppIcon { get; set; }

    public ManagedWindow(IntPtr hwnd, string processName, string title, IntPtr monitorHandle, NativeMethods.RECT originalRect, bool wasMaximized)
    {
        Hwnd = hwnd;
        ProcessName = processName;
        Title = title;
        MonitorHandle = monitorHandle;
        OriginalRect = originalRect;
        WasMaximized = wasMaximized;
        CurrentVisualRect = originalRect;
        TargetVisualRect = originalRect;
    }
}
