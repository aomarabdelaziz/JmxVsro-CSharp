using JmxVsro.GameServer.Items.Consumables;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Objects.TimedJobs;

/// <summary>
/// CCompositeItemWork (CompositeItemWork.cpp; vftable 0xB050DC): the base of the works of a
/// <see cref="CompositeItemKeeper"/>. <see cref="Job"/> is the keeper whose manager carries the
/// messages.
/// </summary>
public abstract class CompositeItemWork
{
    /// <summary>0x653890: the body of <see cref="Reset"/>.</summary>
    protected CompositeItemWork() => ResetBase();

    /// <summary>+04 the period of the reports (3600 s).</summary>
    public float Period { get; set; }
    /// <summary>+08 m_fValue: the seconds of the current period.</summary>
    public float Value { get; set; }
    /// <summary>+0C m_dw0C: 1 when the work reports to the client.</summary>
    public bool Notify { get; set; }
    /// <summary>+10 m_pJob: the keeper.</summary>
    public CompositeItemKeeper? Job { get; set; }

    /// <summary>The record of the job.</summary>
    protected TimedJobRecord Record => Job!.Record!;

    /// <summary>time(NULL) of the job's clock.</summary>
    protected int Now => Job!.Clock.Now;

    /// <summary>Slot 1: the work starts (the derived works send their start message).</summary>
    public abstract void OnStart(Game game);

    /// <summary>CCompositeItemWork::vf02 (0x6538A0): the seconds join the current period.</summary>
    public virtual void AddValue(Game game, float fValue) => Value = fValue + Value;

    /// <summary>CCompositeItemWork::vf03 (0x6538B0): the job, the value 0, the reports on, the period 3600.</summary>
    public virtual void Reset() => ResetBase();

    private void ResetBase()
    {
        Job = null;
        Value = 0f;
        Notify = true;
        Period = 3600.0f;
    }

    /// <summary>Slot 4: the work ends (the derived works send their end message).</summary>
    public abstract void OnEnd(Game game);

    /// <summary>sub_653920: slot 7 of the job's manager.</summary>
    protected Msg? AllocMsg(ushort wOpcode) => Job!.Manager!.AllocMsg(wOpcode);

    /// <summary>sub_653930: slot 8 of the job's manager.</summary>
    protected void SendMsg(Msg msg) => Job!.Manager!.SendMsg(msg);

    /// <summary>sub_653F70: the uses left (Data5 &gt;&gt; 16).</summary>
    public uint GetRemainCount() => unchecked((uint)Record.Data5) >> 16;

    /// <summary>sub_653F90: Data5.</summary>
    public uint GetMaxCount() => unchecked((uint)Record.Data5);

    /// <summary>sub_653F20: one use less (none below 0).</summary>
    public void UseOnce()
    {
        TimedJobRecord record = Record;
        ushort wRemain = unchecked((ushort)((uint)record.Data5 >> 16));
        ushort wMax = unchecked((ushort)record.Data5);
        if (wRemain != 0)
            --wRemain;
        record.Data5 = unchecked((int)(wMax | ((uint)wRemain << 16)));
    }

    /// <summary>
    /// sub_6538D0 (CUsedObjectLimit::LogUse): item log 122 (from, to, JobID, Data1, Data2 as the
    /// item, the record as the parameter) when the owner is a player, else asserted.
    /// </summary>
    protected void LogUse(Game game, byte byFrom, byte byTo, int nJobID, int nData1, int nData2, TimedJobRecord record)
    {
        if (Job!.Owner is not PlayerCharacter)
        {
            Diagnostics.AssertFail("CUsedObjectLimit::LogUse: not a player");
            return;
        }
        Job.Manager!.LogItem(game, 122, byFrom, byTo, unchecked((uint)nJobID), nData1, null, nData2, record);
    }

    /// <summary>
    /// sub_654790 (CUsedObjectLimit::UseAvatarNotice; CGObjPC::OnServiceUse2Req): the owner must
    /// be a player and Data2 the ID of an item 3-3-3-4 without the bionic bit (asserted, 2 without
    /// the player or the item; 2 for another type); the player's avatar notice value (+0x21D4)
    /// becomes Data2 and the use is logged (122: 1, 0xFF). 1.
    /// </summary>
    /// <remarks>
    /// A member of the base here: the original calls it on the buff item work of 0x7160 through a
    /// CUsedObjectLimit cast; it reads only the base's job.
    /// </remarks>
    public ushort UseAvatarNotice(Game game)
    {
        if (Job!.Owner is not PlayerCharacter pc)
        {
            Diagnostics.AssertFail("CUsedObjectLimit::UseAvatarNotice: not a player");
            return 2;
        }
        TimedJobRecord record = Record;
        if (game.Services.RefData.FindRefObj(record.Data2) is not { } refObj)
        {
            Diagnostics.AssertFail("CUsedObjectLimit::UseAvatarNotice: no item " + record.Data2);
            return 2;
        }
        if (!RefTypeID.Is(refObj.TypeID, 0, 3, 3, 3, 4))
            return 2;
        pc.SetField21D4(unchecked((uint)record.Data2));
        LogUse(game, 1, 0xFF, record.JobID, record.Data1, record.Data2, record);
        return 1;
    }
}

/// <summary>
/// CUsedObjectLimit (UsedObjectLimit.cpp; vftable 0xB05140): a work with a limited number of
/// uses per period (Data5: the uses left in the high WORD, the uses of a period in the low WORD;
/// Data4 the end of the period, Data3 its seconds). The four opcodes are those of the derived
/// work (start, end, report, renewal).
/// </summary>
public abstract class UsedObjectLimit : CompositeItemWork
{
    /// <summary>+14 m_awOpcode: the start, end, report and renewal messages (0 after Reset).</summary>
    protected ushort[] Opcodes { get; } = new ushort[4];

    /// <summary>sub_653A10: the seconds left until Data4.</summary>
    public int GetRemainSeconds() => TimedJob.GetRemainSeconds(Record.Data4, Now);

    /// <summary>
    /// sub_653A40: a positive value asserts. Else Data4 moves on by the periods that have passed
    /// plus one (the count an unsigned division truncated to a BYTE), the uses are refilled
    /// (Data5 = max | max &lt;&lt; 16) and the renewal is logged (122: 2, the uses left).
    /// </summary>
    /// <remarks>A period of 0 asserts and renews nothing (the original divides by zero).</remarks>
    public void RenewPeriod(Game game, int nRemainSeconds)
    {
        if (nRemainSeconds > 0)
        {
            Diagnostics.AssertFail("CUsedObjectLimit::RenewPeriod: " + nRemainSeconds);
            return;
        }
        TimedJobRecord record = Record;
        if (record.Data3 == 0)
        {
            // The original divides by zero here.
            Diagnostics.AssertFail("CUsedObjectLimit::RenewPeriod: no period");
            return;
        }
        byte byPeriods = unchecked((byte)((uint)-nRemainSeconds / (uint)record.Data3));
        record.Data4 = unchecked(record.Data4 + (byPeriods + 1) * record.Data3);
        ushort wMax = unchecked((ushort)record.Data5);
        record.Data5 = unchecked((int)(wMax | ((uint)wMax << 16)));
        LogUse(game, 2, unchecked((byte)GetRemainCount()), record.JobID, record.Data1, record.Data2, record);
    }

    /// <summary>
    /// CUsedObjectLimit::vf01 (0x653B40): a used up period is renewed; with the reports on the
    /// start message {JobID, seconds to TimeToKeep, Data2, BYTE uses left}.
    /// </summary>
    public override void OnStart(Game game)
    {
        TimedJobRecord record = Record;
        int nRemain = GetRemainSeconds();
        if (nRemain <= 0)
            RenewPeriod(game, nRemain);
        if (!Notify)
            return;
        if (AllocMsg(Opcodes[0]) is { } msg)
        {
            byte byRemain = unchecked((byte)GetRemainCount());
            int nLeft = TimedJob.GetRemainSeconds(record.TimeToKeep, Now);
            msg.WriteInt32(record.JobID).WriteInt32(nLeft).WriteInt32(record.Data2).WriteByte(byRemain);
            SendMsg(msg);
        }
    }

    /// <summary>
    /// CUsedObjectLimit::vf02 (0x653C30): the base's; a used up period is renewed, the job's record
    /// saved (AQ_BrutalQuery) and, with the reports on, the renewal message {JobID, Data2} sent.
    /// Once the value reaches the period it loses the period and, with the reports on, the report
    /// message {JobID, seconds to TimeToKeep, Data2, BYTE uses left} is sent.
    /// </summary>
    public override void AddValue(Game game, float fValue)
    {
        base.AddValue(game, fValue);
        TimedJobRecord record = Record;
        int nRemain = TimedJob.GetRemainSeconds(record.Data4, Now);
        if (nRemain <= 0)
        {
            RenewPeriod(game, nRemain);
            game.PostTimedJobBrutalQuery(Job!.BuildSaveQuery());
            if (Notify && AllocMsg(Opcodes[3]) is { } renew)
            {
                renew.WriteInt32(record.JobID).WriteInt32(record.Data2);
                SendMsg(renew);
            }
        }
        if (Period <= Value)
        {
            bool bNotify = Notify;
            Value = Value - Period;
            if (bNotify && AllocMsg(Opcodes[2]) is { } msg)
            {
                byte byRemain = unchecked((byte)GetRemainCount());
                int nLeft = TimedJob.GetRemainSeconds(record.TimeToKeep, Now);
                msg.WriteInt32(record.JobID).WriteInt32(nLeft).WriteInt32(record.Data2).WriteByte(byRemain);
                SendMsg(msg);
            }
        }
    }

    /// <summary>CUsedObjectLimit::vf03 (0x653F00): the base's, then the opcodes 0.</summary>
    public override void Reset()
    {
        base.Reset();
        Array.Clear(Opcodes);
    }

    /// <summary>CUsedObjectLimit::vf04 (0x653E80): with the reports on, the end message {JobID, Data2}.</summary>
    public override void OnEnd(Game game)
    {
        if (!Notify)
            return;
        if (AllocMsg(Opcodes[1]) is { } msg)
        {
            msg.WriteInt32(Record.JobID).WriteInt32(Record.Data2);
            SendMsg(msg);
        }
    }

    /// <summary>Slot 7: the use of the item with the use message; the result code (1 used).</summary>
    public abstract ushort Use(Game game, Msg msg);
}

/// <summary>
/// CUsedItemLimit (UsedItemLimit.cpp; vftable 0xB05164, 'UIL1'): a limited use item (the item of
/// the record's Data2) with the messages 0x3159 (start), 0x315B (end), 0x315A (report), 0x3161
/// (renewal).
/// </summary>
public sealed class UsedItemLimit : UsedObjectLimit
{
    /// <summary>CUsedItemLimit::ctor (0x653FA0): the opcodes.</summary>
    public UsedItemLimit() => SetOpcodes();

    private void SetOpcodes()
    {
        Opcodes[0] = 0x3159;
        Opcodes[1] = 0x315B;
        Opcodes[2] = 0x315A;
        Opcodes[3] = 0x3161;
    }

    /// <summary>
    /// CUsedItemLimit::vf07 (0x654080): the item of Data2 (asserted, 2) must be an expendable 3-3
    /// (else 2); a dead player may only use a resurrection item 3-3-13-6 (else 0x1889). By TID3 /
    /// TID4: 3-1 UseResurrectScroll, 3-3 UseReturnScroll with the message, 1-8 the Hwan item, 13-6
    /// UseResurrection (Params[0] the amount, [2] the experience rate, [1] the recovery rate);
    /// other types 2. The Hwan item checks first (CheckHwanItem); on the last use (the BYTE of the
    /// uses left - 1 not above 0) the job of the item ends (its TimeToKeep becomes now), a running
    /// 'thp' char param job ends through its slot 11 (none: "pTimedJob has NULL Pointer!" and 2;
    /// slot 11 failing asserts, 2) and the item's cool time starts; then UseHwanItem with
    /// Params[0]. A result of 1 is logged (122: 1, the uses left - 1).
    /// </summary>
    public override ushort Use(Game game, Msg msg)
    {
        ushort wResult = 2;
        if (Job!.Owner is not PlayerCharacter pc)
        {
            Diagnostics.AssertFail("CUsedItemLimit::Use: not a player");
            return 2;
        }
        TimedJobRecord record = Record;
        if (game.Services.RefData.FindRefObj(record.Data2) is not RefObjItem refItem)
        {
            Diagnostics.AssertFail("CUsedItemLimit::Use: no item " + record.Data2);
            return 2;
        }
        ushort wTypeID = refItem.TypeID;
        if (!RefTypeID.Is(wTypeID, 0, 3, 3))
            return 2;
        if (pc.LifeState == 2 && ((wTypeID & 0x780) != 0x680 || (wTypeID & 0xF800) != 0x3000))
            return 0x1889;
        switch ((wTypeID >> 7) & 0x0F)
        {
            case 1:
                if ((wTypeID & 0xF800) != 0x4000)
                    return wResult;
                wResult = ItemUse.CheckHwanItem(pc);
                if (wResult != 1)
                    return wResult;
                if (Job!.Record == null)
                {
                    Diagnostics.AssertFail("CUsedItemLimit::Use: no record");
                    return 2;
                }
                if ((byte)GetRemainCount() - 1 <= 0)
                {
                    if (pc.TimedJobMgr.FindCompositeItemJob(CompositeItemKeeper.WorkUsedItemLimit, record.Data2) != null)
                        record.TimeToKeep = Now;
                    if (pc.TimedJobMgr.HasCharParamJob(CharParamKeeper.CodeTHP))
                    {
                        // The kind 10 service is a timed job (its slot 11).
                        TimedJob? thp = FindThpCharParamJob(pc);
                        if (thp == null)
                        {
                            Diagnostics.Log(0x2000001, "pTimedJob has NULL Pointer!");
                            Diagnostics.AssertFail("CUsedItemLimit::Use: no 'thp' job");
                            return 2;
                        }
                        if (!thp.Slot11())
                        {
                            Diagnostics.AssertFail("CUsedItemLimit::Use: slot 11");
                            return 2;
                        }
                    }
                    if (refItem.CoolTime != 0)
                        pc.CoolTimes.StartItemCoolTime(unchecked((uint)refItem.ID), refItem.CoolTimeID, refItem.CoolTime, 0, game.TickCount, game, pc);
                }
                wResult = ItemUse.UseHwanItem(pc, unchecked((byte)refItem.Params[0].Param));
                break;
            case 3:
                if ((wTypeID >> 11) == 1)
                    wResult = ItemUse.UseResurrectScroll(game, pc, refItem.Params[0].Param, refItem.Params[1].Param,
                                                         refItem.Params[2].Desc, refItem.Params[3].Desc);
                else if ((wTypeID >> 11) == 3)
                    wResult = ItemUse.UseReturnScroll(game, pc, msg, refItem.Params[0].Param, refItem.Params[1].Param);
                else
                    return wResult;
                break;
            case 13:
                if ((wTypeID & 0xF800) != 0x3000)
                    return wResult;
                wResult = ItemUse.UseResurrection(game, pc, unchecked((uint)refItem.Params[0].Param),
                                                  unchecked((uint)refItem.Params[2].Param), unchecked((uint)refItem.Params[1].Param));
                break;
            default:
                return wResult;
        }
        if (wResult == 1)
            LogUse(game, 1, unchecked((byte)(GetRemainCount() - 1)), record.JobID, record.Data1, record.Data2, record);
        return wResult;
    }

    /// <summary>
    /// CTimedJobManager::FindThpCharParamJob (GObjPC.cpp:2194; CGObjPC::FindKind10Service): the
    /// first char param job (category 10) of the code 'thp', null for none.
    /// </summary>
    private static TimedJob? FindThpCharParamJob(PlayerCharacter pc)
    {
        foreach (TimedJob job in pc.TimedJobMgr.Jobs)
        {
            if (job.Record is { Category: TimedJobCategory.CharParam } r && r.Data1 == CharParamKeeper.CodeTHP)
                return job;
        }
        return null;
    }
}

/// <summary>CUsedQuestLimit (vftable 0xB05188, 'UQL1'): no reports (m_dw0C 0); a use does nothing (1).</summary>
public sealed class UsedQuestLimit : UsedObjectLimit
{
    /// <summary>CUsedQuestLimit::ctor (0x6543D0): the reports off.</summary>
    public UsedQuestLimit() => Notify = false;

    /// <summary>CUsedQuestLimit::vf07 (0x6544A0): 1.</summary>
    public override ushort Use(Game game, Msg msg) => 1;
}

/// <summary>
/// CBuffItem (BuffItem.cpp; vftable 0xB051AC, 'BFI1'): the messages 0x315C (start), 0x315D (every
/// period) and 0x315E (end) carry the JobID, the seconds left and Data2.
/// </summary>
public class BuffItem : CompositeItemWork
{
    /// <summary>The start, report and end messages.</summary>
    public const ushort MsgStart = 0x315C, MsgUpdate = 0x315D, MsgEnd = 0x315E;

    // {JobID, seconds left, Data2} of a buff item message.
    private void WriteState(Msg msg)
    {
        TimedJobRecord record = Record;
        int nRemain = TimedJob.GetRemainSeconds(record.TimeToKeep, Now);
        msg.WriteInt32(record.JobID).WriteInt32(nRemain).WriteInt32(record.Data2);
    }

    /// <summary>CBuffItem::vf01 (0x654580): the start message (when allocated).</summary>
    public override void OnStart(Game game)
    {
        if (AllocMsg(MsgStart) is { } msg)
        {
            WriteState(msg);
            SendMsg(msg);
        }
    }

    /// <summary>CBuffItem::vf02 (0x654630): the base adds the time; a full period is taken off and reported.</summary>
    public override void AddValue(Game game, float fValue)
    {
        base.AddValue(game, fValue);
        if (Period <= Value)
        {
            Value = Value - Period;
            if (AllocMsg(MsgUpdate) is { } msg)
            {
                WriteState(msg);
                SendMsg(msg);
            }
        }
    }

    /// <summary>CBuffItem::vf03 (0x654780): the base's Reset, then the value 0.</summary>
    public override void Reset()
    {
        base.Reset();
        Value = 0f;
    }

    /// <summary>CBuffItem::vf04 (0x654710): {JobID, Data2} (when allocated).</summary>
    public override void OnEnd(Game game)
    {
        if (AllocMsg(MsgEnd) is { } msg)
        {
            msg.WriteInt32(Record.JobID).WriteInt32(Record.Data2);
            SendMsg(msg);
        }
    }
}

/// <summary>
/// CBuffCharacterStatus (BuffCharacterStatus.cpp; vftable 0xB051CC, 'BCS1'): the messages 0x325C
/// (start), 0x325D (every period) and 0x325E (end) carry the owner's game ID, the JobID, the
/// seconds left (start / report) and Data2 as a BYTE. CBuffCharacterStatusForPet derives from it.
/// </summary>
public class BuffCharacterStatus : CompositeItemWork
{
    /// <summary>The start, report and end messages.</summary>
    public const ushort MsgStart = 0x325C, MsgUpdate = 0x325D, MsgEnd = 0x325E;

    /// <summary>CBuffCharacterStatus::vf01 (0x654980): the seconds left (CDateTime::GetCurrent) are taken before the message.</summary>
    public override void OnStart(Game game)
    {
        TimedJobRecord record = Record;
        int nRemain = TimedJob.GetRemainSeconds(record.TimeToKeep, Now);
        if (AllocMsg(MsgStart) is not { } msg)
            return;
        msg.WriteUInt32(Job!.Owner!.GameID).WriteInt32(record.JobID).WriteInt32(nRemain).WriteByte(unchecked((byte)record.Data2));
        SendMsg(msg);
    }

    /// <summary>CBuffCharacterStatus::vf02 (0x654A50): as <see cref="BuffItem.AddValue"/> with this work's report.</summary>
    public override void AddValue(Game game, float fValue)
    {
        base.AddValue(game, fValue);
        if (Period <= Value)
        {
            Value = Value - Period;
            if (AllocMsg(MsgUpdate) is not { } msg)
                return;
            TimedJobRecord record = Record;
            int nRemain = TimedJob.GetRemainSeconds(record.TimeToKeep, Now);
            msg.WriteUInt32(Job!.Owner!.GameID).WriteInt32(record.JobID).WriteInt32(nRemain).WriteByte(unchecked((byte)record.Data2));
            SendMsg(msg);
        }
    }

    /// <summary>CBuffCharacterStatus::vf04 (0x654B50): {owner game ID, JobID, Data2 BYTE}.</summary>
    public override void OnEnd(Game game)
    {
        if (AllocMsg(MsgEnd) is not { } msg)
            return;
        msg.WriteUInt32(Job!.Owner!.GameID).WriteInt32(Record.JobID).WriteByte(unchecked((byte)Record.Data2));
        SendMsg(msg);
    }
}
