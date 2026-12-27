using System.Globalization;
using JmxVsro.GameServer.Objects.Cos;
using JmxVsro.GameServer.Skills;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Records;

namespace JmxVsro.GameServer.Objects.TimedJobs;

/// <summary>
/// CTJ_SkillKeeper (TJ_SkillKeeper.cpp; vftable 0xB04F2C, category 0): a timed skill of a player
/// (a mall buff). <see cref="Start"/> casts the skill on the owner for the time left,
/// <see cref="Update"/> counts it down (a record with Data2 1 keeps an end time, else the seconds
/// left) and saves the record every 300 seconds; the job ends the buff when the time is over.
/// CTJ_SkillKeeperForPet derives from it (the class is not sealed for that).
/// </summary>
/// <remarks>
/// The original's member trigger (CClassTrigger, +20) is the target block's
/// <see cref="SkillTargetBlock.Trigger"/> here.
/// </remarks>
public class SkillKeeper(TimedJobClock clock) : TimedJob
{
    /// <summary>The report of the buff (0x3206 {0 | 8 and the pet's game ID, action ID, duration}).</summary>
    public const ushort MsgSkillState = 0x3206;
    /// <summary>The Basic_Code whose duration is not capped at 'dura'.</summary>
    public const string UncappedSkillCode = "SKILL_MALL_PRE_APRU_4W_01";

    /// <summary>The clocks the keeper reads.</summary>
    protected TimedJobClock Clock { get; } = clock;

    /// <summary>+14 m_bActive: 1 after the constructor.</summary>
    public bool Active { get; protected set; } = true;
    /// <summary>+18 m_bStopRequested: the buff ended itself (the trigger's kind 1).</summary>
    public bool StopRequested { get; protected set; }
    /// <summary>+1C m_fTick.</summary>
    protected float Tick { get; set; }

    /// <summary>
    /// CTJ_SkillKeeper::vf01 (0x6514A0): nothing without a record ID; an active job saves its
    /// record (CTimedJob's slot 1), an ended one deletes it ("DELETE _TIMEDJOB WHERE ID = %d").
    /// </summary>
    public override string BuildSaveQuery()
    {
        int nID = RecordID;
        if (nID == 0)
            return string.Empty;
        if (Active)
            return base.BuildSaveQuery();
        return string.Create(CultureInfo.InvariantCulture, $"DELETE _TIMEDJOB WHERE ID = {nID}");
    }

    // The statement of the record every 300 seconds of the job (AQ_BrutalQuery::Post of slot 1).
    private void SaveEvery300(Game game)
    {
        if (Elapsed < 300.0)
            return;
        Elapsed = (float)(Elapsed - 300.0);
        game.PostTimedJobBrutalQuery(BuildSaveQuery());
    }

    /// <summary>
    /// CTJ_SkillKeeper::vf08 (0x6511D0): the whole seconds of the tick (64-bit truncation) leave
    /// it; the job ends at its end time (Data2 1) or when the seconds run out (Data2 0; another
    /// Data2 asserts). An ended job that the buff did not stop itself ends the buff of the job's
    /// skill and writes item log 111. <see cref="Active"/>.
    /// </summary>
    public override bool Update(Game game, float fElapsed)
    {
        TimedJobRecord record = Record!;
        Elapsed = fElapsed + Elapsed;
        Tick = fElapsed + Tick;
        if (Tick > 1.0)
        {
            uint dwSeconds = unchecked((uint)(long)Tick);
            if (record.Data2 == 1)
            {
                uint dwNow = unchecked((uint)Clock.Now);
                if (unchecked((uint)record.TimeToKeep) <= dwNow)
                {
                    Active = false;
                    Elapsed = 0f;
                    Tick = 0f;
                }
                else
                {
                    Tick = (float)(Tick - (double)dwSeconds);
                    SaveEvery300(game);
                }
            }
            else if (record.Data2 != 0)
            {
                Diagnostics.AssertFail("CTJ_SkillKeeper::Update: Data2 " + record.Data2);
            }
            else if (unchecked((uint)record.TimeToKeep) <= dwSeconds)
            {
                record.TimeToKeep = 0;
                Elapsed = 0f;
                Active = false;
                Tick = 0f;
            }
            else
            {
                record.TimeToKeep = unchecked(record.TimeToKeep - (int)dwSeconds);
                Tick = (float)(Tick - (double)dwSeconds);
                SaveEvery300(game);
            }
        }
        if (!Active && !StopRequested)
        {
            Owner!.SkillBlock.FindBuff(unchecked((uint)record.JobID), 0)?.End(1);
            Manager!.LogItem(game, 111, 0, 0, 0, record.JobID, null, record, null);
        }
        return Active;
    }

    /// <summary>CTJ_SkillKeeper::vf09 (0x650D20): CTimedJob's slot 9, then the tick and the stop request are cleared.</summary>
    public override void Clear()
    {
        base.Clear();
        Tick = 0f;
        StopRequested = false;
    }

    /// <summary>
    /// CTJ_SkillKeeper::vf12 (0x650E70): an expired record (or a JobID that is no skill) ends the
    /// job (true). Else the targets (flag 12, the duration the seconds left in ms, capped at 'dura'
    /// unless the skill is <see cref="UncappedSkillCode"/>, the job's trigger) and an action (cast
    /// state 0x3000, stage 2) join the owner's actions; the cast is announced (0xB070 kind 1, 0xB071
    /// kind 1) and the action gets a second parameter block (the first goes back) whose action ID
    /// goes out with 0x3206 {0 | 8 and the pet's game ID, action ID, duration}; then the overlaps
    /// are set and the skill is engaged. True.
    /// </summary>
    /// <remarks>
    /// The original compares the Basic_Code with CompareStringA of the user locale without flags
    /// (case-sensitive); the port compares ordinally.
    /// </remarks>
    public override bool Start(Game game)
    {
        TimedJobRecord record = Record!;
        Tick = 0f;
        bool bValid = record.TimeToKeep != 0;
        if (record.Data2 == 1)
            bValid = unchecked((uint)Clock.Now) < unchecked((uint)record.TimeToKeep);
        if (!bValid)
        {
            Active = false;
            return true;
        }
        // A job ID that is no skill ends the job like an expired one (the original reads the skill
        // through NULL below).
        if (game.Skills.Find(unchecked((uint)record.JobID)) is not { } skill)
        {
            Active = false;
            return true;
        }
        CharacterObject owner = Owner!;
        int nSeconds = record.Data2 == 1 ? unchecked(record.TimeToKeep - Clock.Now) : record.TimeToKeep;
        SkillTargetBlock targets = new()
        {
            MainTargetID = 0,
            TargetID = 0,
            Flag = 12,
            Duration = unchecked((uint)(1000 * nSeconds)),
            SkillID = unchecked((uint)record.JobID),
            Trigger = OnTrigger,
        };
        uint dwDura = skill.Params.GetU(SkillSlot.Dura);
        if (targets.Duration > dwDura && !string.Equals(skill.Ref.BasicCode, UncappedSkillCode, StringComparison.Ordinal))
            targets.Duration = dwDura;

        SkillEngine engine = game.SkillEngine;
        SkillActionData first = new(skill, engine.ActionIds);
        SkillEngine.SendCastStart(owner, first, 0x3000, targets);
        SkillEngine.SendResult(owner, 1, 0, first.ActionID, false);
        SkillActionData data = new(skill, engine.ActionIds);
        first.Release(engine.ActionIds);
        SkillAction action = new(targets, data) { CastState = 0x3000, StartTick = game.TickCount, Stage = 2 };
        SkillBlock block = owner.SkillBlock;
        block.AddAction(action);
        SkillEngine.SendBuffData(owner, data, skill);
        if (Manager!.AllocMsg(MsgSkillState) is { } msg)
        {
            if (owner.IsPet)
                msg.WriteByte(8).WriteUInt32(owner.GameID);
            else
                msg.WriteByte(0);
            msg.WriteUInt32(data.ActionID).WriteUInt32(targets.Duration);
            Manager.SendMsg(msg);
        }
        action.StartTick = game.TickCount;
        if (skill.Ref.ActionOverlap != 0)
            block.SetOverlapBits(unchecked((uint)skill.Ref.ActionOverlap), false);
        if (skill.Params.Has(SkillSlot.Ovl2))
            block.SetOverlapBits(skill.Params.GetU(SkillSlot.Ovl2), false);
        engine.EngageSkill(owner, action);
        Active = true;
        return true;
    }

    /// <summary>sub_651480 (the trigger's slot 1): kind 1 (the buff ended) stops the job at the next Update without a buff end there.</summary>
    public void OnTrigger(int nKind, SkillAction action)
    {
        if (nKind == 1)
        {
            Active = false;
            StopRequested = true;
        }
    }

    /// <summary>
    /// sub_650D40: a target block of the skill (flag 0; its duration capped at 'dura' with an
    /// assert) passes CheckSkillPreEngageCondition_2 (kind 255); else the error goes to a COS's
    /// owner (0xB070 {2, error}) or the character's skill block (SendError). A skill without 'dura'
    /// (or no skill) asserts and fails with 0x3003. True without an error.
    /// </summary>
    public static bool CanEngage(Game game, uint dwSkillID, CharacterObject chr)
    {
        SkillTargetBlock targets = new() { Flag = 0, MainTargetID = 0, TargetID = 0, SkillID = dwSkillID };
        SkillData? skill = game.Skills.Find(dwSkillID);
        ushort wError;
        if (skill != null && skill.Params.Has(SkillSlot.Dura))
        {
            if (targets.Duration > skill.Params.GetU(SkillSlot.Dura))
            {
                Diagnostics.AssertFail("CTJ_SkillKeeper::CanEngage: duration");
                targets.Duration = skill.Params.GetU(SkillSlot.Dura);
            }
            wError = game.SkillEngine.CheckPreEngage(chr, targets, 255, null);
        }
        else
        {
            Diagnostics.AssertFail("CTJ_SkillKeeper::CanEngage: no 'dura'");
            wError = 0x3003;
        }
        if (wError != 0)
        {
            if (chr is CosObject cos)
            {
                if (cos.Owner is { } cosOwner)
                {
                    if (cosOwner.AllocClientMsg(SkillEngine.MsgCast) is { } msg)
                    {
                        msg.WriteByte(2).WriteUInt16(wError);
                        cosOwner.SendClientMsg(msg);
                    }
                }
            }
            else
            {
                SkillEngine.SendError(chr, wError);
            }
        }
        return wError == 0;
    }
}
