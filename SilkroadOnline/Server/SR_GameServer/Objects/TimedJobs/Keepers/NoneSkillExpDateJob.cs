using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Objects.TimedJobs;

/// <summary>
/// CTJ_NoneSkillExpDateJob (TJ_NoneSkillExpDateJob.cpp, category 4): a timed state with an end
/// time (the record's TimeToKeep) reported to the client at the start (0x3209), every hour
/// (0x320A) and at the end (0x320B). Only JobID 0 is known.
/// </summary>
public sealed class NoneSkillExpDateJob(TimedJobClock clock) : TimedJob
{
    /// <summary>The start {JobID, seconds left, Data1}.</summary>
    public const ushort MsgStart = 0x3209;
    /// <summary>The hourly report {JobID, seconds left, Data1}.</summary>
    public const ushort MsgRemain = 0x320A;
    /// <summary>The end {JobID, Data1}.</summary>
    public const ushort MsgEnd = 0x320B;

    private float _fTick;
    private uint _dwInterval = 3600;

    /// <summary>m_bActive: 1 after the constructor.</summary>
    public bool Active { get; private set; } = true;

    /// <summary>sub_6517F0: the seconds to the end time, 0 once it is reached.</summary>
    private int GetRemainSeconds()
    {
        int nNow = clock.Now;
        int nEnd = Record!.TimeToKeep;
        return nNow < nEnd ? nEnd - nNow : 0;
    }

    /// <summary>
    /// CTJ_NoneSkillExpDateJob::vf08: past the end time (unsigned) the job stops with 0x320B
    /// {JobID, Data1}; else every interval (3600 s) 0x320A {JobID, seconds left, Data1}.
    /// </summary>
    public override bool Update(Game game, float fElapsed)
    {
        if (unchecked((uint)clock.Now) > unchecked((uint)Record!.TimeToKeep))
        {
            Active = false;
            if (Manager!.AllocMsg(MsgEnd) is { } end)
            {
                end.WriteInt32(Record.JobID).WriteInt32(Record.Data1);
                Manager.SendMsg(end);
            }
            return Active;
        }
        float fSum = _fTick + fElapsed;
        _fTick = fSum;
        float fInterval = (float)(double)_dwInterval;
        if (fInterval < fSum)
        {
            _fTick = fSum - fInterval;
            if (Manager!.AllocMsg(MsgRemain) is { } msg)
            {
                msg.WriteInt32(Record.JobID).WriteInt32(GetRemainSeconds()).WriteInt32(Record.Data1);
                Manager.SendMsg(msg);
            }
        }
        return Active;
    }

    /// <summary>CTJ_NoneSkillExpDateJob::vf09: CTimedJob's slot 9, then the tick cleared.</summary>
    public override void Clear()
    {
        base.Clear();
        _fTick = 0f;
    }

    /// <summary>
    /// CTJ_NoneSkillExpDateJob::vf12: an ended record stops the job (true). Else 0x3209 {JobID,
    /// seconds left, Data1}; a JobID other than 0 asserts and fails without the message.
    /// </summary>
    public override bool Start(Game game)
    {
        _fTick = 0f;
        if (unchecked((uint)clock.Now) >= unchecked((uint)Record!.TimeToKeep))
        {
            Active = false;
            return true;
        }
        Msg? msg = Manager!.AllocMsg(MsgStart);
        msg?.WriteInt32(Record.JobID).WriteInt32(GetRemainSeconds()).WriteInt32(Record.Data1);
        if (Record.JobID != 0)
        {
            Diagnostics.AssertFail("CTJ_NoneSkillExpDateJob::Start: JobID " + Record.JobID);
            return false;
        }
        _dwInterval = 3600;
        Active = true;
        if (msg != null)
            Manager.SendMsg(msg);
        return true;
    }
}
