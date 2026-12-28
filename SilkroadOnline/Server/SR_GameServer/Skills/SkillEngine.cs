using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;

namespace JmxVsro.GameServer.Skills;

/// <summary>
/// The skill engine (CGCharSkillBlock's behaviour, ZoeZoeRnd.cpp, and the action handlers of
/// skill\SkillGlobal.cpp): the cast requests, the action handlers (SkillActionHandler), the checks
/// before a cast (CheckSkillPreEngageCondition_2), the update of a skill block and the messages.
/// The state of each character is its <see cref="SkillBlock"/>; the engine is a member of the game
/// (it finds objects, reads the reference skills and the tick count) and owns the action IDs.
/// </summary>
/// <remarks>
/// <para>The original's static singletons (g_SkillActionIDPool, g_bLogDeadSkill, the action handler
/// table) are members here.</para>
/// <para>The buffs (kind 3) are SkillEngine.Buffs.cs, the parameters and effects of EngageSkill
/// SkillEngine.BuffParams.cs, the abnormal states of the hits SkillEngine.States.cs, the damage
/// returns SkillEngine.Defense.cs, the links, parasites and returned hits SkillEngine.Links.cs,
/// the skill objects SkillEngine.SkillObjects.cs.</para>
/// </remarks>
public sealed partial class SkillEngine
{
    /// <summary>The cast start / error (to the region / to the caster).</summary>
    public const ushort MsgCast = 0xB070;
    /// <summary>The result of an action (to the region).</summary>
    public const ushort MsgActionResult = 0xB071;
    /// <summary>The end of actions (to the region).</summary>
    public const ushort MsgActionEnd = 0xB072;

    private readonly Game _game;
    private readonly HashSet<string> _notes = [];

    internal SkillEngine(Game game)
    {
        _game = game;
        ActionIds = SkillActionIdPool.CreateInitialized();
        ResurrectionWaitQuery resurrection = new();
        game.Transactions.RegisterQuery(QueryResurrect, resurrection);
        game.Transactions.RegisterQuery(QueryResurrectSkill, resurrection);
    }

    /// <summary>g_SkillActionIDPool.</summary>
    public SkillActionIdPool ActionIds { get; }

    /// <summary>g_bLogDeadSkill: the trace lines of the skill handlers (off).</summary>
    public bool LogDeadSkill { get; set; }

    private SkillTable Table => _game.Skills;
    private uint Now => _game.TickCount;

    // CGame::FindObjectByID: the object of the game ID as a character, null otherwise.
    private CharacterObject? FindChar(uint dwGameID) => _game.FindObject(dwGameID) as CharacterObject;

    // A port-only note, once per text ("Not ported yet: ...").
    private void NoteOnce(string text)
    {
        if (_notes.Add(text))
            Diagnostics.Log(LogFlags.Notify, "Not ported yet: " + text);
    }

    // ------------------------------------------------------------------------------------------
    // The requests

    /// <summary>
    /// CGCharSkillBlock::OnRequest (sub_59B7C0, the 0x7070 request): nothing for a dead or leaving
    /// owner, in motion 18, or while a cast with 'ao' runs; else the target block of the message is
    /// engaged (<see cref="PreEngage"/>).
    /// </summary>
    public int OnRequest(CharacterObject owner, Msg msg)
    {
        if (!CanRequest(owner))
            return 0;
        SkillTargetBlock targets = new();
        targets.Read(msg, false);
        return PreEngage(owner, targets);
    }

    /// <summary>
    /// CGCharSkillBlock::UseSkillOnTarget (sub_59B840): the checks of <see cref="OnRequest"/>, then a
    /// target block with the target (flag 1) is engaged.
    /// </summary>
    public int UseSkillOnTarget(CharacterObject owner, uint dwSkillID, uint dwTargetID)
    {
        if (!CanRequest(owner))
            return 0;
        SkillTargetBlock targets = new();
        targets.Init(dwSkillID, dwTargetID, SkillTargetFlags.Target);
        return PreEngage(owner, targets);
    }

    private static bool CanRequest(CharacterObject owner)
    {
        if (owner.LifeState is 2 or 3 || owner.MotionState == 18)
            return false;
        return owner.SkillBlock.Casting?.Data.Skill is not { } casting || !casting.Params.Has(SkillSlot.Ao);
    }

    /// <summary>
    /// CGCharSkillBlock::PreEngage (sub_59B480): an unknown skill is refused (0x3003). A new action
    /// with a new parameter block; 'fitp' turns the first target into a place (gone: 0x3006) and
    /// the owner to it; 'nmf' with 'curl' needs an abnormal state of the owner (0x3049). A single
    /// target that is a riding player (the owner not MOB_AUTOMOB) hands the cast to its cart,
    /// vehicle or pet (the ride; asserted without one). A cast of activity 2 stops a moving owner. The chain: the linked action's skill becomes the second skill (and the chain skill
    /// for a chain start); a chained skill takes the chain skill; a chain end clears it. The
    /// caster's buffs of 'skc' bit 2 or overlapped by the skill end, then event 0 of the action's
    /// handler; a character that is not a player hands the cast delay to its command source (event
    /// 4). A finished action (result not 0) leaves the block.
    /// </summary>
    public int PreEngage(CharacterObject owner, SkillTargetBlock targets)
    {
        SkillBlock block = owner.SkillBlock;
        if (Table.Find(targets.SkillID) is not { } skill)
        {
            SendError(owner, 0x3003);
            return 0;
        }
        SkillAction action = new(targets, new SkillActionData(skill, ActionIds));

        if (skill.Params.Has(SkillSlot.Fitp) && (targets.Flag & SkillTargetFlags.Placed) == 0)
        {
            // The original reads the first target through a checked access (an empty list throws).
            CharacterObject? target = targets.Targets.Count != 0 ? FindChar(targets.Targets[0].GameID) : null;
            if (target == null)
            {
                SendError(owner, 0x3006);
                action.Release(ActionIds);
                return 0;
            }
            targets.Place = target.Place;
            owner.Movement.SetDirection(GetAngleTo(owner, target.Place));
            targets.Flag = (byte)((targets.Flag ^ SkillTargetFlags.Target) | SkillTargetFlags.Placed);
        }

        if (owner.LastAbnormal == 0 && skill.Params.Has(SkillSlot.Nmf) && skill.Params.Has(SkillSlot.Curl))
        {
            SendError(owner, 0x3049);
            action.Release(ActionIds);
            return 0;
        }

        // A single target that is a riding player (not for MOB_AUTOMOB casters): the cast goes to
        // his cart / vehicle / pet instead.
        if ((targets.Flag & SkillTargetFlags.Target) != 0 && targets.Targets.Count == 1
            && RefObjIDOf(owner) != Table.AutoMobRefObjID
            && FindChar(targets.Targets[0].GameID) is PlayerCharacter { IsRiding: true } rider)
        {
            if (rider.CosMgr.Ride is not { } ride)
            {
                Diagnostics.AssertFail("CGCharSkillBlock::PreEngage: no ride");
            }
            else if (ride.IsCart || ride.IsVehicle || ride.IsPet)
            {
                targets.Targets.Clear();
                targets.Targets.Add(new SkillTarget { GameID = ride.GameID, By04 = 0, By05 = 100 });
            }
        }
        if (skill.Ref.BasicActivity == 2 && owner.Movement.IsMoving)
            owner.StopMove(owner.Movement.MoveAngle, true);

        SkillActionData data = action.Data;
        if (block.LinkedAction is { } linked)
        {
            data.SecondSkill = linked.Data.Skill;
            if (skill.Ref.BasicChainCode != 0 && skill.ChainedFrom == null)
                block.ChainSkill = linked.Data.Skill;
        }
        else if (skill.ChainedFrom != null && block.ChainSkill != null)
        {
            data.SecondSkill = block.ChainSkill;
        }
        if (skill.Ref.BasicChainCode == 0 && skill.ChainedFrom != null)
            block.ChainSkill = null;

        EndBuffsByFlags(owner, 2, skill);
        int nResult = HandleAction(0, owner, action);
        if (owner is not PlayerCharacter)
            owner.OnCommandEvent(4, unchecked((uint)GetCastDelay(owner, skill)), 0);
        if (nResult != 0 && !RemoveBuff(owner, action))
            action.Release(ActionIds);
        return 1;
    }

    /// <summary>CGObj::GetAngleTo (GObj.cpp): the angle (atan2 of the XZ offset across the regions) to the place.</summary>
    private static float GetAngleTo(CharacterObject owner, in NavPlace place)
    {
        System.Numerics.Vector3 offset = RegionId.OffsetXZ(owner.Place.Position, owner.Place.Region, place.Position, place.Region);
        return (float)Math.Atan2(offset.Z, offset.X);
    }

    // ------------------------------------------------------------------------------------------
    // The update and the stops

    /// <summary>
    /// CGCharSkillBlock::Update (sub_59BB80, from CGObjChar::UpdateStates): every action with an
    /// activity: a moving caster ends its 'skc' bit 1 actions, event 2 of its handler; a result not
    /// 0 takes it out (3: its ID is sent as ended), its parameters and modifiers go. Then the ended
    /// actions are sent.
    /// </summary>
    /// <remarks>
    /// The parameter statuses are updated first (an ended one takes its modifiers with it), then
    /// the damage returns and the returned hits of 'abnb' are applied.
    /// </remarks>
    public void Update(CharacterObject owner)
    {
        SkillBlock block = owner.SkillBlock;
        block.LastUpdateTick = Now;
        UpdateParamStatuses(owner);
        UpdateDamageReturns(owner);
        UpdateReturnedHits(owner);
        List<SkillAction> actions = block.Actions;
        for (int i = 0; i < actions.Count;)
        {
            SkillAction action = actions[i];
            SkillData skill = action.Data.Skill;
            if (skill.Ref.BasicActivity == 0)
            {
                ++i;
                continue;
            }
            if (skill.Params.Has(SkillSlot.Skc) && (skill.Params.Get(SkillSlot.Skc, 1) & 1) != 0
                && action.Data.Holder == SkillHolder.Caster && owner.Movement.IsMoving)
            {
                action.End(0);
            }
            int nResult = HandleAction(2, owner, action);
            if (nResult == 0)
            {
                ++i;
                continue;
            }
            // The handler may have changed the list (a removal before this action): find it again.
            int nAt = actions.IndexOf(action);
            if (nAt >= 0)
                actions.RemoveAt(nAt);
            if (nResult == 3)
                block.EndedActionIDs.Add(action.Data.ActionID);
            RemoveSkillParams(owner, skill);
            owner.Params.RemoveFromAllAndNotify(action.ParamKey);
            action.Release(ActionIds);
            i = nAt >= 0 ? nAt : i;
        }
        SendEndedActions(owner);
    }

    /// <summary>CGCharSkillBlock::UpdateCast (sub_59E840): the owner stops (with the notice).</summary>
    public static void UpdateCast(CharacterObject owner) => owner.StopMove(owner.Movement.MoveAngle, true);

    /// <summary>
    /// CGCharSkillBlock::Stop (sub_59FF80): every action (with <paramref name="bAll"/>), or the cast
    /// and the 'ao' / 'pw' buffs of kind 3 with an activity, end unless they have 'cbuf': event 6
    /// (3: the ID is sent as ended), the parameters and modifiers go. With <paramref name="bAll"/>
    /// no cast is left.
    /// </summary>
    public void Stop(CharacterObject owner, bool bAll)
    {
        SkillBlock block = owner.SkillBlock;
        List<SkillAction> actions = block.Actions;
        for (int i = 0; i < actions.Count;)
        {
            SkillAction action = actions[i];
            SkillData skill = action.Data.Skill;
            bool bStop = bAll
                || (skill.Ref.BasicActivity != 0
                    && ((block.Casting != null && action == block.Casting)
                        || (KindOf(skill) == 3 && (skill.Params.Has(SkillSlot.Ao) || skill.Params.Has(SkillSlot.Pw)))));
            if (skill.Params.Has(SkillSlot.Cbuf) || !bStop)
            {
                ++i;
                continue;
            }
            actions.RemoveAt(i);
            EndRemovedAction(owner, action);
        }
        if (bAll)
            block.Casting = null;
        SendEndedActions(owner);
    }

    /// <summary>
    /// CGCharSkillBlock::StopAll (sub_5A0100): every action with an activity that is not of kind 3
    /// and has no 'cbuf' / 'nbuf' / 'bbuf' ends (as <see cref="Stop"/>); no cast is left.
    /// </summary>
    public void StopAll(CharacterObject owner)
    {
        SkillBlock block = owner.SkillBlock;
        List<SkillAction> actions = block.Actions;
        for (int i = 0; i < actions.Count;)
        {
            SkillAction action = actions[i];
            SkillData skill = action.Data.Skill;
            if (skill.Ref.BasicActivity == 0 || KindOf(skill) == 3 || skill.Params.Has(SkillSlot.Cbuf)
                || skill.Params.Has(SkillSlot.Nbuf) || skill.Params.Has(SkillSlot.Bbuf))
            {
                ++i;
                continue;
            }
            actions.RemoveAt(i);
            EndRemovedAction(owner, action);
        }
        block.Casting = null;
        SendEndedActions(owner);
    }

    // The end of an action taken out of the list (Stop / StopAll): event 6, the parameters, the action.
    private void EndRemovedAction(CharacterObject owner, SkillAction action)
    {
        if (HandleAction(6, owner, action) == 3)
            owner.SkillBlock.EndedActionIDs.Add(action.Data.ActionID);
        RemoveSkillParams(owner, action.Data.Skill);
        owner.Params.RemoveFromAllAndNotify(action.ParamKey);
        action.Release(ActionIds);
    }

    /// <summary>
    /// CGCharSkillBlock::EndBuffsByFlags (sub_5A16C0): every action of the caster with an activity
    /// whose 'skc' block shares a bit with <paramref name="byFlags"/>, or that <paramref name="other"/>
    /// overlaps, ends: event 6 (3: 0xB072 {1, ID} to the region), its parameters and modifiers go.
    /// </summary>
    public void EndBuffsByFlags(CharacterObject owner, byte byFlags, SkillData? other)
    {
        List<SkillAction> actions = owner.SkillBlock.Actions;
        for (int i = 0; i < actions.Count;)
        {
            SkillAction action = actions[i];
            SkillData skill = action.Data.Skill;
            if (skill.Ref.BasicActivity == 0 || action.Data.Holder != SkillHolder.Caster)
            {
                ++i;
                continue;
            }
            bool bSkc = skill.Params.Has(SkillSlot.Skc) && (byFlags & skill.Params.Get(SkillSlot.Skc, 1)) != 0;
            if (!bSkc && !IsOverlappedBy(skill, other))
            {
                ++i;
                continue;
            }
            if (HandleAction(6, owner, action) == 3)
                SendActionEnd(owner, action.Data.ActionID);
            RemoveSkillParams(owner, skill);
            owner.Params.RemoveFromAllAndNotify(action.ParamKey);
            action.Release(ActionIds);
            actions.RemoveAt(i);
        }
    }

    /// <summary>
    /// RefSkill::IsOverlappedBy (sub_5A1840): an overlap byte 29 of <paramref name="other"/> against
    /// a 29 of the skill, or a 35 against a 35 or 29.
    /// </summary>
    public static bool IsOverlappedBy(SkillData skill, SkillData? other)
    {
        if (other == null)
            return false;
        uint dwOther = unchecked((uint)other.Ref.ActionOverlap);
        uint dwOverlap = unchecked((uint)skill.Ref.ActionOverlap);
        for (int nShift = 0; nShift < 24; nShift += 8)
        {
            byte byOther = unchecked((byte)(dwOther >> nShift));
            byte by = unchecked((byte)(dwOverlap >> nShift));
            if (byOther == 29)
            {
                if (by == 29)
                    return true;
            }
            else if (byOther == 35 && (by == byOther || by == 29))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// CGCharSkillBlock::RemoveBuff (sub_59E9B0): an action of the list leaves it, its parameters,
    /// modifiers and blocks go; false when it is not in the list.
    /// </summary>
    public bool RemoveBuff(CharacterObject owner, SkillAction action)
    {
        List<SkillAction> actions = owner.SkillBlock.Actions;
        int nAt = actions.IndexOf(action);
        if (nAt < 0)
            return false;
        RemoveSkillParams(owner, action.Data.Skill);
        owner.Params.RemoveFromAllAndNotify(action.ParamKey);
        action.Release(ActionIds);
        actions.RemoveAt(nAt);
        return true;
    }

    /// <summary>
    /// CGCharSkillBlock::EndBuff (sub_59F020): an active action ends: event 6 (3: 0xB072 {1, ID} to
    /// the region), then it leaves the block (<see cref="RemoveBuff"/>); false when it was not in it.
    /// </summary>
    public bool EndBuff(CharacterObject owner, SkillAction? action)
    {
        if (action == null || action.Active != 1)
            return false;
        if (HandleAction(6, owner, action) == 3)
            SendActionEnd(owner, action.Data.ActionID);
        if (RemoveBuff(owner, action))
            return true;
        action.Release(ActionIds);
        return false;
    }

    /// <summary>
    /// CGCharSkillBlock::RemoveSkillParams (sub_59EB20): the 'setv' parameter IDs of the skill leave
    /// the block's active values (all five, stopping at the first missing one).
    /// </summary>
    public static void RemoveSkillParams(CharacterObject owner, SkillData skill)
    {
        if (!skill.Params.Has(SkillParams.SetvSlot(0)))
            return;
        for (int i = 0; i < 5; ++i)
        {
            int nSlot = SkillParams.SetvSlot(i);
            if (!skill.Params.Has(nSlot))
                return;
            owner.SetSkillParamValue(skill.Params.GetU(nSlot), null);
        }
    }

    // ------------------------------------------------------------------------------------------
    // The values of a skill block

    /// <summary>Param1 of the skill: the kind of its action handler (g_dwSkillActionKind).</summary>
    public static int KindOf(SkillData skill) => skill.Ref.Param.Count != 0 ? skill.Ref.Param[0] : 0;

    /// <summary>
    /// CGCharSkillBlock::GetCastDelay (sub_5A1A40): the reuse delay; for a skill of activity 2 with
    /// an action duration the cast and action time (an unsigned sum kept as a float) scaled by
    /// parameter 140 (percent), rounded to a float and truncated.
    /// </summary>
    public static int GetCastDelay(CharacterObject owner, SkillData skill)
    {
        if (skill.Ref.BasicActivity != 2 || skill.Ref.ActionActionDuration == 0)
            return skill.Ref.ActionReuseDelay;
        float fTime = (float)(unchecked((uint)skill.Ref.ActionCastingTime) + (double)unchecked((uint)skill.Ref.ActionActionDuration));
        float fDelay = (float)(owner.GetParam(Objects.Params.ParamID.Param140) * fTime / 100.0);
        return unchecked((int)(long)fDelay);
    }

    /// <summary>
    /// CGCharSkillBlock::FindUsableSkill (sub_59D600): a player's usable skill
    /// (<see cref="PlayerCharacter.FindUsableSkill"/>); another character: a riding one or one
    /// transformed by an 'msch' 1 buff any skill, else a learned one (an NPC's default skills,
    /// <see cref="NpcObject.LearnDefaultSkills"/>).
    /// </summary>
    public SkillData? FindUsableSkill(CharacterObject owner, uint dwSkillID)
    {
        if (owner is PlayerCharacter player)
            return player.FindUsableSkill(dwSkillID);
        if (!owner.IsRiding)
        {
            SkillData? transform = owner.SkillBlock.TransformBuff?.Data.Skill;
            if ((transform == null || transform.Params.Get(SkillSlot.Msch) != 1) && !HasLearned(owner, dwSkillID))
                return null;
        }
        return Table.Find(dwSkillID);
    }

    /// <summary>CGCharSkillBlock::FindLearnedSkill (sub_59D680): a player's learned skill that is not hidden; an NPC's default skill.</summary>
    public static bool HasLearned(CharacterObject owner, uint dwSkillID) => owner switch
    {
        PlayerCharacter player => player.Skills.FindLearned(dwSkillID) != null,
        NpcObject npc => npc.LearnedSkills.Contains(dwSkillID),
        _ => false,
    };

    /// <summary>CGCharSkillBlock::GetBasicAttackSkillID (sub_59E710): a player's basic attack; 0 for others.</summary>
    public static uint GetBasicAttackSkillID(CharacterObject owner) =>
        owner is PlayerCharacter player ? player.BasicAttackSkillID : 0;

    // ------------------------------------------------------------------------------------------
    // The messages

    /// <summary>
    /// CGCharSkillBlock::SendError (sub_59AD90): to a player 0xB070 {2, error}; another character's
    /// command source gets event 4 (-1, 0).
    /// </summary>
    public static int SendError(CharacterObject owner, ushort wError)
    {
        if (owner is not PlayerCharacter player)
            return owner.OnCommandEvent(4, uint.MaxValue, 0);
        if (player.AllocClientMsg(MsgCast) is { } msg)
        {
            msg.WriteByte(2).WriteUInt16(wError);
            player.SendClientMsg(msg);
        }
        return 0;
    }

    /// <summary>
    /// CGCharSkillBlock::SendResult (sub_59AE10): another character's command source gets event 5
    /// (kind); a gold pet or a monster sends nothing more unless <paramref name="bForce"/>. 0xB071 to
    /// the region: kind 1 {1, action ID, 0 DWORD, 0}; else {kind, error, action ID}.
    /// </summary>
    public static void SendResult(CharacterObject owner, byte byKind, ushort wError, uint dwActionID, bool bForce)
    {
        if (owner is not PlayerCharacter)
        {
            owner.OnCommandEvent(5, byKind, 0);
            if ((owner.IsGoldPet || owner.IsMonster) && !bForce)
                return;
        }
        Msg msg = new(MsgActionResult);
        msg.WriteByte(byKind);
        if (byKind == 1)
            msg.WriteUInt32(dwActionID).WriteUInt32(0).WriteByte(0);
        else
            msg.WriteUInt16(wError).WriteUInt32(dwActionID);
        owner.SendToBlock(msg);
    }

    /// <summary>
    /// CGCharSkillBlock::SendCastStart (sub_59E8F0): 0xB070 to the region {1, cast state, skill ID,
    /// game ID, action ID, main target, result flags, [the hit result], [the move], [the angle of
    /// the owner's direction for a 'fitp' place]}.
    /// </summary>
    public static void SendCastStart(CharacterObject owner, SkillActionData data, ushort wState, SkillTargetBlock targets)
    {
        Msg msg = new(MsgCast);
        msg.WriteByte(1).WriteUInt16(wState).WriteUInt32(targets.SkillID).WriteUInt32(owner.GameID)
           .WriteUInt32(data.ActionID).WriteUInt32(targets.MainTargetID).WriteByte(data.ResultFlags);
        WriteResults(msg, data);
        if ((targets.Flag & SkillTargetFlags.Placed) != 0)
            msg.WriteSingle((float)Math.Atan2(owner.Direction.Z, owner.Direction.X));
        owner.SendToBlock(msg);
    }

    // The result blocks of the flags (1 the hit, 2 / 8 the move); a missing block asserts.
    private static void WriteResults(Msg msg, SkillActionData data)
    {
        if ((data.ResultFlags & 1) != 0)
        {
            if (data.HitResult == null)
                Diagnostics.AssertFail("SendCastStart: no hit result");
            data.HitResult?.Write(msg);
        }
        if ((data.ResultFlags & 0x0A) != 0)
        {
            if (data.MoveResult == null)
                Diagnostics.AssertFail("SendCastStart: no move result");
            data.MoveResult?.Write(msg);
        }
    }

    /// <summary>0xB072 {1, action ID} to the region (the end of one action).</summary>
    private static void SendActionEnd(CharacterObject owner, uint dwActionID)
    {
        Msg msg = new(MsgActionEnd);
        msg.WriteByte(1).WriteUInt32(dwActionID);
        owner.SendToBlock(msg);
    }

    /// <summary>CGCharSkillBlock::SendEndedActions (sub_59ECD0): 0xB072 {count, IDs} to the region, the list emptied.</summary>
    public static void SendEndedActions(CharacterObject owner)
    {
        List<uint> ended = owner.SkillBlock.EndedActionIDs;
        if (ended.Count == 0)
            return;
        Msg msg = new(MsgActionEnd);
        msg.WriteByte(unchecked((byte)ended.Count));
        foreach (uint dwID in ended)
            msg.WriteUInt32(dwID);
        owner.SendToBlock(msg);
        ended.Clear();
    }
}
