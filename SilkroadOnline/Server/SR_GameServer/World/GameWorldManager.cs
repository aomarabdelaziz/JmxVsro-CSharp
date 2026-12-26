using JmxVsro.GameServer.Servers;
using JmxVsro.GameServer.Util;
using JmxVsro.GameServer.Net;
using JmxVsro.ServerCommon.Reference;
using JmxVsro.ServerCommon.Shard;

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

    /// <summary>The AI's set-up of every new layer of every world (CGameWorldLayer::vf04's hive slots).</summary>
    public void SetLayerInitializer(Func<GameWorldLayer, bool>? initializer)
    {
        foreach (GameWorld world in _worlds.Values)
            world.LayerInitializer = initializer;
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

    /// <summary>
    /// CGameWorldMgr::ResetWorlds (sub_5F6D80): the instance layers of every world are dropped.
    /// (The box office, cleared here too, comes with Phase 7.)
    /// </summary>
    public void ResetWorlds()
    {
        foreach (GameWorld world in _worlds.Values)
            world.ResetLayers();
    }

    /// <summary>
    /// CGameWorldMgr::OnMsgBC10 (sub_5F7730): the layers the shard manager opens on this server,
    /// after <see cref="ResetWorlds"/>. WORD world count; per world a WORD world ID (an unknown
    /// world asserts and ends the packet; the rest stays unread) and a WORD layer count; per layer
    /// WORD layer ID, DWORD instance ID, DWORD (dw14) and the create parameters, then the world
    /// creates the layer. The layers created are returned in order.
    /// </summary>
    /// <remarks>
    /// The box office wicket of each layer, the event zone objects of a created layer and the
    /// fortress spawns of a siege world come with Phase 7; the caller does the state change and the
    /// quest job 28 (Phase 8). The create parameters and dw14 are read and not yet kept: the layer
    /// timers that use them come with the instances.
    /// </remarks>
    public int OnGameWorldList(Msg msg)
    {
        ResetWorlds();
        int nCreated = 0;
        ushort wWorldCount = msg.ReadUInt16();
        GameWorldCreateParam param = new();
        for (int w = 0; w < wWorldCount; ++w)
        {
            ushort wWorldID = msg.ReadUInt16();
            if (FindWorld(wWorldID) is not { } world)
            {
                Diagnostics.AssertFail("CGameWorldMgr::OnMsgBC10: unknown world " + wWorldID);
                return nCreated;
            }
            ushort wLayerCount = msg.ReadUInt16();
            for (int l = 0; l < wLayerCount; ++l)
            {
                ushort wLayerID = msg.ReadUInt16();
                uint dwInstanceID = msg.ReadUInt32();
                _ = msg.ReadUInt32();
                param.ReadFromMsg(msg);
                if (wWorldID == 0xFFFF)
                    Diagnostics.AssertFail("CGameWorldMgr::OnMsgBC10: world 0xFFFF");
                if (world.CreateLayer(wLayerID, dwInstanceID) != null)
                    ++nCreated;
            }
        }
        return nCreated;
    }

    /// <summary>
    /// CGameWorldMgr::Broadcast (EventArg.cpp): the message to every player of every world
    /// (<see cref="GameWorld.SendToAll"/>). The message is consumed.
    /// </summary>
    public void Broadcast(AgentMulticast multicast, Msg msg)
    {
        foreach (GameWorld world in _worlds.Values)
            world.SendToAll(multicast, msg);
        msg.SkipRemaining();
    }

    /// <summary>CGameWorldMgr::Update (sub_5F7390, every 300 ms): the layers of every world (Phase 2).</summary>
    public void Update()
    {
    }
}
