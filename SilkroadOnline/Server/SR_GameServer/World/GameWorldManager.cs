using JmxVsro.GameServer.Servers;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.World;

/// <summary>
/// The game worlds (CGameWorldMgr, EventArg.cpp; g_pGameWorldMgr): one <see cref="GameWorld"/> per
/// _RefGame_World row, by ID and by code name, and the battle arena worlds of this server.
/// </summary>
public sealed class GameWorldManager
{
    private readonly SortedDictionary<ushort, GameWorld> _worlds = [];
    private readonly Dictionary<string, GameWorld> _worldsByCodeName = new(StringComparer.Ordinal);
    private readonly SortedDictionary<uint, GameWorld> _arenaWorlds = [];

    /// <summary>+04 the worlds by ID (in ID order).</summary>
    public IReadOnlyDictionary<ushort, GameWorld> Worlds => _worlds;
    /// <summary>+10 the worlds by code name.</summary>
    public IReadOnlyDictionary<string, GameWorld> WorldsByCodeName => _worldsByCodeName;
    /// <summary>+48 the battle arena worlds whose arena area belongs to this server.</summary>
    public IReadOnlyDictionary<uint, GameWorld> ArenaWorlds => _arenaWorlds;

    /// <summary>The world of an ID, null when unknown.</summary>
    public GameWorld? FindWorld(ushort wWorldID) => _worlds.GetValueOrDefault(wWorldID);

    /// <summary>
    /// The kind of a world by its code name (sub_5F5B60's chain; the code names compare case
    /// ignored). <paramref name="normalizeType"/> is the GAME_WORLD_NORMALIZE_TYPE parameter of the
    /// world config (null without one): A gives <see cref="GameWorldKind.NormalizeA"/>, another
    /// type gives null (the world is skipped).
    /// </summary>
    public static GameWorldKind? KindOf(string codeName, string? normalizeType)
    {
        if (Is(codeName, "INS_DEFAULT"))
            return GameWorldKind.Default;
        if (Is(codeName, "INS_FORT_JA") || Is(codeName, "INS_FORT_DW") || Is(codeName, "INS_FORT_HT") || Is(codeName, "INS_FORT_CT")
            || Is(codeName, "INS_FORT_SK") || Is(codeName, "INS_FORT_BJ") || Is(codeName, "INS_FORT_HM") || Is(codeName, "INS_FORT_ER"))
        {
            return GameWorldKind.Siege;
        }
        if (Is(codeName, "INS_QNO_RM_OLDWOMAN_6") || Is(codeName, "INS_QNO_EU_EASTEU_21") || Is(codeName, "INS_QNO_EU_IVY_3")
            || Is(codeName, "INS_QNO_CA_GORIA_7"))
        {
            return GameWorldKind.QuestInstance;
        }
        if (Is(codeName, "INS_QINSHI_FLOOR_5"))
            return GameWorldKind.QinShiFloor5;
        if (Is(codeName, "INS_QINSHI_FLOOR_6"))
            return GameWorldKind.QinShiFloor6;
        if (Is(codeName, "INS_EVENT_RANDOMMATCH"))
            return GameWorldKind.Flag;
        if (Is(codeName, "INS_ROC_TOP"))
            return GameWorldKind.RocTop;
        if (Is(codeName, "INS_ROC_FRONT"))
            return GameWorldKind.RocFront;
        if (IsScoreArena(codeName) || IsFlagArena(codeName))
            return GameWorldKind.BattleArena;
        if (normalizeType == null)
            return GameWorldKind.Plain;
        return Is(normalizeType, "GAME_WORLD_NORMALIZE_TYPE_A") ? GameWorldKind.NormalizeA : null;
    }

    private static bool Is(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static bool IsScoreArena(string codeName) =>
        Is(codeName, "INS_ARENA_SCORE_8") || Is(codeName, "INS_ARENA_SCORE_16") || Is(codeName, "INS_ARENA_SCORE_32");

    private static bool IsFlagArena(string codeName) =>
        Is(codeName, "INS_ARENA_FLAG_8") || Is(codeName, "INS_ARENA_FLAG_16") || Is(codeName, "INS_ARENA_FLAG_32");

    /// <summary>
    /// CGameWorldMgr::Initialize (sub_5F5B60): a world per reference world in ID order. A world of
    /// an unknown normalize type is logged, asserted and skipped. The arena worlds of an arena area
    /// served by this server go to <see cref="ArenaWorlds"/>.
    /// </summary>
    /// <remarks>
    /// The world context controllers, the normalize parameters, the fortress of a siege world and
    /// the box office come with their phases (2 and 7).
    /// </remarks>
    public bool Initialize(ReferenceData refData, GameServerIndex serverIndex, ushort wSelfBodyID)
    {
        _worlds.Clear();
        _worldsByCodeName.Clear();
        _arenaWorlds.Clear();
        foreach (RefGameWorld refWorld in refData.GameWorlds.Values)
        {
            string codeName = refWorld.WorldCodeName128;
            string? normalizeType = refData.GetGameWorldParamString("GAME_WORLD_NORMALIZE_TYPE", refWorld.ConfigGroupCodeName128);
            GameWorldKind? kind = KindOf(codeName, normalizeType);
            if (kind == null)
            {
                Diagnostics.Log(LogFlags.FatalToFile, $"Unknown GAME_WORLD_NORMALIZE_TYPE [{normalizeType}] (World : {codeName})");
                Diagnostics.AssertFail("CGameWorldMgr::Initialize: normalize type");
                continue;
            }
            GameWorld world = new(refWorld, kind.Value);
            if (kind == GameWorldKind.BattleArena
                && IsArenaOfThisServer(refData, serverIndex, wSelfBodyID, IsScoreArena(codeName) ? "ARENA_SCORE" : "ARENA_FLAG"))
            {
                _arenaWorlds.TryAdd(unchecked((uint)refWorld.ID), world);
            }
            world.Init(refData);
            if (_worlds.ContainsKey(world.ID))
            {
                Diagnostics.AssertFail("CGameWorldMgr::Initialize: duplicate world " + world.ID);
                return false;
            }
            _worlds.Add(world.ID, world);
            _worldsByCodeName.TryAdd(codeName, world);
        }
        return true;
    }

    // The arena worlds of the area belong to this server when the area's game server is this one.
    private static bool IsArenaOfThisServer(ReferenceData refData, GameServerIndex serverIndex, ushort wSelfBodyID, string areaName)
    {
        byte byServer = unchecked((byte)refData.FindAssocServerByAreaName(areaName));
        return wSelfBodyID == serverIndex.GetBodyID(byServer);
    }

    /// <summary>
    /// CGameWorldMgr::CanReturnTo (sub_5F85A0): the world is of type 0. An ID of 0, above the
    /// world count or unknown asserts (false).
    /// </summary>
    public bool CanReturnTo(ushort wWorldID)
    {
        if (wWorldID == 0 || wWorldID > _worlds.Count)
        {
            Diagnostics.AssertFail("CGameWorldMgr::CanReturnTo " + wWorldID);
            return false;
        }
        if (!_worlds.TryGetValue(wWorldID, out GameWorld? world))
        {
            Diagnostics.AssertFail("CGameWorldMgr::CanReturnTo " + wWorldID);
            return false;
        }
        return world.IsReturnable;
    }

    /// <summary>CGameWorldMgr::Update (sub_5F7390, every 300 ms): the layers of every world (Phase 2).</summary>
    public void Update()
    {
    }
}
