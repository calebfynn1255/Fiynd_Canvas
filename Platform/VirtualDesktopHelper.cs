using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace WindowsOpenCanvas.Platform;

internal sealed record VirtualDesktopInfo(Guid Id, string Name, bool IsCurrent)
{
    public string DisplayLabel => IsCurrent ? $"{Name} (Current)" : Name;
}

internal static class VirtualDesktopHelper
{
    private const string VirtualDesktopsKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\VirtualDesktops";

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("a5cd92ff-29be-454c-8d04-d82879fb3f1b")]
    private interface IVirtualDesktopManager
    {
        [PreserveSig]
        int IsWindowOnCurrentVirtualDesktop(IntPtr topLevelWindow, out bool onCurrentDesktop);

        [PreserveSig]
        int GetWindowDesktopId(IntPtr topLevelWindow, out Guid desktopId);

        [PreserveSig]
        int MoveWindowToDesktop(IntPtr topLevelWindow, ref Guid desktopId);
    }

    private static readonly Guid ClsidVirtualDesktopManager = new("aa509086-5ca9-4c25-8f95-589d3c07b48a");
    private static IVirtualDesktopManager? _manager;

    private static IVirtualDesktopManager? GetManager()
    {
        if (_manager != null) return _manager;
        try
        {
            var type = Type.GetTypeFromCLSID(ClsidVirtualDesktopManager);
            if (type != null)
            {
                _manager = Activator.CreateInstance(type) as IVirtualDesktopManager;
            }
        }
        catch
        {
            // Ignore COM creation errors
        }
        return _manager;
    }

    public static bool IsOnCurrentVirtualDesktop(IntPtr hwnd)
    {
        try
        {
            var mgr = GetManager();
            if (mgr == null) return true;

            int hr = mgr.IsWindowOnCurrentVirtualDesktop(hwnd, out bool onCurrent);
            return hr != 0 || onCurrent;
        }
        catch
        {
            return true;
        }
    }

    public static Guid? GetWindowDesktopId(IntPtr hwnd)
    {
        try
        {
            var mgr = GetManager();
            if (mgr == null) return null;

            int hr = mgr.GetWindowDesktopId(hwnd, out Guid desktopId);
            return hr == 0 && desktopId != Guid.Empty ? desktopId : null;
        }
        catch
        {
            return null;
        }
    }

    public static Guid? GetCurrentDesktopId()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(VirtualDesktopsKey, false);
            if (key?.GetValue("CurrentVirtualDesktop") is byte[] bytes && bytes.Length == 16)
            {
                return new Guid(bytes);
            }
        }
        catch
        {
            // Ignore registry errors
        }
        return null;
    }

    public static IReadOnlyList<VirtualDesktopInfo> GetVirtualDesktops()
    {
        var result = new List<VirtualDesktopInfo>();
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(VirtualDesktopsKey, false);
            if (key?.GetValue("VirtualDesktopIDs") is not byte[] idBytes || idBytes.Length < 16)
                return result;

            Guid? currentId = GetCurrentDesktopId();
            int count = idBytes.Length / 16;

            for (int i = 0; i < count; i++)
            {
                var slice = new byte[16];
                Array.Copy(idBytes, i * 16, slice, 0, 16);
                var guid = new Guid(slice);

                string name = $"Desktop {i + 1}";
                using var desktopKey = key.OpenSubKey($@"Desktops\{{{guid}}}");
                if (desktopKey?.GetValue("Name") is string customName && !string.IsNullOrWhiteSpace(customName))
                {
                    name = customName;
                }

                result.Add(new VirtualDesktopInfo(guid, name, currentId == guid));
            }
        }
        catch
        {
            // Ignore registry errors
        }
        return result;
    }
}
