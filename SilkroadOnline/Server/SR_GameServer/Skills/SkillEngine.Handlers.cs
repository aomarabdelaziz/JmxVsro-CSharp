using System.Numerics;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Params;
using JmxVsro.GameServer.Objects.Relations;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;
using JmxVsro.NavMesh.Geometry;

namespace JmxVsro.GameServer.Skills;

// The action handlers (SkillActionHandler and g_apfnSkillActionHandler, skill\SkillGlobal.cpp) and
// EngageSkill (ZoeZoeRnd.cpp).
public sealed partial class SkillEngine
{
    /// <summary>
    /// SkillActionHandler (0x589B50): the handler of the skill's kind (Param1) for the event (0 the
    /// request, 2 the update, 3 a passive engage, 6 an end). Kind 4 refuses a request as a macro;
    /// a kind without a handler (2, 5, 6, 7 and more) logs "ActionList empty!". Both disconnect a
    /// player (reason 4) and give 2.
    /// </summary>
    public int HandleAction(int nEvent, CharacterObject chr, SkillAction action)
    {
        if (LogDeadSkill)
            Diagnostics.Log(0x3000000, $"SkillActionHandler() [target:{chr.Ref?.CodeName128}]");
        SkillData skill = action.Data.Skill;
        int nKind = KindOf(skill);
        switch (nKind)
        {
            case 0:
                return HandleKind0(nEvent, chr, action);
            case 1:
                return HandleKind1(nEvent, chr, action);
            case 3:
                return HandleKind3(nEvent, chr, action);
            case 4:
                if (nEvent == 0)
                {
                    DisconnectPlayer(chr);
                    Diagnostics.Log(0x2000001, $"Macro Detected! Skill ID: {skill.ID}, CharName:{CharNameOf(chr)} Handler({nKind}:0)");
                    return 2;
                }
                return HandleKind4(nEvent, chr, action);
        }
        DisconnectPlayer(chr);
        Diagnostics.Log(0x2000001, $"ActionList empty! Action ID: {nKind}, CharName:{CharNameOf(chr)}");
        return 2;
    }

    // CGObjPC::Disconnect(4) of a player; nothing for another character.
    private void DisconnectPlayer(CharacterObject chr)
    {
        if (chr is PlayerCharacter player)
            _game.DisconnectPlayer(player, 4);
    }

    // CGObj::GetCharName: the player's name; another character's is empty.
    private static string CharNameOf(CharacterObject chr) => chr is PlayerCharacter player ? player.Name : string.Empty;

    // ------------------------------------------------------------------------------------------
    // The costs (event 0 of kinds 0 and 1)

    // SkillRatioCost (SkillGlobal.cpp): the percent of the current value, truncated.
    private static uint RatioCost(int nCur, ushort wRatio) => unchecked((uint)(long)(nCur * (wRatio / 100.0)));

    // The HP / MP / Hwan costs of the row, the ratios of the current HP / MP. Kind 0 scales a
    // player's MP as GetParam(0x8D) / 100 * MP, kind 1 as GetParam(0x8D) * MP / 100.
    private static void SetCosts(CharacterObject chr, SkillActionData data, bool bKind0)
    {
        var row = data.Skill.Ref;
        data.HPCost = (ushort)row.ConsumeHP;
        data.MPCost = (ushort)row.ConsumeMP;
        data.HwanCost = (byte)row.ConsumeWHAN;
        if ((ushort)row.ConsumeHPRatio > 0)
            data.HPCost += RatioCost(chr.CurHP, (ushort)row.ConsumeHPRatio);
        if ((ushort)row.ConsumeMPRatio > 0)
            data.MPCost += RatioCost(chr.CurMP, (ushort)row.ConsumeMPRatio);
        if (chr is PlayerCharacter)
        {
            double dRate = chr.GetParam(ParamID.SkillMPCostRate);
            data.MPCost = bKind0
                ? unchecked((uint)(long)(dRate / 100.0 * data.MPCost))
                : unchecked((uint)(long)(dRate * data.MPCost / 100.0));
        }
    }

    // m_pAction2F8 on a player: a chance (parameter 0xC4) to take parameter 0xC5 percent off the MP.
    private static void RollMPReduce(CharacterObject chr, SkillActionData data)
    {
        if (chr.SkillBlock.Action2F8 == null || chr is not PlayerCharacter)
            return;
        double dChance = chr.Params.GetValue(ParamID.SkillMPReduceChance);
        int nRoll = Random.Shared.Next(0x8000) % 100;
        if (nRoll < dChance)
        {
            double dMP = data.MPCost;
            data.MPCost = unchecked((uint)(long)(dMP - chr.Params.GetValue(ParamID.SkillMPReduceRate) / 100.0 * data.MPCost));
        }
    }

    // ------------------------------------------------------------------------------------------
    // Kind 0

    /// <summary>
    /// CheckSkillPreEngageCondition (0x586700), kind 0: event 0 checks the request (all checks) and
    /// takes the costs (less the 'GET_WIMD' / 'GET_BDMD' / 'GET_HLMD' reductions); a skill without
    /// casting time collects its targets, hits and moves at once. The action casts (0x3002, the
    /// cool time when it has a reuse delay, 0xB070); without casting time it engages and ends.
    /// Event 2 is the end of the casting: the checks again (0x1C, then the targets), the targets,
    /// the hit and the move, 0xB071 {1, ID, main target, result flags, [hit], [move]}; a skill
    /// without casting time sends the result kind 1. Event 6 cancels (0xB071 kind 2). Others: 4.
    /// </summary>
    private int HandleKind0(int nEvent, CharacterObject chr, SkillAction action)
    {
        SkillBlock block = chr.SkillBlock;
        SkillActionData data = action.Data;
        SkillData skill = data.Skill;
        var row = skill.Ref;
        if (nEvent == 6)
        {
            SendResult(chr, 2, 0, data.ActionID, false);
            block.Casting = null;
            return 2;
        }
        if (nEvent != 0 && nEvent != 2)
            return 4;

        if (nEvent == 0)
        {
            ushort wError = CheckPreEngage(chr, action.Targets, 0xFF, skill);
            if (wError != 0)
            {
                if (LogDeadSkill)
                    Diagnostics.Log(0x3000000, $"CheckSkillPreEngageCondition() FALSE [Result:{wError}]");
                SendError(chr, wError);
                return 2;
            }
            SetCosts(chr, data, true);
            ReadOnlySpan<int> mpReduce = [SkillSlot.GetWIMD, SkillSlot.GetBDMD, SkillSlot.GetHLMD];
            foreach (int nSlot in mpReduce)
            {
                if (!skill.Params.Has(nSlot) || !chr.TryGetSkillParamValue(skill.Params.GetU(nSlot), out uint dwValue))
                    continue;
                data.MPCost = unchecked((uint)(long)((1.0 - dwValue / 100.0) * data.MPCost));
            }
            RollMPReduce(chr, data);
            if (row.ActionCastingTime == 0)
            {
                if (skill.Params.Has(SkillSlot.Efr1) && CollectTargets(chr, action.Targets, skill, skill, 0) != 0)
                    return 2;
                if (data.SecondSkill is { } second && !HasAllTeleports(skill) && second.Params.Has(SkillSlot.Efr1))
                {
                    ushort wAttackError = CollectTargets(chr, action.Targets, second, skill, 1);
                    if (wAttackError != 0)
                    {
                        SendError(chr, wAttackError);
                        return 2;
                    }
                }
                HitTargets(chr, action);
                if (HasTeleport(skill) && !CalcMoveDest(chr, action))
                    return 2;
            }
            action.CastState = SkillCastState.Cast;
            action.StartTick = Now;
            block.AddAction(action);
            if (row.ActionReuseDelay != 0 && chr is PlayerCharacter player)
                player.CoolTimes.StartSkillCoolTime(skill, player.Param140, Now, _game, player);
            SendCastStart(chr, data, action.CastState, action.Targets);
            if (row.ActionCastingTime == 0)
            {
                EngageSkill(chr, action);
                block.Casting = null;
                return 2;
            }
            action.Stage = 0;
            block.Casting = action;
        }

        // Event 2 (and an event 0 with casting time): the end of the casting.
        uint dwCasting = unchecked((uint)row.ActionCastingTime);
        if (dwCasting > 0 && (action.Active == 0 || CheckPreEngage(chr, action.Targets, 0x1C, skill) != 0))
        {
            SendResult(chr, 2, 0, data.ActionID, false);
            block.Casting = null;
            return 2;
        }
        if (dwCasting != 0 && unchecked(Now - action.StartTick) <= dwCasting)
            return 0;
        if (dwCasting > 0)
        {
            if (CheckPreEngage(chr, action.Targets, 8, skill) != 0)
            {
                SendResult(chr, 2, 0, data.ActionID, false);
                block.Casting = null;
                return 2;
            }
            data.ResultFlags = 0;
            if (skill.Params.Has(SkillSlot.Efr1) && CollectTargets(chr, action.Targets, skill, skill, 0) != 0)
            {
                block.Casting = null;
                return 2;
            }
            if (block.LinkedAction is { } linked)
                data.SecondSkill = linked.Data.Skill;
            if (data.SecondSkill is { } second)
            {
                // The area of the skill; with att +0x10 the second skill's.
                SkillData area = skill.Params.Has(SkillSlot.Att) && skill.Params.Get(SkillSlot.Att, 4) != 0 ? second : skill;
                if (area.Params.Has(SkillSlot.Efr1) && skill.IsHurting)
                {
                    ushort wAttackError = CollectTargets(chr, action.Targets, area, skill, 1);
                    if (wAttackError != 0)
                    {
                        SendResult(chr, 2, wAttackError, data.ActionID, false);
                        block.Casting = null;
                        return 2;
                    }
                }
            }
            HitTargets(chr, action);
            if (chr is PlayerCharacter caster)
            {
                foreach (SkillTarget target in action.Targets.Targets)
                {
                    // A target that left the game is skipped (the original calls through NULL).
                    if (FindChar(target.GameID) is PlayerCharacter pc && !skill.IsHurting)
                        OnAttackPC(caster, pc);
                }
            }
            if (HasTeleport(skill) && !CalcMoveDest(chr, action))
                return 2;
            Msg msg = new(MsgActionResult);
            msg.WriteByte(1).WriteUInt32(data.ActionID).WriteUInt32(action.Targets.MainTargetID).WriteByte(data.ResultFlags);
            WriteResults(msg, data);
            chr.SendToBlock(msg);
        }
        else
        {
            SendResult(chr, 1, 0, data.ActionID, false);
        }
        if (data.TargetDied == 0 || dwCasting > 0)
            EngageSkill(chr, action);
        block.Casting = null;
        return 2;
    }

    // ------------------------------------------------------------------------------------------
    // Kind 1

    /// <summary>
    /// SkillActionHandler_Kind1 (0x5857B0), the attacks that fly: event 0 as kind 0 (an attack
    /// without casting time hits at once and uses its ammunition, 0x300E without; the cool time
    /// always starts). Event 2: stage 1 waits for the flight; stage 0 checks again (0x1C, after the
    /// casting time the targets unless a target died without casting time), the target must still
    /// be there; the flight time is the distance * 1000 / Action_FlyingSpeed; with casting time the
    /// hit goes out in 0xB071 {1, ID, main target, flags, [hit]}; the skill engages.
    /// </summary>
    private int HandleKind1(int nEvent, CharacterObject chr, SkillAction action)
    {
        SkillBlock block = chr.SkillBlock;
        SkillActionData data = action.Data;
        SkillData skill = data.Skill;
        var row = skill.Ref;
        if (nEvent == 6)
        {
            SendResult(chr, 2, 0, data.ActionID, false);
            block.Casting = null;
            return 2;
        }
        if (nEvent != 0 && nEvent != 2)
        {
            Diagnostics.AssertFail("SkillActionHandler_Kind1: event " + nEvent);
            return 1;
        }

        if (nEvent == 0)
        {
            ushort wError = CheckPreEngage(chr, action.Targets, 0xFF, skill);
            if (wError != 0)
            {
                SendError(chr, wError);
                return 2;
            }
            SetCosts(chr, data, false);
            RollMPReduce(chr, data);
            if (skill.Params.Has(SkillSlot.Att) && row.ActionCastingTime == 0)
            {
                if (skill.Params.Has(SkillSlot.Efr1))
                {
                    ushort wAttackError = CollectTargets(chr, action.Targets, skill, skill, 0);
                    if (wAttackError != 0)
                    {
                        SendError(chr, wAttackError);
                        return 2;
                    }
                }
                if (data.SecondSkill is { } second && !HasAllTeleports(skill) && second.Params.Has(SkillSlot.Efr1))
                {
                    ushort wAttackError = CollectTargets(chr, action.Targets, second, skill, 1);
                    if (wAttackError != 0)
                    {
                        SendError(chr, wAttackError);
                        return 2;
                    }
                }
                HitTargets(chr, action);
                if (skill.Params.Has(SkillSlot.Cnsm) && chr is PlayerCharacter && !UseAmmunition(chr, skill))
                {
                    SendError(chr, 0x300E);
                    return 2;
                }
            }
            action.CastState = SkillCastState.Cast;
            action.StartTick = Now;
            block.AddAction(action);
            if (chr is PlayerCharacter player)
                player.CoolTimes.StartSkillCoolTime(skill, player.Param140, Now, _game, player);
            SendCastStart(chr, data, action.CastState, action.Targets);
            if (row.ActionCastingTime == 0)
            {
                EngageSkill(chr, action);
                block.Casting = null;
                return 2;
            }
            action.Stage = 0;
            block.Casting = action;
        }

        // Event 2 (and an event 0 with casting time).
        if (action.Stage != 0)
        {
            if (action.Stage == 1 && data.Flight is { } flight && unchecked(Now - flight.StartTick) > flight.FlightTime)
                return 2;
            return 0;
        }
        if (CheckPreEngage(chr, action.Targets, 0x1C, skill) != 0)
        {
            SendResult(chr, 2, 0, data.ActionID, false);
            block.Casting = null;
            return 2;
        }
        uint dwCasting = unchecked((uint)row.ActionCastingTime);
        if (unchecked(Now - action.StartTick) <= dwCasting)
            return 0;
        if ((data.TargetDied == 0 || dwCasting > 0) && CheckPreEngage(chr, action.Targets, 8, skill) != 0)
        {
            SendResult(chr, 2, 0, data.ActionID, false);
            block.Casting = null;
            return 2;
        }
        if (_game.FindObject(action.Targets.TargetID) is not { } target)
        {
            SendResult(chr, 2, 0, data.ActionID, false);
            block.Casting = null;
            return 2;
        }
        Vector3 offset = RegionId.Offset(chr.Place.Position, chr.Place.Region, target.Place.Position, target.Place.Region);
        uint dwSpeed = unchecked((uint)row.ActionFlyingSpeed);
        data.Flight = new SkillFlight
        {
            StartTick = Now,
            FlightTime = dwSpeed > 0 ? unchecked((uint)(long)(offset.Length() * 1000.0 / dwSpeed)) : 0,
        };
        action.Stage = 1;

        if (dwCasting > 0)
        {
            Msg msg = new(MsgActionResult);
            msg.WriteByte(1).WriteUInt32(data.ActionID).WriteUInt32(action.Targets.MainTargetID);
            data.ResultFlags = 0;
            if (skill.Params.Has(SkillSlot.Att))
            {
                if (skill.Params.Has(SkillSlot.Efr1))
                {
                    ushort wAttackError = CollectTargets(chr, action.Targets, skill, skill, 0);
                    if (wAttackError != 0)
                    {
                        SendResult(chr, 2, wAttackError, data.ActionID, false);
                        block.Casting = null;
                        return 2;
                    }
                }
                if (block.LinkedAction is { } linked)
                    data.SecondSkill = linked.Data.Skill;
                if (data.SecondSkill is { } second && second.Params.Has(SkillSlot.Efr1))
                {
                    ushort wAttackError = CollectTargets(chr, action.Targets, second, skill, 1);
                    if (wAttackError != 0)
                    {
                        SendResult(chr, 2, wAttackError, data.ActionID, false);
                        block.Casting = null;
                        return 2;
                    }
                }
                HitTargets(chr, action);
                if (skill.Params.Has(SkillSlot.Cnsm) && chr is PlayerCharacter && !UseAmmunition(chr, skill))
                {
                    SendResult(chr, 2, 0x300E, data.ActionID, false);
                    block.Casting = null;
                    return 2;
                }
            }
            msg.WriteByte(data.ResultFlags);
            if ((data.ResultFlags & 1) != 0)
                data.HitResult?.Write(msg);
            chr.SendToBlock(msg);
        }
        if (data.TargetDied == 0 || dwCasting > 0)
            EngageSkill(chr, action);
        block.Casting = null;
        return 0;
    }

    // ------------------------------------------------------------------------------------------
    // Kinds 3 and 4

    /// <summary>
    /// SkillActionHandler_Kind4 (0x587260), the passives: event 3 engages and keeps the action, 4 and
    /// 5 give 1, 6 finishes it (FinishKind4: 'dmgr' clears the damage return buff, 'real' removes
    /// the status resistance); another event asserts.
    /// </summary>
    private int HandleKind4(int nEvent, CharacterObject chr, SkillAction action)
    {
        switch (nEvent)
        {
            case 3:
                EngageSkill(chr, action);
                chr.SkillBlock.AddAction(action);
                return 0;
            case 4:
            case 5:
                return 1;
            case 6:
                FinishKind4(chr, action);
                return 0;
            default:
                Diagnostics.AssertFail("SkillActionHandler_Kind4: event " + nEvent);
                return 1;
        }
    }

    // ------------------------------------------------------------------------------------------
    // EngageSkill

    /// <summary>
    /// EngageSkill (0x593540): the costs (ConsumeHpMp flags 4), the hit result, the move of the
    /// result place, 'pw' (the hits of the wall, the shield buff, motion 17), the linked action of an
    /// attack buff, the 'hitm' buff of a target, 'onff', 'summ' (the hawk attack, the summon action);
    /// the monsters of 'ssou', the relation of a 'hntp' link (the caster observes the partner,
    /// mask 1, no range); then the parameters (ApplyCharParams: a pet's targeted buff on its owner,
    /// none without one), the effects (ApplyEffects) and the parameter status (AddParamStatus) of
    /// the skill (SkillEngine.BuffParams.cs).
    /// </summary>
    /// <remarks>A 'hntp' action of the caster without a link makes no relation (the original reads the link through null).</remarks>
    public void EngageSkill(CharacterObject chr, SkillAction action)
    {
        if (LogDeadSkill)
            Diagnostics.Log(0x3000000, $"EngageSkill() [target:{chr.Ref?.CodeName128}]");
        SkillActionData data = action.Data;
        SkillData skill = data.Skill;
        chr.ConsumeHpMp(unchecked((int)data.HPCost), unchecked((int)data.MPCost), 4);
        if (data.HwanCost != 0 && chr is PlayerCharacter payer)
            payer.AddHwanCount(-data.HwanCost, 0);
        if (data.HitResult != null)
            ApplyHitResult(chr, action);
        if (data.MoveResult is { } move)
        {
            Vector3 dest = new(move.X, move.Y, move.Z);
            Vector3 offset = RegionId.Offset(chr.Place.Position, chr.Place.Region, dest, new RegionId(move.RegionID));
            chr.MoveBy(offset);
            chr.SkillBlock.MovePending = false;
        }
        if (skill.Params.Has(SkillSlot.Pw))
        {
            data.WallHitsLeft = skill.Params.GetU(SkillSlot.Pw, 1);
            chr.SkillBlock.ShieldBuff = action;
            chr.SetMotionState(17, 0xFF, 0f);
        }
        if (KindOf(skill) == 3 && skill.Ref.BasicActivity == 1 && skill.Params.Has(SkillSlot.Att))
            chr.SkillBlock.LinkedAction = action;
        if (skill.Params.Has(SkillSlot.Hitm) && data.Holder == SkillHolder.Target)
        {
            if (chr.SkillBlock.HitmBuff is { } old)
                old.Active = 0;
            chr.SkillBlock.HitmBuff = action;
        }
        if (skill.Params.Has(SkillSlot.Onff))
            data.OnOffLastTick = Now;
        if (skill.Params.Has(SkillSlot.Summ))
        {
            data.HawkAttack = new SkillHawkAttack { StartTick = Now };
            chr.SkillBlock.SummonAction = action;
        }
        if (skill.Params.Has(SkillSlot.Ssou) && chr.IsMonster)
            SummonMonsters(chr, skill);
        if (skill.Params.Has(SkillSlot.Hntp) && data.Holder == SkillHolder.Caster
            && data.Link is { } link && FindChar(link.PartnerID) is { } partner)
        {
            ObjectRelation relation = chr.Relations.NewRelation();
            relation.Observe(partner, 1, -1);
            link.Relation = relation;
        }
        if (chr.IsPet && skill.Ref.TargetRequired != 0)
        {
            if ((chr as Objects.Cos.CosObject)?.Owner is { } owner)
                ApplyCharParams(owner, action, false);
        }
        else
        {
            ApplyCharParams(chr, action, false);
        }
        ApplyEffects(chr, action);
        AddParamStatus(chr, action);
    }

    // ------------------------------------------------------------------------------------------
    // Slice c step 3: the targets, the hit and the move

    private static bool HasTeleport(SkillData skill) =>
        skill.Params.Has(SkillSlot.Tele) || skill.Params.Has(SkillSlot.Tel2) || skill.Params.Has(SkillSlot.Tel3);

    // !tele || !tel2 || !tel3 of the second skill test, negated.
    private static bool HasAllTeleports(SkillData skill) =>
        skill.Params.Has(SkillSlot.Tele) && skill.Params.Has(SkillSlot.Tel2) && skill.Params.Has(SkillSlot.Tel3);

    /// <summary>
    /// sSkillActor::CalcMoveDest (sub_5862E0) of the 'tele' / 'tel2' / 'tel3' skills: with 'tel3'
    /// short of the first target by both BC radii (result flag 8), else at the first position
    /// ('tele' flag 8, 'tel2' flag 2); a destination farther than the range (value 1) is cut to
    /// it. The move is resolved on the navmesh (pending until the skill engages); false when it is
    /// refused or there is no destination, else the place of the move result.
    /// </summary>
    private bool CalcMoveDest(CharacterObject chr, SkillAction action)
    {
        SkillParams p = action.Data.Skill.Params;
        SkillActionData data = action.Data;
        SkillTargetBlock targets = action.Targets;
        NavPlace place = chr.Place;
        float fRange = 0f;
        float fOffset = 0f;
        RegionId destRegion;
        Vector3 dest;
        bool bTel3 = p.Has(SkillSlot.Tel3);
        if (bTel3)
        {
            if (targets.Targets.Count == 0)
                return false;
            fRange = p.GetU(SkillSlot.Tel3, 1);
            data.ResultFlags |= 8;
            if (_game.FindObject(targets.Targets[0].GameID) is not CharacterObject { IsChar: true } target)
                return false;
            destRegion = target.Place.Region;
            dest = target.Place.Position;
            fOffset = chr.BCRadius + target.BCRadius;
        }
        else
        {
            if (targets.Positions.Count == 0)
                return false;
            if (p.Has(SkillSlot.Tele))
            {
                fRange = p.GetU(SkillSlot.Tele, 1);
                data.ResultFlags |= 8;
            }
            else if (p.Has(SkillSlot.Tel2))
            {
                fRange = p.GetU(SkillSlot.Tel2, 1);
                data.ResultFlags |= 2;
            }
            SkillTargetPos pos = targets.Positions[0];
            destRegion = (RegionId)pos.RegionID;
            dest = new Vector3(pos.X, pos.Y, pos.Z);
        }

        Vector3 offset = RegionId.Offset(place.Position, place.Region, dest, destRegion);
        float fSquare = offset.X * offset.X + offset.Y * offset.Y + offset.Z * offset.Z;
        if (fRange < Math.Sqrt(fSquare))
        {
            offset = NavMath.NormalizeOrZero(offset) * fRange;
            destRegion = place.Region;
            dest = place.Position + offset;
            RegionId.Normalize(ref dest, ref destRegion);
        }
        else if (bTel3)
        {
            offset = NavMath.NormalizeOrZero(offset);
            dest.X -= offset.X * fOffset;
            dest.Y -= (float)(0.0 * fOffset);
            dest.Z -= offset.Z * fOffset;
        }

        chr.SkillBlock.MovePending = true;
        NavPlace to = new(destRegion, dest);
        int nPCorCOS = chr.IsPlayer || chr.IsCos ? 1 : 0;
        NavMoveResult result = _game.Map.Navigation.ResolveMove(nPCorCOS, 1, ref place, ref to, null, chr);
        if ((result & NavMoveResult.Refused) != 0)
        {
            chr.SkillBlock.MovePending = false;
            return false;
        }
        data.MoveResult = new SkillMoveResult
        {
            RegionID = to.Region.Value,
            X = (int)to.Position.X,
            Y = (int)to.Position.Y,
            Z = (int)to.Position.Z,
        };
        return true;
    }

    /// <summary>The ammunition count message (0x3201): the count left in the ammunition slot.</summary>
    public const ushort MsgAmmoCount = 0x3201;

    /// <summary>
    /// UseAmmunition (SkillGlobal.cpp): a player's 'cnsm' attack uses 'cnsm' value 2 times 'mc'
    /// value 1 (one when one is left); the new count goes to the client (0x3201) and the magazine
    /// is reloaded (<see cref="PlayerCharacter.AutoReloadMagazine"/>). False without a bullet in
    /// the ammunition slot.
    /// </summary>
    private bool UseAmmunition(CharacterObject chr, SkillData skill)
    {
        if (chr is not PlayerCharacter player || player.GetAmmo() is null)
            return false;
        int nCount = player.GetAmmoCount();
        int nUsed = skill.Params.Get(SkillSlot.Cnsm, 2);
        if (skill.Params.Has(SkillSlot.Mc))
            nUsed = skill.Params.Get(SkillSlot.Mc, 1) * nUsed;
        if (nCount == 1 && nUsed > 1)
            nUsed = 1;
        nCount -= nUsed;
        if (nCount < 0)
            nCount = 0;
        Msg msg = new(MsgAmmoCount);
        msg.WriteUInt16(unchecked((ushort)nCount));
        player.SendClientMsg(msg);
        player.AutoReloadMagazine(_game, nUsed);
        return true;
    }

    /// <summary>
    /// CGObjPC::OnAttackPC with flag 0 for every player target of a helping skill (the end of the
    /// casting): a party member is dropped from the caster's PK partners.
    /// </summary>
    private static void OnAttackPC(PlayerCharacter caster, PlayerCharacter target) => caster.OnAttackPC(target, 0);
}
