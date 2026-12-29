using System.Globalization;
using System.Numerics;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Net;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Social.Parties;
using JmxVsro.GameServer.Util;
using JmxVsro.GameServer.World.Siege;
using JmxVsro.ServerCommon.Parties;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;
using JmxVsro.ServerCommon.Shard;

namespace JmxVsro.GameServer.World.Instances;

/// <summary>
/// CDataDrivenGameWorld (DataDrivenGameWorld.cpp): a world whose rules come from the parameters
/// of its world config group (LoadParams): the entry limits (party, job suit, levels, entries a
/// day, riding, cart, free battle, temple association, the world group cool time, stall and
/// trade), the special target of a refused entry, the unique spawn notice and level flags.
/// </summary>
/// <remarks>
/// Deviations: the layer objects (m_mapLayerObject) are kept, but only the box office's item
/// structure (CWicket kind 9) and SpawnWorldNPCs add to them, and neither is ported (the gate
/// structures and the world NPC spawns of the triggers); a layer close releases what is there.
/// The temple user lists are the manager's <see cref="TempleUsers"/> (CAssociationReputationMgr's
/// lists in the original).
/// </remarks>
public class DataDrivenGameWorld(RefGameWorld refWorld, GameWorldKind kind) : GameWorld(refWorld, kind)
{
    private readonly SortedDictionary<ushort, List<GameObject>> _layerObjects = [];

    /// <summary>+58 PARTYMONSTER_SPAWN.</summary>
    public bool PartyMonsterSpawn { get; private set; }
    /// <summary>+5C GAMEWORLD_ENTRY_UNTOUCHABLE_TIME (6.0).</summary>
    public float EntryUntouchable { get; private set; } = 6.0f;
    /// <summary>+60 MAX_SQUAD_MEMBER_COUNT (6).</summary>
    public uint MaxSquadMember { get; private set; } = 6;
    /// <summary>+64 ENTER_LIMIT_CONDITION_ENTRY ("UNLIMITED").</summary>
    public string EnterLimit { get; private set; } = "UNLIMITED";
    /// <summary>+80 ENTER_LIMIT_CONDITION_PARTY.</summary>
    public bool LimitParty { get; private set; }
    /// <summary>+84 ENTER_LIMIT_CONDITION_GAME_WORLD_ASSIGNED.</summary>
    public bool LimitWorldAssigned { get; private set; }
    /// <summary>+88 ENTER_LIMIT_CONDITION_JOB_CLOTHES_PUT_ON.</summary>
    public bool LimitJobSuitOn { get; private set; }
    /// <summary>+8C ENTER_LIMIT_CONDITION_JOB_CLOTHES_TAKE_OFF.</summary>
    public bool LimitJobSuitOff { get; private set; }
    /// <summary>+90 .. +93 the level limits (0 / 0xFF / 0 / 0xFF).</summary>
    public byte LevelMin { get; private set; }
    /// <summary>+91.</summary>
    public byte LevelMax { get; private set; } = 0xFF;
    /// <summary>+92.</summary>
    public byte MaxLevelMin { get; private set; }
    /// <summary>+93.</summary>
    public byte MaxLevelMax { get; private set; } = 0xFF;
    /// <summary>+94 ENTER_LIMIT_CONDITION_ENTRY_MAXIMUM_NUM (0: no limit).</summary>
    public uint EntryMax { get; private set; }
    /// <summary>+98 .. +AC the riding, cart and free battle limits.</summary>
    public bool LimitRiding { get; private set; }
    /// <summary>+9C.</summary>
    public bool LimitNotRiding { get; private set; }
    /// <summary>+A0.</summary>
    public bool LimitCart { get; private set; }
    /// <summary>+A4.</summary>
    public bool LimitNoCart { get; private set; }
    /// <summary>+A8.</summary>
    public bool LimitFreeBattleOn { get; private set; }
    /// <summary>+AC.</summary>
    public bool LimitFreeBattleOff { get; private set; }
    /// <summary>+B0 ENTER_LIMIT_CONDITION_TEMPLE_ASSOCIATION and its minimum and rates (+B4 .. +BC).</summary>
    public bool LimitTemple { get; private set; }
    /// <summary>+B4.</summary>
    public uint TempleMinimum { get; private set; }
    /// <summary>+B8.</summary>
    public int TempleRateMerchantHunter { get; private set; }
    /// <summary>+BC.</summary>
    public int TempleRateThief { get; private set; }
    /// <summary>+C0 ENTERWORLD_LIMIT_CONDITION_FLEAMARKET.</summary>
    public bool LimitStall { get; private set; }
    /// <summary>+C4 ENTERWORLD_LIMIT_CONDITION_TRADE.</summary>
    public bool LimitTrade { get; private set; }
    /// <summary>+C8 CAN_WEARING_CONDITION_TRIJOB_EQUIP.</summary>
    public bool WearTrijobEquip { get; private set; }
    /// <summary>+CC CAN_WEARING_CONDITION_FREEBATTLE_EQUIP.</summary>
    public bool WearFreeBattleEquip { get; private set; }
    /// <summary>+D0 the world is INS_SIEGE_DUNGEON.</summary>
    public bool SiegeDungeon { get; private set; }
    /// <summary>+D4 the world group (its ID), 0 without one.</summary>
    public uint CoolTimeGroupID { get; private set; }
    /// <summary>+D8 the group has ENTER_WORLD_GROUP_COOL_TIME.</summary>
    public bool HasCoolTime { get; private set; }
    /// <summary>+DC 60 * the minutes of the group.</summary>
    public uint CoolTimeSeconds { get; private set; }
    /// <summary>+E0 USER_COUNTING_ON_TEMPLE_ASSOCIATION.</summary>
    public bool UserCountingTemple { get; private set; }
    /// <summary>+E4 FAILED_ENTER_WORLD_TO_SPECIAL_TARGET_SWITCH.</summary>
    public bool SpecialTarget { get; private set; }
    /// <summary>+E8 / +EA the thief's target.</summary>
    public ushort ThiefWorldID { get; private set; }
    /// <summary>+EA.</summary>
    public ushort ThiefRegionID { get; private set; }
    /// <summary>+EC.</summary>
    public Vector3 ThiefPosition { get; private set; }
    /// <summary>+F8 / +FA the merchant's and hunter's target.</summary>
    public ushort HunterWorldID { get; private set; }
    /// <summary>+FA.</summary>
    public ushort HunterRegionID { get; private set; }
    /// <summary>+FC.</summary>
    public Vector3 HunterPosition { get; private set; }
    /// <summary>+108 CONTROL_NOTIFY_SPAWN_UNIQUE_MONSTER_MSG.</summary>
    public bool NotifyUniqueSpawn { get; private set; }
    /// <summary>+10C DO_NOT_SPAWN_MONSTER_OVER_MAX_SERVICE_LEVEL.</summary>
    public bool NoSpawnOverMaxLevel { get; private set; }

    /// <summary>CDataDrivenGameWorld::vf52.</summary>
    public override bool IsUniqueSpawnMsgControlled => NotifyUniqueSpawn;
    /// <summary>CDataDrivenGameWorld::vf53.</summary>
    public override bool IsNoSpawnOverMaxLevel => NoSpawnOverMaxLevel;
    /// <summary>CDataDrivenGameWorld::vf28.</summary>
    public override float EntryUntouchableTime => EntryUntouchable;
    /// <summary>CDataDrivenGameWorld::vf29.</summary>
    public override uint SquadMax => MaxSquadMember;
    /// <summary>CDataDrivenGameWorld::vf48: not with ENTER_LIMIT_CONDITION_RIDE_COS_NOT_RIDING.</summary>
    public override bool IsCosRidingAllowed => !LimitNotRiding;
    /// <summary>CDataDrivenGameWorld::IsUserCountingOnTemple (0x60AAF0).</summary>
    public override bool IsUserCountingOnTemple => UserCountingTemple;
    /// <summary>CDataDrivenGameWorld::vf19.</summary>
    public override bool IsSiegeDungeon => SiegeDungeon;

    /// <summary>
    /// CDataDrivenGameWorld::vf55 (LoadParams): the parameters of the world config group, in the
    /// original's order. An "ON" compares case-sensitively (CompareStringA 0x400, 0); anything
    /// else leaves the flag. Type 0 makes the world private, type 1 public.
    /// </summary>
    public void LoadParams(ReferenceData refData)
    {
        RefGameWorld r = Ref;
        string group = r.ConfigGroupCodeName128;
        if (r.Type == 0)
            IsPublicInstance = false;
        else if (r.Type == 1)
            IsPublicInstance = true;
        bool On(string name) => refData.GetGameWorldParamString(name, group) is { } v && v == "ON";
        int? Int(string name) => refData.GetGameWorldParamInt(name, group);
        float? Float(string name) => refData.FindGameWorldParam(group, name, "FLOAT32") is { } v ? Atof(v) : null;

        if (On("PARTYMONSTER_SPAWN"))
            PartyMonsterSpawn = true;
        if (Float("GAMEWORLD_ENTRY_UNTOUCHABLE_TIME") is { } fTime)
            EntryUntouchable = fTime;
        if (Int("MAX_SQUAD_MEMBER_COUNT") is { } nSquad)
            MaxSquadMember = unchecked((uint)nSquad);
        if (refData.GetGameWorldParamString("ENTER_LIMIT_CONDITION_ENTRY", group) is { } limit)
            EnterLimit = limit;
        if (On("ENTER_LIMIT_CONDITION_PARTY"))
            LimitParty = true;
        if (On("ENTER_LIMIT_CONDITION_GAME_WORLD_ASSIGNED"))
            LimitWorldAssigned = true;
        if (On("ENTER_LIMIT_CONDITION_JOB_CLOTHES_PUT_ON"))
            LimitJobSuitOn = true;
        if (On("ENTER_LIMIT_CONDITION_JOB_CLOTHES_TAKE_OFF"))
            LimitJobSuitOff = true;
        if (Int("ENTER_LIMIT_CONDITION_LEVEL_MINIMUM_NUM") is { } n1)
            LevelMin = unchecked((byte)n1);
        if (Int("ENTER_LIMIT_CONDITION_LEVEL_MAXIMUM_NUM") is { } n2)
            LevelMax = unchecked((byte)n2);
        if (Int("ENTER_LIMIT_CONDITION_MAX_LEVEL_MINIMUM_NUM") is { } n3)
            MaxLevelMin = unchecked((byte)n3);
        if (Int("ENTER_LIMIT_CONDITION_MAX_LEVEL_MAXIMUM_NUM") is { } n4)
            MaxLevelMax = unchecked((byte)n4);
        if (Int("ENTER_LIMIT_CONDITION_ENTRY_MAXIMUM_NUM") is { } nEntry)
            EntryMax = unchecked((uint)nEntry);
        if (On("ENTER_LIMIT_CONDITION_RIDE_COS_RIDING"))
            LimitRiding = true;
        if (On("ENTER_LIMIT_CONDITION_RIDE_COS_NOT_RIDING"))
            LimitNotRiding = true;
        if (On("ENTER_LIMIT_CONDITION_TRADE_COS_RIDING"))
            LimitCart = true;
        if (On("ENTER_LIMIT_CONDITION_TRADE_COS_NOT_RIDING"))
            LimitNoCart = true;
        if (On("ENTER_LIMIT_CONDITION_FRPVP_VOUCHER_PUT_ON"))
            LimitFreeBattleOn = true;
        if (On("ENTER_LIMIT_CONDITION_FRPVP_VOUCHER_TAKE_OFF"))
            LimitFreeBattleOff = true;
        if (refData.GetGameWorldParamString("ENTER_LIMIT_CONDITION_TEMPLE_ASSOCIATION", group) is { } temple)
        {
            if (temple == "ON")
                LimitTemple = true;
            if (LimitTemple)
            {
                if (Int("ENTER_LIMIT_CONDITION_TEMPLE_ASSOCIATION_MINIMUM_NUM") is { } nMin)
                    TempleMinimum = unchecked((uint)nMin);
                if (Int("ENTER_LIMIT_CONDITION_TEMPLE_ASSOCIATION_RATE_MERCHANT_HUNTER") is { } nRateMH)
                    TempleRateMerchantHunter = nRateMH;
                if (Int("ENTER_LIMIT_CONDITION_TEMPLE_ASSOCIATION_RATE_THIEF") is { } nRateThief)
                    TempleRateThief = nRateThief;
            }
        }
        if (On("USER_COUNTING_ON_TEMPLE_ASSOCIATION"))
            UserCountingTemple = true;
        if (On("FAILED_ENTER_WORLD_TO_SPECIAL_TARGET_SWITCH"))
        {
            SpecialTarget = true;
            ReadSpecialTarget("THIEF", out ushort wThiefWorld, out ushort wThiefRegion, out Vector3 thiefPos);
            ThiefWorldID = wThiefWorld;
            ThiefRegionID = wThiefRegion;
            ThiefPosition = thiefPos;
            ReadSpecialTarget("MERCHANT_HUNTER", out ushort wHunterWorld, out ushort wHunterRegion, out Vector3 hunterPos);
            HunterWorldID = wHunterWorld;
            HunterRegionID = wHunterRegion;
            HunterPosition = hunterPos;
        }
        if (On("CONTROL_NOTIFY_SPAWN_UNIQUE_MONSTER_MSG"))
            NotifyUniqueSpawn = true;
        if (On("DO_NOT_SPAWN_MONSTER_OVER_MAX_SERVICE_LEVEL"))
            NoSpawnOverMaxLevel = true;
        // CReferenceData::FindWorld (+8: the group of _RefGameWorldBindGameWorldGroup), the group,
        // its ENTER_WORLD_GROUP_COOL_TIME (CReferenceData::GetGroupCoolTime: INT32, _atoi64).
        if (refData.GameWorldBindGameWorldGroup.TryGetValue(r.ID, out RefTriggerBind? bind) && bind.ID2 != 0
            && refData.GameWorldGroups.TryGetValue(bind.ID2, out RefGameWorldGroup? worldGroup))
        {
            CoolTimeGroupID = unchecked((uint)worldGroup.ID);
            foreach (RefKeyValueStrings config in refData.GameWorldGroupConfigs[worldGroup.ConfigGroupCodeName128])
            {
                if (config.ValueCodeName128 == "ENTER_WORLD_GROUP_COOL_TIME" && config.Type == "INT32")
                {
                    HasCoolTime = true;
                    CoolTimeSeconds = unchecked((uint)(60 * (int)Atoi64(config.Value)));
                    break;
                }
            }
        }
        if (On("ENTERWORLD_LIMIT_CONDITION_FLEAMARKET"))
            LimitStall = true;
        if (On("ENTERWORLD_LIMIT_CONDITION_TRADE"))
            LimitTrade = true;
        if (On("CAN_WEARING_CONDITION_TRIJOB_EQUIP"))
            WearTrijobEquip = true;
        if (On("CAN_WEARING_CONDITION_FREEBATTLE_EQUIP"))
            WearFreeBattleEquip = true;
        if (r.WorldCodeName128 == "INS_SIEGE_DUNGEON")
            SiegeDungeon = true;

        // ReadSpecialTarget (FAILED_ENTER_WORLD_TO_SPECIAL_TARGET_*_<suffix>): a world by code name,
        // the region (INT32) and the position (FLOAT32); a missing value stays 0.
        void ReadSpecialTarget(string suffix, out ushort wWorld, out ushort wRegion, out Vector3 pos)
        {
            wWorld = 0;
            wRegion = 0;
            pos = default;
            if (refData.GetGameWorldParamString("FAILED_ENTER_WORLD_TO_SPECIAL_TARGET_GAMEWORLD_" + suffix, group) is { } name
                && refData.FindGameWorldByCodeName(name) is { } target)
            {
                wWorld = unchecked((ushort)target.ID);
            }
            if (Int("FAILED_ENTER_WORLD_TO_SPECIAL_TARGET_REGION_" + suffix) is { } nRegion)
                wRegion = unchecked((ushort)nRegion);
            if (Float("FAILED_ENTER_WORLD_TO_SPECIAL_TARGET_POSX_" + suffix) is { } x)
                pos.X = x;
            if (Float("FAILED_ENTER_WORLD_TO_SPECIAL_TARGET_POSY_" + suffix) is { } y)
                pos.Y = y;
            if (Float("FAILED_ENTER_WORLD_TO_SPECIAL_TARGET_POSZ_" + suffix) is { } z)
                pos.Z = z;
        }
    }

    /// <summary>
    /// CDataDrivenGameWorld::vf14 (0x60A070): the base entry; then for a player the temple users
    /// (USER_COUNTING_ON_TEMPLE_ASSOCIATION) and the group cool time: a player with the entry of
    /// the group must have it for this layer's instance (31); else the entry is registered (timed
    /// job 12, the group, its seconds, the layer's instance); 2 (asserted) when that fails.
    /// </summary>
    public override byte OnObjectEnter(ushort wLayerID, GameObject obj)
    {
        byte byResult = base.OnObjectEnter(wLayerID, obj);
        if (byResult != 1)
            return byResult;
        if (ID >= 0xFFFF)
            Diagnostics.AssertFail("CDataDrivenGameWorld::OnObjectEnter: world 0xFFFF");
        if (obj is not PlayerCharacter pc)
            return 1;
        if (UserCountingTemple)
            Manager?.TempleUsers.Add(pc);
        if (CoolTimeGroupID == 0 || !HasCoolTime)
            return 1;
        int nGroup = unchecked((int)CoolTimeGroupID);
        if (pc.TimedJobMgr.HasJobWithID(Objects.TimedJobs.TimedJobCategory.EnterWorldGroup, nGroup))
        {
            if (pc.TimedJobMgr.FindJobWithID(Objects.TimedJobs.TimedJobCategory.EnterWorldGroup, nGroup) is not { } entry)
                return 31;
            if (GetLayer(wLayerID) is not { } enteredLayer)
            {
                Diagnostics.AssertFail("CDataDrivenGameWorld::OnObjectEnter: no layer");
                return 2;
            }
            return unchecked((uint)entry.Data1) != enteredLayer.InstanceID ? (byte)31 : (byte)1;
        }
        if (GetLayer(wLayerID) is not { } layer || Manager?.Game is not { } game
            || !pc.TimedJobMgr.AddJob(game, Objects.TimedJobs.TimedJobCategory.EnterWorldGroup, nGroup, unchecked((int)CoolTimeSeconds),
                                      unchecked((int)layer.InstanceID), 0, 0, 0, 0, 0, 0))
        {
            Diagnostics.AssertFail("CDataDrivenGameWorld::OnObjectEnter: RegisterTimedJob");
            return 2;
        }
        return 1;
    }

    /// <summary>
    /// CDataDrivenGameWorld::vf15: the base leave; then the temple users, and a siege dungeon's
    /// fortress notice (the fortress of the layer's parameter +08,
    /// <see cref="SiegeFortress.SendKind25ToShardManager"/>; 2, asserted, without the fortress).
    /// </summary>
    public override byte OnPlayerLeave(PlayerObject player, ushort wLayerID)
    {
        byte byResult = base.OnPlayerLeave(player, wLayerID);
        if (byResult != 1)
            return byResult;
        if (player is PlayerCharacter pc)
        {
            if (UserCountingTemple)
                Manager?.TempleUsers.Remove(pc);
            if (SiegeDungeon && GetLayer(wLayerID) is { } layer && Manager?.Game is { } game)
            {
                uint dwFortressID = layer.Param.Dw8;
                if (game.Siege.FindFortress(dwFortressID) is not { } fortress)
                {
                    Diagnostics.AssertFail("CDataDrivenGameWorld::OnPlayerLeave: fortress " + dwFortressID);
                    return 2;
                }
                fortress.SendKind25ToShardManager(game);
            }
        }
        return 1;
    }

    /// <summary>
    /// CDataDrivenGameWorld::vf16 (0x609850): the base update; with ENTER_LIMIT_CONDITION_PARTY every
    /// layer sends its players without a party out (<see cref="RemovePlayersWithoutParty"/>).
    /// </summary>
    public override void Update(Game game)
    {
        base.Update(game);
        if (!LimitParty)
            return;
        foreach (GameWorldLayer? layer in Layers.ToArray())
        {
            if (layer != null)
                RemovePlayersWithoutParty(game, layer);
        }
    }

    /// <summary>
    /// CGameWorldLayer::RemovePCsWithoutParty (sub_5F3100): every player of the layer without a
    /// party clears the dungeon key of the record entered last (<see cref="PlayerCharacter.ClearLastInstanceKey"/>)
    /// and leaves the world (CGameWorldMgr::LeaveWorld).
    /// </summary>
    private static void RemovePlayersWithoutParty(Game game, GameWorldLayer layer)
    {
        foreach (PlayerObject player in layer.Users.Values.ToArray())
        {
            if (player is not PlayerCharacter pc || pc.Party != null)
                continue;
            pc.ClearLastInstanceKey(game);
            game.Worlds.LeaveWorld(pc);
        }
    }

    /// <summary>CDataDrivenGameWorld::vf17: the layer's objects go (ReleaseLayerObjects), then the base close.</summary>
    public override byte CloseLayer(Game game, ushort wLayerID)
    {
        ReleaseLayerObjects(wLayerID);
        return base.CloseLayer(game, wLayerID);
    }

    /// <summary>
    /// CDataDrivenGameWorld::vf20 (CheckEnter): the base check; then the entry limits in the
    /// original's order: "LIMIT" 16, party 19, job suit on 23 / off 22, levels 20, riding 27 / 26,
    /// cart 25 / 24, free battle 29 / 28, temple association 21, the group cool time 31, stall 32,
    /// trade 33.
    /// </summary>
    public override byte CheckEnter(PlayerObject player, ushort wLayerID)
    {
        byte byResult = base.CheckEnter(player, wLayerID);
        if (byResult != 1)
            return byResult;
        if (ID == 0xFFFF)
            Diagnostics.AssertFail("CDataDrivenGameWorld::CheckEnter: world 0xFFFF");
        if (player is not PlayerCharacter pc)
            return 1;
        if (EnterLimit == "LIMIT")
            return 16;
        if (LimitParty && (pc.Party == null || pc.Party.Members.Count < 2))
            return 19;
        if (LimitJobSuitOn && pc.Inventory[8] is not { IsJobSuit: true })
            return 23;
        if (LimitJobSuitOff && pc.Inventory[8] is { IsJobSuit: true })
            return 22;
        byte byMaxLevel = pc.GetMaxLevel();
        if (pc.Level < LevelMin || pc.Level > LevelMax || byMaxLevel < MaxLevelMin || byMaxLevel > MaxLevelMax)
            return 20;
        if (LimitRiding && pc.CosMgr.Ride == null)
            return 27;
        if (LimitNotRiding && pc.CosMgr.Ride != null)
            return 26;
        if (LimitCart && pc.CosMgr.Cart == null)
            return 25;
        if (LimitNoCart && pc.CosMgr.Cart != null)
            return 24;
        if (LimitFreeBattleOn && !pc.IsInFreeBattleTeam)
            return 29;
        if (LimitFreeBattleOff && pc.IsInFreeBattleTeam)
            return 28;
        if (LimitTemple)
        {
            if (Manager?.FindWorld(pc.WorldID) is not { } current)
                return 2;
            if (!current.IsUserCountingOnTemple || current.ID == ID)
            {
                TempleUsers users = Manager.TempleUsers;
                int nMerchantHunter = users.MerchantCount + users.HunterCount;
                int nThief = users.ThiefCount;
                uint dwTotal = unchecked((uint)(nMerchantHunter + nThief));
                if (TempleMinimum <= dwTotal && dwTotal != 0)
                {
                    // Without a suit in slot 8 the rate checks are skipped (the original calls
                    // through NULL). A total of 0 (a minimum of 0) divides by zero in the original.
                    InventoryItem? suit = pc.Inventory[8];
                    ushort wRateMH = unchecked((ushort)(unchecked((uint)(100 * nMerchantHunter)) / dwTotal));
                    ushort wRateThief = unchecked((ushort)(unchecked((uint)(100 * nThief)) / dwTotal));
                    if (suit != null && (RefTypeID.Is(suit.TypeID, 0, 3, 1, 7, 3) || suit.IsTraderSuit) && wRateMH >= TempleRateMerchantHunter)
                        return 21;
                    if (suit != null && suit.IsJobSuitType2 && wRateThief >= TempleRateThief)
                        return 21;
                }
            }
        }
        if (CoolTimeGroupID != 0 && HasCoolTime
            && pc.TimedJobMgr.HasJobWithID(Objects.TimedJobs.TimedJobCategory.EnterWorldGroup, unchecked((int)CoolTimeGroupID)))
        {
            if (pc.TimedJobMgr.FindJobWithID(Objects.TimedJobs.TimedJobCategory.EnterWorldGroup, unchecked((int)CoolTimeGroupID)) is not { } entry)
                return 31;
            if (GetLayer(wLayerID) is not { } layer)
            {
                Diagnostics.AssertFail("CDataDrivenGameWorld::CheckEnter: no layer");
                return 2;
            }
            if (unchecked((uint)entry.Data1) != layer.InstanceID)
                return 31;
        }
        byte byState = pc.StallState;
        if (LimitStall && byState is 7 or 4)
            return 32;
        if (LimitTrade && byState is 6 or 2)
            return 33;
        return 1;
    }

    /// <summary>CDataDrivenGameWorld::vf21: <see cref="CheckEnter"/> (layer 0) is 1, else 0x18F5.</summary>
    public override bool CanEnter(Game game, PlayerCharacter pc, out ushort wError)
    {
        wError = 0;
        if (CheckEnter(pc, 0) == 1)
            return true;
        wError = 0x18F5;
        return false;
    }

    /// <summary>
    /// CDataDrivenGameWorld::vf27 (GetEntryKind): 3 without a record entered last or when its layer
    /// is gone or not the last entered instance; 1 with its layer when it is this world; else 3,
    /// or 30 with ENTER_LIMIT_CONDITION_GAME_WORLD_ASSIGNED. 2 (asserted) for an unknown world.
    /// </summary>
    public override byte GetEntryKind(Game game, PlayerCharacter pc, ref ushort wLayerID)
    {
        if (pc.FindLastEnteredInstanceData() is not { } data)
            return 3;
        if (game.Worlds.FindWorld(unchecked((ushort)data.WorldID)) is not { } world)
        {
            Diagnostics.AssertFail("CDataDrivenGameWorld::GetEntryKind: world");
            return 2;
        }
        if (world.GetLayer(unchecked((ushort)data.LayerID)) is not { } layer || !layer.IsLastEnteredInstance(pc))
            return 3;
        if (ID == unchecked((ushort)data.WorldID))
        {
            wLayerID = unchecked((ushort)data.LayerID);
            return 1;
        }
        return LimitWorldAssigned ? (byte)30 : (byte)3;
    }

    /// <summary>
    /// CDataDrivenGameWorld::vf47 (CheckWorldLayer): the world and the layer exist (logs "not
    /// exists GameWorld = %d !!" and "Invalid GameWorldLayer!!! GameWorldName = %s , Layer Number =
    /// %d !!", asserted, 0).
    /// </summary>
    public override byte CheckWorldLayer(Game game, ushort wWorldID, ushort wLayerID)
    {
        if (game.Worlds.FindWorld(wWorldID) is not { } world)
        {
            Diagnostics.Log(LogFlags.Fatal, $"not exists GameWorld = {wWorldID} !!");
            Diagnostics.AssertFail("CDataDrivenGameWorld::CheckWorldLayer: world");
            return 0;
        }
        if (world.GetLayer(wLayerID) != null)
            return 1;
        Diagnostics.Log(LogFlags.Fatal, $"Invalid GameWorldLayer!!! GameWorldName = {world.Ref.ConfigGroupCodeName128} , Layer Number = {wLayerID} !!");
        Diagnostics.AssertFail("CDataDrivenGameWorld::CheckWorldLayer: layer");
        return 0;
    }

    /// <summary>
    /// CDataDrivenGameWorld::vf50 (GetEntryPoint): with FAILED_ENTER_WORLD_TO_SPECIAL_TARGET_SWITCH,
    /// the thief's target for job types 0 / 2, the merchant's and hunter's for 1 / 3.
    /// </summary>
    public bool TryGetSpecialTarget(PlayerCharacter pc, out ushort wWorldID, out ushort wRegionID, out Vector3 pos)
    {
        wWorldID = 0;
        wRegionID = 0;
        pos = default;
        if (!SpecialTarget)
            return false;
        switch (pc.TrijobJobType)
        {
            case 0:
            case 2:
                (wWorldID, wRegionID, pos) = (ThiefWorldID, ThiefRegionID, ThiefPosition);
                return true;
            case 1:
            case 3:
                (wWorldID, wRegionID, pos) = (HunterWorldID, HunterRegionID, HunterPosition);
                return true;
            default:
                return false;
        }
    }

    /// <summary>CDataDrivenGameWorld::vf50 through the base slot (the login's place of a refused player).</summary>
    public override bool TryGetEntryPoint(PlayerObject player, out ushort wWorldID, out NavMesh.NavPlace place)
    {
        place = default;
        wWorldID = 0;
        if (player is not PlayerCharacter pc || !TryGetSpecialTarget(pc, out wWorldID, out ushort wRegionID, out Vector3 pos))
            return false;
        place = new NavMesh.NavPlace(new NavMesh.RegionId(wRegionID), pos);
        return true;
    }

    /// <summary>
    /// CDataDrivenGameWorld::vf54 (CreateRelayEntry): layer 1; with the party limit the master
    /// gets layer 0 and a member the layer of the master (18 when the master is in another world,
    /// 2 without the party or the master; a member not in his party asserts, 2).
    /// </summary>
    public override ushort CreateRelayEntry(Game game, PlayerCharacter pc, ref ushort wLayerID)
    {
        wLayerID = 1;
        if (!LimitParty)
            return 1;
        if (pc.Party is not { } party)
            return 2;
        if (pc.JID == party.MasterJID)
        {
            wLayerID = 0;
            return 1;
        }
        if (party.GetMemberByJID(pc.JID) == null)
        {
            Diagnostics.AssertFail("CDataDrivenGameWorld::CreateRelayEntry: member");
            return 2;
        }
        if (party.GetMemberByJID(party.MasterJID) is not { } master)
            return 2;
        // The member info's +0x54 holds the master's world (low WORD) and layer (high WORD).
        uint dwWorldLayer = master.Info.Angle;
        if (game.Worlds.FindWorld(unchecked((ushort)dwWorldLayer)) is not { } world || world.ID != ID)
            return 18;
        wLayerID = (ushort)(dwWorldLayer >> 16);
        return 1;
    }

    /// <summary>
    /// CDataDrivenGameWorld::vf26 (0x60A650, CreateEntry): with ENTER_LIMIT_CONDITION_ENTRY_MAXIMUM_NUM
    /// the record of the world counts the entries of the day (a new day by year / month / day of
    /// LastEnterTime resets EnterCount), 17 at the maximum; with the party limit the party entry
    /// (<see cref="CreatePartyEntry"/>); else layer 0 becomes 1, 1.
    /// </summary>
    public override ushort CreateEntry(Game game, PlayerCharacter pc, ref ushort wLayerID)
    {
        if (EntryMax != 0 && pc.FindInstanceData(ID) is { } data)
        {
            DateTime now = game.LocalNow();
            JmxVsro.BSLib.DB.DBTimestamp last = data.LastEnterTime;
            if (last.Day != now.Day || last.Year != now.Year || last.Month != now.Month)
            {
                if (data.EnterCount != 0)
                    data.EnterCount = 0;
            }
            if (unchecked((uint)data.EnterCount) >= EntryMax)
                return 17;
        }
        if (LimitParty)
            return CreatePartyEntry(game, pc, ref wLayerID);
        if (wLayerID == 0)
            wLayerID = 1;
        return 1;
    }

    /// <summary>
    /// sub_60A7F0 (CreatePartyEntry): the master opens a new layer (CGameWorldMgr::CreateInstanceWorld
    /// with {JID, 2, 0, 1, 0, WorldDurationTime, WorldEmptyRemainTime, 0}): on 1 his record's entry
    /// count goes up, 0xB05A {1} to him and 0x300C {0x0C1B, world} to the local members but him;
    /// 15. A member follows the master's world / layer (18 in another world): the wicket of it takes
    /// him (entry count up, back down when it refuses); 1 with the layer. 2 without the party, the
    /// member (asserted), the master or the wicket.
    /// </summary>
    private ushort CreatePartyEntry(Game game, PlayerCharacter pc, ref ushort wLayerID)
    {
        if (pc.Party is not { } party)
            return 2;
        CharInstanceGameWorldData? data;
        if (pc.JID != party.MasterJID)
        {
            if (party.GetMemberByJID(pc.JID) == null)
            {
                Diagnostics.AssertFail("CDataDrivenGameWorld::CreatePartyEntry: member");
                return 2;
            }
            if (party.GetMemberByJID(party.MasterJID) is not { } master)
                return 2;
            uint dwWorldLayer = master.Info.Angle;
            if (game.Worlds.FindWorld(unchecked((ushort)dwWorldLayer)) is not { } masterWorld || masterWorld.ID != ID)
                return 18;
            data = pc.FindInstanceData(ID);
            if (game.Worlds.BoxOffice.FindWicket(dwWorldLayer, false) is not { } wicket)
                return 2;
            if (data != null)
                data.EnterCount += 1;
            if (wicket.EnterInstance(game, pc, false))
            {
                wLayerID = (ushort)(dwWorldLayer >> 16);
                return 1;
            }
            if (data != null)
                data.EnterCount -= 1;
            return 2;
        }

        GameWorldCreateParam param = new()
        {
            Dw0 = pc.JID,
            B4 = 2,
            Dw8 = 0,
            B12 = 1,
            B13 = 0,
            Duration = unchecked((uint)Ref.WorldDurationTime),
            EmptyRemainTime = unchecked((uint)Ref.WorldEmptyRemainTime),
            B24 = 0,
        };
        if (ID == 0xFFFF)
            Diagnostics.AssertFail("CDataDrivenGameWorld::CreatePartyEntry: world 0xFFFF");
        ushort wResult = game.Worlds.CreateInstanceWorld(game, pc, KeyOf(1), param);
        if (wResult != 1)
            return wResult;
        data = pc.FindInstanceData(ID);
        if (data != null)
            data.EnterCount += 1;
        if (pc.AllocClientMsg(0xB05A) is { } ack)
        {
            ack.WriteByte(1);
            pc.SendClientMsg(ack);
        }
        Msg notice = new(0x300C);
        notice.WriteUInt16(0x0C1B).WriteUInt16(ID);
        party.BroadcastToLocalMembers(notice, pc.JID);
        return 15;
    }

    /// <summary>
    /// CDataDrivenGameWorld::vf56 (CanWearItem): a job suit by CAN_WEARING_CONDITION_TRIJOB_EQUIP,
    /// a free battle item (TypeID 3-1-7-5) by CAN_WEARING_CONDITION_FREEBATTLE_EQUIP, anything else 1.
    /// </summary>
    public override bool CanWearItem(InventoryItem item)
    {
        if (item.IsJobSuit)
            return WearTrijobEquip;
        if (RefTypeID.Is(item.TypeID, 0, 3, 1, 7, 5))
            return WearFreeBattleEquip;
        return true;
    }

    /// <summary>
    /// CDataDrivenGameWorld::vf57 (SpawnWorldNPCs, 0x609970): the _RefGameWorldNPC rows of the
    /// instance world's code name (the reference map +0xAA4; without them "Not Exits
    /// RefGameWorldNPC Data !!! InstanceWorldCodeName = %s!!" is logged and asserted, 0): each row's
    /// monster (its name; skipped without the reference, a character or its tactics) is spawned in
    /// the world / layer at the row's region and position (aw1C as shorts): no owner, angle and
    /// radius 0, the kind the low nibble of its rarity, the unique notice on. 1.
    /// </summary>
    /// <remarks>No caller in the original's code besides the virtual slot (none in the port).</remarks>
    public int SpawnWorldNPCs(Game game, uint dwWorldLayer, string codeName)
    {
        if (game.RefData.GameWorldNpcs.GetValueOrDefault(codeName) is not { } entries)
        {
            Diagnostics.Log(0x2000000, $"Not Exits RefGameWorldNPC Data !!! InstanceWorldCodeName = {codeName}!!");
            Diagnostics.AssertFail("CDataDrivenGameWorld::SpawnWorldNPCs: " + codeName);
            return 0;
        }
        foreach (RefGameWorldNpc entry in entries)
        {
            if (game.RefData.FindRefObjByCodeName(entry.Name) is not RefObjChar refChar)
                continue;
            if (game.AI.FindForRef(refChar, refChar.Rarity != 0) is not { } tactics)
                continue;
            JmxVsro.NavMesh.NavPlace place = default;
            place.Region = new JmxVsro.NavMesh.RegionId(entry.Words[0]);
            place.Position = new Vector3(unchecked((short)entry.Words[1]), unchecked((short)entry.Words[2]), unchecked((short)entry.Words[3]));
            game.SpawnMonster(place, unchecked((ushort)dwWorldLayer), (ushort)(dwWorldLayer >> 16), refChar, null, tactics, 0f, 0f,
                              (byte)(refChar.Rarity & 0x0F), out _, true);
        }
        return 1;
    }

    /// <summary>sub_60A260 (AddLayerObject): the object joins the objects of the layer.</summary>
    public void AddLayerObject(ushort wLayerID, GameObject obj)
    {
        if (!_layerObjects.TryGetValue(wLayerID, out List<GameObject>? list))
            _layerObjects.Add(wLayerID, list = []);
        list.Add(obj);
    }

    /// <summary>sub_60A370 (ReleaseLayerObjects): the objects of the layer go (SetLifeState 3).</summary>
    public void ReleaseLayerObjects(ushort wLayerID)
    {
        if (!_layerObjects.Remove(wLayerID, out List<GameObject>? list))
            return;
        foreach (GameObject obj in list)
            (obj as CharacterObject)?.SetLifeState(3);
    }

    // atof: the longest number at the start (0 without one).
    private static float Atof(string value)
    {
        string s = value.TrimStart();
        int n = 0;
        if (n < s.Length && (s[n] == '+' || s[n] == '-'))
            ++n;
        while (n < s.Length && char.IsAsciiDigit(s[n]))
            ++n;
        if (n < s.Length && s[n] == '.')
        {
            ++n;
            while (n < s.Length && char.IsAsciiDigit(s[n]))
                ++n;
        }
        return double.TryParse(s.AsSpan(0, n), NumberStyles.Float, CultureInfo.InvariantCulture, out double d) ? (float)d : 0.0f;
    }

    // _atoi64: the longest integer at the start (0 without one).
    private static long Atoi64(string value)
    {
        string s = value.TrimStart();
        int n = 0;
        if (n < s.Length && (s[n] == '+' || s[n] == '-'))
            ++n;
        while (n < s.Length && char.IsAsciiDigit(s[n]))
            ++n;
        return long.TryParse(s.AsSpan(0, n), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long l) ? l : 0;
    }
}

/// <summary>
/// CGameWorld_Normalize_A (GameWorld_Normalize_A.cpp): a data driven world of the normalize type
/// A; its slots only forward to <see cref="DataDrivenGameWorld"/>.
/// </summary>
public sealed class NormalizeAGameWorld(RefGameWorld refWorld) : DataDrivenGameWorld(refWorld, GameWorldKind.NormalizeA);
