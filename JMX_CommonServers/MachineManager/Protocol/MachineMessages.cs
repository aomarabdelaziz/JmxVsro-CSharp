using OpenVSRO.BSNet;
using OpenVSRO.MachineManager.Performance;

namespace OpenVSRO.MachineManager.Protocol;

/// <summary>Opcodes of the requests the GlobalManager relays to the MachineManager.</summary>
public static class MachineOpcodes
{
    /// <summary>{BYTE module ID}: (re)start the module.</summary>
    public const ushort StartProcessReq = 0x6301;
    public const ushort StartProcessAck = 0xA301;

    /// <summary>{BYTE module ID}: stop the module.</summary>
    public const ushort StopProcessReq = 0x6302;
    public const ushort StopProcessAck = 0xA302;

    /// <summary>The machine's processor and memory counters.</summary>
    public const ushort PerformanceReq = 0x6304;
    public const ushort PerformanceAck = 0xA304;
}

/// <summary>The error byte of a failed start or stop answer ({2, error}).</summary>
public enum ProcessError : byte
{
    UnknownModule = 1,
    /// <summary>Start: the process could not be (re)started. Stop: it does not run or did not exit.</summary>
    ProcessFailed = 2,
    NotCertified = 3,
}

/// <summary>Builds the MachineManager's answers.</summary>
public static class MachineMessages
{
    private const byte Ok = 1;
    private const byte Failed = 2;

    /// <summary>0xA301: {1}, or {2, error}.</summary>
    public static Msg CreateStartAck(ProcessError? error) => CreateResult(MachineOpcodes.StartProcessAck, error);

    /// <summary>0xA302: {1}, or {2, error}.</summary>
    public static Msg CreateStopAck(ProcessError? error) => CreateResult(MachineOpcodes.StopProcessAck, error);

    /// <summary>0xA304: {1, processor (value, min, max, mean), committed bytes (value, min, max, mean)}.</summary>
    public static Msg CreatePerformanceAck(MachineCounters counters)
    {
        Msg reply = new Msg(MachineOpcodes.PerformanceAck).WriteByte(Ok);
        WriteStatistics(reply, counters.Processor);
        WriteStatistics(reply, counters.CommittedBytes);
        return reply;
    }

    private static Msg CreateResult(ushort opcode, ProcessError? error)
    {
        Msg reply = new(opcode);
        if (error is ProcessError e)
            reply.WriteByte(Failed).WriteByte((byte)e);
        else
            reply.WriteByte(Ok);
        return reply;
    }

    private static void WriteStatistics(Msg reply, CounterStatistics statistics) =>
        reply.WriteInt32(statistics.Value)
             .WriteInt32(statistics.Min)
             .WriteInt32(statistics.Max)
             .WriteInt32(statistics.Mean);
}
