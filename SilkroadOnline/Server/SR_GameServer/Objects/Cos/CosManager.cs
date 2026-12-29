using System.Numerics;
using JmxVsro.BSNet;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Items.Enchant;
using JmxVsro.GameServer.Login;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.GameServer.Objects.Cos;

/// <summary>
/// An entry of the COS manager (COSData): the COS and the summon item it came from.
/// </summary>
/// <remarks>
/// The original keeps the game ID of the item (m_dwItemID) and looks the item up; the C# items
/// have no game IDs, so the entry keeps the item itself (null for a COS without one).
/// </remarks>
public sealed class CosEntry(CosObject cos, CosSummonerItem? item)
{
    /// <summary>+0C m_pCOS: the COS.</summary>
    public CosObject Cos { get; } = cos;
    /// <summary>+10 m_dwItemID: the summon item, null without one.</summary>
    public CosSummonerItem? Item { get; } = item;
}

/// <summary>
/// The COS of a player (CGObjPC_COSManager, GObjPC_COSManager.cpp; 0x70 bytes at CGObjPC +0x1CE8):
/// the vehicle it rides, the data of the COS to spawn again, the cart, the other COS and the
/// monsters that follow the player.
/// </summary>
/// <remarks>
/// The positioner (+04) is only reset by the original; it is not kept. The character data pool
/// (s_CharDataPool) is not kept: the data are objects. The manager is a member of its player: it
/// has its owner from the start (the original sets it in Initialize, asserting a second one), and
/// <see cref="Release"/> clears it as in the original.
/// </remarks>
public sealed partial class CosManager(PlayerCharacter owner)
{
    // The distance limits of CanMoveBy (dbl_B45C68 / flt_B45C40) and the spawn offset of the pets
    // and mercenaries (flt_B45B20).
    private const double CartMoveLimit = 1000.0;
    private const float MonsterMoveLimit = 300.0f;
    private const float PetSpawnDistance = 20.0f;

    /// <summary>The tactics a COS without one of its reference takes (FindTactics (1001)).</summary>
    public const uint DefaultTacticsID = 1001;

    /// <summary>The spawn of a COS to its owner (0x30C8: the COS data mode 1, the slot of a pet's item).</summary>
    public const ushort MsgCosSpawn = 0x30C8;

    // The log texts of SpawnLoaded (byte_AF6140 / byte_AF6174 / byte_AF6194), EUC-KR in the original:
    // the pet data is still there, the COS / the pet could not be made ([name, ID] of the record).
    private const string PetDataLeftText = "\uC528\uBC14! \uC65C \uD3AB \uB370\uC774\uD130\uAC00 \uC544\uC9C1\uAE4C\uC9C0 \uB0A8\uC544\uC788\uB294\uAC70\uC57C![{0}, {1}]";
    private const string CosFailedText = "\uC528\uBC14! COS \uC0DD\uC131 \uC2E4\uD328! [{0}, {1}]";
    private const string PetFailedText = "\uC528\uBC14! PET \uC0DD\uC131 \uC2E4\uD328! [{0}, {1}]";

    private readonly SortedDictionary<uint, CosEntry> _carts = [];
    private readonly SortedDictionary<uint, CosEntry> _cos = [];
    private readonly SortedDictionary<uint, CosObject> _monsters = [];

    /// <summary>+04 m_Positioner: the places of the pets and mercenaries around the player (reset by <see cref="Initialize"/> with data).</summary>
    public Positioner Positioner { get; } = new();
    /// <summary>+2C m_pOwner: the player, null before <see cref="Initialize"/> and after <see cref="Release"/>.</summary>
    public PlayerCharacter? Owner { get; private set; } = owner;

    /// <summary>+30 m_pRide: the COS the owner rides, null without one.</summary>
    public CosObject? Ride { get; private set; }

    /// <summary>+34 m_mapLoadedData: the vehicles, carts and mercenaries of the loaded data (by COS ID).</summary>
    public SortedDictionary<uint, CosData> LoadedData { get; } = [];

    /// <summary>+40 m_mapPetData: the pets to call again (by COS ID; CGObjPC::AddPetData).</summary>
    public SortedDictionary<uint, CosData> PetData { get; } = [];

    /// <summary>+4C m_mapCart: the cart (by game ID).</summary>
    public IReadOnlyDictionary<uint, CosEntry> Carts => _carts;

    /// <summary>+58 m_mapCOS: the other COS (by game ID).</summary>
    public IReadOnlyDictionary<uint, CosEntry> CosEntries => _cos;

    /// <summary>+64 m_mapMonster: the monsters that follow the owner (by reference object ID).</summary>
    public IReadOnlyDictionary<uint, CosObject> Monsters => _monsters;

    /// <summary>
    /// CGObjPC_COSManager::Initialize (sub_4F9DC0, CGObjPC::vf212): the owner (another one than the
    /// player the manager was made for asserts), no ride; with data the pet data is emptied and the vehicles (TypeID4 1), carts (2) and
    /// mercenaries (5) leave the list for <see cref="LoadedData"/>. Always true.
    /// </summary>
    /// <remarks>The reference objects of the records are resolved first (the original's loader did).</remarks>
    public bool Initialize(PlayerCharacter owner, List<CosData> data, ReferenceData refData)
    {
        if (Owner != null && !ReferenceEquals(Owner, owner))
            Diagnostics.AssertFail("CGObjPC_COSManager::Initialize: an owner");
        Owner = owner;
        Ride = null;
        if (data.Count == 0)
            return true;
        PetData.Clear();
        Positioner.Reset();
        foreach (CosData entry in data)
        {
            if (entry.Record.RefObj == null)
                entry.Record.ResolveRefObj(refData);
        }
        for (int i = 0; i < data.Count; ++i)
        {
            ushort wTypeID = data[i].Record.RefObj?.TypeID ?? 0;
            if (RefTypeID.Is(wTypeID, 1, 1, 2, 3, 1) || RefTypeID.Is(wTypeID, 1, 1, 2, 3, 2) || RefTypeID.Is(wTypeID, 1, 1, 2, 3, 5))
            {
                LoadedData[unchecked((uint)data[i].Record.ID)] = data[i];
                data.RemoveAt(i--);
            }
        }
        return true;
    }

    /// <summary>
    /// CGObjPC_COSManager::Release (sub_4F9FA0, CGObjPC::vf214): no owner and no ride, the pet data
    /// emptied, the records of the loaded data released, the entries of the COS and the cart
    /// dropped (the COS stay; the monsters are kept).
    /// </summary>
    public void Release()
    {
        Owner = null;
        Ride = null;
        PetData.Clear();
        foreach (CosData data in LoadedData.Values)
            PlayerCharacter.FreeCosData(data);
        LoadedData.Clear();
        _cos.Clear();
        _carts.Clear();
    }

    /// <summary>
    /// CGObjPC_COSManager::RemoveAll (sub_4FA1F0): the COS leave the player. With reason 4 the
    /// vehicles are released (kind 1); a cart despawns while the owner is dead (life state 2);
    /// every other COS and monster leaves its owner.
    /// </summary>
    public void RemoveAll(Game game, byte byReason)
    {
        if (Owner == null)
            Diagnostics.AssertFail("CGObjPC_COSManager::RemoveAll: no owner");
        if (_cos.Count == 0 && _carts.Count == 0 && _monsters.Count == 0)
            return;

        foreach (CosEntry entry in _cos.Values.ToList())
        {
            if (byReason == 4 && entry.Cos.IsVehicle)
                ReleaseCos(game, entry, false, 1);
            else
                entry.Cos.DetachFromOwner(game);
        }
        _cos.Clear();

        foreach (CosEntry entry in _carts.Values.ToList())
        {
            if (!entry.Cos.IsCart)
                Diagnostics.AssertFail("CGObjPC_COSManager::RemoveAll: not a cart");
            // The despawn releases the cart through its owner (CGObjCOS::DieDefault -> ReleaseCOSByID).
            if (Owner?.LifeState == 2)
                entry.Cos.Despawn(game);
            else
                entry.Cos.DetachFromOwner(game);
        }
        _carts.Clear();

        foreach (CosObject monster in _monsters.Values.ToList())
            monster.DetachFromOwner(game);
        _monsters.Clear();
    }

    /// <summary>
    /// CGObjPC_COSManager::SpawnLoaded (sub_4FA430): the COS of the loaded data are spawned (a pet
    /// there is logged and released; a vehicle is mounted when the owner rides none), then the
    /// pets of <see cref="PetData"/> next to their item; both maps are emptied. A COS that cannot
    /// be made is logged and its records released.
    /// </summary>
    public void SpawnLoaded(Game game)
    {
        if (Owner is not { } owner)
        {
            Diagnostics.AssertFail("CGObjPC_COSManager::SpawnLoaded: no owner");
            return;
        }

        foreach (CosData data in LoadedData.Values)
        {
            InstanceCOS record = data.Record;
            if (record.RefObj is not RefObjChar refChar || InstanceRecordUtil.IsCOSTypeID4_3or4(refChar.TypeID))
            {
                Diagnostics.Log(0x2000000, string.Format(PetDataLeftText, record.GetName(), record.ID));
                PlayerCharacter.FreeCosData(data);
                continue;
            }
            CosObject? cos = SpawnCos(game, refChar, data, 0xFF);
            if (cos != null)
            {
                AddCos(game, new CosEntry(cos, data.Summoner));
                if (cos.CanBeVehicle && Ride == null)
                    owner.MountCos(game, cos.GameID, out _);
            }
            else
            {
                Diagnostics.Log(0x2000000, string.Format(CosFailedText, record.GetName(), record.ID));
                PlayerCharacter.FreeCosData(data);
            }
        }
        LoadedData.Clear();

        foreach (CosData data in PetData.Values)
        {
            InstanceCOS record = data.Record;
            if (!InstanceRecordUtil.IsCOSTypeID4_3or4(record.RefObj?.TypeID ?? 0))
                Diagnostics.AssertFail("CGObjPC_COSManager::SpawnLoaded: not a pet");
            if ((record.State & 1) == 0 || (record.State & 2) == 0)
                Diagnostics.AssertFail("CGObjPC_COSManager::SpawnLoaded: the pet state");
            byte bySlot = 0xFF;
            if (data.Summoner == null || (bySlot = owner.Inventory.FindItemSlotFrom(data.Summoner, 13)) == 0xFF)
                Diagnostics.AssertFail("CGObjPC_COSManager::SpawnLoaded: the pet's item");
            CosObject? cos = record.RefObj is RefObjChar refChar ? SpawnCos(game, refChar, data, bySlot) : null;
            if (cos != null)
            {
                AddCos(game, new CosEntry(cos, data.Summoner));
            }
            else
            {
                Diagnostics.Log(0x2000000, string.Format(PetFailedText, record.GetName(), record.ID));
                PlayerCharacter.FreeCosData(data);
            }
        }
        PetData.Clear();
    }

    /// <summary>
    /// sub_4FA7F0 (AddCOS): the cart goes to the carts (asserted to be the only one; a cart with
    /// trade goods makes the owner a trader of the game: CGame::AddCaravan, UpdateTraderState(1, 0)), the others to the COS.
    /// </summary>
    public void AddCos(Game game, CosEntry entry)
    {
        if (entry.Cos.IsCart)
        {
            if (_carts.Count != 0)
                Diagnostics.AssertFail("CGObjPC_COSManager::AddCOS: a second cart");
            _carts[entry.Cos.GameID] = entry;
            if (entry.Cos.HasTradeItem() && Owner != null)
            {
                game.AddCaravan(Owner.GameID);
                Owner.UpdateTraderState(game, true, 0);
            }
        }
        else
        {
            _cos[entry.Cos.GameID] = entry;
        }
    }

    /// <summary>
    /// The slot of the entry's item in the owner's inventory (from slot 13), 0xFF without the item
    /// (CGame::FindObjectByID of m_dwItemID, then FindItemSlotFrom).
    /// </summary>
    private byte FindItemSlot(CosSummonerItem? item) =>
        item != null && Owner != null ? Owner.Inventory.FindItemSlotFrom(item, 13) : (byte)0xFF;

    /// <summary>
    /// CGObjPC_COSManager::ReleaseCOS (sub_4FA8B0): the summon item gets the state (kind 1: 1, 4: 3,
    /// else 4); kind 8 clears state bits 0 and 1. Kinds 1 (delete) and 8 (store) post a COS job
    /// (false when it cannot be posted), other kinds assert. Then the COS leaves
    /// (<see cref="OnCosLeave"/>); true.
    /// </summary>
    public bool ReleaseCos(Game game, CosEntry entry, bool bKeepCos, byte byKind)
    {
        if (Owner is not { } owner)
            return false;
        byte bySlot = FindItemSlot(entry.Item);
        if (bySlot != 0xFF)
            InventoryOps.SendItemChange(owner, bySlot, 0x40, byKind switch { 1 => 1, 4 => 3, _ => 4 }, 0);

        InstanceCOS record = entry.Cos.Record;
        if (byKind == 8)
        {
            byte byState = record.State;
            if ((byState & 1) != 0)
                byState ^= 1;
            if ((byState & 2) != 0)
                byState ^= 2;
            record.State = byState;
        }

        switch (byKind)
        {
            case 1:
            {
                CosJob job = new(game);
                if (!job.InitDelete(owner, entry.Item, unchecked((uint)entry.Cos.ID64)) || !game.PostTimedJob(job))
                    return false;
                break;
            }
            case 8:
            {
                CosJob job = new(game);
                if (!job.InitChangeState(CosJobKind.ChangeState8, owner, record.State, entry) || !game.PostTimedJob(job))
                    return false;
                break;
            }
            default:
                Diagnostics.AssertFail("CGObjPC_COSManager::ReleaseCOS: kind " + byKind);
                break;
        }

        OnCosLeave(game, entry, bKeepCos);
        return true;
    }

    /// <summary>
    /// CGObjPC_COSManager::PostLoadJob (sub_4FAA60, CGObjPC::vf330): a COS job of kind 3 (load) for
    /// the COS ID and its item; false when it cannot be posted.
    /// </summary>
    public bool PostLoadJob(Game game, uint dwCosID, CosSummonerItem item)
    {
        if (Owner is not { } owner)
            return false;
        CosJob job = new(game);
        return job.InitLoad(owner, dwCosID, item) && game.PostTimedJob(job);
    }

    /// <summary>
    /// CGObjPC_COSManager::StoreCOS (sub_4FAAB0): the pet goes back into its item: the item state 3,
    /// state bit 1 cleared (its dirty bit too: the job writes the state), a job of kind 4, the COS
    /// leaves and its entry is removed, the job posted and logged (0xD4). False when the job fails.
    /// </summary>
    public bool StoreCos(Game game, CosEntry entry)
    {
        if (Owner is not { } owner)
            return false;
        byte bySlot = FindItemSlot(entry.Item);
        if (bySlot != 0xFF)
            InventoryOps.SendItemChange(owner, bySlot, 0x40, 3, 0);
        uint dwRefObjID = entry.Cos.RefObjID;
        string name = entry.Cos.Record.GetName();
        uint dwGameID = entry.Cos.GameID;

        InstanceCOS record = entry.Cos.Record;
        byte byState = record.State;
        if ((byState & 2) == 0)
        {
            Diagnostics.AssertFail("CGObjPC_COSManager::StoreCOS: not called");
        }
        else
        {
            byState ^= 2;
            record.State = byState;
            record.ClearDirty(CosRecordGroup.State);
        }

        CosJob job = new(game);
        if (!job.InitChangeState(CosJobKind.ChangeState, owner, byState, entry))
        {
            Diagnostics.AssertFail("CGObjPC_COSManager::StoreCOS: the job");
            return false;
        }
        OnCosLeave(game, entry, false);
        RemoveData(dwGameID);
        if (!game.PostTimedJob(job))
            return false;
        game.Services.Log.LogChar(name, owner, 0xD4, dwRefObjID, 0);
        return true;
    }

    /// <summary>
    /// CGObjPC_COSManager::RequestRename (sub_4FAD20): the naming job (kind 9) of a COS without a
    /// name; <paramref name="wError"/> 3 without the COS, 5 for a named one.
    /// </summary>
    public bool RequestRename(Game game, uint dwGameID, string name, ref ushort wError)
    {
        if (FindData(dwGameID) is not { } entry)
        {
            wError = 3;
            return false;
        }
        if (entry.Cos.Record.CharName.Length != 0)
        {
            wError = 5;
            return false;
        }
        if (Owner is not { } owner)
            return false;
        CosJob job = new(game);
        return job.InitNaming(owner, name, entry) && game.PostTimedJob(job);
    }

    /// <summary>
    /// CGObjPC_COSManager::SetPetOption (sub_4FADC0): the option of a gold pet (kind 1) or a silk pet
    /// (2) of the COS, saved by a brutal query (group 10). 1 when posted, 3 for a wrong COS, 2
    /// otherwise (an unknown kind asserts).
    /// </summary>
    public ushort SetPetOption(Game game, uint dwOption, uint dwGameID, byte byKind)
    {
        if (!_cos.TryGetValue(dwGameID, out CosEntry? entry))
            return 3;
        CosObject cos = entry.Cos;
        switch (byKind)
        {
            case 1:
                if (!cos.IsGoldPet)
                    return 3;
                break;
            case 2:
                if (!cos.IsSilkPet)
                    return 3;
                break;
            default:
                Diagnostics.AssertFail("CGObjPC_COSManager::SetPetOption: kind " + byKind);
                return 2;
        }
        cos.Record.PetOption = unchecked((int)dwOption);
        if (cos.Record.BuildUpdate(out string sql, CosRecordGroup.PetOption) == 0 || sql.Length == 0)
            return 2;
        return game.PostTimedJobBrutalQuery(sql) ? (ushort)1 : (ushort)2;
    }

    /// <summary>
    /// CGObjPC_COSManager::SpawnCOS (sub_4FBAE0): the COS of the reference at the owner's place and
    /// move angle (the pets and mercenaries 20 away) with the data and the tactics of the reference
    /// (1001 without one); it follows its owner, a COS that is no mercenary is observed by the
    /// owner's relation (1; a pet 2, a silk pet 3; mask 6), the owner gets 0x30C8 (the COS data,
    /// mode 1; a pet adds the slot of its item). Null on failure.
    /// </summary>
    /// <remarks>
    /// After 0x30C8 a pet's timed job manager (slot 374) takes the data's jobs (null when that
    /// fails) and starts them; the other COS have no manager.
    /// </remarks>
    public CosObject? SpawnCos(Game game, RefObjChar refChar, CosData data, byte bySlot)
    {
        if (Owner is not { } owner)
        {
            Diagnostics.AssertFail("CGObjPC_COSManager::SpawnCOS: no owner");
            return null;
        }
        NavPlace place = owner.Place;
        float fAngle = owner.Movement.MoveAngle;
        ushort wTypeID = refChar.TypeID;
        float fDistance = InstanceRecordUtil.IsCOSTypeID4_3or4(wTypeID) || RefTypeID.IsGuildMercenary(wTypeID) ? PetSpawnDistance : 0f;
        RefTactics? tactics = game.AI.FindForRef(refChar, false)
                              ?? game.Services.RefData.Tactics.GetValueOrDefault(DefaultTacticsID);
        if (game.SpawnMonster(place, owner.WorldID, owner.LayerID, refChar, null, tactics, fAngle, fDistance, 0,
                              out _, true, owner, data) is not CosObject cos)
            return null;

        cos.FollowOwner();
        if (!cos.IsMercenary)
        {
            int nIndex = cos.IsPet ? (cos.IsGoldPet ? 2 : 3) : 1;
            owner.Relations.GetRelation(nIndex)?.Observe(cos, 6, -1);
        }

        Msg? msg = owner.AllocClientMsg(MsgCosSpawn);
        if (msg != null)
        {
            // The original writes into the packet (g_PCDataStream): the record and the whole inventory.
            ByteStream stream = new(SpawnWriter.StreamCapacity);
            cos.WriteData(stream, 1);
            msg.WriteBytes(stream.Data);
            if (InstanceRecordUtil.IsCOSTypeID4_3or4(wTypeID))
            {
                if (bySlot == 0xFF)
                    Diagnostics.AssertFail("CGObjPC_COSManager::SpawnCOS: no item slot");
                msg.WriteByte(bySlot);
            }
            owner.SendClientMsg(msg);
        }
        if (cos is PetObject pet)
        {
            if (!pet.TimedJobMgr.Init(game, pet, data.TimedJobs))
                return null;
            pet.TimedJobMgr.Start(game);
        }
        return cos;
    }

    /// <summary>
    /// sub_4FBDD0 (OnCOSLeave): the owner gets off a ridden COS (asserted when it does not ride);
    /// without <paramref name="bKeepCos"/> the COS leaves its owner. 1.
    /// </summary>
    public byte OnCosLeave(Game game, CosEntry entry, bool bKeepCos)
    {
        if (Ride != null && ReferenceEquals(Ride, entry.Cos))
        {
            if (Owner?.IsRiding != true)
                Diagnostics.AssertFail("CGObjPC_COSManager::OnCOSLeave: not riding");
            Owner?.DismountCos(game, out _);
        }
        if (!bKeepCos)
            entry.Cos.DetachFromOwner(game);
        return 1;
    }

    /// <summary>
    /// CGObjPC_COSManager::ReleaseCOSByID (sub_4FBE20): the entry of the game ID (the cart first) is
    /// removed and released (<see cref="ReleaseCos"/>); false without one or when the release fails.
    /// </summary>
    /// <remarks>The entry of a failed release is dropped (the original erases it first and loses it).</remarks>
    public bool ReleaseCosByID(Game game, uint dwGameID, bool bKeepCos, byte byKind)
    {
        if (_carts.Remove(dwGameID, out CosEntry? entry) || _cos.Remove(dwGameID, out entry))
            return ReleaseCos(game, entry, bKeepCos, byKind);
        return false;
    }

    /// <summary>
    /// sub_4FBED0 (AddPetData, CGObjPC::AddPetData): the pet data joins <see cref="PetData"/>
    /// (asserted and false when its ID is there already).
    /// </summary>
    public bool AddPetData(CosData data)
    {
        uint dwID = unchecked((uint)data.Record.ID);
        if (!PetData.TryAdd(dwID, data))
        {
            Diagnostics.AssertFail("CGObjPC_COSManager::AddPetData: known ID");
            return false;
        }
        return true;
    }

    /// <summary>sub_4FBF40 (FindData): the entry of the game ID (the COS first), null without one.</summary>
    public CosEntry? FindData(uint dwGameID) =>
        _cos.GetValueOrDefault(dwGameID) ?? _carts.GetValueOrDefault(dwGameID);

    /// <summary>sub_4FBFD0 (FindDataByCOSID): the entry whose COS has the COS ID (the COS first), null without one.</summary>
    public CosEntry? FindDataByCosID(uint dwCosID)
    {
        foreach (CosEntry entry in _cos.Values)
        {
            if (entry.Cos.ID64 == dwCosID)
                return entry;
        }
        foreach (CosEntry entry in _carts.Values)
        {
            if (entry.Cos.ID64 == dwCosID)
                return entry;
        }
        return null;
    }

    /// <summary>sub_4FC0C0 (FindCOS): the COS of the game ID (the cart first), null without one.</summary>
    public CosObject? FindCos(uint dwGameID) =>
        (_carts.GetValueOrDefault(dwGameID) ?? _cos.GetValueOrDefault(dwGameID))?.Cos;

    /// <summary>sub_4FC160 (CollectCOS): the cart, the COS and the monsters appended; the count of the list.</summary>
    public int CollectCos(List<CosObject> list)
    {
        foreach (CosEntry entry in _carts.Values)
            list.Add(entry.Cos);
        foreach (CosEntry entry in _cos.Values)
            list.Add(entry.Cos);
        list.AddRange(_monsters.Values);
        return list.Count;
    }

    /// <summary>sub_4FC320 (FindSilkPet): the first silk pet, null without one.</summary>
    public CosObject? FindSilkPet() => _cos.Values.FirstOrDefault(e => e.Cos.IsSilkPet)?.Cos;

    /// <summary>sub_4FC3A0 (RemoveData): the entry of the COS is removed (asserted and 0 without one).</summary>
    public byte RemoveData(uint dwGameID)
    {
        if (!_cos.Remove(dwGameID))
        {
            Diagnostics.AssertFail("CGObjPC_COSManager::RemoveData: no entry");
            return 0;
        }
        return 1;
    }

    /// <summary>
    /// sub_4FC400 (OnCOSCommand): the command for the COS of the ID (the COS first); 0x4406 without
    /// one (the rest of the message is skipped).
    /// </summary>
    public ushort OnCosCommand(Game game, uint dwGameID, Msg msg)
    {
        if (FindData(dwGameID) is { } entry)
            return entry.Cos.OnOwnerCommand(game, msg);
        msg.SkipRemaining();
        return 0x4406;
    }

    /// <summary>
    /// sub_4FC4D0 (Mount): the owner mounts the COS. False with <paramref name="wError"/> 3 (no ID),
    /// 7 (no COS), 2 (casting or the protection wall), 5 (riding), 8 (no vehicle), 10 (a cart while
    /// trading, job state 3), 12 (body mode 6 / 7), 4 (a field / dungeon mix or more than 30 away),
    /// 9 (the move to the COS's place failed).
    /// </summary>
    public bool Mount(uint dwGameID, out ushort wError)
    {
        wError = 0;
        if (Owner is not { } owner)
            return false;
        if (dwGameID == 0)
        {
            wError = 3;
            return false;
        }
        if (FindCos(dwGameID) is not { } cos)
        {
            wError = 7;
            return false;
        }
        if (owner.IsCasting || owner.SkillBlock.ShieldBuff != null)
        {
            wError = 2;
            return false;
        }
        if (owner.RidingFlag == 1 || Ride != null)
        {
            wError = 5;
            return false;
        }
        if (!cos.CanBeVehicle)
        {
            wError = 8;
            return false;
        }
        if (owner.JobState == 3 && cos.IsCart)
        {
            wError = 10;
            return false;
        }
        if (owner.BodyMode is 7 or 6)
        {
            wError = 12;
            return false;
        }
        NavPlace place = cos.Place;
        NavPlace ownerPlace = owner.Place;
        if (place.Region.IsDungeon != ownerPlace.Region.IsDungeon)
        {
            wError = 4;
            return false;
        }
        RegionId.TryOffset(ownerPlace.Position, ownerPlace.Region, place.Position, place.Region, out Vector3 offset);
        if (offset.Length() > 30.0)
        {
            wError = 4;
            return false;
        }
        if (owner.MoveToPlace(place, 0) != 2)
        {
            wError = 9;
            return false;
        }
        Ride = cos;
        return true;
    }

    /// <summary>
    /// sub_4FC6D0 (Dismount): the owner leaves the ride: the ride stops (with the notice), the
    /// riding byte is cleared, the owner takes the ride's speed mode, the ride's command source
    /// starts again (event 10), the owner stops (no notice), no ride. False with
    /// <paramref name="wError"/> 3 (no ride) or 5 (not riding); true with 1.
    /// </summary>
    public bool Dismount(out ushort wError)
    {
        if (Ride is not { } ride || Owner is not { } owner)
        {
            wError = 3;
            return false;
        }
        if (owner.RidingFlag != 1)
        {
            wError = 5;
            return false;
        }
        ride.StopMove(owner.Movement.MoveAngle, true);
        owner.RidingFlag = 0;
        owner.SetSpeedMode(ride.Move.SpeedMode);
        ride.NotifyCmdSource10();
        owner.StopMove(owner.Movement.MoveAngle, false);
        Ride = null;
        wError = 1;
        return true;
    }

    /// <summary>sub_4FD5E0 (StopRide, CGObjPC::vf300): a moving ride stops.</summary>
    public void StopRide(float fAngle, bool bNotify)
    {
        if (Ride is { } ride && ride.Movement.IsMoving)
            ride.StopMove(fAngle, bNotify);
    }

    /// <summary>sub_4FD7E0 (GetRideID): the game ID of the ride, 0 without one.</summary>
    public uint RideID => Ride?.GameID ?? 0;

    /// <summary>sub_4FD820 (SetRideSpeedMode): the speed mode of the ride (asserted without one).</summary>
    public void SetRideSpeedMode(byte byMode)
    {
        if (Ride == null)
        {
            Diagnostics.AssertFail("CGObjPC_COSManager::SetRideSpeedMode: no ride");
            return;
        }
        Ride.SetSpeedMode(byMode);
    }

    /// <summary>
    /// sub_4FC770 (BackupDB, CGObjPC::vf320): the save statements (slot 320) of the COS and the cart,
    /// of all or of the one with the game ID.
    /// </summary>
    public void CollectSaveQueries(List<string> queries, int nParts, uint dwGameID)
    {
        foreach (CosEntry entry in _cos.Values.Concat(_carts.Values))
        {
            if (dwGameID == 0 || entry.Cos.GameID == dwGameID)
                entry.Cos.CollectSaveQueries(queries, nParts);
        }
    }

    /// <summary>sub_4FC880 (SendOwnerState): slot 402 of every COS and cart.</summary>
    public void SendOwnerState(byte byMask)
    {
        foreach (CosEntry entry in _cos.Values)
            entry.Cos.SendOwnerState(byMask);
        foreach (CosEntry entry in _carts.Values)
            entry.Cos.SendOwnerState(byMask);
    }

    /// <summary>
    /// sub_4FC960 (RefreshCartInventory): a cart whose inventory grows with the owner's level sends
    /// 0x30C9 {ID, 2, the new size, the items from the old size to the size}.
    /// </summary>
    /// <remarks>As in the original the inventory keeps its size: the range written is empty.</remarks>
    public void RefreshCartInventory(Game game)
    {
        if (Owner is not { } owner)
        {
            Diagnostics.AssertFail("CGObjPC_COSManager::RefreshCartInventory: no owner");
            return;
        }
        foreach (CosEntry entry in _carts.Values)
        {
            CosObject cos = entry.Cos;
            ItemStorage inventory = cos.Inventory;
            int nOldSize = inventory.Size;
            int nSize = cos.CalcInventorySize(game.Services.RefData, owner.GetMaxLevel());
            if (nSize <= nOldSize)
                continue;
            Msg? msg = owner.AllocClientMsg(CosObject.MsgCosNotice);
            if (msg == null)
                continue;
            msg.WriteUInt32(cos.GameID).WriteByte(2).WriteByte(unchecked((byte)nSize));
            ByteStream stream = new(SpawnWriter.StreamCapacity);
            inventory.WriteRange(stream, nOldSize, inventory.Size, 1);
            msg.WriteBytes(stream.Data);
            owner.SendClientMsg(msg);
        }
    }

    /// <summary>
    /// sub_4FCEF0 (CanSummon): 1 when the COS of the reference may be summoned, else the error: a
    /// vehicle or cart (TypeID4 1 / 2) not with a ride or a cart (0x185C), a cart only for a trader
    /// or thief (job state 1 / 2; 0x1849); a pet (3 / 4) from level 5 and the reference's level
    /// (0x186C), one of a TypeID (0x18A9); a mercenary (5) for a guild from level 3 (5), its master
    /// (0x18BC), with mercenaries (logged, 5), one at a time (0x18C9). Other kinds assert (5).
    /// </summary>
    public ushort CanSummon(Game game, RefObjChar refChar)
    {
        if (Owner is not { } owner)
            return 5;
        ushort wTypeID = refChar.TypeID;
        switch (wTypeID >> 11)
        {
            case 1:
            case 2:
                if (Ride != null || _carts.Count >= 1)
                    return 0x185C;
                if (RefTypeID.Is(wTypeID, 1, 1, 2, 3, 2) && owner.JobState != 1 && owner.JobState != 2)
                    return 0x1849;
                return 1;
            case 3:
            case 4:
            {
                byte byLevel = owner.Level;
                if (byLevel < 5 || refChar.Lvl > byLevel)
                    return 0x186C;
                foreach (CosEntry entry in _cos.Values)
                {
                    if (entry.Cos.TypeID == wTypeID)
                        return 0x18A9;
                }
                return 1;
            }
            case 5:
            {
                if (owner.Guild is not { } guild || guild.LevelChecked < 3)
                    return 5;
                if (!guild.IsMemberMaster(owner.CharID))
                    return 0x18BC;
                if (guild.GetMercenaryCount(game) == 0)
                {
                    Diagnostics.Log(0x2000001, $"Trying to summon 0 mernacery count codename[{refChar.CodeName128}] GuildID[{guild.GetID()}] GuildLevel[{guild.LevelChecked}]");
                    return 5;
                }
                foreach (CosEntry entry in _cos.Values)
                {
                    if (RefTypeID.IsGuildMercenary(entry.Cos.TypeID))
                        return 0x18C9;
                }
                return 1;
            }
            default:
                Diagnostics.AssertFail("CGObjPC_COSManager::CanSummon: TypeID4 " + (wTypeID >> 11));
                return 5;
        }
    }

    /// <summary>sub_4FD150 (FindCartWithInventory): the first cart with inventory slots and its size; null (0) without one.</summary>
    public CosObject? FindCartWithInventory(out int nSize)
    {
        foreach (CosEntry entry in _carts.Values)
        {
            nSize = entry.Cos.Inventory.Size;
            if (nSize > 0)
                return entry.Cos;
        }
        nSize = 0;
        return null;
    }

    /// <summary>
    /// sub_4FD1D0 (CanMoveBy, CGObjPC::vf392): false when the step takes the owner further from a
    /// cart that is more than 1000 away (<paramref name="byReason"/> 1) or from a monster more than
    /// 300 away (2); the distances on X / Z.
    /// </summary>
    public bool CanMoveBy(Vector3 step, out byte byReason)
    {
        byReason = 0;
        if (Owner is not { } owner)
        {
            Diagnostics.AssertFail("CGObjPC_COSManager::CanMoveBy: no owner");
            return true;
        }
        bool bCart = HasCart;
        bool bMonster = _monsters.Count != 0;
        if (!bCart && !bMonster)
            return true;
        NavPlace ownerPlace = owner.Place;
        if (bCart)
        {
            foreach (CosEntry entry in _carts.Values)
            {
                if (MovesAway(entry.Cos.Place, ownerPlace, step, out float fNow) && fNow > CartMoveLimit)
                {
                    byReason = 1;
                    return false;
                }
            }
        }
        if (!bMonster)
            return true;
        foreach (CosObject monster in _monsters.Values)
        {
            if (MovesAway(monster.Place, ownerPlace, step, out float fNow) && MonsterMoveLimit < fNow)
            {
                byReason = 2;
                return false;
            }
        }
        return true;
    }

    // The X / Z distance from the owner to the COS now, and whether the step makes it longer
    // (RegionID::GetOffsetChecked of both places; Offset_LengthXZ).
    private static bool MovesAway(NavPlace cosPlace, NavPlace ownerPlace, Vector3 step, out float fNow)
    {
        RegionId.TryOffset(ownerPlace.Position, ownerPlace.Region, cosPlace.Position, cosPlace.Region, out Vector3 now);
        RegionId.TryOffset(ownerPlace.Position + step, ownerPlace.Region, cosPlace.Position, cosPlace.Region, out Vector3 next);
        fNow = LengthXZ(now);
        return fNow < LengthXZ(next);
    }

    private static float LengthXZ(Vector3 v) => (float)Math.Sqrt(0f * 0f + v.X * v.X + v.Z * v.Z);

    /// <summary>sub_4FD620 (CartHasTradeItem, CGObjPC::vf186): a cart holds trade goods.</summary>
    public bool CartHasTradeItem => _carts.Values.Any(e => e.Cos.HasTradeItem());

    /// <summary>sub_4FD6A0 (CartHas188, CGObjPC::vf188): a cart holds an item of TypeID 0x146C.</summary>
    public bool CartHas188 => _carts.Values.Any(e => e.Cos.HasItem188());

    /// <summary>sub_4FD720 (HasCart, CGObjPC::vf187): the first entry of the carts is a cart.</summary>
    public bool HasCart => _carts.Count != 0 && _carts.Values.First().Cos.IsCart;

    /// <summary>sub_4FD760 (HasMercenary, CGObjPC::vf189): a mercenary among the COS.</summary>
    public bool HasMercenary => _cos.Values.Any(e => e.Cos.IsMercenary);

    /// <summary>j_STL_tree_Xiter_56 (GetCart): the COS of the first cart entry, null without one.</summary>
    public CosObject? Cart => _carts.Count != 0 ? _carts.Values.First().Cos : null;

    /// <summary>sub_4FD840 (SetBodyModeAll): the body mode of every cart, COS and monster.</summary>
    public void SetBodyModeAll(byte byMode)
    {
        foreach (CosEntry entry in _carts.Values)
            entry.Cos.SetBodyMode(byMode);
        foreach (CosEntry entry in _cos.Values)
            entry.Cos.SetBodyMode(byMode);
        foreach (CosObject monster in _monsters.Values)
            monster.SetBodyMode(byMode);
    }

    /// <summary>
    /// sub_4FD990 (AddMonster, CGObjPC::vf121): a new monster (by its reference object ID) follows
    /// the owner; false for a known one (asserted for null).
    /// </summary>
    public bool AddMonster(CosObject? monster)
    {
        if (monster == null)
        {
            Diagnostics.AssertFail("CGObjPC_COSManager::AddMonster: null");
            return false;
        }
        if (!_monsters.TryAdd(monster.RefObjID, monster))
            return false;
        monster.FollowOwner();
        return true;
    }

    /// <summary>sub_4FDA20 (FindMonster, CGObjPC::vf122): the monster of the key, null without one.</summary>
    public CosObject? FindMonster(uint dwKey) => _monsters.GetValueOrDefault(dwKey);

    /// <summary>sub_4FDA80 (RemoveMonster, CGObjPC::vf123): the monster leaves its owner and the map; false without one.</summary>
    public bool RemoveMonster(Game game, uint dwKey)
    {
        if (!_monsters.Remove(dwKey, out CosObject? monster))
            return false;
        monster.DetachFromOwner(game);
        return true;
    }

    /// <summary>
    /// sub_4FDB00 (ReleaseMercenaries): the living mercenaries are released (kind 1; a failed release
    /// is asserted, logged and the mercenary leaves its owner); log 0x53 {3}. 1.
    /// </summary>
    public ushort ReleaseMercenaries(Game game)
    {
        foreach (CosEntry entry in _cos.Values.ToList())
        {
            if (!entry.Cos.IsMercenary || entry.Cos.LifeState != 1)
                continue;
            uint dwCosID = unchecked((uint)entry.Cos.ID64);
            _cos.Remove(entry.Cos.GameID);
            if (!ReleaseCos(game, entry, false, 1))
            {
                Diagnostics.AssertFail("CGObjPC_COSManager::ReleaseMercenaries: release");
                Diagnostics.Log(0x2000001, $"Release Mercenary failed!! OwnerCharID[{Owner?.CharID ?? 0}] MercenaryDBID[{dwCosID}]");
                entry.Cos.DetachFromOwner(game);
            }
        }
        game.Services.Log.LogChar(null, Owner, 0x53, 3, 0);
        return 1;
    }

    /// <summary>
    /// CGObjPC_COSManager::ApplyMercenaryGuildBonus (GObjPC_COSManager.cpp:1611): every living
    /// mercenary takes the guild bonus of its owner again (slot 403 with 1: removed without bits).
    /// </summary>
    public void ApplyMercenaryGuildBonus()
    {
        foreach (CosEntry entry in _cos.Values)
        {
            if (entry.Cos is MercenaryObject { LifeState: 1 } mercenary)
                mercenary.ApplyOwnerGuildBonus(true);
        }
    }
}

/// <summary>The update groups of the COS record (InstanceCOS: the dirty bits the COS code clears or builds).</summary>
public static class CosRecordGroup
{
    /// <summary>State (dirty bit 0x40).</summary>
    public const int State = 6;
    /// <summary>CharName (dirty bit 0x80).</summary>
    public const int CharName = 7;
    /// <summary>HGP (COS_DATA_GROUP_HGP).</summary>
    public const int Hgp = 9;
    /// <summary>PetOption.</summary>
    public const int PetOption = 10;
}
