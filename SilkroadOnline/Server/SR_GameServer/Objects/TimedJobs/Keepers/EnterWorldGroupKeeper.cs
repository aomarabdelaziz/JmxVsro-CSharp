using JmxVsro.ServerCommon.Records;

namespace JmxVsro.GameServer.Objects.TimedJobs;

/// <summary>
/// CTJ_EnterWorldGroupKeeper (TJ_EnterWorldGroupKeeper.cpp, category 12): a wait before a world
/// group can be entered again, by JobID, ending at the record's TimeToKeep (an absolute time).
/// </summary>
public sealed class EnterWorldGroupKeeper(TimedJobClock clock) : TimedJob
{
    /// <summary>The report {12, JobID, seconds left}.</summary>
    public const ushort MsgState = 0x320C;

    /// <summary>
    /// CTJ_EnterWorldGroupKeeper::vf03: CTimedJob's slot 3 (with 0); a new job
    /// (<paramref name="nArg4"/> 1) turns its TimeToKeep seconds into the end time (now + them).
    /// </summary>
    public override bool Initialize(TimedJobManager manager, CharacterObject owner, TimedJobRecord record, int nArg4)
    {
        if (!base.Initialize(manager, owner, record, 0))
            return false;
        if (unchecked((byte)nArg4) == 1)
            record.TimeToKeep = unchecked(clock.Now + record.TimeToKeep);
        return true;
    }

    /// <summary>CTJ_EnterWorldGroupKeeper::vf08: every 10 seconds the end time is checked; false once reached.</summary>
    public override bool Update(Game game, float fElapsed)
    {
        float fTick = fElapsed + Elapsed;
        Elapsed = fTick;
        if (fTick >= 10.0)
        {
            if (unchecked(Record!.TimeToKeep - clock.Now) <= 0)
                return false;
            Elapsed = (float)(Elapsed - 10.0);
        }
        return true;
    }

    /// <summary>CTJ_EnterWorldGroupKeeper::vf12: 0x320C {12, JobID, seconds left}. True.</summary>
    public override bool Start(Game game)
    {
        int nLeft = unchecked(Record!.TimeToKeep - clock.Now);
        if (Manager!.AllocMsg(MsgState) is { } msg)
        {
            msg.WriteByte(12).WriteInt32(Record.JobID).WriteInt32(nLeft);
            Manager.SendMsg(msg);
        }
        return true;
    }
}
