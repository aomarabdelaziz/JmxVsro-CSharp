using OpenVSRO.BSLib.NewSchedule;

namespace OpenVSRO.ShardManager.Protocol;

/// <summary>The state of the 0x34FE head (sScheduleInfo::bBegin).</summary>
public static class ScheduleNotifyStates
{
    public const int End = 0;
    public const int Begin = 1;
    public const int Tick = 2;
}

/// <summary>
/// The schedule notice to the game servers (0x34FE, ShardSchedule.h): {DWORD group ID, DWORD
/// schedule ID, DWORD begin, DWORD end, DWORD state (0 end, 1 begin, 2 tick), string define},
/// then the job's own fields.
/// </summary>
public static class ScheduleMessages
{
    /// <summary>ShardSchedule_WriteHead: the head of 0x34FE.</summary>
    public static Msg WriteHead(Msg msg, ScheduleInfo info)
    {
        msg.WriteUInt32(info.GroupID).WriteUInt32(info.ScheduleID).WriteUInt32(info.Begin).WriteUInt32(info.End)
           .WriteUInt32(unchecked((uint)info.State));
        msg.WriteString(info.Define);
        return msg;
    }

    /// <summary>A new 0x34FE message with the head of <paramref name="info"/>.</summary>
    public static Msg BuildNotify(ScheduleInfo info) => WriteHead(new Msg(ShardOpcodes.ScheduleNotify), info);

    /// <summary>The mirror of <see cref="WriteHead"/> (CShard_ScheduleExecutor::OnScheduleMsg) into a cleared info.</summary>
    public static ScheduleInfo ReadHead(Msg msg)
    {
        ScheduleInfo info = new()
        {
            GroupID = msg.ReadUInt32(),
            ScheduleID = msg.ReadUInt32(),
            Begin = msg.ReadUInt32(),
            End = msg.ReadUInt32(),
            State = unchecked((int)msg.ReadUInt32()),
        };
        info.Define = msg.ReadString();
        return info;
    }
}
