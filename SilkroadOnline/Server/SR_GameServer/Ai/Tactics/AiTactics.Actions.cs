using System.Numerics;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Objects.Params;
using JmxVsro.GameServer.Skills;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;

namespace JmxVsro.GameServer.Ai.Tactics;

/// <summary>
/// The actions a tactics' slot (+E8, 16 slots) may hold (the member function pointers of
/// AI::CTactics, AITactics_ExtRoutine.cpp), named by their original address.
/// </summary>
public enum ActionKind
{
    /// <summary>Act_None (ReturnConst_0_5, 0x559000): nothing, 0.</summary>
    None,
    /// <summary>Act_5472A0 (slot 0): the skill attack.</summary>
    Act_5472A0,
    /// <summary>Act_5473C0 (slot 1): the aggro of an attack.</summary>
    Act_5473C0,
    /// <summary>Act_547570 (slot 2): the aggro of the attacker's party for the monsters around.</summary>
    Act_547570,
    /// <summary>Act_547860 (slot 3): back to the reference run speed.</summary>
    Act_547860,
    /// <summary>Act_5478F0 (slot 4): the target scan.</summary>
    Act_5478F0,
    /// <summary>Act_547AD0 (slot 4, tactics 0x21 / 0x3F / 0x71): the player scan.</summary>
    Act_547AD0,
    /// <summary>Act_547F40 (slot 4 after Slot21): the monster scan.</summary>
    Act_547F40,
    /// <summary>Act_547C70 (slot 4 of a summoned COS, Slot19): the scan of the mercenaries / assaulters.</summary>
    Act_547C70,
    /// <summary>Act_5487B0 (slot 8 of a summoned COS, Slot19): give the far leader up.</summary>
    Act_5487B0,
    /// <summary>Act_548090 (slot 5): an attack changes the target.</summary>
    Act_548090,
    /// <summary>Act_548120 (slot 6): give the target up.</summary>
    Act_548120,
    /// <summary>Act_5481A0 (slot 6, flag 4): the trader's cart.</summary>
    Act_5481A0,
    /// <summary>Act_548270 (slot 6, flag 0x80): the thief's cart.</summary>
    Act_548270,
    /// <summary>Act_548340 (slot 6, tactics 0x21 / 0x3F / 0x71): the reserve within the battle range.</summary>
    Act_548340,
    /// <summary>Act_5483C0 (slot 7): the run mode against the target.</summary>
    Act_5483C0,
    /// <summary>Act_5484B0 (slot 7 in a dungeon).</summary>
    Act_5484B0,
    /// <summary>Act_5485B0 (slot 8): follow the leader.</summary>
    Act_5485B0,
    /// <summary>Act_548950 (slot 9): the call for help.</summary>
    Act_548950,
    /// <summary>Act_5489B0 (slot 10): the run mode.</summary>
    Act_5489B0,
    /// <summary>Act_548BE0 (slot 11): the chase.</summary>
    Act_548BE0,
    /// <summary>Act_549460 (slot 11 in a dungeon).</summary>
    Act_549460,
    /// <summary>Act_5496C0 (slot 12): back home.</summary>
    Act_5496C0,
    /// <summary>Act_549970 (slot 12 in a dungeon).</summary>
    Act_549970,
    /// <summary>Act_549AC0 (slot 13): keep the distance.</summary>
    Act_549AC0,
    /// <summary>Act_54A440 (slot 14): flee.</summary>
    Act_54A440,
    /// <summary>Act_54A570 (slot 15): to a place.</summary>
    Act_54A570,
    /// <summary>Act_5488B0 (slot 8 of a pet, Slot18): give the far leader up.</summary>
    Act_5488B0,
    /// <summary>Act_548A30 (slot 10 of a pet / mercenary, Slot18 / Slot19): run at the owner's speed.</summary>
    Act_548A30,
    /// <summary>Act_549040 (slot 11 of a pet, Slot18): the chase without the detour.</summary>
    Act_549040,
    /// <summary>Act_549F80 (slot 13 of a pet / mercenary, Slot18 / Slot19): to its place around the owner.</summary>
    Act_549F80,
}

/// <summary>
/// What the original passes to an action as its two DWORDs: the target (a character), the attack
/// (<see cref="AiDamageEvent"/>), a place, the distance of action 10, and the target slot action 1
/// writes back for action 5.
/// </summary>
public sealed class ActionArgs
{
    /// <summary>The character of dwParam1.</summary>
    public CharacterObject? Target;
    /// <summary>The attack of dwParam1 (actions 1, 2, 5).</summary>
    public AiDamageEvent? Event;
    /// <summary>The place of dwParam1 (action 15).</summary>
    public NavPlace Place;
    /// <summary>The float distance of dwParam1 (action 10 of a pet / mercenary).</summary>
    public float Distance;
    /// <summary>The slot action 1 gives (0 current, 1 reserve, 2 none); -1 when not asked.</summary>
    public int Slot = -1;
}

// The result of a cell scan: the found object (vector element 0), the best distance and the
// range (AIFoundVector, dwBest, dwRange of ScanCells); handler 1 collects all.
internal sealed class ScanResult(uint dwRange)
{
    public CharacterObject? Found;
    public bool HasFound;
    public uint Best;
    public readonly uint Range = dwRange;
    public readonly List<CharacterObject> All = [];
}

// AITactics_ExtRoutine.cpp: the actions of the slots and the scan handlers.
public sealed partial class AiTactics
{
    /// <summary>
    /// AI::CTactics::Slot18 (the leader kind 1, a COS following its owner): a pet's actions 10,
    /// 13, 8 and 11 (Act_548A30, Act_549F80, Act_5488B0, Act_549040), else action 8 follows the
    /// leader (Act_5485B0). True for a pet.
    /// </summary>
    public bool Slot18()
    {
        if (Owner?.IsPet == true)
        {
            _actions[10] = ActionKind.Act_548A30;
            _actions[13] = ActionKind.Act_549F80;
            _actions[8] = ActionKind.Act_5488B0;
            _actions[11] = ActionKind.Act_549040;
            return true;
        }
        _actions[8] = ActionKind.Act_5485B0;
        return false;
    }

    /// <summary>
    /// AI::CTactics::Slot19 (the leader kind 2, a summoned COS): actions 4 (Act_547C70) and 8
    /// (Act_5487B0); a mercenary also 13 and 10 (Act_549F80, Act_548A30). True for a mercenary.
    /// </summary>
    public bool Slot19()
    {
        _actions[4] = ActionKind.Act_547C70;
        _actions[8] = ActionKind.Act_5487B0;
        bool bMercenary = Owner?.IsMercenary == true;
        if (bMercenary)
        {
            _actions[13] = ActionKind.Act_549F80;
            _actions[10] = ActionKind.Act_548A30;
        }
        return bMercenary;
    }

    /// <summary>AI::CTactics::Slot20 (the leader kind 3): actions 1, 2, 4, 6, 7, 9 and 11 do nothing, 8 follows the leader (Act_5485B0).</summary>
    public void Slot20()
    {
        _actions[4] = ActionKind.None;
        _actions[1] = ActionKind.None;
        _actions[2] = ActionKind.None;
        _actions[9] = ActionKind.None;
        _actions[6] = ActionKind.None;
        _actions[7] = ActionKind.None;
        _actions[11] = ActionKind.None;
        _actions[8] = ActionKind.Act_5485B0;
    }

    /// <summary>
    /// AI::CTactics::SetupActions (vf17, 0x53F9A0 ..): the actions of the slots by the reference;
    /// slot 4 scans only with a scan range (Dw14); the flags 4 / 0x80 and the tactics 0x21 / 0x3F
    /// / 0x71 change the slots 4 / 6; in a dungeon the slots 7, 11, 12, 15.
    /// </summary>
    public void SetupActions()
    {
        _actions[0] = ActionKind.Act_5472A0;
        _actions[1] = ActionKind.Act_5473C0;
        _actions[2] = ActionKind.Act_547570;
        _actions[3] = ActionKind.Act_547860;
        _actions[5] = ActionKind.Act_548090;
        _actions[6] = ActionKind.Act_548120;
        _actions[7] = ActionKind.Act_5483C0;
        _actions[8] = ActionKind.Act_5485B0;
        _actions[9] = ActionKind.Act_548950;
        _actions[10] = ActionKind.Act_5489B0;
        _actions[11] = ActionKind.Act_548BE0;
        _actions[12] = ActionKind.Act_5496C0;
        _actions[13] = ActionKind.Act_549AC0;
        _actions[14] = ActionKind.Act_54A440;
        _actions[15] = ActionKind.Act_54A570;
        _actions[4] = Ref!.Dw14 != 0 ? ActionKind.Act_5478F0 : ActionKind.None;
        if ((Ref.Dw90 & 4) != 0)
        {
            _actions[6] = ActionKind.Act_5481A0;
        }
        else if ((Ref.Dw90 & 0x80) != 0)
        {
            _actions[6] = ActionKind.Act_548270;
        }
        else if (Ref.TacticsID is 0x21 or 0x3F or 0x71)
        {
            _actions[4] = ActionKind.Act_547AD0;
            _actions[6] = ActionKind.Act_548340;
        }
        if (Owner!.Place.Region.IsDungeon)
        {
            _actions[7] = ActionKind.Act_5484B0;
            _actions[11] = ActionKind.Act_549460;
            _actions[12] = ActionKind.Act_549970;
            _actions[15] = ActionKind.None;
        }
    }

    /// <summary>AI::CTactics::Slot21 (vf21): kind 16 scans the monsters (slot 4); another kind asserts.</summary>
    public void Slot21(uint dwKind)
    {
        if (dwKind != 16)
        {
            Diagnostics.AssertFail("AI::CTactics::Slot21: kind " + dwKind);
            return;
        }
        _actions[4] = ActionKind.Act_547F40;
    }

    /// <summary>
    /// AI_Act: the action of the slot with the argument of dwParam1 (a character, an attack or a
    /// place); dwParam2 is a pointer only for the slots 7 / 8 (<see cref="Act7"/>, <see cref="Act8"/>).
    /// </summary>
    public int Act(int nSlot, object? arg, uint dwParam2)
    {
        ActionArgs args = new();
        switch (arg)
        {
            case CharacterObject chr:
                args.Target = chr;
                break;
            case AiDamageEvent ev:
                args.Event = ev;
                break;
            case NavPlace place:
                args.Place = place;
                break;
        }
        byte byUnused = 0;
        return RunAction(_actions[nSlot], args, ref byUnused);
    }

    /// <summary>Slot 7 (the run mode against the target): the BYTE mode goes to <paramref name="byMode"/>.</summary>
    public int Act7(CharacterObject? target, ref byte byMode) => RunAction(_actions[7], new ActionArgs { Target = target }, ref byMode);

    /// <summary>Slot 8 (follow the leader): the BYTE result goes to <paramref name="byResult"/>.</summary>
    public int Act8(ref byte byResult) => RunAction(_actions[8], null, ref byResult);

    /// <summary>Slot 15: to the place.</summary>
    public int Act15(NavPlace place)
    {
        byte byUnused = 0;
        return RunAction(_actions[15], new ActionArgs { Place = place }, ref byUnused);
    }

    /// <summary>The call of an action (this-&gt;*m_apfnAction[n]); <paramref name="byValue"/> is the BYTE dwParam2 points to.</summary>
    public int RunAction(ActionKind kind, ActionArgs? args, ref byte byValue)
    {
        args ??= new ActionArgs();
        switch (kind)
        {
            case ActionKind.Act_5472A0: return Act_5472A0(args.Target!);
            case ActionKind.Act_5473C0: return Act_5473C0(args);
            case ActionKind.Act_547570: return Act_547570(args.Event);
            case ActionKind.Act_547860: return Act_547860();
            case ActionKind.Act_5478F0: return Act_5478F0(false);
            case ActionKind.Act_547AD0: return Act_547AD0(false);
            case ActionKind.Act_547F40: return Act_547F40();
            case ActionKind.Act_547C70: return Act_547C70();
            case ActionKind.Act_5487B0: return Act_5487B0(ref byValue);
            case ActionKind.Act_548090: return Act_548090(args.Event!);
            case ActionKind.Act_548120: return Act_548120(args.Target!);
            case ActionKind.Act_5481A0: return Act_5481A0(args.Target!);
            case ActionKind.Act_548270: return Act_548270(args.Target!);
            case ActionKind.Act_548340: return Act_548340(args.Target!);
            case ActionKind.Act_5483C0: return Act_5483C0(args.Target, ref byValue, 0, 100.0f, 150.0f);
            case ActionKind.Act_5484B0: return Act_5483C0(args.Target, ref byValue, 100, 200.0f, 250.0f);
            case ActionKind.Act_5485B0: return Act_5485B0(ref byValue);
            case ActionKind.Act_548950: return Act_548950();
            case ActionKind.Act_5489B0: return Act_5489B0(ref byValue);
            case ActionKind.Act_548BE0: return ChaseToSquadPlace(args.Target!, true);
            case ActionKind.Act_549460: return Act_549460(args.Target!);
            case ActionKind.Act_5496C0: return Act_5496C0();
            case ActionKind.Act_549970: return Act_549970();
            case ActionKind.Act_549AC0: return Act_549AC0(args.Target!);
            case ActionKind.Act_54A440: return Act_54A440(args.Target);
            case ActionKind.Act_54A570: return Act_54A570(args.Place);
            case ActionKind.Act_5488B0: return Act_5488B0(ref byValue);
            case ActionKind.Act_548A30: return Act_548A30(args.Distance, ref byValue);
            case ActionKind.Act_549040: return ChaseToSquadPlace(args.Target!, false);
            case ActionKind.Act_549F80: return Act_549F80(args.Target!);
            default: return 0;
        }
    }

    // ------------------------------------------------------------------------------------------
    // Action 0: the skill attack

    /// <summary>
    /// Act_5472A0: 2 while timer 5 runs; the current skill (else a chosen one; 1 without); the
    /// battle range of the skill, timer 5 for the skill delay; 1 (timer 5 due again) when the
    /// skill cannot be used; else the 0x7070 command at the target.
    /// </summary>
    private int Act_5472A0(CharacterObject target)
    {
        if (!TimeManager.CheckTimer(5, Tick))
            return 2;
        SkillData? skill = _skill.Current;
        if (skill == null)
        {
            _skill.ChooseSkill(this, target, out skill);
            if (skill == null)
                return 1;
        }
        _skill.SetCurrentSkill(skill);
        SetSkillBattleRange(target, skill);
        TimeManager.SetTimer(_skill.Delay, 5, 0, Tick, false);
        if (!_skill.CanUseSkill(this, target, skill))
        {
            TimeManager.GetTimer(5).Time = 0;
            return 1;
        }
        Targets[0].Time = Tick;
        PushSkillCmd(skill.ID, 1, target.GameID);
        if (SquadSlot <= 0)
            SquadSlot = 0;
        return 0;
    }

    // ------------------------------------------------------------------------------------------
    // Action 1: the aggro

    /// <summary>
    /// Act_5473C0: 1 without the attacker; a unique (class 3) that cannot move loses the aggro of
    /// an attacker beyond its scan range (1). The damage is summed; the attacker's slot (the
    /// current target when there is none or it is the attacker, else the reserve, else 2) gets the
    /// damage and its aggro (aggro + aggro x percent / 100 + bonus, not below 0). 1 when the current
    /// target's aggro is 0 or less.
    /// </summary>
    private int Act_5473C0(ActionArgs args)
    {
        AiDamageEvent ev = args.Event!;
        uint dwCurID = Targets[0].ID;
        uint dwID = ev.SourceID;
        CharacterObject? attacker = FindChar(dwID);
        if (attacker == null)
            return 1;
        CharacterObject owner = Owner!;
        if (owner is MonsterObject { Class: 3 } && !(0.0f < owner.WalkSpeed) && !(0.0f < owner.RunSpeed))
        {
            float fRange = (int)Ref!.Dw14;
            if (fRange < PlaceDistance(owner, attacker))
            {
                if (dwID == dwCurID)
                {
                    Targets[0].Aggro = 0;
                    return 1;
                }
                if (Targets[1].ID == dwID)
                    Targets[1].Aggro = 0;
                return 1;
            }
        }
        DamageSum = unchecked(DamageSum + (uint)ev.Damage);
        AiTarget? target = null;
        int nSlot;
        if (dwCurID == 0 || dwID == dwCurID)
        {
            target = Targets[0];
            nSlot = 0;
        }
        else if (Targets[1].ID == 0 || Targets[1].ID == dwID)
        {
            target = Targets[1];
            nSlot = 1;
        }
        else
        {
            nSlot = 2;
        }
        args.Slot = nSlot;
        if (target != null)
        {
            ++target.Set;
            int nAggro = target.Aggro;
            target.ID = dwID;
            target.Dw04 = unchecked(target.Dw04 + (uint)ev.Damage);
            nAggro = nAggro + nAggro * ev.AggroPercent / 100;
            nAggro += ev.Aggro;
            if (nAggro < 0)
                nAggro = 0;
            target.Aggro = nAggro;
            target.Time = Tick;
            if (nSlot == 0 && nAggro <= 0)
                return 1;
        }
        return 0;
    }

    /// <summary>
    /// Act_547570 (the party aggro link): 1 without an aggro or an attacking player; 0 for a player
    /// outside a party that shares the experience. Otherwise the monsters near the attacker are
    /// collected (<see cref="CollectNearMonsters"/>); the attacker and every other member near the
    /// owner's region within 1000 of it count; that many of the near monsters (at most all) that
    /// are valid targets get event 14 with the damage event (its damage 0, its aggro at least 1),
    /// the aggro shrinking by MONSTER_AGGRO_LINK_DECREASE_RATIO after each. 0.
    /// </summary>
    private int Act_547570(AiDamageEvent? ev)
    {
        if (ev == null || ev.Aggro == 0)
            return 1;
        if (FindChar(ev.SourceID) is not PlayerCharacter attacker)
            return 1;
        if (attacker.Party is not { } party || (party.Type & Social.Parties.Party.TypeShareExp) == 0)
            return 0;

        CollectNearMonsters(attacker);
        CharacterObject owner = Owner!;
        int nCount = 0;
        foreach (Social.Parties.PartyMember member in party.Members)
        {
            if (Game.FindPlayerByJID(member.JID) is not { } pc)
                continue;
            if (pc == attacker)
            {
                ++nCount;
                continue;
            }
            if (!RegionId.IsNear(owner.Place.Region, pc.Place.Region))
                continue;
            Vector3 offset = RegionId.Offset(owner.Place.Position, owner.Place.Region, pc.Place.Position, pc.Place.Region);
            if (offset.Length() <= 1000.0)
                ++nCount;
        }
        nCount = Math.Clamp(nCount, 0, NearMonsters.Count);

        ev.Damage = 0;
        float fRatio = Game.Config.MonsterAggroLinkDecreaseRatio;
        for (int i = 0; i < nCount; ++i)
        {
            if (ev.Aggro <= 0)
                ev.Aggro = 1;
            if (CheckValidTarget(Game.FindObject(NearMonsters[i]) as CharacterObject) is Objects.Npc.NpcObject { Tactics: { } tactics })
            {
                tactics.OnEvent(14, 0, 0, ev);
                ev.Aggro = (int)(ev.Aggro * (double)fRatio);
            }
        }
        return 0;
    }

    /// <summary>Act_547860: a running owner whose run speed differs from the reference's gets parameter 24 at 100 percent.</summary>
    private int Act_547860()
    {
        CharacterObject owner = Owner!;
        if (owner.Move.SpeedMode == 1)
        {
            float fDiff = Math.Abs(owner.RunSpeed - (int)(owner.Ref?.Speed2 ?? 0));
            if (fDiff > 0.000001f)
            {
                owner.Params.Set(24, ParamCategory.Percent, 0, 100.0f);
                owner.UpdateSpeed();
            }
        }
        return 0;
    }

    // ------------------------------------------------------------------------------------------
    // Action 4: the scans

    /// <summary>
    /// Act_5478F0: no COS; when timer 1 is due and the scan mode is 0 or 3 (or forced): the scan
    /// of the home range (flag 4: handler 3 of players / COS; flag 0x80: handler 4; flag 0x100:
    /// handler 5 with siege objects; else handler 2 of players); 2 when the found one became the
    /// target.
    /// </summary>
    private int Act_5478F0(bool bForce)
    {
        if (Owner!.IsCos || !TimeManager.CheckTimer(1, Tick) || !(bForce || ScanMode == 0 || ScanMode == 3))
            return 0;
        uint dwRange = unchecked((uint)(long)HomeRange);
        uint dwKind = Ref!.Dw90;
        bool bFound;
        CharacterObject? found;
        if ((dwKind & 4) != 0)
        {
            bFound = ScanCells(5, 3, dwRange, out found);
        }
        else if ((dwKind & 0x80) == 0)
        {
            byte byFlags = 1;
            int nHandler = 2;
            if ((dwKind & 0x100) != 0)
            {
                nHandler = 5;
                byFlags = 17;
            }
            bFound = ScanCells(byFlags, nHandler, dwRange, out found);
        }
        else
        {
            bFound = ScanCells(5, 4, dwRange, out found);
        }
        if (bFound && found != null && SetTarget(RiderOf(found).GameID, 0))
            return 2;
        return 0;
    }

    /// <summary>Act_547AD0: when timer 1 is due and the scan mode is 0 or 3: the nearest player (handler 2), forced as the target.</summary>
    private int Act_547AD0(bool bForce)
    {
        if (TimeManager.CheckTimer(1, Tick) && (bForce || ScanMode == 0 || ScanMode == 3))
        {
            uint dwRange = unchecked((uint)(long)HomeRange);
            if (ScanCells(1, 2, dwRange, out CharacterObject? found) && found != null
                && SetTarget(RiderOf(found).GameID, 1))
            {
                return 2;
            }
        }
        return 0;
    }

    /// <summary>Act_547F40: when timer 1 is due: the nearest monster (handler 0).</summary>
    private int Act_547F40()
    {
        if (TimeManager.CheckTimer(1, Tick))
        {
            uint dwRange = unchecked((uint)(long)HomeRange);
            if (ScanCells(2, 0, dwRange, out CharacterObject? found) && found != null && SetTarget(found.GameID, 0))
                return 2;
        }
        return 0;
    }

    // AI_RiderOf (AITactics_ExtRoutine.cpp:74): the riding owner of a COS, else the character itself.
    private static CharacterObject RiderOf(CharacterObject chr) =>
        chr is Objects.Cos.CosObject { Owner: { IsRiding: true } owner } ? owner : chr;

    // ------------------------------------------------------------------------------------------
    // Action 5: the attack changes the target

    /// <summary>
    /// Act_548090: the run mode; 1 when action 1 refuses the attack; the reference mode Ab20[0] 1
    /// takes the attacker, 2 the target SelectTarget gives with the slot of action 1.
    /// </summary>
    /// <remarks>
    /// The original passes its own parameter as the slot's start value (an action 1 that writes no
    /// slot leaves a pointer); here a slot not written is 2 (no slot).
    /// </remarks>
    private int Act_548090(AiDamageEvent ev)
    {
        uint dwID = ev.SourceID;
        UpdateRunMode(0.0f);
        ActionArgs args = new() { Event = ev };
        byte byUnused = 0;
        if (RunAction(_actions[1], args, ref byUnused) != 0)
            return 1;
        int nSlot = args.Slot < 0 ? 2 : args.Slot;
        uint dwCurID = Targets[0].ID;
        byte byMode = Ref!.Ab20[0];
        if (byMode == 1)
        {
            if (dwCurID != dwID)
                SetTarget(dwID, 1);
        }
        else if (byMode == 2)
        {
            CharacterObject? target = SelectTarget((byte)nSlot, dwID);
            if (target != null && target.GameID != dwCurID)
                SetTarget(target.GameID, 1);
        }
        return 0;
    }

    // ------------------------------------------------------------------------------------------
    // Action 6: give up the target

    /// <summary>Act_548120: 1 for the reference modes B89 1 / 2 (3 below HP grade 2), else 1 out of the pursuit range.</summary>
    private int Act_548120(CharacterObject target)
    {
        if ((Ref!.Dw90 & 4) != 0)
            Diagnostics.AssertFail("AI::CTactics::Act_548120: flag 4");
        if ((Ref.Dw90 & 0x80) != 0)
            Diagnostics.AssertFail("AI::CTactics::Act_548120: flag 0x80");
        float fDist = PlaceDistance(Owner!, target);
        byte byMode = Ref.B89;
        if (byMode != 0 && (byMode <= 2 || (byMode == 3 && GetHPGrade() < 2)))
            return 1;
        return IsInPursuitRange(fDist) ? 0 : 1;
    }

    /// <summary>
    /// Act_5481A0 (flag 4): the other character of the target (a player's cart when it is a
    /// trader's, a COS's owner) becomes the target (2) when it is a valid target 15 or more nearer
    /// than the target; 0 otherwise.
    /// </summary>
    private int Act_5481A0(CharacterObject target)
    {
        if ((Ref!.Dw90 & 4) == 0)
            Diagnostics.AssertFail("AI::CTactics::Act_5481A0: no flag 4");
        CharacterObject? other = null;
        if (target is PlayerCharacter pc)
        {
            other = pc.CosMgr.Cart;
            if (other == null || IsTraderSideJob(other) == 0)
                other = null;
        }
        else if (target is Objects.Cos.CosObject cos)
        {
            other = cos.Owner;
        }
        return TakeOtherTarget(target, other);
    }

    /// <summary>
    /// Act_548270 (flag 0x80): as <see cref="Act_5481A0"/> with a thief (a player's cart is only
    /// dropped when it is not a thief's).
    /// </summary>
    private int Act_548270(CharacterObject target)
    {
        if ((Ref!.Dw90 & 0x80) == 0)
            Diagnostics.AssertFail("AI::CTactics::Act_548270: no flag 0x80");
        CharacterObject? other = null;
        if (target is PlayerCharacter pc)
        {
            other = pc.CosMgr.Cart;
            if (other != null && IsThiefSideJob(other) == 0)
                other = null;
        }
        else if (target is Objects.Cos.CosObject cos)
        {
            other = cos.Owner;
        }
        return TakeOtherTarget(target, other);
    }

    // The end of Act_5481A0 / Act_548270: a valid other character 15 or more nearer than the
    // target ((int) of the difference) becomes the target (2).
    private int TakeOtherTarget(CharacterObject target, CharacterObject? other)
    {
        CharacterObject owner = Owner!;
        float fDist = PlaceDistance(owner, target);
        CharacterObject? valid = CheckValidTarget(other);
        if (valid == null)
            return 0;
        if ((int)(fDist - PlaceDistance(owner, valid)) < 15)
            return 0;
        SetTarget(valid.GameID, 0);
        return 2;
    }

    /// <summary>Act_548340: a target beyond the battle range is swapped for a valid reserve within it (1 when the squad refused it).</summary>
    private int Act_548340(CharacterObject target)
    {
        CharacterObject owner = Owner!;
        if (BattleRange < PlaceDistance(owner, target) && Targets[1].ID != 0)
        {
            CharacterObject? reserve = CheckValidTarget(FindChar(Targets[1].ID));
            if (reserve != null && BattleRange > PlaceDistance(owner, reserve) && !SetTarget(reserve.GameID, 1))
                return 1;
        }
        return 0;
    }

    // ------------------------------------------------------------------------------------------
    // Action 7: the run mode against the target

    /// <summary>
    /// Act_5483C0 (and Act_5484B0 in a dungeon: the range + 100, 200 / 250): not for the flags 4 /
    /// 0x80 or the B79 modes 0 / 2; when timer 6 is due: 2 without a target; mode 0xFF, 1 beyond
    /// the pursuit range (Dw7C), after 5 s on the target 2 / 3 near / far (100 / 150, a moving
    /// target 100).
    /// </summary>
    private int Act_5483C0(CharacterObject? target, ref byte byMode, int nExtra, float fNearMoving, float fNear)
    {
        uint dwKind = Ref!.Dw90;
        if ((dwKind & 4) != 0 || (dwKind & 0x80) != 0 || Ref.B79 == 0 || Ref.B79 == 2)
            return 0;
        if (!TimeManager.CheckTimer(6, Tick))
            return 0;
        if (target == null)
            return 2;
        byMode = 0xFF;
        float fDist = PlaceDistance(Owner!, target);
        if (!((float)unchecked((int)(Ref.Dw7C + (uint)nExtra)) > fDist))
        {
            byMode = 1;
            return 2;
        }
        if (unchecked(Tick - Targets[0].Time) < 5000)
            return 0;
        float fLimit = target.Movement.IsMoving ? fNearMoving : fNear;
        byMode = fLimit > fDist ? (byte)2 : (byte)3;
        return 2;
    }

    // ------------------------------------------------------------------------------------------
    // Action 8: follow the leader

    /// <summary>
    /// Act_5485B0: with a leader, when timer 7 is due: a valid leader 65 or more away gives up
    /// (result 0, 2); within the BC radius and standing, a step to a random place around the
    /// leader (its BC radius + the owner's + 1 .. 5).
    /// </summary>
    private int Act_5485B0(ref byte byResult)
    {
        if (LeaderID == 0 || !TimeManager.CheckTimer(7, Tick))
            return 0;
        CharacterObject? leader = CheckValidTarget(FindChar(LeaderID));
        if (leader == null)
            return 0;
        CharacterObject owner = Owner!;
        float fDist = PlaceDistance(owner, leader);
        if (!(fDist < 65.0f))
        {
            byResult = 0;
            return 2;
        }
        if (BCRadius < fDist || owner.Movement.IsMoving)
            return 0;
        float fRadius = (float)(leader.BCRadius + BCRadius);
        NavPlace ownerPlace = owner.Place;
        NavPlace place = leader.Place;
        int nDir = AiRandom.Abs() % 36;
        float fStep = (float)(AiRandom.Abs() % 5 + 1 + fRadius);
        Vector3 step = _ai.GetDirection(nDir);
        Vector3 position = place.Position + new Vector3(step.X * fStep, step.Y * fStep, fStep * step.Z);
        RegionId region = place.Region;
        RegionId.Normalize(ref position, ref region);
        Vector3 dir = RegionId.OffsetXZ(ownerPlace.Position, ownerPlace.Region, position, region);
        float fLength = dir.Length();
        MoveTo(Normalize(dir), fLength);
        return 0;
    }

    // ------------------------------------------------------------------------------------------
    // Action 9 / 10

    /// <summary>Act_548950: the call for help, once, below HP grade 1 with a valid target (not for the flags 4 / 0x80 or Ab20[1] 2); 1 otherwise.</summary>
    private int Act_548950()
    {
        uint dwKind = Ref!.Dw90;
        if ((dwKind & 4) != 0 || (dwKind & 0x80) != 0 || Ref.Ab20[1] == 2 || CalledHelp
            || FindValidTarget(Targets[0].ID) == null || GetHPGrade() > 0)
        {
            return 1;
        }
        CalledHelp = true;
        CallForHelp();
        return 0;
    }

    /// <summary>
    /// Act_5489B0: walk without a run speed, run without a walk speed; walk in WANDER and in FLEE
    /// from HP grade 3 (FLEE below it keeps the mode); run otherwise.
    /// </summary>
    private int Act_5489B0(ref byte byRun)
    {
        CharacterObject owner = Owner!;
        if (owner.RunSpeed <= 0.000001f)
        {
            byRun = 0;
            return 0;
        }
        if (owner.WalkSpeed <= 0.000001f)
        {
            byRun = 1;
            return 0;
        }
        int nState = CurrentState!.GetStateID();
        if (nState == AiStateID.Wander)
        {
            byRun = 0;
            return 0;
        }
        if (nState == AiStateID.Flee)
        {
            if (GetHPGrade() < 3)
                return 0;
            byRun = 0;
            return 0;
        }
        byRun = 1;
        return 0;
    }

    // ------------------------------------------------------------------------------------------
    // Action 11 / 12 in a dungeon

    /// <summary>
    /// Act_549460: 2 when the owner cannot run; when timer 3 is due: the squad place; 1 when not
    /// near; straight to it unless it is on another cell and the navigation collides: then through
    /// the dungeon portals (<see cref="MoveInDungeon"/>).
    /// </summary>
    private int Act_549460(CharacterObject target)
    {
        CharacterObject owner = Owner!;
        if (!(0.0f < owner.RunSpeed))
            return 2;
        if (!TimeManager.CheckTimer(3, Tick))
            return 0;
        Squad?.ChangePlace(this);
        NavPlace ownerPlace = owner.Place;
        NavPlace dest = GetSquadPlace(SquadSlot, target);
        if (!RegionId.IsNear(ownerPlace.Region, dest.Region))
            return 1;
        if (ownerPlace.Cell != dest.Cell)
        {
            NavPlace from = ownerPlace;
            NavPlace check = dest;
            NavMoveResult result = Game.Map.Navigation.ResolveMove(owner.IsPlayer || owner.IsCos ? 1 : 0, 1, ref from, ref check, 2);
            if ((result & NavMoveResult.Collided) != 0)
                return MoveInDungeon(dest, ownerPlace);
        }
        Vector3 dir = RegionId.Offset(ownerPlace.Position, ownerPlace.Region, dest.Position, dest.Region);
        float fLen = dir.Length();
        MoveTo(Normalize(dir), fLen);
        return 0;
    }

    /// <summary>
    /// Act_549970: when timer 0 is due: on the cell of the place, 2 when near, else straight to it;
    /// another cell goes through the dungeon portals (<see cref="MoveInDungeon"/>; 1 when that fails).
    /// </summary>
    private int Act_549970()
    {
        if (!TimeManager.CheckTimer(0, Tick))
            return 0;
        NavPlace ownerPlace = Owner!.Place;
        if (Place16C.Cell == ownerPlace.Cell)
        {
            if (IsNear(Place16C))
                return 2;
            Vector3 dir = RegionId.OffsetXZ(ownerPlace.Position, ownerPlace.Region, Place16C.Position, Place16C.Region);
            float fLen = dir.Length();
            MoveTo(Normalize(dir), fLen);
            return 0;
        }
        return MoveInDungeon(Place16C, ownerPlace) != 0 ? 1 : 0;
    }

    // ------------------------------------------------------------------------------------------
    // Action 12: back home

    /// <summary>
    /// Act_5496C0: when timer 0 is due: 2 when the place (+16C) is near or farther from home than
    /// the owner; outside the home radius the owner's heading is mixed in (50 .. 150 percent); a
    /// free step of 3 tries, else the move.
    /// </summary>
    private int Act_5496C0()
    {
        if (!TimeManager.CheckTimer(0, Tick))
            return 0;
        if (IsNear(Place16C))
            return 2;
        CharacterObject owner = Owner!;
        NavPlace ownerPlace = owner.Place;
        Vector3 dir = RegionId.OffsetXZ(ownerPlace.Position, ownerPlace.Region, Place16C.Position, Place16C.Region);
        float fLen = dir.Length();
        dir = Normalize(dir);
        NavPlace home = HomePlace;
        Vector3 ownerHome = RegionId.OffsetXZ(ownerPlace.Position, ownerPlace.Region, home.Position, home.Region);
        Vector3 placeHome = RegionId.OffsetXZ(Place16C.Position, Place16C.Region, home.Position, home.Region);
        float fOwnerHome = ownerHome.Length();
        if (placeHome.Length() > fOwnerHome)
            return 2;
        if (fOwnerHome > HomeRadius)
        {
            float fShare = (float)((AiRandom.Abs() % 101 + 50) * 0.009999999776482582);
            Vector3 heading = owner.Direction;
            dir = Normalize(new Vector3(heading.X * fShare + dir.X, heading.Y * fShare + dir.Y, fShare * heading.Z + dir.Z));
        }
        if (!FindFreeStep(ref dir, ownerPlace, 3))
            MoveTo(dir, fLen);
        return 0;
    }

    // ------------------------------------------------------------------------------------------
    // Action 13: keep the distance

    /// <summary>
    /// Act_549AC0: 1 within the BC radius + 50 of the target; else to a random distance beside the
    /// target, on the side the owner stands (the direction slot of the target's heading turned by
    /// 90 degrees).
    /// </summary>
    private int Act_549AC0(CharacterObject target)
    {
        CharacterObject owner = Owner!;
        NavPlace place = target.Place;
        NavPlace ownerPlace = owner.Place;
        Vector3 offset = RegionId.OffsetXZ(ownerPlace.Position, ownerPlace.Region, place.Position, place.Region);
        if (BCRadius + 50.0 > offset.Length())
            return 1;
        Vector3 heading = owner.Direction;
        float fAwayX = -offset.X;
        float fAwayZ = -offset.Z;
        Vector3 targetDir = target.Direction;
        float fSide = 1.0f;
        float fCross = fAwayZ * heading.X - heading.Z * fAwayX;
        if (fCross < 0.0f)
            fSide = -1.0f;
        double dY = targetDir.Y * 0.0;
        Vector3 sideDir = new(
            (float)(dY - targetDir.Z * fSide),
            (float)(targetDir.Z * 0.0 - 0.0 * targetDir.X),
            (float)(targetDir.X * fSide - dY));
        int nDir = GameAI.GetDirectionIndex(sideDir);
        Vector3 step = _ai.GetDirection(nDir);
        float fRandom = AiRandom.Abs() % 10 + 1;
        float fDist = (float)(target.BCRadius + BCRadius + fRandom);
        Vector3 position = place.Position + new Vector3(fDist * step.X, step.Y * fDist, fDist * step.Z);
        RegionId region = place.Region;
        RegionId.Normalize(ref position, ref region);
        Vector3 dir = RegionId.OffsetXZ(ownerPlace.Position, ownerPlace.Region, position, region);
        float fLen = dir.Length();
        dir = Normalize(dir);
        float fAngle = (float)(AngleBetween(heading, dir) * (180.0 / Math.PI));
        UpdateRunMode(fLen);
        return FinishChase(dir, fLen, fAngle, ownerPlace, false, true, false);
    }

    // ------------------------------------------------------------------------------------------
    // Action 14 / 15

    /// <summary>Act_54A440: 1 without a target or a run speed; 2 while timer 4 runs; the flee way (1 without), a free step of 5 tries (1 when none), the move.</summary>
    private int Act_54A440(CharacterObject? target)
    {
        CharacterObject owner = Owner!;
        if (target == null || owner.RunSpeed <= 0.0f)
            return 1;
        if (!TimeManager.CheckTimer(4, Tick))
            return 2;
        NavPlace ownerPlace = owner.Place;
        if (!GetFleeWay(ownerPlace, target.Place, out Vector3 dir, out float fDist))
            return 1;
        if (FindFreeStep(ref dir, ownerPlace, 5))
            return 1;
        MoveTo(dir, fDist);
        return 0;
    }

    /// <summary>Act_54A570: when timer 0 is due: 2 near the place, else a free step of 3 tries or the move.</summary>
    private int Act_54A570(NavPlace place)
    {
        if (TimeManager.CheckTimer(0, Tick))
        {
            NavPlace ownerPlace = Owner!.Place;
            if (IsNear(place))
                return 2;
            Vector3 dir = RegionId.OffsetXZ(ownerPlace.Position, ownerPlace.Region, place.Position, place.Region);
            float fLen = dir.Length();
            dir = Normalize(dir);
            if (!FindFreeStep(ref dir, ownerPlace, 3))
                MoveTo(dir, fLen);
        }
        return 0;
    }

    // ------------------------------------------------------------------------------------------
    // The scan handlers

    // CGObj::IsObjKind (sub_540B90): 1 a player, 2 a monster, 4 a COS, 8 an item; 0x10 the siege
    // objects of types 1 / 4 / 3 (true at once).
    private static bool IsObjKind(GameObject obj, byte byMask)
    {
        bool bResult = false;
        if ((byMask & 1) != 0)
            bResult = obj.IsPlayer;
        if ((byMask & 2) != 0 && obj.IsMonster)
            bResult = true;
        if ((byMask & 4) != 0 && obj.IsCos)
            bResult = true;
        if ((byMask & 8) != 0 && obj.IsItem)
            bResult = true;
        if ((byMask & 0x10) != 0
            && (obj.IsSiegeObjectOfType(1) || obj.IsSiegeObjectOfType(4) || obj.IsSiegeObjectOfType(3)))
            return true;
        return bResult;
    }

    private static bool InRange(ScanResult result, float fDist) => !((double)result.Range < fDist);

    private static void SetFound(ScanResult result, CharacterObject? obj, float fDist)
    {
        result.Best = unchecked((uint)(long)fDist);
        result.Found = obj;
        result.HasFound = obj != null;
    }

    // AI_TakeNearest: the nearest wins; no distance yet (0) lets any object win.
    private static void TakeNearest(ScanResult result, CharacterObject? obj, float fDist)
    {
        if (result.Found == null)
        {
            SetFound(result, obj, fDist);
            return;
        }
        if (result.Best != 0 && !((double)result.Best > fDist))
            return;
        SetFound(result, obj, fDist);
    }

    // AI_TakeBySideJob: an object of the side job over one without; else the nearer one.
    private static void TakeBySideJob(ScanResult result, CharacterObject obj, float fDist, Func<CharacterObject, int> sideJob)
    {
        CharacterObject? cur = result.Found;
        if (cur == null)
        {
            SetFound(result, obj, fDist);
            return;
        }
        int nNew = sideJob(obj);
        int nCur = sideJob(cur);
        if (nNew == 0)
        {
            if (nCur != 0 || !(fDist < (double)result.Best))
                return;
            SetFound(result, obj, fDist);
        }
        else if (nNew == 1)
        {
            if (nCur == 0)
            {
                SetFound(result, obj, fDist);
                return;
            }
            if (nCur != 1 || !(fDist < (double)result.Best))
                return;
            SetFound(result, obj, fDist);
        }
    }

    // CGObjChar::IsTraderSideJob (slot 337): CGObjPC's (0x4E59C0) job state 3, 1 or 4; CGObjCOS's
    // the owner's (asserted without one); 0 for another character. IsThiefSideJob (slot 338):
    // CGObjPC's (0x4E59E0) job state 2 or 4, the COS the owner's.
    private static int IsTraderSideJob(CharacterObject chr) => chr switch
    {
        PlayerCharacter pc => pc.GetJobState() is 3 or 1 or 4 ? 1 : 0,
        Objects.Cos.CosObject cos => cos.JobOwner is { } owner ? IsTraderSideJob(owner) : 0,
        _ => 0,
    };

    private static int IsThiefSideJob(CharacterObject chr) => chr switch
    {
        PlayerCharacter pc => pc.GetJobState() is 2 or 4 ? 1 : 0,
        Objects.Cos.CosObject cos => cos.JobOwner is { } owner ? IsThiefSideJob(owner) : 0,
        _ => 0,
    };

    /// <summary>
    /// The handler of a scan (m_apfnHandler): 0 the nearest object of the kinds (Handler_546330),
    /// 1 all of them (Handler_546460), 2 the nearest enemy (Handler_5464E0), 3 / 4 the traders /
    /// thieves first (Handler_546790 / Handler_546A30).
    /// </summary>
    /// <remarks>
    /// 5 the nearest enemy of a siege object owner (Handler_547070: the owner not a siege object
    /// asserts); 6 / 7 the enemies of a mercenary / assaulter (<see cref="RunSummonedHandler"/>).
    /// Another handler index is not in the original's table (it asserts here).
    /// </remarks>
    private void RunHandler(int nHandler, byte byFlags, ScanResult result, CharacterObject obj)
    {
        CharacterObject owner = Owner!;
        switch (nHandler)
        {
            case 0:
            {
                if (!IsObjKind(obj, byFlags))
                    return;
                float fDist = PlaceDistance(owner, obj);
                if (!InRange(result, fDist))
                    return;
                TakeNearest(result, obj, fDist);
                return;
            }
            case 1:
            {
                if (!IsObjKind(obj, byFlags))
                    return;
                float fDist = PlaceDistance(owner, obj);
                if (!InRange(result, fDist))
                    return;
                if (result.Found != null)
                {
                    result.All.Add(obj);
                }
                else
                {
                    result.Found = obj;
                    result.All.Add(obj);
                }
                return;
            }
            case 2:
            {
                if (!IsObjKind(obj, byFlags))
                    return;
                if (obj.IsCos || obj.IsItem)
                    Diagnostics.AssertFail("AI::CTactics::Handler_5464E0: a COS or an item");
                float fBest = PlaceDistance(owner, obj);
                CharacterObject? found = obj;
                if (obj is PlayerCharacter pc)
                {
                    // The nearer of the player and its COS the owner is hostile to.
                    List<Objects.Cos.CosObject> cosList = [];
                    int nCount = pc.CosMgr.CollectCos(cosList);
                    CharacterObject? best = CheckValidTarget(obj);
                    if (best != null && !owner.IsEnemy(best, 1))
                        best = null;
                    for (int i = 0; i < nCount; ++i)
                    {
                        CharacterObject? cosTarget = CheckValidTarget(cosList[i]);
                        if (cosTarget == null)
                            continue;
                        float fCur = 1000000.0f;
                        float fCos = 1000000.0f;
                        if (!owner.IsEnemy(cosTarget, 1))
                            cosTarget = null;
                        if (best != null)
                            fCur = fBest;
                        if (cosTarget != null)
                            fCos = PlaceDistance(owner, cosTarget);
                        if (fCur > fCos)
                        {
                            fBest = fCos;
                            best = cosTarget;
                        }
                    }
                    found = best;
                }
                if (!InRange(result, fBest))
                    return;
                TakeNearest(result, found, fBest);
                return;
            }
            case 3:
            case 4:
            {
                if (!IsObjKind(obj, byFlags))
                    return;
                if (obj.IsMonster || obj.IsItem)
                    Diagnostics.AssertFail("AI::CTactics::Handler_546790: a monster or an item");
                if (!owner.IsEnemy(obj, 1))
                    return;
                if (obj.IsPlayer)
                {
                    byte byJob = obj.GetJobState();
                    if (nHandler == 3 ? byJob is 4 or 2 : byJob != 2)
                        return;
                }
                else if (obj is Objects.Cos.CosObject cos)
                {
                    // The COS's owner in the job state (no owner: nothing).
                    if (cos.Owner is not { } master)
                        return;
                    byte byJob = master.GetJobState();
                    if (nHandler == 3 ? byJob is 4 or 2 : byJob != 2)
                        return;
                }
                float fDist = PlaceDistance(owner, obj);
                if (!InRange(result, fDist))
                    return;
                TakeBySideJob(result, obj, fDist, nHandler == 3 ? IsTraderSideJob : IsThiefSideJob);
                return;
            }
            case 5:
            {
                if (!owner.IsSiegeObject)
                    Diagnostics.AssertFail("AI::CTactics::Handler_547070: not a siege object");
                if (!IsObjKind(obj, byFlags))
                    return;
                if (!owner.IsEnemy(obj, 1))
                    return;
                float fDist = PlaceDistance(owner, obj);
                if (!InRange(result, fDist))
                    return;
                TakeNearest(result, obj, fDist);
                return;
            }
            case 6:
            case 7:
                RunSummonedHandler(nHandler, byFlags, result, obj);
                return;
            default:
                Diagnostics.AssertFail("AI::CTactics::RunHandler: handler " + nHandler);
                return;
        }
    }
}
