using System.Numerics;
using JmxVsro.GameServer.Ai.Tactics;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Ai;

// GameAI.cpp / AITactics.cpp: the tactics of CGameAI (m_mapTactics, m_vecDeleteTactics), the squad
// manager, the custom states and the 36 obstacle directions (g_avAIDirection).
public sealed partial class GameAI
{
    // m_mapTactics: the tactics by ID.
    private readonly SortedDictionary<uint, AiTactics> _tactics = [];
    // The tactics of m_mapTactics in order for the pass, taken again after a change of the map.
    private readonly List<AiTactics> _passTactics = [];
    private bool _tacticsChanged;
    // m_vecDeleteTactics: the tactics deleted after the next pass's hives.
    private readonly List<uint> _deleteTactics = [];
    private uint _nextTacticsID = 1;

    // g_avAIDirection (AI_InitDirections): +X turned by 5 + 10 n degrees.
    private static readonly Vector3[] s_directions = BuildDirections();

    /// <summary>m_pSquadManager: the squads of the targets.</summary>
    public SquadManager SquadManager { get; } = new();
    /// <summary>CAIStateManager: the custom states of the tactics.</summary>
    public AiStateManager StateManager { get; } = new();
    /// <summary>m_mapTactics: the tactics by ID.</summary>
    public IReadOnlyDictionary<uint, AiTactics> Tactics => _tactics;

    private static Vector3[] BuildDirections()
    {
        Vector3[] dirs = new Vector3[36];
        for (int nDegree = 5; nDegree < 365; nDegree += 10)
            dirs[(nDegree - 5) / 10] = SquadManager.MakeYawDirection(nDegree);
        return dirs;
    }

    /// <summary>g_avAIDirection[n]: the obstacle direction n (5 + 10 n degrees).</summary>
    public Vector3 GetDirection(int nIndex) => s_directions[nIndex];

    /// <summary>
    /// CGameAI::AllocTactics: a new tactics in the map. The pool of the original is not kept: a
    /// tactics is made per object and its ID counts up (CanAllocTactics is always true).
    /// </summary>
    public AiTactics AllocTactics()
    {
        uint dwID = _nextTacticsID++;
        if (_nextTacticsID == 0)
            _nextTacticsID = 1;
        AiTactics tactics = new(this, dwID);
        _tactics[dwID] = tactics;
        _tacticsChanged = true;
        return tactics;
    }

    /// <summary>
    /// CGameAI::ReserveDeleteTactics: the tactics is deleted at the next pass; an unknown one asserts
    /// and logs "Trying to delete tactics is already deleted!!!" (0x2000000).
    /// </summary>
    public bool ReserveDeleteTactics(uint dwTacticsID)
    {
        if (!_tactics.ContainsKey(dwTacticsID))
        {
            Diagnostics.AssertFail("CGameAI::ReserveDeleteTactics: unknown tactics " + dwTacticsID);
            Diagnostics.Log(0x2000000, "Trying to delete tactics is already deleted!!!");
            return false;
        }
        _deleteTactics.Add(dwTacticsID);
        return true;
    }

    /// <summary>
    /// The tactics part of CGameAI::Update: the reserved tactics leave the map (an unknown one
    /// asserts), then every tactics updates by ID. (The original logs and removes a null one; the
    /// map here holds none.)
    /// </summary>
    private void UpdateTactics()
    {
        foreach (uint dwID in _deleteTactics)
        {
            if (!_tactics.Remove(dwID))
                Diagnostics.AssertFail("CGameAI::Update: unknown tactics " + dwID);
        }
        if (_deleteTactics.Count != 0)
            _tacticsChanged = true;
        _deleteTactics.Clear();

        // A tactics may make another one while they update (it waits for the next pass); a deletion is
        // only reserved, so every tactics of the list is still in the map.
        if (_tacticsChanged)
        {
            _tacticsChanged = false;
            _passTactics.Clear();
            _passTactics.AddRange(_tactics.Values);
        }
        foreach (AiTactics tactics in _passTactics)
            tactics.Update();
    }

    /// <summary>
    /// CGameAI::GetDirectionIndex (sub_53DAD0): the angle between +X and the reversed X / Z vector
    /// in steps of 10 degrees (asserted outside 0 .. 35, then clamped).
    /// </summary>
    public static int GetDirectionIndex(Vector3 dir)
    {
        Vector3 back = new((float)(dir.X * -1.0), 0.0f, (float)(-1.0 * dir.Z));
        float fDegree = (float)(AiTactics.AngleBetween(new Vector3(1.0f, 0.0f, 0.0f), back) * 57.295780181884766);
        int nIndex = (int)(fDegree / 10.0);
        if (nIndex < 0 || nIndex >= 36)
            Diagnostics.AssertFail("CGameAI::GetDirectionIndex: " + nIndex);
        if (nIndex < 0)
            return 0;
        return nIndex >= 35 ? 35 : nIndex;
    }
}
