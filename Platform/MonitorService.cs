using System.Runtime.InteropServices;

namespace WindowsOpenCanvas.Platform;

internal sealed record MonitorBounds(
    IntPtr Handle,
    string DeviceName,
    bool IsPrimary,
    NativeMethods.RECT MonitorRect,
    NativeMethods.RECT WorkArea,
    bool HasLeftNeighbor,
    bool HasRightNeighbor)
{
    public string DisplayLabel =>
        $"{DeviceName.Replace(@"\\.\DISPLAY", "Display ")}{(IsPrimary ? " (Primary)" : "")} — {MonitorRect.Width}×{MonitorRect.Height}";
}

internal static class MonitorService
{
    private const uint MONITORINFOF_PRIMARY = 0x00000001;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MONITORINFOEX
    {
        public int cbSize;
        public NativeMethods.RECT rcMonitor;
        public NativeMethods.RECT rcWork;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string szDevice;
    }

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFOEX lpmi);

    public static IReadOnlyList<MonitorBounds> GetAllMonitors()
    {
        var rawMonitors = new List<(IntPtr Handle, string Device, bool Primary, NativeMethods.RECT Monitor, NativeMethods.RECT Work)>();

        NativeMethods.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero,
            (IntPtr hMonitor, IntPtr _, ref NativeMethods.RECT _, IntPtr _) =>
            {
                var info = new MONITORINFOEX
                {
                    cbSize = Marshal.SizeOf<MONITORINFOEX>()
                };
                if (GetMonitorInfo(hMonitor, ref info))
                {
                    bool isPrimary = (info.dwFlags & MONITORINFOF_PRIMARY) != 0;
                    rawMonitors.Add((hMonitor, info.szDevice, isPrimary, info.rcMonitor, info.rcWork));
                }
                return true;
            },
            IntPtr.Zero);

        var result = new List<MonitorBounds>(rawMonitors.Count);
        foreach (var m in rawMonitors)
        {
            bool hasLeft = false;
            bool hasRight = false;

            foreach (var other in rawMonitors)
            {
                if (other.Handle == m.Handle) continue;

                bool verticalOverlap = other.Monitor.Top < m.Monitor.Bottom && other.Monitor.Bottom > m.Monitor.Top;
                if (!verticalOverlap) continue;

                if (other.Monitor.Right <= m.Monitor.Left + 8 && other.Monitor.Right >= m.Monitor.Left - 8)
                    hasLeft = true;
                if (other.Monitor.Left >= m.Monitor.Right - 8 && other.Monitor.Left <= m.Monitor.Right + 8)
                    hasRight = true;
            }

            result.Add(new MonitorBounds(m.Handle, m.Device, m.Primary, m.Monitor, m.Work, hasLeft, hasRight));
        }

        return result.OrderByDescending(m => m.IsPrimary).ThenBy(m => m.MonitorRect.Left).ToList();
    }

    public static MonitorBounds? GetMonitorForWindow(IntPtr hwnd, IReadOnlyList<MonitorBounds> monitors)
    {
        var hMon = NativeMethods.MonitorFromWindow(hwnd, NativeMethods.MONITOR_DEFAULTTONEAREST);
        return monitors.FirstOrDefault(m => m.Handle == hMon) ?? monitors.FirstOrDefault();
    }
}
