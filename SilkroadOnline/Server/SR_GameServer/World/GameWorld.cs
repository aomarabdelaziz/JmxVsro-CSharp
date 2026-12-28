using JmxVsro.GameServer.Ai;
using JmxVsro.GameServer.Net;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.World;

/// <summary>
/// The kinds of game world (the CGameWorld classes CGameWorldMgr::Initialize makes by code name).
/// The behaviour of each kind (siege, arenas, instances, Roc, ...) comes with its feature phase.
/// </summary>
public enum GameWorldKind
{
    /// <summary>CGameWorld with CInstanceWorldContextController: a world without its own class.</summary>
    Plain,
    /// <summary>CGameWorld_Default (INS_DEFAULT): the field.</summary>
    Default,
    /// <summary>CGameWorld_Siege (INS_FORT_*): a fortress.</summary>
    Siege,
    /// <summary>CGameWorld with CInstanceWorldContextController (the four quest instances INS_QNO_*).</summary>
    QuestInstance,
    /// <summary>CGameWorld_Chins_Floor5 (INS_QINSHI_FLOOR_5).</summary>
    QinShiFloor5,
    /// <summary>CGameWorld_Chins_Floor6 (INS_QINSHI_FLOOR_6).</summary>
    QinShiFloor6,
    /// <summary>CGameWorld_Flag (INS_EVENT_RANDOMMATCH): capture the flag.</summary>
    Flag,
    /// <summary>CGameWorld_RocTop (INS_ROC_TOP).</summary>
    RocTop,
    /// <summary>CGameWorld_RocFront (INS_ROC_FRONT).</summary>
    RocFront,
    /// <summary>CGameWorld_BattleArena (INS_ARENA_SCORE_* / INS_ARENA_FLAG_*).</summary>
    BattleArena,
    /// <summary>CGameWorld_Normalize_A (GAME_WORLD_NORMALIZE_TYPE_A in the world config).</summary>
    NormalizeA,
}

/// <summary>
/// A game world (CGameWorld, GameWorld.cpp): one _RefGame_World row with its layers (layer 0 and
/// one slot per instance, WorldMaxCount + 1), its start positions and, for a world this server
/// loads, its world map.
/// </summary>
/// <remarks>
/// The slots the world kinds answer otherwise are virtual: a feature's world (the siege, flag and
/// arena worlds, the data driven ones) derives from this class and is made by
/// <see cref="GameWorldManager.CreateWorld"/>.
/// </remarks>
public partial class GameWorld
{
    private readonly List<GameWorldLayer?> _layers = [];
    private readonly List<RefInstanceWorldStartPos> _startPositions = [];

    /// <summary>A world of the kind (CGameWorldMgr::Initialize's new).</summary>
    public GameWorld(RefGameWorld refWorld, GameWorldKind kind)
    {
        IsPublicInstance = kind is GameWorldKind.QinShiFloor5 or GameWorldKind.QinShiFloor6 or GameWorldKind.RocTop;
        Ref = refWorld;
        Kind = kind;
    }

    /// <summary>m_pRef: the reference world.</summary>
    public RefGameWorld Ref { get; }
    /// <summary>The kind (the class of the original).</summary>
    public GameWorldKind Kind { get; }
    /// <summary>The world ID (the WORD of the reference ID).</summary>
    public ushort ID => unchecked((ushort)Ref.ID);
    /// <summary>+08 the world map (CGameWorld::vf09), null before the map is made.</summary>
    public WorldMap? WorldMap { get; set; }
    /// <summary>m_vecLayer: layer 0 and the instance slots (null when free).</summary>
    public IReadOnlyList<GameWorldLayer?> Layers => _layers;
    /// <summary>The AI's set-up of a new layer (its hive slots); null until the AI is initialised.</summary>
    internal Func<GameWorldLayer, bool>? LayerInitializer { get; set; }
    /// <summary>m_vecStartPos: the _RefInstance_World_Start_Pos rows of the world.</summary>
    public IReadOnlyList<RefInstanceWorldStartPos> StartPositions => _startPositions;
    /// <summary>
    /// +38 the world context controller (CGameWorld::vf22 / vf23): the rules of the world for the
    /// characters in it, set by the manager when the world is made.
    /// </summary>
    public Controllers.WorldContextController? Controller { get; private set; }

    /// <summary>CGameWorld::vf22 (SetWorldContextController): the controller; the previous one is returned.</summary>
    public Controllers.WorldContextController? SetWorldContextController(Controllers.WorldContextController? controller)
    {
        Controllers.WorldContextController? previous = Controller;
        Controller = controller;
        return previous;
    }

    /// <summary>Type 0: a player may return to the world (CGameWorldMgr::CanReturnTo).</summary>
    public bool IsReturnable => Ref.Type == 0;

    /// <summary>
    /// CGameWorld::vf52 (0 in the base): the world keeps the notices of its unique monsters to
    /// itself. A data driven world's flag (m_bNotifyUniqueSpawn) comes with those worlds (Phase 7).
    /// </summary>
    public virtual bool IsUniqueSpawnMsgControlled => false;

    /// <summary>
    /// CGameWorld::vf53 (0 in the base): no monster above level 110 spawns. A data driven world's
    /// flag (m_bNoSpawnOverMaxLevel) comes with those worlds (Phase 7).
    /// </summary>
    public virtual bool IsNoSpawnOverMaxLevel => false;

    /// <summary>
    /// CGameWorld::vf01: the layers, the start positions, the trigger variables of the world
    /// (LoadVariables "Gameworld", GameWorld.Triggers.cs).
    /// </summary>
    public void Init(ReferenceData refData)
    {
        InitLayers();
        CollectStartPositions(refData);
        LoadTriggerVariables(refData);
    }

    /// <summary>CGameWorld::vf02: WorldMaxCount + 1 slots, layer 0 made.</summary>
    private void InitLayers()
    {
        _layers.Clear();
        int nSlots = unchecked((ushort)Ref.WorldMaxCount) + 1;
        for (int i = 0; i < nSlots; ++i)
            _layers.Add(null);
        _layers[0] = new GameWorldLayer(ID, 0, 0);
    }

    /// <summary>
    /// The layer of an instance opened by the shard manager (CGameWorld::vf13, the layers of
    /// 0xBC10): a slot above the world's count or a taken slot asserts (null).
    /// </summary>
    public virtual GameWorldLayer? CreateLayer(ushort wLayerID, uint dwInstanceID, uint dwOpenTime = 0)
    {
        if (wLayerID >= _layers.Count || _layers[wLayerID] != null)
        {
            Diagnostics.AssertFail("CGameWorld::CreateLayer " + wLayerID);
            return null;
        }
        GameWorldLayer layer = new(ID, wLayerID, dwInstanceID) { OpenTime = dwOpenTime };
        // CGameWorldLayer::vf04: the hive slots of the layer (CGameAI::CreateInstanceHiveSlots, asserted).
        if (LayerInitializer != null && !LayerInitializer(layer))
            Diagnostics.AssertFail("CGameWorldLayer::Init: hive slots");
        // The rest of CGameWorldLayer::vf04: the triggers and the "Layer" variables.
        InitLayerTriggers(layer);
        _layers[wLayerID] = layer;
        return layer;
    }

    /// <summary>
    /// CGameWorld::ResetLayers (GameWorld.cpp): every instance layer (slot 1 and up) is dropped; layer
    /// 0 stays. (The original resets the layers into a pool for reuse; a layer here is a small
    /// object, so it is left to the collector.)
    /// </summary>
    public void ResetLayers()
    {
        for (int i = 1; i < _layers.Count; ++i)
            _layers[i] = null;
    }

    /// <summary>
    /// CGameWorld::SendToAll (GameWorld.cpp): the unread payload to every player of every layer of
    /// the world, as one agent multicast. A player without a client is logged
    /// (GameWorld_AddLayerClients). The message is not consumed; the count of targets is returned.
    /// </summary>
    public int SendToAll(AgentMulticast multicast, Msg msg)
    {
        multicast.Reset();
        int nCount = 0;
        foreach (GameWorldLayer? layer in _layers)
        {
            if (layer == null)
                continue;
            foreach (PlayerObject player in layer.Users.Values)
            {
                if (player.Client is { } client)
                {
                    multicast.AddTarget(client);
                    ++nCount;
                }
                else
                {
                    Diagnostics.Log(LogFlags.FatalToFile, "CGameWorld::SendMsgToAllGameWorldUser() - Cant get client context from PC!!!");
                }
            }
        }
        if (nCount > 0)
            multicast.Send(msg);
        return nCount;
    }

    /// <summary>
    /// CGameWorld::OnObjectEnter (0x5EC3F0, via CGameWorldMgr::EnterInstanceWorld): 1 when the object
    /// may be in the layer. A player joins the layer's users by JID: a full layer refuses
    /// (14, GMs excepted), a JID already there asserts (10); a missing layer asserts (8). Then
    /// the layer's triggers get event 0x20101 {world / layer, JID}.
    /// </summary>
    public virtual byte OnObjectEnter(ushort wLayerID, GameObject obj)
    {
        if (GetLayer(wLayerID) is not { } layer)
        {
            Diagnostics.AssertFail("CGameWorld::OnObjectEnter: no layer " + wLayerID);
            return 8;
        }
        if (obj is not PlayerObject player)
            return 1;
        if (wLayerID == 0)
            Diagnostics.AssertFail("CGameWorld::OnObjectEnter: a player in layer 0");
        ushort wMaxUser = unchecked((ushort)Ref.WorldMaxUserCount);
        if (wMaxUser != 0 && wMaxUser <= layer.Users.Count && !player.IsGM)
            return 14;
        if (!layer.AddUser(player))
        {
            Diagnostics.AssertFail("CGameWorld::OnObjectEnter: JID twice " + player.JID);
            return 10;
        }
        FireWorldEntrance(wLayerID, player);
        return 1;
    }

    /// <summary>
    /// CGameWorld::CheckEnter (0x5EC2C0 area, GameWorld.cpp): 1 when the player may enter the layer:
    /// always without a user limit or for layer 0, 2 without the layer, 14 when the layer is full
    /// (GMs excepted).
    /// </summary>
    public virtual byte CheckEnter(PlayerObject player, ushort wLayerID)
    {
        ushort wMaxUser = unchecked((ushort)Ref.WorldMaxUserCount);
        if (wMaxUser == 0 || wLayerID == 0)
            return 1;
        if (GetLayer(wLayerID) is not { } layer)
            return 2;
        if (player.IsGM)
            return 1;
        return layer.Users.Count < wMaxUser ? (byte)1 : (byte)14;
    }

    /// <summary>
    /// CGameWorld::GetEntryPoint (slot, GameWorld.cpp): the place a player who may not enter goes
    /// instead; the base world has none (0). The worlds with one (the sieges) override it.
    /// </summary>
    public virtual bool TryGetEntryPoint(PlayerObject player, out ushort wWorldID, out NavMesh.NavPlace place)
    {
        wWorldID = 0;
        place = default;
        return false;
    }

    /// <summary>
    /// CGameWorld::OnPCLeave (0x5ECB70): the player leaves the layer's users (unknown: asserted, 11;
    /// no layer: asserted, 2); the last player of a closing layer sends 0x7C14 {3, world, layer}
    /// to the shard manager (<see cref="NotifyLayerEmpty"/>).
    /// </summary>
    public virtual byte OnPlayerLeave(PlayerObject player, ushort wLayerID)
    {
        if (GetLayer(wLayerID) is not { } layer)
        {
            Diagnostics.AssertFail("CGameWorld::OnPCLeave: no layer " + wLayerID);
            return 2;
        }
        if (!layer.RemoveUser(player.JID))
        {
            Diagnostics.AssertFail("CGameWorld::OnPCLeave: not a user " + player.JID);
            return 11;
        }
        NotifyLayerEmpty(layer);
        return 1;
    }

    /// <summary>CGameWorld::vf03: the start positions of the world, in table order.</summary>
    private void CollectStartPositions(ReferenceData refData)
    {
        foreach (RefInstanceWorldStartPos pos in refData.InstanceWorldStartPositions)
        {
            if (pos.WorldID == Ref.ID)
                _startPositions.Add(pos);
        }
    }

    /// <summary>The layer of an ID, null when the slot is free or out of range.</summary>
    public GameWorldLayer? GetLayer(ushort wLayerID) => wLayerID < _layers.Count ? _layers[wLayerID] : null;

    /// <inheritdoc/>
    public override string ToString() => $"{ID} {Ref.WorldCodeName128} ({Kind})";
}

/// <summary>
/// A layer of a game world (CGameWorldLayer, GameWorldLayer.cpp): layer 0 of every world, and one
/// per open instance: its players by JID, its named values and the spawn state of the hives; its
/// triggers, event handlers and triggered actors (GameWorld.Triggers.cs).
/// </summary>
public sealed partial class GameWorldLayer(ushort worldID, ushort layerID, uint instanceID)
{
    private readonly SortedDictionary<uint, PlayerObject> _users = [];
    private readonly Dictionary<string, long> _data = new(StringComparer.Ordinal);

    /// <summary>+68 the world of the layer.</summary>
    public ushort WorldID { get; } = worldID;
    /// <summary>+74 the layer ID (its slot in the world).</summary>
    public ushort LayerID { get; } = layerID;
    /// <summary>+70 the instance of the layer (the shard manager's ID).</summary>
    public uint InstanceID { get; } = instanceID;
    /// <summary>
    /// +14 m_dw14: the open time of the layer as the shard manager sends it (0xBC10), packed as
    /// RefObj_PackTypeID packs the OpenedTime of a _CharInstanceWorldData record.
    /// </summary>
    public uint OpenTime { get; init; }
    /// <summary>+08 the players of the layer by JID (slot 152).</summary>
    public IReadOnlyDictionary<uint, PlayerObject> Users => _users;
    /// <summary>+18 the spawn state of the hives of the world in the layer, by the hive's index (empty before the AI).</summary>
    public IReadOnlyList<HiveSlot> HiveSlots { get; private set; } = [];

    internal void SetHiveSlots(HiveSlot[] slots) => HiveSlots = slots;

    internal bool AddUser(PlayerObject player) => _users.TryAdd(player.JID, player);
    internal bool RemoveUser(uint dwJID) => _users.Remove(dwJID);

    /// <summary>CGameWorldLayer::vf02 (0x5F2E70): the named value (an unknown name gets 0).</summary>
    public long GetData(string name)
    {
        ref long value = ref System.Runtime.InteropServices.CollectionsMarshal.GetValueRefOrAddDefault(_data, name, out _);
        return value;
    }

    /// <summary>CGameWorldLayer::vf03 (0x5F3000): sets the named value.</summary>
    public void SetData(string name, long value) => _data[name] = value;
}
