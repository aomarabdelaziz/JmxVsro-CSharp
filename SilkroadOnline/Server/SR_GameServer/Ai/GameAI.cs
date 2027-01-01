using JmxVsro.GameServer.Util;
using JmxVsro.GameServer.World;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Ai;

/// <summary>
/// AI_TACTICS_GROUP: the reference tactics of one monster (by the row's Dw04, a RefObjID); the rows
/// with a champion tactics (Dw8C) apart.
/// </summary>
public sealed class TacticsGroup
{
    /// <summary>vecWithFlag: the rows with Dw8C set.</summary>
    public List<RefTactics> WithFlag { get; } = [];
    /// <summary>vecWithoutFlag.</summary>
    public List<RefTactics> WithoutFlag { get; } = [];

    /// <summary>sub_54C1C0: a random row of one list (the only one without a random number); null when it is empty.</summary>
    public RefTactics? Pick(bool bWithoutFlag)
    {
        List<RefTactics> list = bWithoutFlag ? WithoutFlag : WithFlag;
        return list.Count switch
        {
            0 => null,
            1 => list[0],
            _ => list[Random.Shared.Next(0x8000) % list.Count],
        };
    }
}

/// <summary>
/// CGameAI (GameAI.cpp): the AI of the game. This part holds the hives of every game world, their
/// spawn passes and the tactics groups; a member of <see cref="Game"/> (the original's global
/// 0xD6A96C).
/// </summary>
/// <remarks>
/// The tactics, the squads and the directions are in GameAI.Tactics.cs; the AI navigation data of
/// the dungeons (g_pAINavDataManager) is <see cref="NavData"/>. Deviation: the tactics pool's size
/// (AITacticsCount / AITacticsReserve) is not kept, a tactics is made per object.
/// </remarks>
public sealed partial class GameAI
{
    private const float SchedulePeriod = 30f;

    // m_mapWorldHive: by world ID, each by HiveID.
    private readonly SortedDictionary<ushort, SortedDictionary<uint, Hive>> _worldHives = [];
    // m_mapTacticsGroup: by RefObjID (Dw04).
    private readonly Dictionary<uint, TacticsGroup> _tacticsGroups = [];
    private uint _lastUpdate;
    private float _scheduleElapsed;

    internal GameAI(Game game) => Game = game;

    /// <summary>The game.</summary>
    public Game Game { get; }
    /// <summary>g_dwAITick: the tick of the AI pass (GetTickCount on the game's tick source).</summary>
    public uint Tick { get; private set; }
    /// <summary>A tactics queued a command since the last pump (<see cref="Game.UpdateNpcs"/>); not in the original.</summary>
    internal bool CommandsPending;
    /// <summary>The hives by world ID, each by HiveID.</summary>
    public IReadOnlyDictionary<ushort, SortedDictionary<uint, Hive>> WorldHives => _worldHives;
    /// <summary>0xD6A97C of AI::CNest::GetPCCount: "Nest Region is invalid" was logged.</summary>
    internal bool NestRegionLogged;
    /// <summary>g_pAINavDataManager: the AI navigation data of the dungeons (the portals of MoveInDungeon).</summary>
    public AiNavDataManager NavData { get; } = new();

    /// <summary>
    /// sub_54B1D0 (GameAI_Initialize): the AI tick, the tactics groups, the hives of the game worlds,
    /// the AI navigation data of the dungeons (<see cref="AiNavDataManager.LoadNavData"/> of the
    /// map's navmesh folder; its result is not checked, as in the original), the 30 s schedule and
    /// the start of every hive. False when a hive fails to start.
    /// </summary>
    public bool Initialize()
    {
        Tick = Game.TickCount;
        BuildTacticsGroups();
        BuildWorldHives();
        NavData.LoadNavData(Path.Combine(Game.Map.DataRoot, "navmesh"));
        _lastUpdate = 0;
        _scheduleElapsed = 0f;
        return StartHives();
    }

    /// <summary>
    /// DB_Update_tactics (0x54B300, every 300 ms): the hives of every world but those of HatchObjType
    /// 2 run in every layer from 1 on; the 30 s schedule ticks with the elapsed time cut to 0 .. 0.2 s.
    /// </summary>
    public uint Update()
    {
        Tick = Game.TickCount;
        float fElapsed = (float)(unchecked(Tick - _lastUpdate) / 1000.0);
        if (fElapsed < 0f)
            fElapsed = 0f;
        else if (fElapsed >= 0.2f)
            fElapsed = 0.2f;

        foreach ((ushort wWorldID, SortedDictionary<uint, Hive> hives) in _worldHives)
        {
            GameWorld? world = Game.Worlds.FindWorld(wWorldID);
            if (world == null)
            {
                Diagnostics.AssertFail("CGameAI::Update: no world " + wWorldID);
                continue;
            }
            foreach (Hive hive in hives.Values)
            {
                if (hive.Ref.HatchObjType == 2)
                    continue;
                ushort wCount = (ushort)world.Layers.Count;
                for (ushort i = 1; i < wCount; ++i)
                {
                    if (world.Layers[i] is not { } layer)
                        continue;
                    if (hive.Index >= layer.HiveSlots.Count)
                    {
                        Diagnostics.AssertFail("CGameAI::Update: hive slot " + hive.Index);
                        continue;
                    }
                    hive.Update(layer.HiveSlots[hive.Index], wWorldID, layer.LayerID);
                }
            }
        }

        UpdateTactics();
        _scheduleElapsed += fElapsed;
        if (_scheduleElapsed >= SchedulePeriod)
        {
            _scheduleElapsed -= SchedulePeriod;
            OnSchedule();
        }
        _lastUpdate = Tick;
        return Tick;
    }

    /// <summary>
    /// sub_54B710: the hives of every game world (<see cref="CreateHives"/>), the slots of its layers
    /// (<see cref="CreateHiveSlots"/>).
    /// </summary>
    private void BuildWorldHives()
    {
        _worldHives.Clear();
        SortedDictionary<uint, Hive> first = [];
        foreach (GameWorld world in Game.Worlds.Worlds.Values)
        {
            first.Clear();
            SortedDictionary<uint, Hive> all = [];
            CreateHives(world.ID, first, all);
            CreateHiveSlots(world, first, all);
            if (!_worldHives.TryAdd(world.ID, all))
                Diagnostics.AssertFail("CGameAI::BuildWorldHives " + world.ID);
        }
    }

    /// <summary>
    /// sub_54B8D0: every hive of the world with HatchObjType 2 goes to both maps (its index in the
    /// first), then every one with HatchObjType 1 to the second (its index there); hives without
    /// nests are dropped.
    /// </summary>
    private void CreateHives(ushort wWorldID, SortedDictionary<uint, Hive> first, SortedDictionary<uint, Hive> all)
    {
        foreach (RefHive refHive in Game.RefData.Hives.Values)
        {
            if (refHive.GameWorldID != wWorldID || refHive.HatchObjType != 2)
                continue;
            Hive hive = new(this, refHive);
            hive.Init(wWorldID, first.Count);
            if (hive.NestMap.Count == 0)
                continue;
            first.TryAdd(refHive.HiveID, hive);
            all.TryAdd(refHive.HiveID, hive);
        }
        foreach (RefHive refHive in Game.RefData.Hives.Values)
        {
            if (refHive.GameWorldID != wWorldID || refHive.HatchObjType != 1)
                continue;
            Hive hive = new(this, refHive);
            hive.Init(wWorldID, all.Count);
            if (hive.NestMap.Count == 0)
                continue;
            all.TryAdd(refHive.HiveID, hive);
        }
    }

    /// <summary>
    /// sub_54BB60: the slots of layer 0 (the first map) and of the instance layers there are (all the
    /// hives). The original builds those of its pooled layers; a new layer gets its slots when it is
    /// made (<see cref="CreateInstanceHiveSlots"/>).
    /// </summary>
    private void CreateHiveSlots(GameWorld world, SortedDictionary<uint, Hive> first, SortedDictionary<uint, Hive> all)
    {
        if (world.GetLayer(0) is not { } layer0)
            return;
        BuildHiveSlots(layer0, first);
        for (int i = 1; i < world.Layers.Count; ++i)
        {
            if (world.Layers[i] is { } layer)
                BuildHiveSlots(layer, all);
        }
    }

    /// <summary>
    /// sub_54C8C0 (CGameWorldLayer::vf04): the slots of the hives of the world in a new layer. False
    /// when the AI has no hives of the world.
    /// </summary>
    public bool CreateInstanceHiveSlots(GameWorldLayer layer)
    {
        if (!_worldHives.TryGetValue(layer.WorldID, out SortedDictionary<uint, Hive>? hives))
            return false;
        BuildHiveSlots(layer, hives);
        return true;
    }

    /// <summary>
    /// sub_54BBF0 (GameWorldInstance_BuildHiveSlots): one slot per hive (a new list of the hive count),
    /// each with one nest slot per nest: Type 0, Respawn and MaxTotalCount of the row, a delay; the
    /// spawn nest of the hive (<see cref="Hive.GetSlotValue"/>).
    /// </summary>
    private void BuildHiveSlots(GameWorldLayer layer, SortedDictionary<uint, Hive> hives)
    {
        HiveSlot[] slots = new HiveSlot[hives.Count];
        foreach (Hive hive in hives.Values)
        {
            HiveSlot slot = new(Tick, hive.NestMap.Count);
            for (int i = 0; i < hive.Nests.Count; ++i)
            {
                Nest nest = hive.Nests[i];
                NestSlot nestSlot = slot.Nests[i];
                nestSlot.LastTime = 0;
                nestSlot.NoRespawnType = nest.Ref.Type == 0;
                nestSlot.Respawn = nest.Ref.Respawn;
                nestSlot.MaxTotalCount = nest.Ref.MaxTotalCount;
                nest.BindSlot(nestSlot);
            }
            slot.SpawnNest = hive.GetSlotValue();
            slots[hive.Index] = slot;
        }
        layer.SetHiveSlots(slots);
    }

    /// <summary>sub_54C000: Start of every hive (its NPCs spawn); false when one fails.</summary>
    private bool StartHives()
    {
        foreach ((ushort wWorldID, SortedDictionary<uint, Hive> hives) in _worldHives)
        {
            foreach (Hive hive in hives.Values)
            {
                if (!hive.Start(wWorldID))
                    return false;
            }
        }
        return true;
    }

    /// <summary>sub_54C450: the nest of the hive of the world, null without one.</summary>
    public Nest? FindNest(ushort wWorldID, uint dwHiveID, uint dwNestID) => FindHive(wWorldID, dwHiveID)?.FindNest(dwNestID);

    /// <summary>sub_54C4F0: the first hive of the world that knows the nest answers; null without one.</summary>
    public Nest? FindNestInWorld(ushort wWorldID, uint dwNestID)
    {
        if (!_worldHives.TryGetValue(wWorldID, out SortedDictionary<uint, Hive>? hives))
            return null;
        foreach (Hive hive in hives.Values)
        {
            if (hive.FindNest(dwNestID) is { } nest)
                return nest;
        }
        return null;
    }

    /// <summary>sub_54C5B0: the hive of the world, null without one.</summary>
    public Hive? FindHive(ushort wWorldID, uint dwHiveID) =>
        _worldHives.TryGetValue(wWorldID, out SortedDictionary<uint, Hive>? hives) ? hives.GetValueOrDefault(dwHiveID) : null;

    /// <summary>
    /// sub_54C6E0 (the 30 s schedule): every hive but those of HatchObjType 2 runs
    /// <see cref="Hive.OnSchedule"/> in every layer from 1 on (a world that does not exist asserts).
    /// </summary>
    public void OnSchedule()
    {
        foreach ((ushort wWorldID, SortedDictionary<uint, Hive> hives) in _worldHives)
        {
            GameWorld? world = Game.Worlds.FindWorld(wWorldID);
            if (world == null)
            {
                Diagnostics.AssertFail("CGameAI::OnSchedule: no world " + wWorldID);
                continue;
            }
            ushort wCount = (ushort)world.Layers.Count;
            for (ushort i = 1; i < wCount; ++i)
            {
                if (world.Layers[i] is not { } layer)
                    continue;
                foreach (Hive hive in hives.Values)
                {
                    if (hive.Ref.HatchObjType != 2)
                        hive.OnSchedule(wWorldID, layer.LayerID, layer.HiveSlots[hive.Index]);
                }
            }
        }
    }

    /// <summary>sub_54BDE0: the reference tactics with a Dw04 (or the ID 3000) go to the group of their Dw04.</summary>
    private void BuildTacticsGroups()
    {
        _tacticsGroups.Clear();
        foreach (RefTactics tactics in Game.RefData.Tactics.Values)
        {
            if (tactics.Dw04 == 0 && tactics.TacticsID != 3000)
                continue;
            if (!_tacticsGroups.TryGetValue(tactics.Dw04, out TacticsGroup? group))
            {
                group = new TacticsGroup();
                _tacticsGroups.Add(tactics.Dw04, group);
            }
            (tactics.Dw8C != 0 ? group.WithFlag : group.WithoutFlag).Add(tactics);
        }
    }

    /// <summary>sub_54C2A0: the tactics group of the key, null without one.</summary>
    public TacticsGroup? FindTacticsGroup(uint dwKey) => _tacticsGroups.GetValueOrDefault(dwKey);

    /// <summary>
    /// sub_54C0E0: the tactics of the group of the reference's ID, else of its OrgObjID, from the list
    /// <paramref name="bWithoutFlag"/> chooses (the other one when it is empty); without a reference the
    /// first row of group 0 without the flag. Null without one.
    /// </summary>
    /// <remarks>
    /// The spawn passes the kind's class (byKind &amp; 0x0F) as <paramref name="bWithoutFlag"/>: a
    /// champion or giant takes a row without the flag, a normal monster one with it. Without a
    /// reference the original reads element 0 of a list that may be empty; the port answers null.
    /// </remarks>
    public RefTactics? FindForRef(RefObjCommon? refObj, bool bWithoutFlag)
    {
        if (refObj == null)
        {
            TacticsGroup? zero = FindTacticsGroup(0);
            return zero is { WithoutFlag.Count: > 0 } ? zero.WithoutFlag[0] : null;
        }
        TacticsGroup? group = FindTacticsGroup(unchecked((uint)refObj.ID)) ?? FindTacticsGroup(unchecked((uint)refObj.OrgObjID));
        if (group == null)
            return null;
        return group.Pick(bWithoutFlag) ?? group.Pick(!bWithoutFlag);
    }
}
