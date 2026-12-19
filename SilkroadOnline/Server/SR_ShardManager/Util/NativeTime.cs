using System.Runtime.InteropServices;

namespace OpenVSRO.ShardManager.Util;

/// <summary>SetLocalTime of kernel32 (the SMC's OS time change, 0x4021).</summary>
internal static partial class NativeTime
{
    [StructLayout(LayoutKind.Sequential)]
    private struct SYSTEMTIME
    {
        public ushort Year;
        public ushort Month;
        public ushort DayOfWeek;
        public ushort Day;
        public ushort Hour;
        public ushort Minute;
        public ushort Second;
        public ushort Milliseconds;
    }

    [LibraryImport("kernel32.dll", EntryPoint = "SetLocalTime", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetLocalTimeNative(in SYSTEMTIME time);

    /// <summary>SetLocalTime: false with the error code when it fails (or off Windows).</summary>
    public static bool SetLocalTime(ushort wYear, ushort wMonth, ushort wDay, ushort wHour, ushort wMinute, ushort wSecond, out uint dwError)
    {
        dwError = 0;
        if (!OperatingSystem.IsWindows())
        {
            dwError = 50;   // ERROR_NOT_SUPPORTED
            return false;
        }
        SYSTEMTIME time = new() { Year = wYear, Month = wMonth, Day = wDay, Hour = wHour, Minute = wMinute, Second = wSecond };
        if (SetLocalTimeNative(in time))
            return true;
        dwError = (uint)Marshal.GetLastPInvokeError();
        return false;
    }
}
