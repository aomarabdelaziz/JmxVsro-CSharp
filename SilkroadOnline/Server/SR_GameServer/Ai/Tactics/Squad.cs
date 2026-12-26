using System.Numerics;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;

namespace JmxVsro.GameServer.Ai.Tactics;

/// <summary>
/// The monsters that attack one target from the 8 places around it (AI::CSquad, AISquad.cpp
/// 0x55DB40 ..): the members by tactics ID, the places by slot.
/// </summary>
public sealed class Squad
{
    private readonly SquadManager _manager;
    private readonly AiTactics?[] _places = new AiTactics?[8];

    internal Squad(SquadManager manager, uint dwTargetID)
    {
        _manager = manager;
        TargetID = dwTargetID;
    }

    /// <summary>m_dwTargetID: the game ID of the target.</summary>
    public uint TargetID { get; }
    /// <summary>m_nPlaceCount: the places taken.</summary>
    public int PlaceCount { get; private set; }
    /// <summary>m_mapMember: the members by tactics ID.</summary>
    public SortedDictionary<uint, AiTactics> Members { get; } = [];

    /// <summary>The tactics of a place (null when free).</summary>
    public AiTactics? GetPlace(int nSlot) => _places[nSlot];

    /// <summary>
    /// AI::CSquad::AddTactics: not beyond the world's squad size (6) unless forced, not twice; the
    /// tactics takes a place (-1: refused).
    /// </summary>
    public bool AddTactics(AiTactics tactics, bool bForce)
    {
        int nMax = SquadManager.GetSquadMax(tactics);
        if (!bForce && Members.Count >= nMax)
            return false;
        if (Members.ContainsKey(tactics.ID))
            return false;
        if (TakePlace(tactics) == -1)
            return false;
        Members.Add(tactics.ID, tactics);
        return true;
    }

    /// <summary>AI::CSquad::RemoveMember: out of the members and of its place.</summary>
    public bool RemoveMember(AiTactics tactics)
    {
        if (!Members.Remove(tactics.ID))
            return false;
        int nSlot = tactics.SquadSlot;
        if (nSlot is >= 0 and <= 7 && _places[nSlot] == tactics)
        {
            _places[nSlot] = null;
            --PlaceCount;
        }
        return true;
    }

    /// <summary>
    /// AI::CSquad::Leave: the member goes (asserted when it is none); the last one gives the squad
    /// back to the manager (and the places are cleared).
    /// </summary>
    /// <remarks>
    /// The original clears the place of the leaving member once more after the squad went back to
    /// the pool (a freed object); here the squad is no longer used then.
    /// </remarks>
    public bool Leave(AiTactics tactics)
    {
        if (!RemoveMember(tactics))
        {
            Diagnostics.AssertFail("AI::CSquad::Leave: not a member");
            return false;
        }
        if (Members.Count <= 0)
        {
            _manager.ReleaseSquad(this);
            Array.Clear(_places);
        }
        int nSlot = tactics.SquadSlot;
        if (nSlot is >= 0 and < 8 && _places[nSlot] == tactics)
        {
            _places[nSlot] = null;
            --PlaceCount;
        }
        return true;
    }

    /// <summary>AI::CSquad::ReleasePlace: the place of the tactics is free again.</summary>
    public void ReleasePlace(int nPlace, AiTactics tactics)
    {
        if (nPlace is >= 0 and <= 7 && _places[nPlace] == tactics)
        {
            _places[nPlace] = null;
            --PlaceCount;
        }
    }

    /// <summary>AI::CSquad::ChangePlace: the tactics takes a place again (-1 without a place in a full squad).</summary>
    public int ChangePlace(AiTactics tactics)
    {
        int nPlace = tactics.SquadSlot;
        if (nPlace == -1 && Members.Count >= 8)
            return -1;
        if (nPlace is >= 0 and <= 7 && _places[nPlace] == tactics)
        {
            _places[nPlace] = null;
            --PlaceCount;
        }
        TakePlace(tactics);
        return 0;
    }

    /// <summary>
    /// AI::CSquad::FindFreePlace: the places beside the slot, one step further each try (next,
    /// then previous); -1 when both are taken (the try goes on).
    /// </summary>
    private int FindFreePlace(ref int nTry, int nSlot)
    {
        if (nSlot == -1)
        {
            Diagnostics.AssertFail("AI::CSquad::FindFreePlace: slot -1");
            return -1;
        }
        int nNext = (++nTry + nSlot) % 8;
        if (_places[nNext] == null)
            return nNext;
        int nPrev = ((nSlot - nTry) % 8 + 8) % 8;
        if (_places[nPrev] == null)
            return nPrev;
        return -1;
    }

    /// <summary>
    /// AI::CSquad::TakePlace: the slot of the owner's side of the target (AI_GetDirectionSlot); a
    /// taken one gives the nearest free one. A full squad hands out the slot without the place.
    /// Without the target: logged ("Why not exist SquadTargetCharID!! ...") and -1; -1 when the
    /// regions are not near.
    /// </summary>
    public int TakePlace(AiTactics tactics)
    {
        CharacterObject? target = tactics.FindChar(TargetID);
        if (target == null)
        {
            uint dwObjID = tactics.Ref?.Dw04 ?? 0;
            uint dwTacticsID = tactics.Ref?.TacticsID ?? 0;
            uint dwOwnerGID = tactics.Owner?.GameID ?? 0;
            Diagnostics.Log(0x2000001,
                $"Why not exist SquadTargetCharID!! SquadTargetCharID : {(int)TargetID}, TacticsOwnerGID : {(int)dwOwnerGID}, TacticsID : {(int)dwTacticsID}, TacticsObjID : {(int)dwObjID}");
            Diagnostics.AssertFail("AI::CSquad::TakePlace: no target");
            return -1;
        }
        NavPlace owner = tactics.Owner!.Place;
        NavPlace place = target.Place;
        if (!RegionId.IsNear(owner.Region, place.Region))
            return -1;
        Vector3 offset = RegionId.OffsetXZ(owner.Position, owner.Region, place.Position, place.Region);
        int nSlot = GetDirectionSlot(offset);
        if (PlaceCount < 8)
        {
            if (_places[nSlot] != null)
            {
                int nTry = 0;
                int nFree;
                do
                {
                    nFree = FindFreePlace(ref nTry, nSlot);
                }
                while (nFree == -1 && nTry < 8);
                if (nFree is < 0 or >= 8)
                {
                    Diagnostics.AssertFail("AI::CSquad::TakePlace: no free place");
                    tactics.SquadSlot = nSlot;
                    return nSlot;
                }
                if (_places[nFree] == null)
                    ++PlaceCount;
                _places[nFree] = tactics;
                tactics.SquadSlot = nFree;
                return nFree;
            }
            ++PlaceCount;
            _places[nSlot] = tactics;
        }
        tactics.SquadSlot = nSlot;
        return nSlot;
    }

    /// <summary>
    /// AI_GetDirectionSlot (with the fix GS-1050 of the C++ rewrite): the monster's 45 degree
    /// sector around the target from the monster-to-target offset reversed (0 for no offset).
    /// </summary>
    public static int GetDirectionSlot(Vector3 offset)
    {
        if (offset.X == 0.0f && offset.Z == 0.0f)
            return 0;
        double dAngle = Math.Atan2(offset.Z, -(double)offset.X);
        if (dAngle < 0.0)
            dAngle += 2.0 * Math.PI;
        return (int)((dAngle + 0.5 * (Math.PI / 180.0)) / (Math.PI / 4.0)) & 7;
    }
}

/// <summary>
/// The squads by target (AI::CSquadManager, AISquadManager.cpp; CGameAI +m_pSquadManager) and the
/// 8 place directions (22 + 45 n degrees).
/// </summary>
public sealed class SquadManager
{
    private readonly SortedDictionary<uint, Squad> _squads = [];
    private readonly Vector3[] _placeDirs = new Vector3[8];

    /// <summary>CSquadManager::InitPlaceDirections: +X turned by 22 + 45 n degrees.</summary>
    public SquadManager()
    {
        for (int nDegree = 22; nDegree < 382; nDegree += 45)
            _placeDirs[(nDegree - 22) / 45] = MakeYawDirection(nDegree);
    }

    /// <summary>m_mapSquad: the squads by target game ID.</summary>
    public IReadOnlyDictionary<uint, Squad> Squads => _squads;

    /// <summary>m_avPlaceDir: the direction of a place.</summary>
    public Vector3 GetPlaceDirection(int nSlot) => _placeDirs[nSlot];

    /// <summary>CGameWorld::GetSquadMax (vf29): 6 in every world (the sieges have no other rule yet).</summary>
    public static int GetSquadMax(AiTactics tactics) => 6;

    /// <summary>CSquadManager::FindSquad: the squad of the target.</summary>
    public Squad? FindSquad(uint dwTargetID) => _squads.GetValueOrDefault(dwTargetID);

    /// <summary>
    /// AI::CSquadManager::JoinSquad: the squad of the target (a new one when there is none and the
    /// target exists) takes the tactics; null when it refuses. No target asserts unless a tactics
    /// is given.
    /// </summary>
    public Squad? JoinSquad(uint dwTargetID, AiTactics? tactics, bool bForce)
    {
        if (dwTargetID == 0)
        {
            if (tactics == null)
                Diagnostics.AssertFail("AI::CSquadManager::JoinSquad: no target");
            return null;
        }
        if (tactics == null)
        {
            Diagnostics.AssertFail("AI::CSquadManager::JoinSquad: no tactics");
            return null;
        }
        if (_squads.TryGetValue(dwTargetID, out Squad? squad))
            return squad.AddTactics(tactics, bForce) ? squad : null;
        // AI::CSquad::Init: the target must exist.
        if (tactics.FindChar(dwTargetID) == null)
            return null;
        squad = new Squad(this, dwTargetID);
        if (!squad.AddTactics(tactics, bForce))
            return null;
        _squads.Add(dwTargetID, squad);
        return squad;
    }

    /// <summary>AI::CSquadManager::ReleaseSquad: the squad of its target goes (asserted when unknown).</summary>
    public bool ReleaseSquad(Squad squad)
    {
        if (!_squads.Remove(squad.TargetID))
        {
            Diagnostics.AssertFail("AI::CSquadManager::ReleaseSquad: unknown");
            return false;
        }
        return true;
    }

    /// <summary>MakeYawDirection: +X turned by the degrees around Y ((cos, 0, -sin)), normalised.</summary>
    public static Vector3 MakeYawDirection(int nDegree)
    {
        float fRadian = (float)(nDegree * (Math.PI / 180.0));
        float fSin = (float)Math.Sin(fRadian);
        float fCos = (float)Math.Cos(fRadian);
        return AiTactics.Normalize(new Vector3(fCos, 0f, -fSin));
    }
}
