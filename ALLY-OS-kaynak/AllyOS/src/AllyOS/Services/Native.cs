using System.Diagnostics;
using System.Management;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Windows.Management.Deployment;

namespace AllyOS.Services;

/// <summary>Thin, reversible wrappers over Windows. Nothing here needs admin rights.</summary>
public static class Native
{
    public static bool Open(string target, string? args = null)
    {
        try
        {
            var info = new ProcessStartInfo(target) { UseShellExecute = true, Arguments = args ?? "" };
            if (File.Exists(target)) info.WorkingDirectory = Path.GetDirectoryName(target)!;
            Process.Start(info);
            return true;
        }
        catch (Exception ex) { Log.Error("open " + target, ex); return false; }
    }

    // ---------- Battery / CPU / RAM ----------
    [StructLayout(LayoutKind.Sequential)]
    private struct PowerStatus { public byte AcLine, Flag, Percent, Saver; public int LifeTime, FullLifeTime; }
    [DllImport("kernel32.dll")] private static extern bool GetSystemPowerStatus(out PowerStatus s);

    public static string Battery() =>
        GetSystemPowerStatus(out var s) && s.Percent <= 100
            ? $"{(s.AcLine == 1 ? "⚡ " : "")}%{s.Percent}" : "—";

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus
    {
        public uint Length, Load;
        public ulong Total, Available, TotalPage, AvailPage, TotalVirtual, AvailVirtual, AvailExtended;
    }
    [DllImport("kernel32.dll")] private static extern bool GlobalMemoryStatusEx(ref MemoryStatus m);

    public static string Ram()
    {
        var m = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
        if (!GlobalMemoryStatusEx(ref m)) return "—";
        const double gb = 1 << 30;
        return $"{(m.Total - m.Available) / gb:0.0} / {m.Total / gb:0.0} GB";
    }

    [DllImport("kernel32.dll")] private static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    private static long _idle, _total;

    public static string Cpu()
    {
        if (!GetSystemTimes(out var idle, out var kernel, out var user)) return "—";
        var total = kernel + user;               // kernel time already includes idle
        var dt = total - _total;
        var di = idle - _idle;
        var first = _total == 0;
        _total = total; _idle = idle;
        return first || dt <= 0 ? "…" : $"%{100.0 * (dt - di) / dt:0}";
    }

    public static string Temperature()
    {
        try
        {
            using var s = new ManagementObjectSearcher(@"root\cimv2",
                "SELECT Temperature FROM Win32_PerfFormattedData_Counters_ThermalZoneInformation");
            var max = s.Get().Cast<ManagementObject>()
                .Select(o => Convert.ToDouble(o["Temperature"]) - 273.15)
                .Where(c => c is > 0 and < 130).DefaultIfEmpty(0).Max();
            return max > 0 ? $"{max:0} °C" : "Desteklenmiyor";
        }
        catch (Exception ex) { Log.Error("temperature", ex); return "Desteklenmiyor"; }
    }

    public static string Wifi()
    {
        var up = NetworkInterface.GetAllNetworkInterfaces().Any(n =>
            n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 &&
            n.OperationalStatus == OperationalStatus.Up);
        return up ? "Wi‑Fi bağlı" : "Wi‑Fi yok";
    }

    // ---------- Volume (Core Audio) ----------
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] private class DeviceEnumerator { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDeviceEnumerator
    {
        int EnumAudioEndpoints();
        [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int context, IntPtr parameters,
                                   [MarshalAs(UnmanagedType.IUnknown)] out object result);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IEndpointVolume
    {
        // Order must match the COM vtable.
        [PreserveSig] int RegisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int UnregisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int GetChannelCount(out uint count);
        [PreserveSig] int SetMasterVolumeLevel(float db, ref Guid context);
        [PreserveSig] int SetMasterVolumeLevelScalar(float level, ref Guid context);
        [PreserveSig] int GetMasterVolumeLevel(out float db);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
    }

    private static IEndpointVolume? Endpoint()
    {
        var enumerator = (IDeviceEnumerator)new DeviceEnumerator();
        if (enumerator.GetDefaultAudioEndpoint(0, 1, out var device) != 0) return null;
        var iid = typeof(IEndpointVolume).GUID;
        return device.Activate(ref iid, 23, IntPtr.Zero, out var o) == 0 ? (IEndpointVolume)o : null;
    }

    public static int? GetVolume()
    {
        try
        {
            var e = Endpoint();
            if (e is null) return null;
            e.GetMasterVolumeLevelScalar(out var level);
            return (int)Math.Round(level * 100);
        }
        catch (Exception ex) { Log.Error("volume", ex); return null; }
    }

    public static void SetVolume(int percent)
    {
        try
        {
            var context = Guid.Empty;
            Endpoint()?.SetMasterVolumeLevelScalar(Math.Clamp(percent, 0, 100) / 100f, ref context);
        }
        catch (Exception ex) { Log.Error("volume set", ex); }
    }

    // ---------- Brightness (WMI, internal panel) ----------
    public static int? GetBrightness()
    {
        try
        {
            using var s = new ManagementObjectSearcher(@"root\WMI", "SELECT CurrentBrightness FROM WmiMonitorBrightness");
            foreach (ManagementObject o in s.Get()) return Convert.ToInt32(o["CurrentBrightness"]);
        }
        catch (Exception ex) { Log.Error("brightness", ex); }
        return null;
    }

    public static void SetBrightness(int percent)
    {
        try
        {
            using var s = new ManagementObjectSearcher(@"root\WMI", "SELECT * FROM WmiMonitorBrightnessMethods");
            foreach (ManagementObject o in s.Get())
                o.InvokeMethod("WmiSetBrightness", new object[] { 1u, (byte)Math.Clamp(percent, 5, 100) });
        }
        catch (Exception ex) { Log.Error("brightness set", ex); }
    }

    // ---------- Taskbar auto-hide ----------
    [StructLayout(LayoutKind.Sequential)]
    private struct AppBarData
    {
        public int Size; public IntPtr Window; public uint Callback, Edge;
        public int Left, Top, Right, Bottom; public IntPtr Param;
    }
    [DllImport("shell32.dll")] private static extern IntPtr SHAppBarMessage(uint message, ref AppBarData data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string cls, string? title);

    public static int GetTaskbarState()
    {
        var d = new AppBarData { Size = Marshal.SizeOf<AppBarData>() };
        return (int)SHAppBarMessage(4 /* ABM_GETSTATE */, ref d);
    }

    public static void SetTaskbarState(int state)
    {
        var d = new AppBarData
        {
            Size = Marshal.SizeOf<AppBarData>(),
            Window = FindWindow("Shell_TrayWnd", null),
            Param = state
        };
        SHAppBarMessage(10 /* ABM_SETSTATE */, ref d);
    }

    // ---------- Start with Windows (current user only) ----------
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public static bool Autostart
    {
        get
        {
            using var k = Registry.CurrentUser.OpenSubKey(RunKey);
            return k?.GetValue("AllyOS") is not null;
        }
        set
        {
            using var k = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) k.SetValue("AllyOS", $"\"{Environment.ProcessPath}\"");
            else k.DeleteValue("AllyOS", false);
        }
    }

    // ---------- Touch keyboard ----------
    [ComImport, Guid("4CE576FA-83DC-4F88-951C-9D0782B4E376")] private class TipHost { }

    [ComImport, Guid("37C994E7-432B-4834-A2F7-DCE1F13B834B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ITipInvocation { void Toggle(IntPtr window); }

    [DllImport("user32.dll")] private static extern IntPtr GetDesktopWindow();

    public static async Task<bool> ToggleKeyboardAsync()
    {
        var tabTip = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFiles),
                                  "microsoft shared", "ink", "TabTip.exe");
        for (var attempt = 0; attempt < 2; attempt++)
        {
            try { ((ITipInvocation)new TipHost()).Toggle(GetDesktopWindow()); return true; }
            catch (COMException) { Open(tabTip); await Task.Delay(700); }
            catch (Exception ex) { Log.Error("keyboard", ex); break; }
        }
        return false;
    }

    // ---------- Store apps such as Armoury Crate SE ----------
    public static async Task<bool> OpenPackageAsync(string namePart)
    {
        try
        {
            var package = new PackageManager().FindPackagesForUser("")
                .FirstOrDefault(p => p.Id.Name.Contains(namePart, StringComparison.OrdinalIgnoreCase) && !p.IsFramework);
            if (package is null) return false;
            var entries = await package.GetAppListEntriesAsync();
            return entries.Count > 0 && Open("explorer.exe", @"shell:AppsFolder\" + entries[0].AppUserModelId);
        }
        catch (Exception ex) { Log.Error("package " + namePart, ex); return false; }
    }
}
