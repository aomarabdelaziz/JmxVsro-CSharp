using System.Runtime.InteropServices;
using static OpenVSRO.MachineManager.Interop.NativeMethods;

namespace OpenVSRO.MachineManager.Performance;

/// <summary>Processor and memory load of the machine at one moment.</summary>
public readonly record struct SystemLoad(double ProcessorPercent, double MemoryPercent, ulong TotalMemory, ulong UsedMemory);

/// <summary>
/// Measures the machine load for the module window, separately from the PDH samples the
/// GlobalManager gets (taking those here would change what it receives).
/// </summary>
public sealed class SystemLoadMeter
{
    private ulong _lastIdle;
    private ulong _lastTotal;

    /// <summary>The load since the previous call (the processor reads 0 on the first call).</summary>
    public SystemLoad Measure()
    {
        double processor = 0;
        if (GetSystemTimes(out ulong idle, out ulong kernel, out ulong user))
        {
            // Kernel time includes the idle time.
            ulong total = kernel + user;
            if (_lastTotal != 0 && total > _lastTotal)
                processor = 100.0 * (1 - (double)(idle - _lastIdle) / (total - _lastTotal));
            _lastIdle = idle;
            _lastTotal = total;
        }

        MemoryStatusEx memory = new() { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
        if (!GlobalMemoryStatusEx(ref memory))
            return new SystemLoad(Math.Clamp(processor, 0, 100), 0, 0, 0);
        return new SystemLoad(Math.Clamp(processor, 0, 100), memory.MemoryLoad, memory.TotalPhys,
                              memory.TotalPhys - memory.AvailPhys);
    }
}
