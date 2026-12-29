using JmxVsro.GameServer.Objects.Params;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Records;

namespace JmxVsro.GameServer.Objects.TimedJobs;

/// <summary>
/// CTJ_CharParamKeeper (TJ_CharParamKeeper.cpp, category 10): a timed character parameter. The
/// record keeps the parameter code (Data1: 'thp', 'urep', 'ursp', 'ures'), the value (Data2) and
/// the end time (TimeToKeep); the parameter is set on the owner (kind 0, keyed by the JobID) while
/// the job runs.
/// </summary>
public sealed class CharParamKeeper(TimedJobClock clock) : TimedJob
{
    /// <summary>CHAR_PARAM_CODE_THP 'thp'.</summary>
    public const int CodeTHP = 0x00706874;
    /// <summary>CHAR_PARAM_CODE_UREP 'urep'.</summary>
    public const int CodeUREP = 0x70657275;
    /// <summary>CHAR_PARAM_CODE_URSP 'ursp'.</summary>
    public const int CodeURSP = 0x70737275;
    /// <summary>CHAR_PARAM_CODE_URES 'ures'.</summary>
    public const int CodeURES = 0x73657275;
    /// <summary>The start {owner game ID, JobID, code, value, seconds left}.</summary>
    public const ushort MsgStarted = 0x325F;
    /// <summary>The end {owner game ID, JobID, code}.</summary>
    public const ushort MsgExpired = 0x3261;
    /// <summary>The item logs of the start and the end.</summary>
    public const byte LogStarted = 125, LogExpired = 127;

    // CHAR_PARAM_KEEPER_ENTRY: the active slot, the parameter, the kind (0).
    private readonly record struct Entry(int Index, ushort ParamID, ParamCategory Kind);

    // sub_6552D0 (InitParams): the codes.
    private static readonly Dictionary<int, Entry> s_params = new()
    {
        [CodeTHP] = new(0, 0x3C, ParamCategory.Base),
        [CodeUREP] = new(1, 0x100, ParamCategory.Base),
        [CodeURSP] = new(2, 0x102, ParamCategory.Base),
        [CodeURES] = new(3, 0x102, ParamCategory.Base),
    };

    // +14 m_adwActive: the parameter of the slot is set.
    private readonly bool[] _active = new bool[4];

    /// <summary>
    /// CTJ_CharParamKeeper::vf03: CTimedJob's slot 3 (with 0) and the parameter table; a missing
    /// argument is logged ("CTJ_CharParamKeeper::Create() Parameter has NULL Pointer") and asserted.
    /// </summary>
    public override bool Initialize(TimedJobManager manager, CharacterObject owner, TimedJobRecord record, int nArg4)
    {
        if (manager != null && owner != null && record != null)
            return base.Initialize(manager, owner, record, 0);
        Diagnostics.Log(LogFlags.FatalToFile, "CTJ_CharParamKeeper::Create() Parameter has NULL Pointer");
        Diagnostics.AssertFail("CTJ_CharParamKeeper::Initialize");
        return false;
    }

    /// <summary>CTJ_CharParamKeeper::vf08: true before the end time (unsigned); then <see cref="OnExpired"/> (false when it ran).</summary>
    public override bool Update(Game game, float fElapsed)
    {
        if (unchecked((uint)clock.Now) < unchecked((uint)Record!.TimeToKeep))
        {
            Elapsed += fElapsed;
            return true;
        }
        return !OnExpired(game);
    }

    /// <summary>CTJ_CharParamKeeper::vf09: the active slots cleared, then CTimedJob's slot 9.</summary>
    public override void Clear()
    {
        Array.Clear(_active);
        base.Clear();
    }

    /// <summary>CTJ_CharParamKeeper::vf11: the job ends at once (the TimeToKeep becomes now). True.</summary>
    public override bool Slot11()
    {
        Record!.TimeToKeep = clock.Now;
        return true;
    }

    /// <summary>
    /// CTJ_CharParamKeeper::vf12: the parameter of the code is set (the value as an unsigned
    /// number), 0x325F {owner game ID, JobID, code, value, seconds left}, item log 125. False
    /// (asserted) for an unknown code.
    /// </summary>
    public override bool Start(Game game)
    {
        TimedJobRecord record = Record!;
        int nCode = record.Data1;
        int nValue = record.Data2;
        int nLeft = unchecked(record.TimeToKeep - clock.Now);
        int nJobID = record.JobID;
        if (!FindParam(nCode, out Entry entry))
            return false;
        SetParam(entry, true, unchecked((uint)nValue));
        if (Manager!.AllocMsg(MsgStarted) is { } msg)
        {
            msg.WriteUInt32(Owner!.GameID).WriteInt32(nJobID).WriteInt32(nCode).WriteInt32(nValue).WriteInt32(nLeft);
            Manager.SendMsg(msg);
        }
        Manager.LogItem(game, LogStarted, 0, 0, unchecked((uint)nCode), record.JobID, null, record, null);
        return true;
    }

    /// <summary>
    /// CTJ_CharParamKeeper::vf15: the parameter is removed, 0x3261 {owner game ID, JobID, code},
    /// item log 127. False (asserted) for an unknown code.
    /// </summary>
    public bool OnExpired(Game game)
    {
        TimedJobRecord record = Record!;
        int nCode = record.Data1;
        int nValue = record.Data2;
        int nJobID = record.JobID;
        if (!FindParam(nCode, out Entry entry))
            return false;
        SetParam(entry, false, unchecked((uint)nValue));
        if (Manager!.AllocMsg(MsgExpired) is { } msg)
        {
            msg.WriteUInt32(Owner!.GameID).WriteInt32(nJobID).WriteInt32(nCode);
            Manager.SendMsg(msg);
        }
        Manager.LogItem(game, LogExpired, 0, 255, unchecked((uint)nCode), record.JobID, null, record, null);
        return true;
    }

    // sub_6553C0: the entry of the code; an unknown code asserts.
    private static bool FindParam(int nCode, out Entry entry)
    {
        if (s_params.TryGetValue(nCode, out entry))
            return true;
        Diagnostics.AssertFail("CTJ_CharParamKeeper::FindParam: code " + nCode);
        return false;
    }

    // sub_655430: nothing when the slot already has the state; else the parameter is set (keyed
    // by the JobID) or removed.
    private void SetParam(Entry entry, bool bOn, uint dwValue)
    {
        if (bOn == _active[entry.Index])
            return;
        _active[entry.Index] = bOn;
        uint dwKey = unchecked((uint)Record!.JobID);
        if (bOn)
            Owner!.Params.Set(entry.ParamID, entry.Kind, dwKey, dwValue);
        else
            Owner!.Params.Remove(entry.ParamID, dwKey);
    }
}
