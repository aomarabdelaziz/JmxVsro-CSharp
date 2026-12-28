using System.Globalization;
using System.Numerics;
using JmxVsro.BSLib.DB;
using JmxVsro.BSNet;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Objects.Siege;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.World.Siege;

// The siege objects and structures of a fortress (SiegeFortressCommon.cpp: m_mapObject +0x18,
// m_mapStruct +0x24, SpawnObjects sub_629C60, the finders, counters and their queries).
public sealed partial class SiegeFortress
{
    private readonly SortedDictionary<uint, SiegeObject> _objects = [];
    private readonly SortedDictionary<uint, SiegeStructObject> _structs = [];

    /// <summary>m_mapObject: the spawned siege objects by their ID.</summary>
    public IReadOnlyDictionary<uint, SiegeObject> Objects => _objects;
    /// <summary>m_mapStruct: the spawned siege structures by their RefEventStructID (the spot).</summary>
    public IReadOnlyDictionary<uint, SiegeStructObject> Structs => _structs;

    /// <summary>sub_62A390 (FindObject): the siege object of the ID, null without one.</summary>
    public SiegeObject? FindObject(uint dwObjectID) => _objects.GetValueOrDefault(dwObjectID);

    /// <summary>sub_62A3F0 (FindStruct): the siege structure of the spot, null without one.</summary>
    public SiegeStructObject? FindStruct(uint dwSpotID) => _structs.GetValueOrDefault(dwSpotID);

    /// <summary>sub_62A750 (FindStructType1): the first type 1 structure (the heart), null without one.</summary>
    public SiegeStructObject? FindStructType1()
    {
        foreach (SiegeStructObject obj in _structs.Values)
        {
            if (obj.IsSiegeStructOfType(1))
                return obj;
        }
        return null;
    }

    /// <summary>sub_62A6B0 (CountType2StructsStateBit0Clear): the type 2 structures whose State bit 0 is clear.</summary>
    public byte CountType2StructsStateBit0Clear()
    {
        byte byCount = 0;
        foreach (SiegeStructObject obj in _structs.Values)
        {
            if (obj.IsSiegeStructOfType(2) && (obj.State & 1) == 0)
                ++byCount;
        }
        return byCount;
    }

    /// <summary>sub_620270 (HasType5StructOfGuild): a type 5 structure of the guild.</summary>
    public bool HasType5StructOfGuild(uint dwGuildID)
    {
        foreach (SiegeStructObject obj in _structs.Values)
        {
            if (obj.IsSiegeStructOfType(5) && obj.OwnerGuildID == dwGuildID)
                return true;
        }
        return false;
    }

    /// <summary>sub_6203E0 (CountBarricades): the type 6 structures.</summary>
    public byte CountBarricades()
    {
        byte byCount = 0;
        foreach (SiegeStructObject obj in _structs.Values)
        {
            if (obj.IsSiegeStructOfType(6))
                ++byCount;
        }
        return byCount;
    }

    /// <summary>sub_620450 (CountGuards): the objects of type 1 or 4.</summary>
    public byte CountGuards()
    {
        byte byCount = 0;
        foreach (SiegeObject obj in _objects.Values)
        {
            if (obj.IsSiegeObjectOfType(1) || obj.IsSiegeObjectOfType(4))
                ++byCount;
        }
        return byCount;
    }

    /// <summary>sub_628EE0 (LoadObjects): the object records of the fortress join the list to spawn.</summary>
    public bool LoadObjects(ISiegeStore store) => SelectSub(store, ShardTableSlot.SiegeFortressObject, _objectRecords);

    /// <summary>sub_629A40 (LoadStructs): the structure records of the fortress join the list to spawn.</summary>
    public bool LoadStructs(ISiegeStore store) => SelectSub(store, ShardTableSlot.SiegeFortressStruct, _structRecords);

    /// <summary>
    /// sub_629C60 (CSiegeFortressCommon::SpawnObjects): the loaded records go into the fortress's
    /// world, layer 1. An object at its record's region and position (a place without a cell
    /// drops the record), a structure at its spot's event zone and angle ("invalid Register Siege
    /// Struct gen position is designated! [%s] : [%d, %f, %f, %f]" drops it); each with the tactics
    /// of its reference. A missing reference, spot or tactics asserts and fails (0); a failed spawn
    /// asserts, frees the record and fails. Then +0C 1, back to 0 without a type 2 structure whose
    /// State bit 0 is clear. 1.
    /// </summary>
    /// <remarks>
    /// The spot's event zone is the map's zone object of the reference event zone (the original
    /// reads the zone pointer of the spot entry, +0xDC); a spot without one asserts and fails. The
    /// spot's code name of the log is the reference's (lower case, as the port loads it).
    /// </remarks>
    public int SpawnObjects(Game game)
    {
        ushort wWorldID = WorldID;
        if (wWorldID == 0xFFFF)
            Diagnostics.AssertFail("CSiegeFortressCommon::SpawnObjects: world 0xFFFF");
        ReferenceData refData = game.Services.RefData;
        NavWorld nav = game.Map.Navigation;
        while (_objectRecords.Count != 0)
        {
            InstanceSiegeFortressObject record = _objectRecords[0];
            if (refData.FindRefObj(record.RefObjID) is not RefObjChar refChar)
            {
                Diagnostics.AssertFail("CSiegeFortressCommon::SpawnObjects: object reference " + record.RefObjID);
                return 0;
            }
            NavPlace place = new(new RegionId(unchecked((ushort)record.Region)), new Vector3(record.PosX, record.PosY, record.PosZ));
            if (!nav.ResolveCell(ref place))
            {
                _objectRecords.RemoveAt(0);
                continue;
            }
            if (game.AI.FindForRef(refChar, false) is not { } tactics)
            {
                Diagnostics.AssertFail("CSiegeFortressCommon::SpawnObjects: no tactics " + refChar.CodeName128);
                return 0;
            }
            if (game.SpawnSiegeCharacter(place, wWorldID, 1, refChar, tactics, record.Direction, record) is not SiegeObject obj)
            {
                Diagnostics.AssertFail("CSiegeFortressCommon::SpawnObjects: object spawn " + refChar.CodeName128);
                _objectRecords.RemoveAt(0);
                Manager.Store.FreeRecord(ShardTableSlot.SiegeFortressObject, record);
                return 0;
            }
            _objects.TryAdd(unchecked((uint)record.ID), obj);
            _objectRecords.RemoveAt(0);
        }

        while (_structRecords.Count != 0)
        {
            InstanceSiegeFortressStruct record = _structRecords[0];
            if (refData.FindRefObj(record.RefObjID) is not RefObjChar refChar)
            {
                Diagnostics.AssertFail("CSiegeFortressCommon::SpawnObjects: structure reference " + record.RefObjID);
                return 0;
            }
            if (refData.EventZones.GetValueOrDefault(unchecked((uint)record.RefEventStructID)) is not { } spot
                || !EventZoneObject.GetPlace(game.Map.EventZoneObjects.GetValueOrDefault(spot.ID), out NavPlace place, out float fAngle))
            {
                Diagnostics.AssertFail("CSiegeFortressCommon::SpawnObjects: spot " + record.RefEventStructID);
                return 0;
            }
            if (!nav.ResolveCell(ref place))
            {
                Diagnostics.Log(0x2000000, string.Create(CultureInfo.InvariantCulture,
                    $"invalid Register Siege Struct gen position is designated! [{spot.CodeName128}] : [{place.Region.Value}, {place.Position.X:F6}, {place.Position.Y:F6}, {place.Position.Z:F6}]"));
                _structRecords.RemoveAt(0);
                continue;
            }
            if (game.AI.FindForRef(refChar, false) is not { } tactics)
            {
                Diagnostics.AssertFail("CSiegeFortressCommon::SpawnObjects: no tactics " + refChar.CodeName128);
                return 0;
            }
            if (game.SpawnSiegeCharacter(place, wWorldID, 1, refChar, tactics, fAngle, record) is not SiegeStructObject obj)
            {
                Diagnostics.AssertFail("CSiegeFortressCommon::SpawnObjects: structure spawn " + refChar.CodeName128);
                _structRecords.RemoveAt(0);
                Manager.Store.FreeRecord(ShardTableSlot.SiegeFortressStruct, record);
                return 0;
            }
            _structs.TryAdd(unchecked((uint)record.RefEventStructID), obj);
            _structRecords.RemoveAt(0);
        }

        Dw0C = 1;
        if (CountType2StructsStateBit0Clear() == 0)
            Dw0C = 0;
        return 1;
    }

    /// <summary>
    /// The first part of the siege finish (OnSiegeFinishQueryDone): every object and structure
    /// goes (life state 3) and leaves its map, the records are loaded again and spawned.
    /// </summary>
    private void RespawnObjects(Game game)
    {
        foreach (SiegeObject obj in _objects.Values)
            obj.SetLifeState(3);
        _objects.Clear();
        LoadObjects(Manager.Store);
        foreach (SiegeStructObject obj in _structs.Values)
            obj.SetLifeState(3);
        _structs.Clear();
        LoadStructs(Manager.Store);
        SpawnObjects(game);
    }

    /// <summary>
    /// sub_61FCE0 (WriteStructInfo): {15, FortressID, BYTE count, each structure: DWORD spot,
    /// DWORD RefObjID, DWORD HP, WORD state, BYTE 1 and the owner guild's name for a type 5
    /// structure whose guild is found, else BYTE 0}.
    /// </summary>
    public void WriteStructInfo(Game game, Msg msg)
    {
        msg.WriteByte(15);
        msg.WriteUInt32(FortressID);
        msg.WriteByte(unchecked((byte)_structs.Count));
        foreach (SiegeStructObject obj in _structs.Values)
        {
            msg.WriteUInt32(obj.RefEventStructID);
            msg.WriteUInt32(obj.RecordRefObjID);
            msg.WriteUInt32(unchecked((uint)obj.CurHP));
            msg.WriteUInt16(obj.State);
            if (obj.IsSiegeStructOfType(5) && game.Guilds.FindGuild(obj.OwnerGuildID) is { } guild)
            {
                msg.WriteByte(1);
                msg.WriteString(guild.Name);
                continue;
            }
            msg.WriteByte(0);
        }
    }

    /// <summary>
    /// sub_61E000 (WriteStructRemainTimes): BYTE count, each structure: DWORD spot, DWORD the
    /// minutes left of its Except_3 since its MakeDate (0 when none is left). True.
    /// </summary>
    public bool WriteStructRemainTimes(Msg msg, DateTime now)
    {
        DateTime current = new(now.Year, now.Month, now.Day, now.Hour, now.Minute, now.Second);
        msg.WriteByte(unchecked((byte)_structs.Count));
        foreach (SiegeStructObject obj in _structs.Values)
        {
            msg.WriteUInt32(obj.RefEventStructID);
            DBTimestamp made = obj.MakeDate;
            int nMinutes = (int)(current - ToDateTime(made)).TotalMinutes;
            int nRemain = obj.GetRefExcept3() - nMinutes;
            msg.WriteUInt32(nRemain <= 0 ? 0u : unchecked((uint)nRemain));
        }
        return true;
    }

    // CDateTime of a TIMESTAMP_STRUCT (an invalid date counts as the minimum).
    internal static DateTime ToDateTime(DBTimestamp t)
    {
        try
        {
            return new DateTime(t.Year, t.Month, t.Day, t.Hour, t.Minute, t.Second);
        }
        catch (ArgumentOutOfRangeException)
        {
            return DateTime.MinValue;
        }
    }

    /// <summary>
    /// sub_61FAF0 (GetStructTeleportPos): the place by the guild's type 5 structure: the fortress's
    /// world, a place 250 away from the structure in a random direction (the move resolved from
    /// it); false without such a structure or a cell at its place.
    /// </summary>
    public bool GetStructTeleportPos(Game game, uint dwGuildID, out ushort wWorld, out ushort wRegion, out Vector3 pos)
    {
        wWorld = 0;
        wRegion = 0;
        pos = default;
        SiegeStructObject? found = null;
        foreach (SiegeStructObject obj in _structs.Values)
        {
            if (obj.IsSiegeStructOfType(5) && obj.OwnerGuildID == dwGuildID)
            {
                found = obj;
                break;
            }
        }
        if (found == null)
            return false;
        wWorld = WorldID;
        wRegion = found.Place.Region.Value;
        pos = found.Place.Position;
        NavPlace place = new(found.Place.Region, found.Place.Position);
        NavWorld nav = game.Map.Navigation;
        if (!nav.ResolveCell(ref place))
            return false;
        NavPlace dest = place;
        float fRandom = (float)(Random.Shared.Next(0x8000) / 32767.0);
        float fAngle = (float)(fRandom * (2.0 * Math.PI) + 0.0);
        Game.OffsetXZ(ref dest.Position, fAngle, 250.0f);
        nav.ResolveMove(0, 1, ref place, ref dest);
        wRegion = dest.Region.Value;
        pos = dest.Position;
        return true;
    }

    /// <summary>sub_61FF80 (WriteGuildListToStream): {16, FortressID, BYTE count, the owner guilds}.</summary>
    public void WriteGuildListToStream(Msg msg)
    {
        msg.WriteByte(NotifyGuildList);
        msg.WriteUInt32(FortressID);
        msg.WriteByte(unchecked((byte)_ownerGuilds.Count));
        foreach (uint dwGuildID in _ownerGuilds)
            msg.WriteUInt32(dwGuildID);
    }

    /// <summary>
    /// sub_6204E0 (EndRankBuff): the buff of the player's battle rank (its record's CurRank, the
    /// rank's BindedSkillID) ends; nothing without a record or a rank.
    /// </summary>
    public void EndRankBuff(Game game, PlayerCharacter pc)
    {
        if (!_battleRecords.TryGetValue(pc.CharID, out InstanceSiegeFortressBattleRecord? record))
            return;
        byte byRank = record.CurRank;
        if (byRank == 0)
            return;
        IReadOnlyList<RefSiegeFortressBattleRank> ranks = game.Services.RefData.SiegeFortressBattleRanks;
        if (byRank - 1 >= ranks.Count)
        {
            Diagnostics.AssertFail("CReferenceData::GetSiegeFortressBattleRank: rank " + byRank);
            return;
        }
        if (ranks[byRank - 1] is { } rank)
            pc.SkillBlock.FindBuff(unchecked((uint)rank.BindedSkillID), 0)?.End(1);
    }

    /// <summary>
    /// sub_61E620 (UpdateAllStructs): a structure whose saved HP is above its HP (unsigned) is
    /// saved (QUERY_SIEGE_STRUCT_UPDATE without a player); a failed post logs "Failed to Update all
    /// siege struct!!! FortressID : %d, Struct ObjID : %d" and fails (0). 1.
    /// </summary>
    public int UpdateAllStructs(Game game)
    {
        foreach (SiegeStructObject obj in _structs.Values)
        {
            if (unchecked((uint)obj.SavedHP) > unchecked((uint)obj.CurHP) && !PostStructUpdate(game, null, obj, 0))
            {
                Diagnostics.Log(0x2000001, $"Failed to Update all siege struct!!! FortressID : {Rec.FortressID}, Struct ObjID : {obj.Ref?.ID ?? 0}");
                return 0;
            }
        }
        return 1;
    }

    // -- the posts -----------------------------------------------------------------------------------

    // The body of the Initialize_* posts: Init (logged with 0x2000000 on a failure, the job back to
    // its pool), then the post to the overlap task 1.
    private bool PostSubQuery(Game game, object subject, PlayerCharacter? pc, int nKind, long nValue, ushort wValue, string initLog, uint dwLogFlags = 0x2000000)
    {
        SiegeQueryJob job = SiegeQueryJob.Create(Manager, game);
        if (!job.Init(subject, pc, nKind, FortressID, nValue, wValue))
        {
            Diagnostics.Log(dwLogFlags, initLog);
            job.ReturnToPool();
            return false;
        }
        return Manager.PostQuery(job);
    }

    /// <summary>
    /// Initialize_13 (SpawnGuard): QUERY_SIEGE_OBJECT_ADD of a new object (the fortress, the owner
    /// guild, the reference, its HP, the place, the angle and the owner level; "Initialize():
    /// Failed To Initialize AQ_Siege::QUERY_SIEGE_OBJECT_ADD").
    /// </summary>
    public bool SpawnGuard(Game game, Vector3 pos, PlayerCharacter? pc, uint dwGuildID, uint dwRefObjID, uint dwMaxHP,
                           ushort wRegion, float fAngle, byte byLevel)
    {
        SiegeObjectRequest request = new()
        {
            FortressID = FortressID,
            OwnerGuildID = dwGuildID,
            RefObjID = dwRefObjID,
            HP = unchecked((int)dwMaxHP),
            Region = wRegion,
            PosX = pos.X,
            PosY = pos.Y,
            PosZ = pos.Z,
            Direction = fAngle,
            OwnerLevel = byLevel,
        };
        return PostSubQuery(game, request, pc, SiegeQueryJob.KindObjectAdd, 0, 0,
            "Initialize(): Failed To Initialize AQ_Siege::QUERY_SIEGE_OBJECT_ADD", 0x2000001);
    }

    /// <summary>
    /// Initialize_20 (BuildStruct): QUERY_SIEGE_STRUCT_ADD of a new structure of the spot (state 0,
    /// MakeDate now; "Initialize(): Failed To Initialize AQ_Siege::QUERY_SIEGE_STRUCT_ADD").
    /// </summary>
    public bool BuildStruct(Game game, PlayerCharacter? pc, uint dwGuildID, uint dwSpotID, uint dwRefObjID, uint dwMaxHP)
    {
        SiegeStructRequest request = new()
        {
            FortressID = FortressID,
            OwnerGuildID = dwGuildID,
            RefEventStructID = dwSpotID,
            RefObjID = dwRefObjID,
            HP = unchecked((int)dwMaxHP),
            State = 0,
            MakeDate = DBTimestamp.FromDateTime(game.LocalNow()),
        };
        return PostSubQuery(game, request, pc, SiegeQueryJob.KindStructAdd, 0, 0,
            "Initialize(): Failed To Initialize AQ_Siege::QUERY_SIEGE_STRUCT_ADD");
    }

    /// <summary>
    /// Initialize_23 (AddRequest): QUERY_SIEGE_STRUCT_UPGRADE of the request with the value
    /// ("Initialize(): Failed To Initialize AQ_Siege::QUERY_SIEGE_STRUCT_UPGRADE").
    /// </summary>
    public bool AddRequest(Game game, PlayerCharacter? pc, SiegeStructRequest request, byte byValue) =>
        PostSubQuery(game, request, pc, SiegeQueryJob.KindStructUpgrade, byValue, 0,
            "Initialize(): Failed To Initialize AQ_Siege::QUERY_SIEGE_STRUCT_UPGRADE");

    /// <summary>
    /// Initialize_14 (PostObjectRemove): QUERY_SIEGE_OBJECT_REMOVE of the object ("CSiegeFortress::
    /// RemoveSiegeObject pGObjFortressObject is NULL! (%d)" without one).
    /// </summary>
    public bool PostObjectRemove(Game game, uint dwObjectID, PlayerCharacter? pc)
    {
        if (FindObject(dwObjectID) is not { } obj)
        {
            Diagnostics.Log(0x2000001, $"CSiegeFortress::RemoveSiegeObject pGObjFortressObject is NULL! ({unchecked((int)dwObjectID)})");
            return false;
        }
        return PostSubQuery(game, obj, pc, SiegeQueryJob.KindObjectRemove, 0, 0,
            "Initialize(): Failed To Initialize AQ_Siege::QUERY_SIEGE_OBJECT_REMOVE");
    }

    /// <summary>Initialize_15 (PostObjectUpdate): QUERY_SIEGE_OBJECT_UPDATE of the object.</summary>
    public bool PostObjectUpdate(Game game, SiegeObject obj) =>
        PostSubQuery(game, obj, null, SiegeQueryJob.KindObjectUpdate, 0, 0,
            "Initialize(): Failed To Initialize AQ_Siege::QUERY_SIEGE_OBJECT_UPDATE");

    /// <summary>Initialize_21 (PostStructRemove): QUERY_SIEGE_STRUCT_REMOVE of the spot's structure (asserted without one).</summary>
    public bool PostStructRemove(Game game, uint dwSpotID, PlayerCharacter? pc)
    {
        if (FindStruct(dwSpotID) is not { } obj)
        {
            Diagnostics.AssertFail("CSiegeFortress::PostStructRemove: no structure " + dwSpotID);
            return false;
        }
        return PostSubQuery(game, obj, pc, SiegeQueryJob.KindStructRemove, 0, 0,
            "Initialize(): Failed To Initialize AQ_Siege::QUERY_SIEGE_STRUCT_REMOVE");
    }

    /// <summary>Initialize_22 (PostStructUpdate): QUERY_SIEGE_STRUCT_UPDATE of the structure with the value (12 repair, 21 state, 0 save).</summary>
    public bool PostStructUpdate(Game game, PlayerCharacter? pc, SiegeStructObject obj, byte byValue) =>
        PostSubQuery(game, obj, pc, SiegeQueryJob.KindStructUpdate, byValue, 0,
            "Initialize(): Failed To Initialize AQ_Siege::QUERY_SIEGE_STRUCT_UPDATE");

    /// <summary>sub_62A330 (FindStoneState): the stone state of the guild, null without one.</summary>
    public InstanceSiegeFortressStoneState? FindStoneState(uint dwGuildID)
    {
        foreach (InstanceSiegeFortressStoneState state in _stoneStates)
        {
            if (unchecked((uint)state.GuildID) == dwGuildID)
                return state;
        }
        return null;
    }

    /// <summary>
    /// 0x622460 (PostStoneStateAdd): a new stone state (table 0x2B) of the player's guild with
    /// the damage, QUERY_SIEGE_STONE_STATE_ADD; it joins the list once posted, else the record goes
    /// back to its table.
    /// </summary>
    public bool PostStoneStateAdd(Game game, int nDamage, PlayerCharacter pc)
    {
        if (Manager.Store.CreateRecord<InstanceSiegeFortressStoneState>(ShardTableSlot.SiegeFortressStoneState) is not { } record)
        {
            Diagnostics.AssertFail("CSiegeFortress::PostStoneStateAdd: no record");
            return false;
        }
        record.FortressID = Rec.FortressID;
        record.GuildID = unchecked((int)pc.GuildID);
        record.AccumulateDamage = nDamage;
        if (PostSubQuery(game, record, null, SiegeQueryJob.KindStoneStateAdd, 0, 0,
                "Initialize(): Failed To Initialize AQ_Siege::QUERY_SIEGE_STONE_STATE_ADD"))
        {
            _stoneStates.Add(record);
            return true;
        }
        Manager.Store.FreeRecord(ShardTableSlot.SiegeFortressStoneState, record);
        return false;
    }

    /// <summary>Initialize_19 (PostStoneStateUpdate): QUERY_SIEGE_STONE_STATE_UPDATE of the stone state.</summary>
    public bool PostStoneStateUpdate(Game game, InstanceSiegeFortressStoneState state) =>
        PostSubQuery(game, state, null, SiegeQueryJob.KindStoneStateUpdate, 0, 0,
            "Initialize(): Failed To Initialize AQ_Siege::QUERY_SIEGE_STONE_STATE_UPDATE");

    /// <summary>Initialize_9 (PostItemForgeUpdate): QUERY_SIEGE_ITEM_FORGE_UPDATE of the forge.</summary>
    public bool PostItemForgeUpdate(Game game, InstanceSiegeFortressItemForge forge) =>
        PostSubQuery(game, forge, null, SiegeQueryJob.KindItemForgeUpdate, 0, 0,
            "Initialize(): Failed To Initialize AQ_Siege::QUERY_SIEGE_ITEM_FORGE_UPDATE");

    /// <summary>0x621D40 (PostItemForgeRemove): QUERY_SIEGE_ITEM_FORGE_REMOVE of the forge of the item; false without one.</summary>
    public bool PostItemForgeRemove(Game game, PlayerCharacter? pc, int nItemRefID)
    {
        foreach (InstanceSiegeFortressItemForge forge in _itemForges)
        {
            if (forge.ItemRefID == nItemRefID)
                return PostSubQuery(game, forge, pc, SiegeQueryJob.KindItemForgeRemove, 0, 0,
                    "Initialize(): Failed To Initialize AQ_Siege::QUERY_SIEGE_ITEM_FORGE_REMOVE");
        }
        return false;
    }

    /// <summary>Initialize_12 (PostItemForgeCollect): QUERY_SIEGE_ITEM_FORGE_COLLECT of the forge with the count.</summary>
    public bool PostItemForgeCollect(Game game, PlayerCharacter? pc, InstanceSiegeFortressItemForge forge, ushort wValue) =>
        PostSubQuery(game, forge, pc, SiegeQueryJob.KindItemForgeCollect, 0, wValue,
            "Initialize(): Failed To Initialize AQ_Siege::QUERY_SIEGE_ITEM_FORGE_COLLECT");

    /// <summary>
    /// Initialize_10 (PostItemForgeAdd): a new forge (table 0x27: the item, the amount, the start,
    /// not finished, the finish) posted as QUERY_SIEGE_ITEM_FORGE_ADD with the gold (low DWORD) and
    /// the GP (high DWORD); the record goes back to its table when it is not posted.
    /// </summary>
    public bool PostItemForgeAdd(Game game, DBTimestamp finish, PlayerCharacter? pc, uint dwItemRefID, ushort wAmount,
                                 DBTimestamp start, uint dwGold, uint dwGP)
    {
        if (Manager.Store.CreateRecord<InstanceSiegeFortressItemForge>(ShardTableSlot.SiegeFortressItemForge) is not { } record)
        {
            Diagnostics.AssertFail("CSiegeFortress::PostItemForgeAdd: no record");
            return false;
        }
        record.FortressID = Rec.FortressID;
        record.ItemRefID = unchecked((int)dwItemRefID);
        record.Amount = unchecked((short)wAmount);
        record.StartDate = start;
        record.Finished = 0;
        record.FinishDate = finish;
        long nValue = (long)dwGP << 32 | dwGold;
        if (PostSubQuery(game, record, pc, SiegeQueryJob.KindItemForgeAdd, nValue, 0,
                "Initialize(): Failed To Initialize AQ_Siege::QUERY_SIEGE_ITEM_FORGE_ADD"))
            return true;
        Manager.Store.FreeRecord(ShardTableSlot.SiegeFortressItemForge, record);
        return false;
    }

    /// <summary>
    /// sub_61DAC0 (FindItemForge): the first forge whose item is (<paramref name="bTypeMatch"/>) or
    /// is not of TypeID 3-3-3-2 (more than 2 forges assert; an unknown item asserts and is
    /// skipped).
    /// </summary>
    public InstanceSiegeFortressItemForge? FindItemForge(ReferenceData refData, bool bTypeMatch)
    {
        if (_itemForges.Count > 2)
            Diagnostics.AssertFail("CSiegeFortressCommon::FindItemForge: forges " + _itemForges.Count);
        foreach (InstanceSiegeFortressItemForge forge in _itemForges)
        {
            if (refData.FindRefObj(forge.ItemRefID) is not { } refObj)
            {
                Diagnostics.AssertFail("CSiegeFortressCommon::FindItemForge: item " + forge.ItemRefID);
                continue;
            }
            ushort wTypeID = refObj.TypeID;
            bool bMatch = (wTypeID & 2) == 0 && (wTypeID & 0x1C) == 0x0C && (wTypeID & 0x60) == 0x60
                          && (wTypeID & 0x780) == 0x180 && (wTypeID & 0xF800) == 0x1000;
            if (bMatch == bTypeMatch)
                return forge;
        }
        return null;
    }

    /// <summary>
    /// sub_627F50 (SiegeFortressItemForge::CheckFinished): a forge not finished whose FinishDate has
    /// come becomes finished (true).
    /// </summary>
    public static bool CheckFinished(InstanceSiegeFortressItemForge forge, DateTime now)
    {
        if (forge.Finished != 0)
            return false;
        if (!(now >= ToDateTime(forge.FinishDate)))
            return false;
        if (forge.Finished != 1)
            forge.Finished = 1;
        return true;
    }

    /// <summary>
    /// sub_61E5C0 (CheckItemForges): the forge of another type, then the one of TypeID 3-3-3-2,
    /// when finished, are saved (PostItemForgeUpdate); the result of the second.
    /// </summary>
    public bool CheckItemForges(Game game)
    {
        DateTime now = game.LocalNow();
        ReferenceData refData = game.Services.RefData;
        if (FindItemForge(refData, false) is { } other && CheckFinished(other, now))
            PostItemForgeUpdate(game, other);
        if (FindItemForge(refData, true) is not { } forge)
            return false;
        if (!CheckFinished(forge, now))
            return false;
        return PostItemForgeUpdate(game, forge);
    }

    /// <summary>
    /// sub_61DC20 / sub_61DE10 (WriteItemForgeInfo0 / 1, SiegeFortress_WriteItemForgeInfo): the
    /// forge of the kind (<see cref="FindItemForge"/>): BYTE 0 without one; else {1, DWORD
    /// ItemRefID, WORD amount, BYTE finished, QWORD the seconds to the finish (0 once finished)}.
    /// </summary>
    public void WriteItemForgeInfo(Game game, Msg msg, bool bForgeKind)
    {
        if (FindItemForge(game.Services.RefData, bForgeKind) is not { } forge)
        {
            msg.WriteByte(0);
            return;
        }
        long nRemain = 0;
        if (forge.Finished == 0)
        {
            DateTime now = game.LocalNow();
            DateTime current = new(now.Year, now.Month, now.Day, now.Hour, now.Minute, now.Second);
            nRemain = (long)(ToDateTime(forge.FinishDate) - current).TotalSeconds;
        }
        msg.WriteByte(1);
        msg.WriteUInt32(unchecked((uint)forge.ItemRefID));
        msg.WriteUInt16(unchecked((ushort)forge.Amount));
        msg.WriteByte(forge.Finished);
        msg.WriteUInt64(unchecked((ulong)nRemain));
    }

    /// <summary>sub_62A220 (RemoveItemForge): the forge leaves the list and goes back to its table.</summary>
    public void RemoveItemForge(InstanceSiegeFortressItemForge forge)
    {
        if (_itemForges.Remove(forge))
            Manager.Store.FreeRecord(ShardTableSlot.SiegeFortressItemForge, forge);
    }

    /// <summary>sub_627FF0 (SiegeFortressItemForge::TakeAmount): the amount goes down by the count; false when it is less.</summary>
    public static bool TakeAmount(InstanceSiegeFortressItemForge forge, ushort wCount)
    {
        ushort wAmount = unchecked((ushort)forge.Amount);
        if (wAmount < wCount)
            return false;
        forge.Amount = unchecked((short)(wAmount - wCount));
        return true;
    }
}
