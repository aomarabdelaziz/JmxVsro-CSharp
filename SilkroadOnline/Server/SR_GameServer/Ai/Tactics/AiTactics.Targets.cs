using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Util;
using JmxVsro.GameServer.World;
using JmxVsro.NavMesh;

namespace JmxVsro.GameServer.Ai.Tactics;

// AITacticsTarget.cpp (in AITactics.cpp): the targets, the squad, the scans of the cells and the
// AI messages between the monsters.
public sealed partial class AiTactics
{
    private readonly List<MessageBlock> _cells = [];

    /// <summary>
    /// sub_53FFE0 (SetTarget): 0 leaves the squad and clears the targets (true). Otherwise the
    /// target (forced for the flags 4 / 0x80) and its squad; false when the squad refused it (the
    /// targets are cleared).
    /// </summary>
    public bool SetTarget(uint dwTargetID, byte bForce)
    {
        if (dwTargetID == 0)
        {
            LeaveSquad();
            Targets[0].Clear();
            Targets[1].Clear();
            return true;
        }
        uint dwFlags = Ref!.Dw90;
        if ((dwFlags & 4) != 0 || (dwFlags & 0x80) != 0)
            bForce = 1;
        Targets[0].ID = dwTargetID;
        Targets[0].Time = Tick;
        if (JoinTargetSquad(bForce != 0))
        {
            Targets[0].Clear();
            Targets[1].Clear();
            return false;
        }
        return Targets[0].ID != 0;
    }

    /// <summary>sub_540C50 (JoinTargetSquad): out of the old squad, into the target's; true when there is no target or no squad took the tactics.</summary>
    public bool JoinTargetSquad(bool bForce)
    {
        if (Targets[0].ID == 0)
            return true;
        LeaveSquad();
        Squad = _ai.SquadManager.JoinSquad(Targets[0].ID, this, bForce);
        return Squad == null;
    }

    /// <summary>sub_540CB0 (LeaveSquad): out of the squad, no squad place.</summary>
    public void LeaveSquad()
    {
        Squad?.Leave(this);
        Squad = null;
        SquadSlot = 0;
    }

    /// <summary>sub_540DA0 (FindValidTarget): the character of the game ID when it is a valid target.</summary>
    public CharacterObject? FindValidTarget(uint dwID) => dwID == 0 ? null : CheckValidTarget(FindChar(dwID));

    /// <summary>sub_540DC0 (CheckValidTarget).</summary>
    public CharacterObject? CheckValidTarget(CharacterObject? chr) => chr != null && IsValidTarget(chr) ? chr : null;

    /// <summary>
    /// sub_540DE0 (IsValidTarget): a living character; any for a COS owner (Phase 6); else not in
    /// the body modes 2 .. 4, and 6 / 7 only with the tactics flag 0x200.
    /// </summary>
    public bool IsValidTarget(CharacterObject? chr)
    {
        if (chr == null || !chr.IsChar || chr.LifeState != 1 || Owner == null)
            return false;
        if (Owner.IsCos)
            return true;
        byte byBodyMode = chr.BodyMode;
        return (byBodyMode < 2 || byBodyMode > 4)
            && ((byBodyMode != 6 && byBodyMode != 7) || (Ref!.Dw90 & 0x200) != 0);
    }

    /// <summary>
    /// sub_545680 (SelectTarget): the target to attack. Mode 0: the current one. Mode 1: the
    /// reserve takes over when the current one is not valid; a valid reserve swaps with the
    /// current one when it has more aggro or the current one was set twice the skill delay ago.
    /// Other modes: the ID becomes the target (the current one into reserve) when the current one
    /// is not valid or is farther away.
    /// </summary>
    public CharacterObject? SelectTarget(byte bMode, uint dwID)
    {
        if (bMode == 0)
            return FindChar(Targets[0].ID);
        if (bMode == 1)
        {
            uint dwSkillDelay = _skill.Delay;
            CharacterObject? cur = FindChar(Targets[0].ID);
            CharacterObject? reserve = FindChar(Targets[1].ID);
            CharacterObject? valid = CheckValidTarget(cur);
            if (valid == null)
            {
                Targets[0].CopyFrom(Targets[1]);
                Targets[1].Clear();
                return reserve;
            }
            CharacterObject? validReserve = CheckValidTarget(reserve);
            if (validReserve == null)
                return valid;
            if (Targets[1].Aggro <= Targets[0].Aggro && unchecked(Tick - Targets[0].Time) < 2 * dwSkillDelay)
                return valid;
            Targets[1].Swap(Targets[0]);
            return validReserve;
        }
        CharacterObject? current = FindChar(Targets[0].ID);
        CharacterObject? next = FindChar(dwID);
        if (next == null)
            return current;
        CharacterObject? validCur = CheckValidTarget(current);
        if (validCur != null)
        {
            float fNewDist = PlaceDistance(Owner!, next);
            float fCurDist = PlaceDistance(Owner!, validCur);
            if (fCurDist <= fNewDist)
                return validCur;
            Targets[1].CopyFrom(Targets[0]);
        }
        Targets[0].Set = 0;
        Targets[0].Time = 0;
        Targets[0].Dw04 = 0;
        Targets[0].Aggro = 0;
        Targets[0].B0C = 0;
        Targets[0].ID = dwID;
        Targets[0].Time = Tick;
        Targets[0].Set = 1;
        return next;
    }

    /// <summary>
    /// sub_541E00 (GetScanRange): the home range, x 1.4 / 1.2 when the owner is 4 / 1 levels above
    /// the target, x 0.6 / 0.8 when 7 / 4 below (truncated).
    /// </summary>
    public uint GetScanRange(CharacterObject? target)
    {
        if (target == null)
            return unchecked((uint)(long)HomeRange);
        float fRange = HomeRange;
        int nDiff = Owner!.Level - target.Level;
        if (nDiff >= 4)
            fRange = (float)(fRange * (double)1.4f);
        else if (nDiff >= 1)
            fRange = (float)(fRange * (double)1.2f);
        else if (nDiff <= -7)
            fRange = (float)(fRange * (double)0.6f);
        else if (nDiff <= -4)
            fRange = (float)(fRange * (double)0.8f);
        return unchecked((uint)(long)fRange);
    }

    /// <summary>sub_540580 (CollectNearMonsters): the nearest monsters within the scan range go to <see cref="NearMonsters"/>; true when there are none.</summary>
    public bool CollectNearMonsters(CharacterObject? target) => CollectNearestMonsters(GetScanRange(target), NearMonsters);

    /// <summary>
    /// sub_540860 (CollectNearestMonsters): the game IDs of the up to 10 nearest monsters (not
    /// "MOB_AUTOMOB", not the owner) of the cells within the range; true when there are none. A
    /// range of a region or more asserts.
    /// </summary>
    public bool CollectNearestMonsters(uint dwRange, List<uint> ids)
    {
        CharacterObject owner = Owner!;
        if (owner.Block == null)
            return false;
        if (dwRange >= RegionId.Size)
            Diagnostics.AssertFail("AI::CTactics::CollectNearestMonsters: range " + dwRange);
        LineUpper lineUp = new();
        lineUp.Reset();
        float fRange = dwRange;
        ids.Clear();
        _cells.Clear();
        Game.Map.CollectBlocks(owner.WorldID, owner.Place, fRange, _cells);
        foreach (MessageBlock block in _cells)
        {
            if (block.GetLayer(owner.LayerID) is not { } layer)
                continue;
            foreach (GameObject obj in layer.Objects.Values)
            {
                if (obj == owner || !obj.IsMonster)
                    continue;
                if (string.Equals(obj.Ref?.CodeName128, "MOB_AUTOMOB", StringComparison.CurrentCultureIgnoreCase))
                    continue;
                float fDist = PlaceDistance(owner, obj);
                if (fRange >= fDist)
                    lineUp.Push(obj.GameID, fDist);
            }
        }
        for (int n = 0; n < 10; ++n)
        {
            uint dwID = lineUp.Pop();
            if (dwID == 0)
                break;
            ids.Add(dwID);
        }
        return ids.Count == 0;
    }

    /// <summary>
    /// sub_5405B0 (ScanCells): the players (flag 1) and the other objects (flags 0x1E) of the cells
    /// within the range go to the handler; true when it found one (the result).
    /// </summary>
    public bool ScanCells(byte byFlags, int nHandler, uint dwRange, out CharacterObject? found)
    {
        found = null;
        CharacterObject owner = Owner!;
        if (owner.Block == null)
            return false;
        if (dwRange >= RegionId.Size)
            Diagnostics.AssertFail("AI::CTactics::ScanCells: range " + dwRange);
        ScanResult result = new(dwRange);
        _cells.Clear();
        Game.Map.CollectBlocks(owner.WorldID, owner.Place, dwRange, _cells);
        foreach (MessageBlock block in _cells)
        {
            if (block.GetLayer(owner.LayerID) is not { } layer)
                continue;
            if ((byFlags & 1) != 0)
            {
                foreach (PlayerObject player in layer.Players.Values.ToList())
                {
                    if (player != owner && player is CharacterObject chr)
                        RunHandler(nHandler, byFlags, result, chr);
                }
            }
            if ((byFlags & 0x1E) != 0)
            {
                foreach (GameObject obj in layer.Objects.Values.ToList())
                {
                    if (obj != owner && obj is CharacterObject chr)
                        RunHandler(nHandler, byFlags, result, chr);
                }
            }
        }
        found = result.Found;
        return found != null;
    }

    /// <summary>
    /// sub_541200 (CallForHelp): unless the reference refuses (Ab20[1] 2), the AI message 1 {Ab20[1],
    /// owner game ID, TacticsID, level, target} goes to every other monster's tactics within the
    /// nest radius (500 without a nest); the owner gets the emotion 12 (0x704F) and timer 11 is the
    /// current one, due in 3 s.
    /// </summary>
    public void CallForHelp()
    {
        if (Ref!.Ab20[1] == 2)
            return;
        CharacterObject owner = Owner!;
        AiMsg msg = new(1);
        uint dwTargetID = Targets[0].ID;
        msg.WriteByte(Ref.Ab20[1]);
        msg.WriteUInt32(owner.GameID);
        msg.WriteUInt32(Ref.TacticsID);
        msg.WriteByte(owner.Level);
        msg.WriteUInt32(dwTargetID);
        float fRadius = 500.0f;
        if (Nest != null)
            fRadius = (int)Nest.Ref.Radius;
        _cells.Clear();
        Game.Map.CollectBlocks(owner.WorldID, owner.Place, fRadius, _cells);
        foreach (MessageBlock block in _cells)
        {
            if (block.GetLayer(owner.LayerID) is not { } layer)
                continue;
            foreach (GameObject obj in layer.Objects.Values)
            {
                if (!obj.IsMonster || obj is not NpcObject npc)
                    continue;
                if (npc.Tactics is { } source && source != this)
                    source.SetMsg(msg);
            }
        }
        PushByteCmd(0x704F, 12);
        TimeManager.SetTimer(3000, 11, 0, Tick, true);
    }

    /// <summary>
    /// sub_5415A0 (CallMonstersAround): the AI message 4 {owner game ID} goes to the monsters of the
    /// owner's block (not the owner) and of the block.
    /// </summary>
    public void CallMonstersAround(MessageBlock block)
    {
        CharacterObject owner = Owner!;
        AiMsg msg = new(4);
        msg.WriteUInt32(owner.GameID);
        if (owner.Block?.GetLayer(owner.LayerID) is { } own)
        {
            foreach (GameObject obj in own.Objects.Values)
            {
                if (obj != owner && obj.IsMonster && obj is NpcObject { Tactics: { } source })
                    source.SetMsg(msg);
            }
        }
        if (block.GetLayer(owner.LayerID) is { } layer)
        {
            foreach (GameObject obj in layer.Objects.Values)
            {
                if (obj.IsMonster && obj is NpcObject { Tactics: { } source })
                    source.SetMsg(msg);
            }
        }
    }

    /// <summary>
    /// sub_540120 (OnMsg1, help): unless the reference refuses (Ab20[2] 2); for the sender's tactics
    /// (or any with its first byte); a valid sender, not already in BATTLE unless the fourth field
    /// is 1, a valid enemy target, 80 % HP or more, within the pursuit range and (in the field)
    /// reachable: the target and BATTLE.
    /// </summary>
    /// <remarks>
    /// The fourth field the original reads as a "force" byte is the sender's level (CallForHelp
    /// writes the level there), so only the helpers of a level 1 sender leave a battle.
    /// </remarks>
    public int OnMsg1(AiMsg msg)
    {
        if (Ref!.Ab20[2] == 2)
            return 0;
        msg.BeginRead();
        byte bAnyTactics = msg.ReadByte();
        uint dwSenderID = msg.ReadUInt32();
        uint dwTacticsID = msg.ReadUInt32();
        byte bForce = msg.ReadByte();
        uint dwTargetID = msg.ReadUInt32();
        if (bAnyTactics == 0 && dwTacticsID != Ref.TacticsID)
            return 0;
        if (FindValidTarget(dwSenderID) == null
            || (bForce != 1 && CurrentState!.GetStateID() == AiStateID.Battle))
        {
            return 0;
        }
        CharacterObject? target = FindValidTarget(dwTargetID);
        if (target == null)
            return 0;
        CharacterObject owner = Owner!;
        if (!owner.IsEnemy(target, 1))
            return 0;
        float fHPPercent = (float)(owner.CurHP * 100.0 / owner.MaxHP);
        if (fHPPercent < 80.0f)
            return 0;
        if (!IsInPursuitRange(PlaceDistance(owner, target)))
            return 0;
        if (!owner.Place.Region.IsDungeon)
        {
            NavPlace from = owner.Place;
            NavPlace place = target.Place;
            NavMoveResult result = Game.Map.Navigation.ResolveMove(owner.IsPlayer || owner.IsCos ? 1 : 0, 1, ref from, ref place);
            if ((result & NavMoveResult.Collided) != 0)
                return 0;
        }
        if (!SetTarget(dwTargetID, 1))
            return 0;
        CalledHelp = true;
        ChangeState(AiStateID.Battle, 0, 0);
        return 1;
    }

    /// <summary>sub_540340 (OnMsg2): attack the target {target, duration} for the time, then back to the state before.</summary>
    public int OnMsg2(AiMsg msg)
    {
        msg.BeginRead();
        uint dwTargetID = msg.ReadUInt32();
        uint dwDuration = msg.ReadUInt32();
        if (Game.FindObject(dwTargetID) == null)
            return 0;
        SetTarget(0, 0);
        if (SetTarget(dwTargetID, 1))
        {
            int nState = CurrentState!.GetStateID();
            ChangeState(AiStateID.Battle, 0, 0);
            CurrentState!.Duration = dwDuration;
            CurrentState.NextState = nState;
            return 1;
        }
        ChangeState(AiStateID.Idle, 0, 0);
        return 0;
    }

    /// <summary>sub_540430 (OnMsg3): flee from the target {target, duration} for the time.</summary>
    public int OnMsg3(AiMsg msg)
    {
        msg.BeginRead();
        uint dwTargetID = msg.ReadUInt32();
        uint dwDuration = msg.ReadUInt32();
        if (Game.FindObject(dwTargetID) == null)
            return 0;
        SetTarget(0, 0);
        if (SetTarget(dwTargetID, 1))
        {
            CurrentState!.NextState = AiStateID.Idle;
            ChangeState(AiStateID.Flee, 0, 0);
            CurrentState!.Duration = dwDuration;
            return 1;
        }
        ChangeState(AiStateID.Idle, 0, 0);
        return 0;
    }

    /// <summary>sub_540500 (OnMsg4): the sender exists: the nearest monsters of the home range.</summary>
    public int OnMsg4(AiMsg msg)
    {
        msg.BeginRead();
        uint dwSenderID = msg.ReadUInt32();
        if (Game.FindObject(dwSenderID) == null)
            return 0;
        CollectNearestMonsters(GetScanRange(null), NearMonsters);
        return 1;
    }
}
