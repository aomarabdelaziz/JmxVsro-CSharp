using System.Globalization;
using JmxVsro.BSLib.DB;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Login;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Objects.Cos;

/// <summary>The operations of a COS job (COS_OP_*, AQ_COSManipulator::m_nKind).</summary>
public enum CosJobKind
{
    /// <summary>COS_OP_ADD_NEW: a new COS (_AddNewCOS; once per guild mercenary).</summary>
    AddNew = 0,
    /// <summary>COS_OP_DELETE: the COS of a player is deleted (_DeleteCharCOS).</summary>
    Delete = 1,
    /// <summary>COS_OP_2: no statement of its own (refused).</summary>
    Kind2 = 2,
    /// <summary>COS_OP_LOAD: a stored pet is called (_ChangeCOSState 3, its storage and timed jobs).</summary>
    Load = 3,
    /// <summary>COS_OP_CHANGE_STATE: the state of a stored COS (_ChangeCOSState).</summary>
    ChangeState = 4,
    /// <summary>COS_OP_UPDATE: an update statement of a record.</summary>
    Update = 5,
    /// <summary>COS_OP_UPDATE_HGP: the HGP group of a COS.</summary>
    UpdateHgp = 6,
    /// <summary>COS_OP_UPDATE_RENTTIME: the rent time of a COS record.</summary>
    UpdateRentTime = 7,
    /// <summary>COS_OP_CHANGE_STATE_8: the state of a released COS (a silk pet saves its data too).</summary>
    ChangeState8 = 8,
    /// <summary>COS_OP_NAMING: the name of a COS (_COS_Naming).</summary>
    Naming = 9,
}

/// <summary>
/// AQ_COSManipulator (AsyncQuery.cpp:511; job type 5): the database work of the COS of a player.
/// The statement is built on the main task (the Init methods), run on the second overlap task,
/// and the owner's COS manager gets the answer (<see cref="PlayerCharacter.OnCosJobResult"/>).
/// </summary>
/// <remarks>
/// The original keeps the job in a class pool and its target / subject as untyped values; the port
/// makes a job per request with a typed member per value. The C# items have no game IDs, so the
/// job keeps the summon item itself where the original keeps its game ID.
/// </remarks>
public sealed class CosJob(Game game) : OverlapJobLocal
{
    /// <summary>AQ_TYPE_COS: the job type CGObjPC::OnQuerySucceeded / OnQueryFailed switch on.</summary>
    public const int QueryType = 5;

    /// <summary>+28 m_nKind: the operation.</summary>
    public CosJobKind Kind { get; private set; } = (CosJobKind)(-1);
    /// <summary>+2C m_dwOwnerID: the game ID of the player.</summary>
    public uint OwnerID { get; private set; }
    /// <summary>+38 m_nResult: the return value of the procedure.</summary>
    public long Result { get; private set; }
    /// <summary>+40 m_strName: the name of a naming job.</summary>
    public string Name { get; private set; } = string.Empty;
    /// <summary>+5C m_strQuery: the statement.</summary>
    public string Query { get; private set; } = string.Empty;
    /// <summary>+78 m_listQuery: the save statements of the COS of kinds 4 / 8.</summary>
    public List<string> SaveQueries { get; } = [];
    /// <summary>+88 m_nItemSerial: the serial of the summon item of a mercenary (kind 0).</summary>
    public long ItemSerial { get; private set; }
    /// <summary>+90 m_Data: the loaded storage and timed jobs (kind 3).</summary>
    public CosData? Data { get; private set; }
    /// <summary>+100 m_COS: the record a new COS is made from (kind 0).</summary>
    public InstanceCOS NewCos { get; } = new();
    /// <summary>+180 m_vecNewCOS: the IDs _AddNewCOS returned.</summary>
    public List<uint> NewCosIDs { get; } = [];

    /// <summary>m_dwTarget of kind 0: the reference of the new COS.</summary>
    public RefObjChar? Ref { get; private set; }
    /// <summary>m_dwSubject of kinds 0 / 1 / 3 / 7: the summon item (kind 0 a pet's; null for the others).</summary>
    public CosSummonerItem? Item { get; private set; }
    /// <summary>m_dwSubject of kind 0 for a mercenary: the count of mercenaries.</summary>
    public byte MercenaryCount { get; private set; }
    /// <summary>m_dwTarget of kinds 3 / 4 / 7 / 8: the COS ID.</summary>
    public uint CosID { get; private set; }
    /// <summary>m_dwTarget of kinds 5 / 6 / 9: the game ID of the COS.</summary>
    public uint CosGameID { get; private set; }
    /// <summary>m_dwSubject of kind 6: the HGP before the change.</summary>
    public int OldHgp { get; private set; }

    // The members of AQ_COSManipulator::Init (sub_440120) every kind sets: the owner task, the
    // values reset (an unreleased data asserts), the kind and the owner. False without a CharID.
    private bool Begin(CosJobKind kind, PlayerCharacter pc)
    {
        Init(game.Services.HasMain ? game.Services.Main.MainTask : null);
        AcquireId();
        if (pc.CharID == 0)
        {
            Diagnostics.AssertFail("AQ_COSManipulator::Init: no CharID");
            return false;
        }
        if (Data != null)
            Diagnostics.AssertFail("AQ_COSManipulator::Init: data left");
        Data = null;
        NewCosIDs.Clear();
        SaveQueries.Clear();
        Query = string.Empty;
        Kind = kind;
        OwnerID = pc.GameID;
        ItemSerial = 0;
        return true;
    }

    private static string D(uint v) => unchecked((int)v).ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// AQ_COSManipulator::Init, COS_OP_ADD_NEW: the new record of the reference (HP / MP / level of
    /// the reference, keeper 0, state 3, HGP 10000, the pet option) and
    /// "{?=CALL _AddNewCOS (...)}". A pet (TypeID4 3 / 4) is made without an owner CharID, with
    /// option 1 (gold pet) / 7 (silk pet), the item's ID64 and the rent end of the item's rent
    /// span; a silk pet has 0x1C inventory slots, a gold pet none. A mercenary (5) takes the
    /// mercenary count of the guild as its count, the item's serial and its rent span.
    /// </summary>
    /// <remarks>
    /// For a vehicle or cart (TypeID4 1 / 2) the original keeps
    /// the item's address where the answer reads a game ID; the port passes no item to the answer,
    /// as for a mercenary. The item of a mercenary is the guild item that summons it
    /// (CGItemExpendable::UseGuildItem passes itself), so the item is an <see cref="InventoryItem"/>;
    /// only a summoner item is kept for a pet.
    /// </remarks>
    public bool InitAddNew(PlayerCharacter pc, RefObjChar refChar, InventoryItem? item)
    {
        if (!Begin(CosJobKind.AddNew, pc))
            return false;
        uint dwCharID = pc.CharID;
        Ref = refChar;
        Item = null;
        MercenaryCount = 0;
        NewCos.InitData();
        long nItemDBID = 0;
        byte byPetOption = 0;
        DateTime rentEnd = game.LocalNow();
        int nTypeID4 = (refChar.TypeID >> 11) & 0x1F;
        if (nTypeID4 is 3 or 4)
        {
            dwCharID = 0;
            byPetOption = nTypeID4 == 4 ? (byte)7 : (byte)1;
            if (item is CosSummonerItem summoner)
            {
                nItemDBID = summoner.Record.ID64;
                Item = summoner;
                rentEnd += GetRentSpan(item);
                NewCos.RentEndTime = DBTimestamp.FromDateTime(rentEnd);
            }
        }
        else if (nTypeID4 == 5)
        {
            if (pc.Guild == null)
                Diagnostics.AssertFail("AQ_COSManipulator::Init: no guild");
            MercenaryCount = pc.Guild?.GetMercenaryCount(game) ?? 0;
            if (item != null)
            {
                ItemSerial = item.Record.Serial64;
                rentEnd += GetRentSpan(item);
            }
            NewCos.RentEndTime = DBTimestamp.FromDateTime(rentEnd);
        }

        NewCos.RefCharID = refChar.ID;
        NewCos.HP = refChar.MaxHP;
        NewCos.MP = refChar.MaxMP;
        NewCos.KeeperNPC = 0;
        NewCos.Lvl = refChar.Lvl;
        NewCos.State = 3;
        NewCos.HGP = 10000;
        NewCos.PetOption = byPetOption;

        ushort wTypeID = refChar.TypeID;
        int nInventorySize = refChar.InventorySize;
        if (InstanceRecordUtil.IsCOSTypeID4_3or4(wTypeID))
        {
            if (RefTypeID.Is(wTypeID, 1, 1, 2, 3, 4))
                nInventorySize = 0x1C;
            else if (InstanceRecordUtil.IsCOSTypeID4_3(wTypeID))
                nInventorySize = 0;
            else
                Diagnostics.AssertFail("AQ_COSManipulator::Init: pet TypeID");
        }
        Query = string.Create(CultureInfo.InvariantCulture,
            $"{{?=CALL _AddNewCOS ({D(dwCharID)},{refChar.ID},{refChar.Lvl},{refChar.MaxHP},{refChar.MaxMP},{10000},1,{3},{nInventorySize},{unchecked((int)nItemDBID)},{byPetOption},'{rentEnd.Year}-{rentEnd.Month}-{rentEnd.Day} {rentEnd.Hour}:{rentEnd.Minute}:{rentEnd.Second}')}}");
        return Query.Length != 0;
    }

    /// <summary>
    /// SummonItem_GetRentSpan (AsyncQuery.cpp): the rent time of a summon item, Params[0] of its
    /// reference item in minutes (CTimeSpan(0, 0, Params[0], 0)).
    /// </summary>
    /// <remarks>An item without a reference item (the original reads it unchecked) is asserted and has no span.</remarks>
    internal static TimeSpan GetRentSpan(InventoryItem item)
    {
        if (item.RefItem is not { } refItem)
        {
            Diagnostics.AssertFail("SummonItem_GetRentSpan: no reference item");
            return TimeSpan.Zero;
        }
        return TimeSpan.FromMinutes(refItem.Params[0].Param);
    }

    /// <summary>
    /// AQ_COSManipulator::Init, COS_OP_DELETE: "{?=CALL _DeleteCharCOS (CharID, COS ID, item ID64)}"
    /// (the item's ID64 0 without an item).
    /// </summary>
    /// <remarks>The original reads slot 224 of the item (its ID64) through a player cast.</remarks>
    public bool InitDelete(PlayerCharacter pc, CosSummonerItem? item, uint dwCosID)
    {
        if (!Begin(CosJobKind.Delete, pc))
            return false;
        CosID = dwCosID;
        Item = item;
        uint dwItemID = item != null ? unchecked((uint)item.Record.ID64) : 0;
        Query = $"{{?=CALL _DeleteCharCOS ({D(pc.CharID)},{D(dwCosID)},{D(dwItemID)})}}";
        return true;
    }

    /// <summary>AQ_COSManipulator::Init, COS_OP_LOAD: the item (asserted without one) and "{?=CALL _ChangeCOSState (COS ID,3)}".</summary>
    public bool InitLoad(PlayerCharacter pc, uint dwCosID, CosSummonerItem? item)
    {
        if (!Begin(CosJobKind.Load, pc))
            return false;
        if (item == null)
        {
            Diagnostics.AssertFail("AQ_COSManipulator::Init: load without an item");
            return false;
        }
        CosID = dwCosID;
        Item = item;
        Data = new CosData(new InstanceCOS());
        Query = $"{{?=CALL _ChangeCOSState ({D(dwCosID)},{3})}}";
        return true;
    }

    /// <summary>
    /// AQ_COSManipulator::Init, COS_OP_CHANGE_STATE / COS_OP_CHANGE_STATE_8: "{?=CALL _ChangeCOSState
    /// (COS ID, state)}"; kind 4 and a silk pet's kind 8 also take the save statements of the COS
    /// (slot 320 with 12: the record and the inventory; a list left over asserts).
    /// </summary>
    public bool InitChangeState(CosJobKind kind, PlayerCharacter pc, byte byState, CosEntry entry)
    {
        if (!Begin(kind, pc))
            return false;
        CosObject cos = entry.Cos;
        CosID = unchecked((uint)cos.ID64);
        Query = $"{{?=CALL _ChangeCOSState ({D(CosID)},{byState})}}";
        if (kind == CosJobKind.ChangeState8 && !cos.IsSilkPet)
            return true;
        if (SaveQueries.Count != 0)
        {
            Diagnostics.AssertFail("AQ_COSManipulator::Init: save statements left");
            SaveQueries.Clear();
        }
        cos.CollectSaveQueries(SaveQueries, 12);
        return true;
    }

    /// <summary>AQ_COSManipulator::Init, COS_OP_UPDATE: the update statement (all groups) of the record, for the COS of the game ID.</summary>
    public bool InitUpdate(PlayerCharacter pc, uint dwCosGameID, DBRecord record)
    {
        if (!Begin(CosJobKind.Update, pc))
            return false;
        CosGameID = dwCosGameID;
        record.BuildUpdate(out string sql, -1);
        if (sql.Length == 0)
        {
            Diagnostics.AssertFail("AQ_COSManipulator::Init: update");
            return false;
        }
        Query = sql;
        return true;
    }

    /// <summary>
    /// AQ_COSManipulator::Init, COS_OP_UPDATE with a summon item as its target (the pet revival of
    /// CGItemExpendable::UsePetItem): as <see cref="InitUpdate(PlayerCharacter, uint, DBRecord)"/>;
    /// the answer sends the state of <paramref name="item"/>.
    /// </summary>
    /// <remarks>The original keeps the item's game ID; the port's items have none, so the job keeps the item.</remarks>
    public bool InitUpdate(PlayerCharacter pc, CosSummonerItem item, DBRecord record)
    {
        if (!InitUpdate(pc, 0, record))
            return false;
        Item = item;
        return true;
    }

    /// <summary>
    /// AQ_COSManipulator::Init, COS_OP_UPDATE_HGP: the HGP group (9) of the COS record and the old
    /// HGP; "COS_DATA_GROUP_HGP AQ Failed!" without a statement.
    /// </summary>
    public bool InitUpdateHgp(PlayerCharacter pc, CosObject cos, int nOldHgp)
    {
        if (!Begin(CosJobKind.UpdateHgp, pc))
            return false;
        OldHgp = nOldHgp;
        CosGameID = cos.GameID;
        cos.Record.BuildUpdate(out string sql, CosRecordGroup.Hgp);
        if (sql.Length != 0)
        {
            Query = sql;
            return true;
        }
        Diagnostics.AssertFail("AQ_COSManipulator::Init: HGP");
        Diagnostics.Log(0x1000000, "COS_DATA_GROUP_HGP AQ Failed!");
        return false;
    }

    /// <summary>
    /// AQ_COSManipulator::Init, COS_OP_UPDATE_RENTTIME: the update statement of the COS record and
    /// the item; "COS_OP_UPDATE_RENTTIME AQ Failed!" without a statement.
    /// </summary>
    public bool InitUpdateRentTime(PlayerCharacter pc, InstanceCOS record, CosSummonerItem item)
    {
        if (!Begin(CosJobKind.UpdateRentTime, pc))
            return false;
        Item = item;
        CosID = unchecked((uint)record.ID);
        record.BuildUpdate(out string sql, -1);
        if (sql.Length != 0)
        {
            Query = sql;
            return true;
        }
        Diagnostics.AssertFail("AQ_COSManipulator::Init: rent time");
        Diagnostics.Log(0x1000000, "COS_OP_UPDATE_RENTTIME AQ Failed!");
        return false;
    }

    /// <summary>AQ_COSManipulator::Init, COS_OP_NAMING: the name and "{?=CALL _COS_Naming (COS ID,'name')}".</summary>
    public bool InitNaming(PlayerCharacter pc, string name, CosEntry entry)
    {
        if (!Begin(CosJobKind.Naming, pc))
            return false;
        Name = name;
        CosGameID = entry.Cos.GameID;
        Query = $"{{?=CALL _COS_Naming ({entry.Cos.Record.ID},'{name}')}}";
        return true;
    }

    /// <inheritdoc/>
    public override bool Prepare() => true;

    /// <summary>
    /// AQ_COSManipulator::Execute (vf06, 0x440870): "AQ_COSManipulator::DoWork() - nothing to
    /// query" without a statement. Kind 0 runs the statement once per COS (the mercenary count),
    /// each must return an ID above 0; kind 3 needs a value above 0, then the storage of the COS
    /// and its timed jobs; kinds 4 / 8 a value above 0, then the save statements; kinds 5 .. 7 the
    /// statement, then the timed jobs of the COS; kind 9 succeeds for 1 and -2. An ODBC error logs
    /// "AQ_COSManipulator::DB Query Error(%d): %s".
    /// </summary>
    /// <remarks>
    /// Kind 3 reads the storage with <see cref="CharacterLoader.LoadStorage"/> (kind 2, the COS
    /// inventory): the same statements as AQ_COSManipulator::LoadStorage, whose only difference is
    /// the text of a failed _DelExpiredRentItemInStorage. The timed jobs of kinds 5 .. 7 go to the
    /// job's own data (as in the original, which reads them by the COS ID or game ID it keeps).
    /// </remarks>
    public override bool Execute()
    {
        if (Query.Length == 0)
        {
            Diagnostics.AssertFail("AQ_COSManipulator::Execute: no statement");
            Diagnostics.Log(0x2000000, "AQ_COSManipulator::DoWork() - nothing to query");
            return false;
        }
        IShardQueries db = game.Services.Queries;
        int nResult;
        switch (Kind)
        {
            case CosJobKind.AddNew:
            {
                byte byCount = Ref != null && RefTypeID.IsGuildMercenary(Ref.TypeID) ? MercenaryCount : (byte)1;
                for (byte i = 0; i < byCount; ++i)
                {
                    Result = 0;
                    game.CountQuery();
                    nResult = db.ExecuteWithReturnValue(Query, out int nValue);
                    Result = nValue;
                    if ((nResult & ~1) != 0)
                        return QueryError(nResult);
                    if (nValue <= 0)
                        return false;
                    NewCosIDs.Add(unchecked((uint)nValue));
                }
                return true;
            }
            case CosJobKind.Load:
            {
                Result = 0;
                game.CountQuery();
                nResult = db.ExecuteWithReturnValue(Query, out int nValue);
                Result = nValue;
                if ((nResult & ~1) != 0)
                    return QueryError(nResult);
                if (nValue <= 0)
                    return false;
                CharacterLoader loader = new(db, game.Services.RefData, game.CountQuery, game.LocalNow);
                if (!loader.LoadStorage(StorageKind.Cos, CosID, Data!))
                    return false;
                return LoadTimedJobs(loader, CosID);
            }
            case CosJobKind.ChangeState:
            case CosJobKind.ChangeState8:
            {
                game.CountQuery();
                Result = 0;
                nResult = db.ExecuteWithReturnValue(Query, out int nValue);
                Result = nValue;
                if ((nResult & ~1) != 0)
                    return QueryError(nResult);
                if (nValue <= 0)
                    return false;
                foreach (string sql in SaveQueries)
                {
                    game.CountQuery();
                    nResult = db.Execute(sql);
                    if ((nResult & ~1) != 0)
                    {
                        Diagnostics.Log(0x2000000, $"AQ_COSManipulator::DB Query Error({nResult}): {sql}");
                        return false;
                    }
                }
                return true;
            }
            case CosJobKind.Update:
            case CosJobKind.UpdateHgp:
            case CosJobKind.UpdateRentTime:
            {
                game.CountQuery();
                nResult = db.Execute(Query);
                if ((nResult & ~1) != 0)
                    return QueryError(nResult);
                Data ??= new CosData(new InstanceCOS());
                uint dwTarget = Kind == CosJobKind.UpdateRentTime ? CosID : CosGameID;
                return LoadTimedJobs(new CharacterLoader(db, game.Services.RefData, game.CountQuery, game.LocalNow), dwTarget);
            }
            case CosJobKind.Naming:
            {
                Result = 0;
                game.CountQuery();
                nResult = db.ExecuteWithReturnValue(Query, out int nValue);
                Result = nValue;
                if ((nResult & ~1) != 0)
                    return QueryError(nResult);
                return nValue == 1 || nValue == -2;
            }
            default:
            {
                Result = 0;
                game.CountQuery();
                nResult = db.ExecuteWithReturnValue(Query, out int nValue);
                Result = nValue;
                if ((nResult & ~1) != 0)
                    return QueryError(nResult);
                return nValue > 0;
            }
        }
    }

    private bool LoadTimedJobs(CharacterLoader loader, uint dwCosID)
    {
        if (loader.LoadTimedJobForPet(Data!.TimedJobs, dwCosID))
            return true;
        Diagnostics.Log(0x2000000, "AQ_COSManipulator::DB Query Error For AQ_CharDataLoader::LoadTimedJobForPet");
        return false;
    }

    private bool QueryError(int nResult)
    {
        Diagnostics.Log(0x2000000, $"AQ_COSManipulator::DB Query Error({nResult}): {Query}");
        return false;
    }

    /// <summary>
    /// AQ_COSManipulator::OnComplete (vf07, 0x441180): the player of the owner ID gets the answer
    /// (CGObjPC::OnAsyncQueryResult, TRUE); no owner ID asserts. Always true.
    /// </summary>
    public override bool OnComplete()
    {
        Answer(true);
        return true;
    }

    /// <summary>AQ_COSManipulator::OnFail (vf08, 0x4411C0): as <see cref="OnComplete"/>, with the failure.</summary>
    public override bool OnFail()
    {
        Answer(false);
        return true;
    }

    private void Answer(bool bSucceeded)
    {
        if (OwnerID == 0)
        {
            Diagnostics.AssertFail("AQ_COSManipulator: no owner");
            return;
        }
        if (game.FindObject(OwnerID) is PlayerCharacter pc)
            pc.OnCosJobResult(game, this, bSucceeded);
    }

    /// <summary>AQ_COSManipulator::OnPost (vf09, 0x440800): the player is busy (no owner ID asserts).</summary>
    public void OnPost()
    {
        if (OwnerID == 0)
            Diagnostics.AssertFail("AQ_COSManipulator::OnPost: no owner");
        (game.FindObject(OwnerID) as PlayerCharacter)?.SetAsyncQueryPending(1);
    }

    /// <summary>AQ_COSManipulator::OnUnpost (vf10, 0x440830): a player of the owner ID is free again.</summary>
    public void OnUnpost() => (game.FindObject(OwnerID) as PlayerCharacter)?.SetAsyncQueryPending(0);

    /// <summary>AQ_COSManipulator::ReleaseId (vf02, 0x440080): the values, the statements and the data are cleared.</summary>
    public override void ReturnToPool()
    {
        base.ReturnToPool();
        OwnerID = 0;
        Kind = (CosJobKind)(-1);
        Result = 0;
        Ref = null;
        Item = null;
        CosID = 0;
        CosGameID = 0;
        ItemSerial = 0;
        SaveQueries.Clear();
        Query = string.Empty;
        NewCosIDs.Clear();
        Data = null;
    }
}
