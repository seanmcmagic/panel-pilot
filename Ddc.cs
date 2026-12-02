using System.Runtime.InteropServices;
namespace PanelPilot;

// DDC/CI access to the monitor. Only codes in Allowed can ever be written.
// FE / F1 / EF (EEPROM/flash) and 0C (save) are deliberately absent: never add them.
static class Ddc
{
    public static readonly HashSet<byte> Allowed = new() { 0x10, 0x12, 0x60, 0x62, 0x8D, 0xDC, 0xEC, 0xEE, 0xF6, 0x14, 0x72, 0x8A, 0x16, 0x18, 0x1A,
        0xE6, 0xEA, 0xFC };   // Adaptive-Sync, power light, power setting: mapped and write-tested with Sean 2026-12-02

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct PM { public IntPtr h; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string d; }
    delegate bool MonEnum(IntPtr hm, IntPtr hdc, IntPtr r, IntPtr p);
    [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonEnum f, IntPtr p);
    [DllImport("dxva2.dll")] static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr hm, out uint n);
    [DllImport("dxva2.dll")] static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr hm, uint n, [Out] PM[] a);
    [DllImport("dxva2.dll")] static extern bool DestroyPhysicalMonitors(uint n, PM[] a);
    [DllImport("dxva2.dll")] static extern bool SetVCPFeature(IntPtr h, byte code, uint v);
    [DllImport("dxva2.dll")] static extern bool GetVCPFeatureAndVCPFeatureReply(IntPtr h, byte code, IntPtr t, out uint cur, out uint max);

    static readonly object Gate = new();

    static T WithMonitor<T>(Func<IntPtr, T> f, T fallback)
    {
        lock (Gate)
        {
            T result = fallback; bool done = false;
            EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (hm, a, b, c) =>
            {
                if (done) return false;
                if (!GetNumberOfPhysicalMonitorsFromHMONITOR(hm, out uint n) || n == 0) return true;
                var arr = new PM[n];
                if (!GetPhysicalMonitorsFromHMONITOR(hm, n, arr)) return true;
                try { result = f(arr[0].h); done = true; } finally { DestroyPhysicalMonitors(n, arr); }
                return false;
            }, IntPtr.Zero);
            return result;
        }
    }

    public static int? Get(byte code) => WithMonitor<int?>(h =>
        GetVCPFeatureAndVCPFeatureReply(h, code, IntPtr.Zero, out uint cur, out _) ? (int)cur : null, null);

    public static bool Set(byte code, uint value)
    {
        if (!Allowed.Contains(code)) throw new InvalidOperationException($"VCP {code:X2} is not allowed");
        return WithMonitor(h => SetVCPFeature(h, code, value), false);
    }
}
