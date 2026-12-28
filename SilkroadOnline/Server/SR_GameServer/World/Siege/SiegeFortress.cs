using System.Globalization;
using System.Numerics;
using JmxVsro.BSLib.DB;
using JmxVsro.BSNet;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Social.Guilds;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;
using JmxVsro.ServerCommon.Shard;

namespace JmxVsro.GameServer.World.Siege;

/// <summary>
/// CSiegeFortress / CSiegeFortressCommon (SiegeFortress.cpp, SiegeFortressCommon.cpp; operator new
/// 0x100): a fortress of _SiegeFortress (shard table 0x25) with its sub records (the objects
/// 0x26, the item forges 0x27, the requests 0x28, the battle records 0x29, the structures 0x2A,
/// the stone states 0x2B), its world (+10) and game server (+14), the war / owner guild sets
/// and its dungeon.
/// </summary>
/// <remarks>
/// The original keeps the sub records in pooled holders (SiegeFortressRequest, ...) that point
/// to their record; the port keeps the records themselves. The fortress keeps no game: the
/// methods that need the guilds, the worlds or the jobs take it.
/// </remarks>
public sealed partial class SiegeFortress(SiegeFortressManager manager)
{
    /// <summary>MSG_SIEGE_NOTIFY: the siege notices (shard manager and client).</summary>
    public const ushort MsgSiegeNotify = 0x385F;
    /// <summary>MSG_SIEGE_ANSWER: the answer of the siege NPC jobs and of the siege queries.</summary>
    public const ushort MsgSiegeAnswer = 0xB05E;

    /// <summary>The kinds of 0x385F the fortress sends (SIEGE_NOTIFY_*).</summary>
    public const byte NotifyTaxRatio = 7, NotifyOwnerGuild = 8, NotifyGuildRequest = 12, NotifyRequestRemoved = 13,
                      NotifyGuildList = 16, NotifyNpcHired = 18, NotifyIntroduction = 26;

    private readonly SortedDictionary<uint, InstanceSiegeFortressRequest> _requests = [];
    private readonly SortedDictionary<uint, InstanceSiegeFortressBattleRecord> _battleRecords = [];
    private readonly List<InstanceSiegeFortressItemForge> _itemForges = [];
    private readonly List<InstanceSiegeFortressStoneState> _stoneStates = [];
    private readonly List<InstanceSiegeFortressObject> _objectRecords = [];
    private readonly List<InstanceSiegeFortressStruct> _structRecords = [];
    private readonly SortedSet<uint> _warGuilds = [];
    private readonly SortedSet<uint> _ownerGuilds = [];

    /// <summary>The manager of the fortress (the original reaches g_pSiegeFortressMgr).</summary>
    public SiegeFortressManager Manager { get; } = manager;
    /// <summary>+04 m_pRecord: the _SiegeFortress row.</summary>
    public InstanceSiegeFortress? Record { get; private set; }
    /// <summary>+10 m_w10: the fortress's game world (0 until SetWorldAndServer).</summary>
    public ushort WorldID { get; private set; }
    /// <summary>+14 m_dwServerIndex: the position of the fortress's game server in the farm.</summary>
    public uint ServerIndex { get; private set; }
    /// <summary>+0C m_dw0C: 1 by the ctor; 0 once no type 2 structure has its State bit 0 clear.</summary>
    public uint Dw0C { get; private set; } = 1;
    /// <summary>+78 m_dw78: the ID of the teleport of the fortress's LinkedTeleportCodeName (the gate point).</summary>
    public uint GatePointID { get; private set; }
    /// <summary>m_nTaxIncome (CSiegeFortress::vf04 / vf05): the tax at the last save.</summary>
    public long TaxIncome { get; set; }
    /// <summary>m_str: the introduction of a posted MODIFY_GUILD_INTRODUCTION.</summary>
    public string PendingIntroduction { get; private set; } = string.Empty;

    /// <summary>m_Dungeon.m_w00: the region of the dungeon's gate (ENTER_GATE_TARGAET_REGION).</summary>
    public ushort DungeonGateRegion { get; private set; }
    /// <summary>m_Dungeon.m_vPos: the position of the dungeon's gate (ENTER_GATE_TARGAET_X / _Y / _Z).</summary>
    public Vector3 DungeonGatePos { get; private set; }
    /// <summary>m_Dungeon.m_dw04: the world key of the dungeon (its world, layer 0xFFFF).</summary>
    public uint DungeonWorldKey { get; internal set; }
    /// <summary>m_Dungeon.m_by40: the dungeon is open (OnDungeonCreated; cleared by CloseDungeon).</summary>
    public byte DungeonBy40 { get; internal set; }
    /// <summary>
    /// m_Dungeon.m_Param: the create parameters of the dungeon (m_dw0 the JID of the opener, m_b4
    /// the world's WorldEntryType, m_dw8 the FortressID, m_b12 / m_b13 its WorldEntranceType /
    /// WorldLeaveType, the duration and empty remain time of the world reference).
    /// </summary>
    public GameWorldCreateParam DungeonParam { get; } = new();
    /// <summary>m_Dungeon.m_by41: the open entries of the dungeon (0x385F kind 25 gives one back).</summary>
    public byte DungeonEntries { get; internal set; }

    /// <summary>m_mapRequest: the requests by GuildID.</summary>
    public IReadOnlyDictionary<uint, InstanceSiegeFortressRequest> Requests => _requests;
    /// <summary>m_mapBattleRecord: the battle records by CharID.</summary>
    public IReadOnlyDictionary<uint, InstanceSiegeFortressBattleRecord> BattleRecords => _battleRecords;
    /// <summary>m_listItemForge.</summary>
    public IReadOnlyList<InstanceSiegeFortressItemForge> ItemForges => _itemForges;
    /// <summary>m_listStoneState.</summary>
    public IReadOnlyList<InstanceSiegeFortressStoneState> StoneStates => _stoneStates;
    /// <summary>m_list48: the loaded object records (spawned by SpawnObjects).</summary>
    public IReadOnlyList<InstanceSiegeFortressObject> ObjectRecords => _objectRecords;
    /// <summary>m_list54: the loaded structure records (spawned by SpawnObjects).</summary>
    public IReadOnlyList<InstanceSiegeFortressStruct> StructRecords => _structRecords;
    /// <summary>m_setWarGuild: the guilds that attack.</summary>
    public IReadOnlySet<uint> WarGuilds => _warGuilds;
    /// <summary>m_setOwnerGuild: the guilds that defend.</summary>
    public IReadOnlySet<uint> OwnerGuilds => _ownerGuilds;

    private InstanceSiegeFortress Rec
    {
        get
        {
            if (Record == null)
                Diagnostics.AssertFail("CSiegeFortress: no record");
            return Record!;
        }
    }

    /// <summary>sub_61C9D0 (GetFortressID): the record's FortressID (asserted).</summary>
    public uint FortressID => unchecked((uint)Rec.FortressID);
    /// <summary>sub_61C9F0 (GetGuildID): the record's GuildID (asserted).</summary>
    public uint GuildID => unchecked((uint)Rec.GuildID);
    /// <summary>sub_5C32B0 (GetTempGuildID): the record's TempGuildID (asserted).</summary>
    public uint TempGuildID => unchecked((uint)Rec.TempGuildID);
    /// <summary>sub_61CA10 (GetTaxRatio): the record's TaxRatio as a WORD (asserted).</summary>
    public ushort TaxRatio => unchecked((ushort)Rec.TaxRatio);
    /// <summary>sub_61CB00 (GetNPCHired): the record's NPCHired (asserted).</summary>
    public byte NPCHired => Rec.NPCHired;
    /// <summary>GetTax: the record's Tax (asserted).</summary>
    public long Tax => Rec.Tax;
    /// <summary>The ID of the guild that holds the fortress: the TempGuildID, else the GuildID.</summary>
    public uint HolderGuildID => Rec.TempGuildID != 0 ? unchecked((uint)Rec.TempGuildID) : unchecked((uint)Rec.GuildID);

    /// <summary>sub_62E1B0 (SetIntroduction): the record's Introduction (nothing without a record).</summary>
    public void SetIntroduction(string text)
    {
        if (Record != null)
            Record.Introduction = text;
    }

    /// <summary>SetWorldAndServer (CGameWorldMgr::Initialize): the fortress's world and game server.</summary>
    public void SetWorldAndServer(ushort wWorldID, uint dwServerIndex)
    {
        WorldID = wWorldID;
        ServerIndex = dwServerIndex;
    }

    /// <summary>The fortress's game world, null when it is not a siege world of the manager.</summary>
    public SiegeGameWorld? GetWorld(Game game) => game.Worlds.FindWorld(WorldID) as SiegeGameWorld;

    /// <summary>
    /// CSiegeFortressCommon::vf01 (SetRecord): the record (a second one or null asserts and
    /// fails); a CreatedDungeonTime without year, month or day becomes now.
    /// </summary>
    private bool SetCommonRecord(Game game, InstanceSiegeFortress? record)
    {
        if (Record != null || record == null)
        {
            Diagnostics.AssertFail("CSiegeFortressCommon::SetRecord");
            return false;
        }
        Record = record;
        DBTimestamp created = record.CreatedDungeonTime;
        if (created.Year == 0 || created.Month == 0 || created.Day == 0)
            record.CreatedDungeonTime = DBTimestamp.FromDateTime(game.LocalNow());
        return true;
    }

    /// <summary>
    /// CSiegeFortress::vf01 (SetRecord): the common part, then the dungeon of the fortress
    /// (_RefSiegeDungeon of the FortressID, the ENTER_GATE_TARGAET_REGION / _X / _Y / _Z parameters
    /// of its world's config group; the world key of its world with layer 0xFFFF) and the gate
    /// point: the ID of the teleport whose code name is the fortress's LinkedTeleportCodeName
    /// (case ignored). A missing dungeon or parameter asserts and fails; no record logs "NULL ==
    /// Instance siege fortress. Failed to create siege fortress", no reference row "NULL ==
    /// pRefFortress", no teleport "Can't find Linked Village Teleport (%s)".
    /// </summary>
    /// <remarks>
    /// The create parameters of the dungeon world (sGameWorldCreateParam: the world's entry type,
    /// duration and empty time) belong to the dungeon creation, which is not ported (the
    /// instances); they are not kept.
    /// </remarks>
    public bool SetRecord(Game game, InstanceSiegeFortress? record)
    {
        if (record == null)
        {
            Diagnostics.AssertFail("CSiegeFortress::SetRecord: no record");
            Diagnostics.Log(LogFlags.FatalToFile, "NULL == Instance siege fortress. Failed to create siege fortress");
            return false;
        }
        if (!SetCommonRecord(game, record))
            return false;
        ReferenceData refData = game.Services.RefData;
        if (!SetDungeon(refData, record.FortressID))
            return false;

        if (GetRef(refData) is not { } refFortress)
        {
            Diagnostics.AssertFail("CSiegeFortress::SetRecord: no reference row");
            Diagnostics.Log(LogFlags.FatalToFile, "NULL == pRefFortress");
            return false;
        }
        foreach (RefTeleport teleport in refData.Teleports.Values)
        {
            if (string.Equals(teleport.CodeName128, refFortress.LinkedTeleportCodeName, StringComparison.OrdinalIgnoreCase))
            {
                GatePointID = teleport.ID;
                return true;
            }
        }
        Diagnostics.Log(LogFlags.Warning, $"Can't find Linked Village Teleport ({refFortress.LinkedTeleportCodeName})");
        return false;
    }

    // The dungeon part of CSiegeFortress::SetRecord: the _RefSiegeDungeon row of the fortress and
    // the ENTER_GATE_TARGAET_* parameters of its world's config group; a missing part asserts and
    // fails, as the original (the assert texts name the fortress and world, not in the original).
    private bool SetDungeon(ReferenceData refData, int nFortressID)
    {
        DungeonBy40 = 0;
        if (!refData.SiegeDungeons.TryGetValue(nFortressID, out RefSiegeDungeon? dungeon))
        {
            Diagnostics.AssertFail($"CSiegeFortress::SetRecord: no dungeon (FortressID {nFortressID})");
            return false;
        }
        RefGameWorld? world = refData.FindGameWorld(unchecked((uint)dungeon.WorldID));
        string group = world?.ConfigGroupCodeName128 ?? string.Empty;
        if (world == null
            || refData.GetGameWorldParamInt("ENTER_GATE_TARGAET_REGION", group) is not { } nRegion
            || ParamFloat(refData, group, "ENTER_GATE_TARGAET_X") is not { } fX
            || ParamFloat(refData, group, "ENTER_GATE_TARGAET_Y") is not { } fY
            || ParamFloat(refData, group, "ENTER_GATE_TARGAET_Z") is not { } fZ)
        {
            Diagnostics.AssertFail($"CSiegeFortress::SetRecord: dungeon world parameters (FortressID {nFortressID}, WorldID {dungeon.WorldID})");
            return false;
        }
        GameWorldCreateParam param = new()
        {
            Dw0 = 0,
            B4 = world.WorldEntryType,
            Dw8 = unchecked((uint)nFortressID),
            B12 = world.WorldEntranceType,
            B13 = world.WorldLeaveType,
            Duration = unchecked((uint)world.WorldDurationTime),
            EmptyRemainTime = unchecked((uint)world.WorldEmptyRemainTime),
            B24 = 0,
        };
        DungeonGateRegion = unchecked((ushort)nRegion);
        DungeonGatePos = new Vector3(fX, fY, fZ);
        DungeonWorldKey = unchecked((uint)world.ID & 0xFFFF) | 0xFFFF0000u;
        param.CopyTo(DungeonParam);
        return true;
    }

    // CReferenceData::GetParamFloat (sub_4252B0): the FLOAT32 parameter (atof) of the group.
    private static float? ParamFloat(ReferenceData refData, string group, string name)
    {
        if (refData.FindGameWorldParam(group, name, "FLOAT32") is not { } text)
            return null;
        return (float)Atof(text);
    }

    // atof: the longest leading number of the text (0 without one).
    private static double Atof(string text)
    {
        string trimmed = text.TrimStart();
        for (int nLen = trimmed.Length; nLen > 0; --nLen)
        {
            if (double.TryParse(trimmed.AsSpan(0, nLen), NumberStyles.Float, CultureInfo.InvariantCulture, out double value))
                return value;
        }
        return 0.0;
    }

    /// <summary>sub_62A520 (GetRef): the _RefSiegeFortress row of the record's FortressID, null without record or row.</summary>
    public RefSiegeFortress? GetRef(ReferenceData refData)
    {
        if (Record is not { } record)
            return null;
        foreach (RefSiegeFortress row in refData.SiegeFortresses)
        {
            if (row.FortressID == record.FortressID)
                return row;
        }
        return null;
    }

    // -- load / clear ------------------------------------------------------------------------------

    /// <summary>
    /// CSiegeFortressCommon::vf02 (Load): the objects, item forges, requests, structures, battle
    /// records and stone states of the FortressID ("WHERE FortressID = %d", connection 6), then
    /// "At initialize Server, Loading Siege data :: CurrentTax = %I64d". A second request of a
    /// guild or a second battle record of a character goes back to its table.
    /// </summary>
    public bool Load(ISiegeStore store)
    {
        if (!SelectSub(store, ShardTableSlot.SiegeFortressObject, _objectRecords)
            || !SelectSub(store, ShardTableSlot.SiegeFortressItemForge, _itemForges))
            return false;
        List<InstanceSiegeFortressRequest> requests = [];
        if (!SelectSub(store, ShardTableSlot.SiegeFortressRequest, requests))
            return false;
        foreach (InstanceSiegeFortressRequest request in requests)
        {
            if (!_requests.TryAdd(unchecked((uint)request.GuildID), request))
                store.FreeRecord(ShardTableSlot.SiegeFortressRequest, request);
        }
        if (!SelectSub(store, ShardTableSlot.SiegeFortressStruct, _structRecords))
            return false;
        List<InstanceSiegeFortressBattleRecord> battles = [];
        if (!SelectSub(store, ShardTableSlot.SiegeFortressBattleRecord, battles))
            return false;
        foreach (InstanceSiegeFortressBattleRecord battle in battles)
        {
            if (!_battleRecords.TryAdd(unchecked((uint)battle.CharID), battle))
                store.FreeRecord(ShardTableSlot.SiegeFortressBattleRecord, battle);
        }
        if (!SelectSub(store, ShardTableSlot.SiegeFortressStoneState, _stoneStates))
            return false;
        Diagnostics.Log(LogFlags.FatalToFile, $"At initialize Server, Loading Siege data :: CurrentTax = {Tax}");
        return true;
    }

    // SiegeFortress_SelectSubRecords: "WHERE FortressID = %d" of the table (connection 6). Not in
    // the original: a failed select asserts with the table, so the log names it.
    private bool SelectSub<T>(ISiegeStore store, ShardTableSlot slot, List<T> list) where T : DBRecord
    {
        if (store.SelectWhere(slot, $"WHERE FortressID = {Rec.FortressID}", list))
            return true;
        Diagnostics.AssertFail($"CSiegeFortressCommon::Load: {slot} (FortressID {Rec.FortressID}{(store.HasTable(slot) ? "" : ", table not registered")})");
        return false;
    }

    /// <summary>
    /// CSiegeFortressCommon::vf03 (Clear): the object / structure lists are asserted empty, the
    /// item forges, requests, battle records and stone states go back to their tables.
    /// </summary>
    public void Clear(ISiegeStore store)
    {
        if (_objectRecords.Count != 0)
            Diagnostics.AssertFail("CSiegeFortressCommon::Clear: objects");
        foreach (InstanceSiegeFortressItemForge forge in _itemForges)
            store.FreeRecord(ShardTableSlot.SiegeFortressItemForge, forge);
        _itemForges.Clear();
        ClearRequests(store);
        if (_structRecords.Count != 0)
            Diagnostics.AssertFail("CSiegeFortressCommon::Clear: structures");
        foreach (InstanceSiegeFortressBattleRecord battle in _battleRecords.Values)
            store.FreeRecord(ShardTableSlot.SiegeFortressBattleRecord, battle);
        _battleRecords.Clear();
        ClearStoneStates(store);
    }

    /// <summary>sub_628CA0 (ClearRequests): every request goes back to its table.</summary>
    public void ClearRequests(ISiegeStore store)
    {
        foreach (InstanceSiegeFortressRequest request in _requests.Values)
            store.FreeRecord(ShardTableSlot.SiegeFortressRequest, request);
        _requests.Clear();
    }

    /// <summary>sub_628D50 (ClearBattleRecords): every battle record goes back to its table.</summary>
    public void ClearBattleRecords(Game game)
    {
        foreach (InstanceSiegeFortressBattleRecord battle in _battleRecords.Values)
            Manager.Store.FreeRecord(ShardTableSlot.SiegeFortressBattleRecord, battle);
        _battleRecords.Clear();
    }

    /// <summary>sub_628E00 (ClearStoneStates): every stone state goes back to its table.</summary>
    public void ClearStoneStates(ISiegeStore store)
    {
        foreach (InstanceSiegeFortressStoneState stone in _stoneStates)
            store.FreeRecord(ShardTableSlot.SiegeFortressStoneState, stone);
        _stoneStates.Clear();
    }

    /// <summary>sub_628C20 (ClearItemForges): every item forge goes back to its table.</summary>
    public void ClearItemForges(ISiegeStore store)
    {
        foreach (InstanceSiegeFortressItemForge forge in _itemForges)
            store.FreeRecord(ShardTableSlot.SiegeFortressItemForge, forge);
        _itemForges.Clear();
    }

    /// <summary>sub_61EE00 (ClearGuildMaps): the war and owner guild sets are emptied.</summary>
    public void ClearGuildMaps()
    {
        _warGuilds.Clear();
        _ownerGuilds.Clear();
    }

    // -- guilds ------------------------------------------------------------------------------------

    /// <summary>sub_62A270 (FindRequest): the request of the guild, null without one.</summary>
    public InstanceSiegeFortressRequest? FindRequest(uint dwGuildID) => _requests.GetValueOrDefault(dwGuildID);

    /// <summary>sub_61D280 (GetOwnerGuild): the guild of the TempGuildID, else of the GuildID; null for 0 or an unknown guild.</summary>
    public Guild? GetOwnerGuild(Game game)
    {
        uint dwGuildID = HolderGuildID;
        return dwGuildID == 0 ? null : game.Guilds.FindGuild(dwGuildID);
    }

    /// <summary>sub_61D2E0 (GetOwnerAllianceID): the alliance of the owner guild, 0 without one.</summary>
    public uint GetOwnerAllianceID(Game game) => GetOwnerGuild(game)?.AllianceIDChecked ?? 0;

    /// <summary>sub_61D300 (IsAllianceGuild): the guild belongs to the owner guild's alliance (an alliance and the guild needed).</summary>
    public bool IsAllianceGuild(Game game, uint dwGuildID)
    {
        uint dwAllianceID = GetOwnerAllianceID(game);
        if (dwAllianceID == 0)
            return false;
        return game.Guilds.FindGuild(dwGuildID) is { } guild && guild.AllianceIDChecked == dwAllianceID;
    }

    /// <summary>
    /// sub_61D350 (CheckGuildMember): the player belongs to the holder guild (TempGuildID, else
    /// GuildID; else 0x7C07) and is in job state 4 (else 0x7C06).
    /// </summary>
    public bool CheckGuildMember(PlayerCharacter pc, out ushort wError)
    {
        wError = 0;
        if (pc.GuildID != HolderGuildID)
        {
            wError = 0x7C07;
            return false;
        }
        if (pc.GetJobState() != 4)
        {
            wError = 0x7C06;
            return false;
        }
        return true;
    }

    /// <summary>
    /// sub_61D3D0 (CheckAdmission, CSiegeFortressMgr::CanPassGate): job state 4 (else 0x1C1A); no
    /// running siege lets in. A player without guild 0x1C1C; a guild that is neither the owner
    /// (GuildID only) nor a requester 0x1C1C. The owner guild or its alliance may take half the
    /// MaxAdmission (the world's other players, slot 40); the others need the war not to have
    /// started (slot 41, else 0x1C1E) and take the MaxAdmission (half with an owner) of the war
    /// players (slot 39); full 0x1C1B.
    /// </summary>
    public bool CheckAdmission(Game game, PlayerCharacter pc, out ushort wError)
    {
        wError = 0;
        if (pc.GetJobState() != 4)
        {
            wError = 0x1C1A;
            return false;
        }
        if (!Manager.IsSiegeRunning)
            return true;
        SiegeGameWorld? world = GetWorld(game);
        uint dwGuildID = pc.GuildID;
        if (dwGuildID == 0)
        {
            wError = 0x1C1C;
            return false;
        }
        if ((Rec.GuildID == 0 || GuildID != dwGuildID) && FindRequest(dwGuildID) == null)
        {
            wError = 0x1C1C;
            return false;
        }
        RefSiegeFortress? refFortress = GetRef(game.Services.RefData);
        uint dwMaxAdmission = unchecked((ushort)(refFortress?.MaxAdmission ?? 0));
        bool bFull;
        if ((GetOwnerGuild(game) is { } owner && dwGuildID == owner.GetID()) || IsAllianceGuild(game, dwGuildID))
        {
            bFull = (dwMaxAdmission >> 1) <= unchecked((uint)(world?.Slot40() ?? 0));
        }
        else
        {
            if ((world?.Dw84 ?? 0) == 0)
            {
                wError = 0x1C1E;
                return false;
            }
            uint dwMax = dwMaxAdmission;
            if (GuildID != 0)
                dwMax >>= 1;
            bFull = dwMax <= unchecked((uint)(world?.Slot39() ?? 0));
        }
        if (bFull)
        {
            wError = 0x1C1B;
            return false;
        }
        return true;
    }

    /// <summary>sub_620330 (IsSiegeGuild): the guild has a request at the fortress, or is its GuildID.</summary>
    public bool IsSiegeGuild(uint dwGuildID)
    {
        foreach (InstanceSiegeFortressRequest request in _requests.Values)
        {
            if (unchecked((uint)request.GuildID) == dwGuildID)
                return true;
        }
        return GuildID == dwGuildID;
    }

    /// <summary>sub_620310 (TestNPCHired): the mask's bits of NPCHired.</summary>
    public int TestNPCHired(byte byMask) => byMask & NPCHired;

    /// <summary>
    /// CSiegeFortress::CheckOwnerMaster: 0x2806 when the player is not of the owner guild, 0x2807
    /// when it is not its master, else 0.
    /// </summary>
    public ushort CheckOwnerMaster(Game game, PlayerCharacter pc)
    {
        Guild? guild = GetOwnerGuild(game);
        if (guild == null || guild.GetID() != pc.GuildID)
            return 0x2806;
        if (!guild.IsMemberMaster(pc.CharID))
            return 0x2807;
        return 0;
    }

    /// <summary>sub_62A5B0 (GetTopDamageGuildID): the first stone state with the highest damage (unsigned), 0 without one.</summary>
    public uint GetTopDamageGuildID()
    {
        uint dwMaxDamage = 0, dwGuildID = 0;
        foreach (InstanceSiegeFortressStoneState stone in _stoneStates)
        {
            if (unchecked((uint)stone.AccumulateDamage) > dwMaxDamage)
            {
                dwMaxDamage = unchecked((uint)stone.AccumulateDamage);
                dwGuildID = unchecked((uint)stone.GuildID);
            }
        }
        return dwGuildID;
    }

    /// <summary>
    /// sub_61EE70 (BuildWarGuilds): the guild sets of the final state (the GuildID owns) or of the
    /// temporal one (the TempGuildID owns). Without an owner every requester attacks. Else the
    /// owner's requests and those of its alliance defend, the others attack (an unknown guild
    /// asserts and is skipped); the GuildID then defends (final, or the temporal owner is the
    /// GuildID) or attacks. An unknown owner asserts and ends the build.
    /// </summary>
    public void BuildWarGuilds(Game game, bool bFinal)
    {
        ClearGuildMaps();
        uint dwOwnerID = bFinal ? GuildID : TempGuildID;
        if (dwOwnerID == 0)
        {
            foreach (InstanceSiegeFortressRequest request in _requests.Values)
                _warGuilds.Add(unchecked((uint)request.GuildID));
            return;
        }
        if (game.Guilds.FindGuild(dwOwnerID) is not { } owner)
        {
            Diagnostics.AssertFail("CSiegeFortress::BuildWarGuilds: no owner guild");
            return;
        }
        foreach (InstanceSiegeFortressRequest request in _requests.Values)
        {
            uint dwGuildID = unchecked((uint)request.GuildID);
            if (game.Guilds.FindGuild(dwGuildID) is not { } guild)
            {
                Diagnostics.AssertFail("CSiegeFortress::BuildWarGuilds: no guild");
                continue;
            }
            if (owner.GetID() == dwGuildID)
                _ownerGuilds.Add(dwGuildID);
            else if (owner.AllianceIDChecked != 0 && guild.AllianceIDChecked == owner.AllianceIDChecked)
                _ownerGuilds.Add(dwGuildID);
            else
                _warGuilds.Add(dwGuildID);
        }
        if (Rec.GuildID == 0)
            return;
        if (bFinal)
        {
            _ownerGuilds.Add(dwOwnerID);
            return;
        }
        if (GuildID == TempGuildID)
            _ownerGuilds.Add(GuildID);
        else
            _warGuilds.Add(GuildID);
    }

    // -- the tax -----------------------------------------------------------------------------------

    /// <summary>sub_61E5A0 (IsOnThisServer): the fortress's game server is this one.</summary>
    public bool IsOnThisServer(Game game) =>
        Manager.SelfBodyID(game) == game.ServerIndex.GetBodyID(unchecked((byte)ServerIndex));

    /// <summary>CSiegeFortressCommon::AddTaxIncome: Tax + the amount (0 below 0).</summary>
    public void AddTaxIncome(long nAmount)
    {
        long nTax = nAmount + Rec.Tax;
        if (nTax < 0)
            nTax = 0;
        Rec.Tax = nTax;
    }

    /// <summary>
    /// sub_61E970 (SetTaxRatio, 0x385F kind 7 of the shard): a fortress of another server takes
    /// the ratio; then 0x385F {7, FortressID, WORD ratio} to every player of the game worlds.
    /// </summary>
    public void SetTaxRatio(Game game, ushort wTaxRatio)
    {
        if (!IsOnThisServer(game))
            Rec.TaxRatio = unchecked((short)wTaxRatio);
        Msg msg = new(MsgSiegeNotify);
        msg.WriteByte(NotifyTaxRatio);
        msg.WriteUInt32(FortressID);
        msg.WriteUInt16(wTaxRatio);
        Manager.Broadcast(game, msg);
    }

    /// <summary>
    /// sub_6201A0 (Save): flag 0 saves the tax (QUERY_SIEGE_TAX_ACCUMULATE) when it grew by more
    /// than 10000 since the last save (else "Failed Update Accumulated Tax[ACCUMUlATE_TAX]"); flag
    /// 1 always ("Failed Update Accumulated Tax[COLLECT_TAX]") and takes the tax as saved. Another
    /// flag asserts.
    /// </summary>
    public void Save(Game game, byte byFlag)
    {
        if (byFlag == 0)
        {
            long nDiff = Rec.Tax - TaxIncome;
            if (nDiff >= 0 && nDiff > 10000)
            {
                if (PostTaxAccumulate(game))
                    TaxIncome = Rec.Tax;
                else
                    Diagnostics.Log(LogFlags.FatalToFile, "Failed Update Accumulated Tax[ACCUMUlATE_TAX]");
            }
        }
        else if (byFlag == 1)
        {
            if (!PostTaxAccumulate(game))
                Diagnostics.Log(LogFlags.Fatal, "Failed Update Accumulated Tax[COLLECT_TAX]");
            TaxIncome = Rec.Tax;
        }
        else
        {
            Diagnostics.AssertFail("CSiegeFortress::Save: flag " + byFlag);
        }
    }

    // -- messages ----------------------------------------------------------------------------------

    /// <summary>sub_61DA40 (WriteTaxInfo): FortressID, WORD TaxRatio, QWORD Tax.</summary>
    public void WriteTaxInfo(Msg msg)
    {
        msg.WriteUInt32(FortressID);
        msg.WriteUInt16(TaxRatio);
        msg.WriteUInt64(unchecked((ulong)Tax));
    }

    /// <summary>sub_61D980 (WriteHasOpenRequest): 1 when a request of type 0 exists, else 0.</summary>
    public void WriteHasOpenRequest(Msg msg)
    {
        byte byResult = 0;
        foreach (InstanceSiegeFortressRequest request in _requests.Values)
        {
            if (request.RequestType == 0)
            {
                byResult = 1;
                break;
            }
        }
        msg.WriteByte(byResult);
    }

    /// <summary>
    /// sub_61D540 (WriteGuildInfo): FortressID, the holder guild's name, its ID; with the guild
    /// its master's name, the introduction, its crest revision, its alliance and the alliance's
    /// crest revision (0, 0 without an alliance); without the guild two empty texts and three 0.
    /// Then the war state (slot 41: 0, else {1, slot 42}) and the heart state (slot 44: 0, else
    /// {1, slot 45}) of the fortress's world. With a guild, the fortress of the guild (owner,
    /// temporal owner or requester) goes into <paramref name="dwCollected"/>.
    /// </summary>
    public void WriteGuildInfo(Game game, Msg msg, uint dwGuildID, ref uint dwCollected)
    {
        uint dwOwnerID = HolderGuildID;
        Guild? guild = dwOwnerID != 0 ? game.Guilds.FindGuild(dwOwnerID) : null;
        msg.WriteUInt32(FortressID);
        msg.WriteString(guild?.Name ?? string.Empty);
        msg.WriteUInt32(dwOwnerID);
        if (guild != null)
        {
            msg.WriteString(guild.MasterRecord?.CharName ?? string.Empty);
            msg.WriteString(Record?.Introduction);
            msg.WriteUInt32(unchecked((uint)(guild.Record?.CurCrestRev ?? 0)));
            if (game.Guilds.FindGuildAlliance(guild.AllianceIDChecked) is { } alliance)
            {
                msg.WriteUInt32(guild.AllianceIDChecked);
                msg.WriteUInt32(unchecked((uint)(alliance.Record?.CurCrestRev ?? 0)));
            }
            else
            {
                msg.WriteUInt32(0);
                msg.WriteUInt32(0);
            }
        }
        else
        {
            msg.WriteString(null);
            msg.WriteString(null);
            msg.WriteUInt32(0);
            msg.WriteUInt32(0);
            msg.WriteUInt32(0);
        }
        SiegeGameWorld? world = GetWorld(game);
        if (world != null && world.Dw84 != 0)
        {
            msg.WriteByte(0);
        }
        else
        {
            msg.WriteByte(1);
            msg.WriteUInt32(world?.Dw88 ?? 0);
        }
        if (world != null && world.Slot44)
        {
            msg.WriteByte(0);
        }
        else
        {
            msg.WriteByte(1);
            msg.WriteUInt32(world?.Dw8C ?? 0);
        }
        if (dwGuildID == 0)
            return;
        if (GuildID == dwGuildID || TempGuildID == dwGuildID)
            dwCollected = FortressID;
        else if (FindRequest(dwGuildID) != null)
            dwCollected = FortressID;
    }

    /// <summary>sub_61D0F0 (SendToFortressWorld): the message to the players of layer 1 of the fortress's world.</summary>
    public int SendToFortressWorld(Game game, Msg msg)
    {
        if (GetWorld(game) is not { } world)
            return 0;
        return world.SendToLayer(game, 1, msg);
    }

    /// <summary>
    /// sub_61E620 (AddGuildRequest, 0x385F kind 12): a fortress of another server makes the
    /// request record (FortressID, GuildID, RequestType); the guild's local members get 0x385F
    /// {12, FortressID, RequestType} (an unknown guild asserts and gets nothing).
    /// </summary>
    public void AddGuildRequest(Game game, uint dwGuildID, byte byRequestType)
    {
        if (!IsOnThisServer(game))
        {
            InstanceSiegeFortressRequest? request = Manager.Store.CreateRecord<InstanceSiegeFortressRequest>(ShardTableSlot.SiegeFortressRequest);
            if (request == null)
            {
                Diagnostics.AssertFail("CSiegeFortress::AddGuildRequest: no record");
                return;
            }
            request.FortressID = Rec.FortressID;
            request.GuildID = unchecked((int)dwGuildID);
            request.RequestType = byRequestType;
            _requests.TryAdd(dwGuildID, request);
        }
        if (game.Guilds.FindGuild(dwGuildID) is not { } guild)
        {
            Diagnostics.AssertFail("CSiegeFortress::AddGuildRequest: no guild");
            return;
        }
        Msg msg = new(MsgSiegeNotify);
        msg.WriteByte(NotifyGuildRequest);
        msg.WriteUInt32(FortressID);
        msg.WriteByte(byRequestType);
        guild.BroadcastToLocalMember(game, msg, 0);
    }

    /// <summary>
    /// sub_61E7E0 (RemoveGuildRequest, 0x385F kind 13): the first request of the guild goes back
    /// to its table; the guild's local members get 0x385F {13, FortressID, RequestType} (an
    /// unknown guild asserts).
    /// </summary>
    public void RemoveGuildRequest(Game game, uint dwGuildID, byte byRequestType)
    {
        if (_requests.Remove(dwGuildID, out InstanceSiegeFortressRequest? request))
            Manager.Store.FreeRecord(ShardTableSlot.SiegeFortressRequest, request);
        if (game.Guilds.FindGuild(dwGuildID) is not { } guild)
        {
            Diagnostics.AssertFail("CSiegeFortress::RemoveGuildRequest: no guild");
            return;
        }
        Msg msg = new(MsgSiegeNotify);
        msg.WriteByte(NotifyRequestRemoved);
        msg.WriteUInt32(FortressID);
        msg.WriteByte(byRequestType);
        guild.BroadcastToLocalMember(game, msg, 0);
    }

    /// <summary>
    /// sub_61EA30 (OnOwnerGuildChanged, 0x385F kind 8): a fortress of another server takes the
    /// GuildID. For a known guild: 0x385F {8, FortressID, name, master name, introduction, GuildID,
    /// crest revision, alliance ID, alliance crest revision} to every player (a guild without its
    /// master record logs "%d guild master pointer NULL" and asserts), then {16, FortressID, the
    /// owner guilds} to the fortress's world.
    /// </summary>
    public void OnOwnerGuildChanged(Game game, uint dwGuildID)
    {
        if (!IsOnThisServer(game))
            Rec.GuildID = unchecked((int)dwGuildID);
        if (game.Guilds.FindGuild(dwGuildID) is not { } guild)
            return;
        Msg msg = new(MsgSiegeNotify);
        msg.WriteByte(NotifyOwnerGuild);
        msg.WriteUInt32(FortressID);
        msg.WriteString(guild.Name);
        if (guild.MasterRecord is not { } master)
        {
            Diagnostics.Log(LogFlags.FatalToFile, $"{guild.GetID()} guild master pointer NULL");
            Diagnostics.AssertFail("CSiegeFortress::OnOwnerGuildChanged: no master");
            return;
        }
        msg.WriteString(master.CharName);
        msg.WriteString(Record?.Introduction);
        msg.WriteUInt32(dwGuildID);
        msg.WriteUInt32(unchecked((uint)(guild.Record?.CurCrestRev ?? 0)));
        if (game.Guilds.FindGuildAlliance(guild.AllianceIDChecked) is { } alliance)
        {
            msg.WriteUInt32(guild.AllianceIDChecked);
            msg.WriteUInt32(unchecked((uint)(alliance.Record?.CurCrestRev ?? 0)));
        }
        else
        {
            msg.WriteUInt32(0);
            msg.WriteUInt32(0);
        }
        Manager.Broadcast(game, msg);

        Msg list = new(MsgSiegeNotify);
        list.WriteByte(NotifyGuildList);
        list.WriteUInt32(FortressID);
        list.WriteByte(unchecked((byte)_ownerGuilds.Count));
        foreach (uint dwOwner in _ownerGuilds)
            list.WriteUInt32(dwOwner);
        SendToFortressWorld(game, list);
    }

    /// <summary>
    /// sub_61F130 (OnSiegeServerReady, a siege that runs on this server): the guild sets of the
    /// final state; with a temporal owner and a dead or broken heart (the type 1 structure: HP 0
    /// or State bit 0) QUERY_SIEGE_TEMP_FINISHED ("Failed Siege Fortress Heart
    /// Broken[ApplySiegeFinished]"); slot 10 kind 2 of the fortress's world; +0C 1, back to 0 when
    /// no type 2 structure has its State bit 0 clear (their count).
    /// </summary>
    public byte OnSiegeServerReady(Game game)
    {
        BuildWarGuilds(game, true);
        if (FindStructType1() is { } heart && Rec.TempGuildID != 0
            && (heart.CurHP == 0 || (heart.State & 1) != 0) && !PostSiegeFinished(game, false))
            Diagnostics.Log(0x2000000, "Failed Siege Fortress Heart Broken[ApplySiegeFinished]");
        if (GetWorld(game) is { } world)
            world.Slot10(game, WorldID, 2);
        else
            Diagnostics.AssertFail("CSiegeFortress::OnSiegeServerReady: no world " + WorldID);
        Dw0C = 1;
        byte byCount = CountType2StructsStateBit0Clear();
        if (byCount == 0)
            Dw0C = 0;
        return byCount;
    }

    /// <summary>
    /// sub_61F260 (OnHeartBroken): the stone state guild with the most damage becomes the temporal
    /// owner (QUERY_SIEGE_TEMPORAL_OWNER; nothing more when it is not posted), the guild sets of
    /// the temporal state, QUERY_SIEGE_TEMP_FINISHED ("Failed Siege Fortress Heart
    /// Broken[ApplySiegeFinished]"), then slot 10 kind 5 of the fortress's world.
    /// </summary>
    public void OnHeartBroken(Game game)
    {
        if (!PostTemporalOwner(game, GetTopDamageGuildID()))
            return;
        BuildWarGuilds(game, false);
        if (!PostSiegeFinished(game, false))
            Diagnostics.Log(LogFlags.Fatal, "Failed Siege Fortress Heart Broken[ApplySiegeFinished]");
        if (GetWorld(game) is { } world)
            world.Slot10(game, WorldID, 5);
        else
            Diagnostics.AssertFail("CSiegeFortress::OnHeartBroken: no world " + WorldID);
    }

    /// <summary>
    /// sub_61F1E0 (ApplySiegeFinished): slot 10 kind 3 of the fortress's world, then
    /// QUERY_SIEGE_FINISHED ("Failed Siege End[ApplySiegeFinished]").
    /// </summary>
    public void ApplySiegeFinished(Game game)
    {
        if (GetWorld(game) is { } world)
            world.Slot10(game, WorldID, 3);
        else
            Diagnostics.AssertFail("CGameWorldMgr::Sub5F7400: no world " + WorldID);
        if (!PostSiegeFinished(game, true))
            Diagnostics.Log(LogFlags.Fatal, "Failed Siege End[ApplySiegeFinished]");
    }
}
