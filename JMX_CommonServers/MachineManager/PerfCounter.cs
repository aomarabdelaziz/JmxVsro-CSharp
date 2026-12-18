using System.Runtime.InteropServices;

namespace OpenVSRO.MachineManager;

// Performance counters of the machine, read through PDH (pdh.dll) for the 0x6304 statistics.
// One query with the counters of CounterPaths, each with a ring of the last 20 raw samples for
// the minimum, maximum and mean.
public static class PerfCounter
{
    public const int Processor = 0;     // "\Processor(_Total)\% Processor Time"
    public const int Memory = 1;        // "\Memory\Committed Bytes"
    public const int Samples = 20;

    public static readonly string[] CounterPaths =
    [
        "\\Processor(_Total)\\% Processor Time",
        "\\Memory\\Committed Bytes",
    ];

    private const uint ErrorSuccess = 0;
    private const uint PdhFmtLong = 0x00000100;

    [StructLayout(LayoutKind.Sequential)]
    private struct PdhRawCounter
    {
        public uint CStatus;
        public uint TimeStampLow;
        public uint TimeStampHigh;
        public long FirstValue;
        public long SecondValue;
        public uint MultiCount;
    }

    [StructLayout(LayoutKind.Explicit, Size = 16)]
    private struct PdhFmtCounterValue
    {
        [FieldOffset(0)] public uint CStatus;
        [FieldOffset(8)] public int LongValue;
    }

    [StructLayout(LayoutKind.Explicit, Size = 56)]
    private struct PdhStatistics
    {
        [FieldOffset(0)] public uint Format;
        [FieldOffset(4)] public uint Count;
        [FieldOffset(8)] public PdhFmtCounterValue Min;
        [FieldOffset(24)] public PdhFmtCounterValue Max;
        [FieldOffset(40)] public PdhFmtCounterValue Mean;
    }

    [DllImport("pdh.dll", EntryPoint = "PdhOpenQueryA", CharSet = CharSet.Ansi)]
    private static extern uint PdhOpenQuery(string? dataSource, nint userData, out nint query);

    [DllImport("pdh.dll")]
    private static extern uint PdhCloseQuery(nint query);

    [DllImport("pdh.dll", EntryPoint = "PdhAddCounterA", CharSet = CharSet.Ansi)]
    private static extern uint PdhAddCounter(nint query, string path, nint userData, out nint counter);

    [DllImport("pdh.dll")]
    private static extern uint PdhCollectQueryData(nint query);

    [DllImport("pdh.dll")]
    private static extern uint PdhGetFormattedCounterValue(nint counter, uint format, nint type, out PdhFmtCounterValue value);

    [DllImport("pdh.dll")]
    private static extern uint PdhGetRawCounterValue(nint counter, nint type, out PdhRawCounter value);

    [DllImport("pdh.dll")]
    private static extern uint PdhComputeCounterStatistics(nint counter, uint format, uint first, uint count,
                                                           [In] PdhRawCounter[] raw, out PdhStatistics stats);

    private sealed class Counter
    {
        public int Value;               // last formatted value
        public nint Handle;
        public int Next;                // raw slot of the next sample
        public int First;               // oldest sample once the ring is full
        public int Count;               // samples in the ring (at most 20)
        public int Min;
        public int Max;
        public int Mean;
        public readonly PdhRawCounter[] Raw = new PdhRawCounter[Samples];
    }

    private static readonly object s_sync = new();
    private static nint s_query;
    private static readonly SortedDictionary<int, Counter> s_counters = [];

    // Opens the query (user data 1). True on success.
    public static bool OpenQuery()
    {
        lock (s_sync)
        {
            try
            {
                return PdhOpenQuery(null, 1, out s_query) == ErrorSuccess;
            }
            catch (DllNotFoundException)
            {
                return false;
            }
        }
    }

    // Closes the query and drops every counter.
    public static void CloseAll()
    {
        lock (s_sync)
        {
            if (s_query != 0)
            {
                PdhCloseQuery(s_query);
                s_query = 0;
            }
            s_counters.Clear();
        }
    }

    // Adds the counter CounterPaths[nIndex] to the query and registers it under nIndex (not when
    // PDH refuses it). Returns false in every case, as the original.
    public static bool Add(int nIndex)
    {
        lock (s_sync)
        {
            if (s_query == 0)
                return false;
            Counter counter = new();
            if (PdhAddCounter(s_query, CounterPaths[nIndex], 0, out counter.Handle) == ErrorSuccess)
                s_counters.TryAdd(nIndex, counter);
            return false;
        }
    }

    // Collects the query and updates every counter's value, sample ring and statistics.
    public static void CollectAll()
    {
        lock (s_sync)
        {
            if (s_query == 0 || PdhCollectQueryData(s_query) != ErrorSuccess)
                return;
            foreach (Counter p in s_counters.Values)
            {
                if (PdhGetFormattedCounterValue(p.Handle, PdhFmtLong, 0, out PdhFmtCounterValue value) != ErrorSuccess
                    || value.CStatus != ErrorSuccess)
                {
                    continue;
                }
                p.Value = value.LongValue;
                if (PdhGetRawCounterValue(p.Handle, 0, out p.Raw[p.Next]) != ErrorSuccess)
                    continue;
                int nCount = Math.Min(p.Count + 1, Samples);
                int nNext = (p.Next + 1) % Samples;
                p.Count = nCount;
                p.Next = nNext;
                if (nCount >= Samples)
                    p.First = nNext;
                if (PdhComputeCounterStatistics(p.Handle, PdhFmtLong, (uint)p.First, (uint)nCount, p.Raw,
                                                out PdhStatistics stats) != ErrorSuccess)
                {
                    continue;
                }
                p.Min = stats.Min.CStatus == ErrorSuccess ? stats.Min.LongValue : 0;
                p.Max = stats.Max.CStatus == ErrorSuccess ? stats.Max.LongValue : 0;
                p.Mean = stats.Mean.CStatus == ErrorSuccess ? stats.Mean.LongValue : 0;
            }
        }
    }

    // Value, minimum, maximum and mean of the counter; the outputs are left alone when the index
    // is unknown.
    public static void GetValues(int nIndex, ref int nValue, ref int nMin, ref int nMax, ref int nMean)
    {
        lock (s_sync)
        {
            if (!s_counters.TryGetValue(nIndex, out Counter? p))
                return;
            nValue = p.Value;
            nMin = p.Min;
            nMax = p.Max;
            nMean = p.Mean;
        }
    }
}
