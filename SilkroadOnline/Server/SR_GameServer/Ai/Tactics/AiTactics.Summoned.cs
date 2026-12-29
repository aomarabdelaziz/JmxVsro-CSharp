using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Cos;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Ai.Tactics;

// AITactics_ExtRoutine.cpp: the actions of a summoned COS (Slot19: Act_547C70, Act_5487B0) and the
// scan handlers 6 / 7 of the mercenaries and assaulters.
public sealed partial class AiTactics
{
    /// <summary>TypeID_Is1_2_3_8 (GObjCOS_Mercenary.cpp): an assaulter (bionic 1-2-3-8).</summary>
    public static bool IsAssaulterType(ushort wTypeID) => RefTypeID.Is(wTypeID, 1, 1, 2, 3, 8);

    /// <summary>
    /// CCmdSource::GetKind (AITactics.cpp:891): the state ID of the character's command source
    /// (9: following); -1 for a character without one (the original reads it through NULL).
    /// </summary>
    public static int GetCommandKind(CharacterObject chr) =>
        chr is NpcObject { Tactics.CurrentState: { } state } ? state.GetStateID() : -1;

    /// <summary>
    /// Act_547C70 (slot 4 of a summoned COS): when timer 1 is due the home range is scanned (flags
    /// 1 / handler 2; a mercenary 5 / 6; an assaulter 2 / 7; tactics flags 0x84 assert); without a
    /// find, the nearer of the leader's current and reserve targets (a living monster leader with a
    /// command source, asserted, 2 without). The rider of the find becomes the target (2).
    /// </summary>
    private int Act_547C70()
    {
        if (!TimeManager.CheckTimer(1, Tick))
            return 0;
        uint dwRange = unchecked((uint)(long)HomeRange);
        byte byFlags = 1;
        int nHandler = 2;
        if ((Ref!.Dw90 & 0x84) != 0)
            Diagnostics.AssertFail("AI::CTactics::Act_547C70: tactics flags");
        CharacterObject owner = Owner!;
        if (owner.IsMercenary)
        {
            byFlags = 5;
            nHandler = 6;
        }
        if (IsAssaulterType(owner.TypeID))
        {
            byFlags = 2;
            nHandler = 7;
        }

        CharacterObject? found;
        if (!ScanCells(byFlags, nHandler, dwRange, out found))
        {
            CharacterObject? leader = FindChar(LeaderID);
            if (leader == null || leader.LifeState != 1 || !leader.IsMonster)
                return 2;
            if (leader is not NpcObject { Tactics: { } leaderTactics })
            {
                Diagnostics.AssertFail("AI::CTactics::Act_547C70: no leader tactics");
                return 2;
            }
            CharacterObject? cur = CheckValidTarget(FindChar(leaderTactics.Targets[0].ID));
            CharacterObject? reserve = CheckValidTarget(FindChar(leaderTactics.Targets[1].ID));
            float fCur = 1000000.0f;
            float fReserve = 1000000.0f;
            if (cur != null)
                fCur = PlaceDistance(owner, cur);
            if (reserve != null)
                fReserve = PlaceDistance(owner, reserve);
            found = fReserve < fCur ? reserve : cur;
        }
        if (found == null)
            return 0;
        if (SetTarget(RiderOf(found).GameID, 0))
            return 2;
        return 0;
    }

    /// <summary>
    /// Act_5487B0 (slot 8 of a summoned COS): with a leader, when timer 7 is due: a living leader in
    /// a near region at the limit or farther (a monster leader's largest skill range + 200, else
    /// 200) is given up (result 0, 2).
    /// </summary>
    private int Act_5487B0(ref byte byResult)
    {
        if (LeaderID == 0 || !TimeManager.CheckTimer(7, Tick))
            return 0;
        CharacterObject? leader = FindChar(LeaderID);
        if (leader == null || leader.LifeState != 1)
            return 0;
        CharacterObject owner = Owner!;
        if (!RegionId.IsNear(owner.Place.Region, leader.Place.Region))
            return 0;
        float fDist = PlaceDistance(owner, leader);
        float fLimit;
        if (leader.IsMonster)
            fLimit = (float)((leader as NpcObject)?.Tactics?.MaxSkillRange + 200.0 ?? 200.0);
        else
            fLimit = 200.0f;
        if (fLimit > fDist)
            return 0;
        byResult = 0;
        return 2;
    }

    // Handler_546CA0 (6, a mercenary) / Handler_546E60 (7, an assaulter): the nearest valid enemy
    // that the master's world controller (slot 8) accepts: a player, or the owner of a COS that is
    // not a following mercenary / assaulter; the assaulter takes only the last attacker of the
    // master.
    private void RunSummonedHandler(int nHandler, byte byFlags, ScanResult result, CharacterObject obj)
    {
        CharacterObject owner = Owner!;
        if (nHandler == 6)
        {
            if (!owner.IsMercenary)
                Diagnostics.AssertFail("AI::CTactics::Handler_546CA0: not a mercenary");
        }
        else
        {
            ushort wOwnerType = owner.TypeID;
            if ((wOwnerType & 2) == 0 || (wOwnerType & 0x1C) != 4 || (wOwnerType & 0x60) != 0x40
                || (wOwnerType & 0x780) != 0x180 || (wOwnerType & 0xF800) != 0x4000)
            {
                Diagnostics.AssertFail("AI::CTactics::Handler_546E60: not an assaulter");
            }
        }
        if (!IsObjKind(obj, byFlags))
            return;
        CharacterObject? target = CheckValidTarget(obj);
        if (target == null || !owner.IsEnemy(target, 1))
            return;
        if ((owner as CosObject)?.Owner is not { } master)
            return;
        CharacterObject? checkedChr = null;
        if (target.IsPlayer)
        {
            checkedChr = target;
        }
        else if (target is CosObject cos)
        {
            bool bFollowing = nHandler == 6 ? cos.IsMercenary : IsAssaulterType(cos.TypeID);
            if (bFollowing && GetCommandKind(cos) == AiStateID.Follow)
                return;
            checkedChr = cos.Owner;
            if (checkedChr == null)
                return;
        }
        if (checkedChr != null && !master.IsLawfulTarget(checkedChr))
            return;
        if (nHandler == 7 && master.LastAttackerID != target.GameID)
            return;
        float fDist = PlaceDistance(owner, target);
        if (!InRange(result, fDist))
            return;
        TakeNearer(result, target, fDist);
    }

    // AI_TakeNearer: the nearest wins (strictly nearer than the distance so far).
    private static void TakeNearer(ScanResult result, CharacterObject obj, float fDist)
    {
        if (result.Found == null)
        {
            SetFound(result, obj, fDist);
            return;
        }
        if (!((double)fDist < result.Best))
            return;
        SetFound(result, obj, fDist);
    }
}
