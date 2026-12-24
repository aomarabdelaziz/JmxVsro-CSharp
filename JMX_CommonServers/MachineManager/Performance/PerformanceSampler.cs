using static JmxVsro.MachineManager.Interop.NativeMethods;

namespace JmxVsro.MachineManager.Performance;

/// <summary>A counter's last value and the minimum, maximum and mean of its last samples.</summary>
public readonly record struct CounterStatistics(int Value, int Min, int Max, int Mean);

/// <summary>The two counters the MachineManager reports to the GlobalManager (0x6304).</summary>
public sealed record MachineCounters(CounterStatistics Processor, CounterStatistics CommittedBytes)
{
    public static readonly MachineCounters Empty = new(default, default);
}

/// <summary>
/// Reads the machine's processor and memory counters through PDH. Each <see cref="Collect"/>
/// takes one sample; minimum, maximum and mean cover the last <see cref="SampleCount"/> samples.
/// </summary>
/// <remarks>
/// Values are read as 64-bit (PDH_FMT_LARGE) and limited to the int range of the 0x6304 fields
/// (fix MM-006, upstream f87fc90b; not in the original). The original read PDH_FMT_LONG, so committed
/// bytes above 2 GB came back as -2147483648. A counter PDH does not accept stays at zero.
/// <para>
/// The methods may be called from any thread (the query is opened after certification, sampled by
/// the main process, closed at shutdown). <see cref="Current"/> takes no lock.
/// </para>
/// </remarks>
public sealed class PerformanceSampler : IDisposable
{
    private readonly object _sync = new();
    public const int SampleCount = 20;
    public const string ProcessorPath = @"\Processor(_Total)\% Processor Time";
    public const string CommittedBytesPath = @"\Memory\Committed Bytes";

    private nint _query;
    private CounterSeries? _processor;
    private CounterSeries? _committedBytes;
    private MachineCounters _current = MachineCounters.Empty;

    /// <summary>The values of the last <see cref="Collect"/>.</summary>
    public MachineCounters Current => Volatile.Read(ref _current);

    public bool IsOpen => _query != 0;

    /// <summary>Opens the PDH query with both counters. False when PDH is not available.</summary>
    public bool Open()
    {
        lock (_sync)
        {
            if (_query != 0)
                return true;
            try
            {
                if (PdhOpenQuery(null, 1, out nint query) != PdhSuccess)
                    return false;
                _query = query;
            }
            catch (DllNotFoundException)
            {
                return false;
            }
            _processor = CounterSeries.TryAdd(_query, ProcessorPath);
            _committedBytes = CounterSeries.TryAdd(_query, CommittedBytesPath);
            return true;
        }
    }

    /// <summary>Takes a sample of every counter and publishes the new values.</summary>
    public MachineCounters Collect()
    {
        lock (_sync)
        {
            if (_query == 0 || PdhCollectQueryData(_query) != PdhSuccess)
                return Current;

            _processor?.Sample();
            _committedBytes?.Sample();
            MachineCounters counters = new(
                _processor?.Statistics ?? default,
                _committedBytes?.Statistics ?? default);
            Volatile.Write(ref _current, counters);
            return counters;
        }
    }

    public void Dispose()
    {
        lock (_sync)
        {
            if (_query != 0)
            {
                PdhCloseQuery(_query);
                _query = 0;
            }
            _processor = null;
            _committedBytes = null;
        }
    }

    /// <summary>One counter with a ring of its last raw samples.</summary>
    private sealed class CounterSeries(nint handle)
    {
        private readonly PdhRawCounter[] _samples = new PdhRawCounter[SampleCount];
        private int _next;      // slot of the next sample
        private int _first;     // oldest sample once the ring is full
        private int _count;

        public CounterStatistics Statistics { get; private set; }

        public static CounterSeries? TryAdd(nint query, string path) =>
            PdhAddEnglishCounter(query, path, 0, out nint handle) == PdhSuccess ? new CounterSeries(handle) : null;

        // As the original: without a valid value the sample is skipped and the old statistics stay;
        // when only the statistics fail, the value is updated alone.
        public void Sample()
        {
            if (PdhGetFormattedCounterValue(handle, PdhFormatLarge, 0, out PdhFormattedValue value) != PdhSuccess
                || value.CStatus != PdhSuccess)
            {
                return;
            }
            Statistics = Statistics with { Value = ToInt(value.LargeValue) };

            if (PdhGetRawCounterValue(handle, 0, out _samples[_next]) != PdhSuccess)
                return;
            _count = Math.Min(_count + 1, SampleCount);
            _next = (_next + 1) % SampleCount;
            if (_count == SampleCount)
                _first = _next;

            if (PdhComputeCounterStatistics(handle, PdhFormatLarge, (uint)_first, (uint)_count, _samples,
                                            out PdhStatistics stats) != PdhSuccess)
            {
                return;
            }
            Statistics = Statistics with
            {
                Min = ValueOrZero(stats.Min),
                Max = ValueOrZero(stats.Max),
                Mean = ValueOrZero(stats.Mean),
            };
        }

        private static int ValueOrZero(PdhFormattedValue value) => value.CStatus == PdhSuccess ? ToInt(value.LargeValue) : 0;

        /// <summary>A 64-bit value limited to the int range of 0x6304 (MM-006).</summary>
        internal static int ToInt(long value) => (int)Math.Clamp(value, int.MinValue, int.MaxValue);
    }
}
