using System.Runtime.InteropServices;

namespace JmxVsro.MachineManager.Interop;

/// <summary>
/// Windows functions the MachineManager calls. Source-generated (LibraryImport): no runtime
/// marshalling stubs, and the Unicode entry points.
/// </summary>
internal static partial class NativeMethods
{
    // ---------------------------------------------------------------------------------------
    // user32: closing a module's window

    public const uint WmClose = 0x0010;

    [LibraryImport("user32.dll", EntryPoint = "FindWindowW", StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint FindWindow(string className, string windowName);

    [LibraryImport("user32.dll")]
    public static partial uint GetWindowThreadProcessId(nint window, out uint processId);

    [LibraryImport("user32.dll", EntryPoint = "PostMessageW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool PostMessage(nint window, uint message, nint wParam, nint lParam);

    // ---------------------------------------------------------------------------------------
    // kernel32: starting a module in a console of its own (System.Diagnostics.Process cannot)

    public const uint CreateNewConsole = 0x00000010;

    /// <summary>STARTUPINFOW; only the size is used.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct StartupInfo
    {
        public uint Size;
        public nint Reserved;
        public nint Desktop;
        public nint Title;
        public uint X;
        public uint Y;
        public uint XSize;
        public uint YSize;
        public uint XCountChars;
        public uint YCountChars;
        public uint FillAttribute;
        public uint Flags;
        public ushort ShowWindow;
        public ushort Reserved2Size;
        public nint Reserved2;
        public nint StdInput;
        public nint StdOutput;
        public nint StdError;
    }

    /// <summary>PROCESS_INFORMATION.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct ProcessInformation
    {
        public nint Process;
        public nint Thread;
        public uint ProcessId;
        public uint ThreadId;
    }

    [LibraryImport("kernel32.dll", EntryPoint = "CreateProcessW", StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool CreateProcess(string application, [In, Out] char[] commandLine, nint processAttributes,
        nint threadAttributes, [MarshalAs(UnmanagedType.Bool)] bool inheritHandles, uint creationFlags, nint environment,
        string currentDirectory, in StartupInfo startupInfo, out ProcessInformation processInformation);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool CloseHandle(nint handle);

    // ---------------------------------------------------------------------------------------
    // kernel32: machine load for the module window

    [StructLayout(LayoutKind.Sequential)]
    public struct MemoryStatusEx
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhys;
        public ulong AvailPhys;
        public ulong TotalPageFile;
        public ulong AvailPageFile;
        public ulong TotalVirtual;
        public ulong AvailVirtual;
        public ulong AvailExtendedVirtual;
    }

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetSystemTimes(out ulong idle, out ulong kernel, out ulong user);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GlobalMemoryStatusEx(ref MemoryStatusEx status);

    // ---------------------------------------------------------------------------------------
    // pdh: the counters of 0x6304

    public const uint PdhSuccess = 0;
    public const uint PdhFormatLong = 0x00000100;
    public const uint PdhFormatLarge = 0x00000400;

    /// <summary>PDH_RAW_COUNTER.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct PdhRawCounter
    {
        public uint CStatus;
        public uint TimeStampLow;
        public uint TimeStampHigh;
        public long FirstValue;
        public long SecondValue;
        public uint MultiCount;
    }

    /// <summary>PDH_FMT_COUNTERVALUE with the LONG and LONGLONG members of the union.</summary>
    [StructLayout(LayoutKind.Explicit, Size = 16)]
    public struct PdhFormattedValue
    {
        [FieldOffset(0)] public uint CStatus;
        [FieldOffset(8)] public int LongValue;
        [FieldOffset(8)] public long LargeValue;
    }

    /// <summary>PDH_STATISTICS.</summary>
    [StructLayout(LayoutKind.Explicit, Size = 56)]
    public struct PdhStatistics
    {
        [FieldOffset(0)] public uint Format;
        [FieldOffset(4)] public uint Count;
        [FieldOffset(8)] public PdhFormattedValue Min;
        [FieldOffset(24)] public PdhFormattedValue Max;
        [FieldOffset(40)] public PdhFormattedValue Mean;
    }

    [LibraryImport("pdh.dll", EntryPoint = "PdhOpenQueryW", StringMarshalling = StringMarshalling.Utf16)]
    public static partial uint PdhOpenQuery(string? dataSource, nint userData, out nint query);

    [LibraryImport("pdh.dll")]
    public static partial uint PdhCloseQuery(nint query);

    /// <summary>Takes the English counter path on every Windows language.</summary>
    [LibraryImport("pdh.dll", EntryPoint = "PdhAddEnglishCounterW", StringMarshalling = StringMarshalling.Utf16)]
    public static partial uint PdhAddEnglishCounter(nint query, string path, nint userData, out nint counter);

    [LibraryImport("pdh.dll")]
    public static partial uint PdhCollectQueryData(nint query);

    [LibraryImport("pdh.dll")]
    public static partial uint PdhGetFormattedCounterValue(nint counter, uint format, nint type, out PdhFormattedValue value);

    [LibraryImport("pdh.dll")]
    public static partial uint PdhGetRawCounterValue(nint counter, nint type, out PdhRawCounter value);

    [LibraryImport("pdh.dll")]
    public static partial uint PdhComputeCounterStatistics(nint counter, uint format, uint first, uint count,
        [In] PdhRawCounter[] samples, out PdhStatistics statistics);
}
