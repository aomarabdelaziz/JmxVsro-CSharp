using System.Globalization;
using JmxVsro.BSLib.DB;
using JmxVsro.GameServer.Login;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Items;

/// <summary>
/// The database job of a storage update (AQ_StorageUpdater, AsyncQuery_Storage.cpp, job type 1):
/// the statements are built on the main task from the storage after the update was applied, run
/// on the second overlap task, and the answer goes back to the player on the main task.
/// </summary>
/// <remarks>
/// The moves inside the inventory (operation 0 and its sub-updates) and the items added to or
/// removed from the player's inventory (BuildAddItem / BuildDeleteItem, StorageUpdateJob.Items.cs)
/// are built, and the linked storage of a storage item 3-2-3-1 (StorageUpdateJob.Linked.cs). The
/// other builders (BuildChestMove, the cash items, the sold items) and the COS inventories come
/// with the operations that need them; until then
/// <see cref="Create"/> refuses their operations as the original's default case does. The original keeps the job in a class pool;
/// the port makes a job per update.
/// </remarks>
public sealed partial class StorageUpdateJob : StorageJob
{
    private readonly List<string> _queries = [];
    private readonly IShardQueries _db;
    private readonly Action? _countQuery;
    private InventoryItem? _newItem;
    private long _serial;

    private StorageUpdateJob(IShardQueries db, StorageUpdate update, Action? countQuery) : base(update)
    {
        _db = db;
        _countQuery = countQuery;
    }

    /// <inheritdoc/>
    public override int QueryType => 1;
    /// <inheritdoc/>
    public override bool HoldsPlayer => true;
    /// <summary>m_dwCharID: the character of the owner.</summary>
    public uint CharID { get; private set; }
    /// <summary>m_listQuery: the statements.</summary>
    public IReadOnlyList<string> Queries => _queries;
    /// <summary>m_nResult: the return value of the last statement, or the ID64 of the new item.</summary>
    public long Result { get; private set; }

    /// <summary>
    /// AQ_StorageUpdater::HasItemResult: the update makes an item whose ID64 and serial the only
    /// statement returns (a split, and the operations that add an item).
    /// </summary>
    public bool HasItemResult => Update.Operation switch
    {
        0 or 1 or 16 => Update.Move == StorageUpdate.MoveType.Split,
        6 or 8 or 14 or 17 or 19 or 21 or 24 or 28 or 34 => true,
        _ => false,
    };

    /// <summary>
    /// AQ_StorageUpdater::Alloc + Init (0x460): the statements of the update of
    /// <paramref name="player"/>, owned by <paramref name="owner"/>; null when they cannot be built
    /// (logged and asserted as in the original; the caller answers 0x1811).
    /// </summary>
    public static StorageUpdateJob? Create(ProcessTask? owner, IShardQueries db, PlayerCharacter player,
                                           StorageUpdate update, Action? countQuery = null)
    {
        StorageUpdateJob job = new(db, update, countQuery);
        byte byOperation = update.Operation;
        // The owner of the storage is m_pPC2: a COS (its record ID is its CharID) or the player.
        Objects.Cos.CosObject? cos = update.PC2 as Objects.Cos.CosObject;
        if (byOperation is >= 16 and <= 20 && cos == null)
        {
            Diagnostics.Log(LogFlags.Fatal, "AQ_StorageUpdater::Init() Failed!! - Line: 92");
            Diagnostics.AssertFail("AQ_StorageUpdater::Init: not a COS");
            return null;
        }
        ItemStorage inventory = cos?.Inventory ?? player.Inventory;
        uint dwCharID = cos != null ? unchecked((uint)cos.Record.ID) : player.CharID;
        if (dwCharID == 0)
        {
            Diagnostics.Log(LogFlags.Fatal, "AQ_StorageUpdater::Init() Failed!! - Line: 100");
            Diagnostics.AssertFail("AQ_StorageUpdater::Init: no CharID");
            return null;
        }
        job.CharID = dwCharID;
        job.JID = player.JID;
        job.OwnerID = cos?.GameID ?? player.GameID;

        bool bResult;
        switch (byOperation)
        {
            case StorageOp.InventoryMove:
            case StorageOp.PetMove:
                bResult = job.BuildMoveInStorage(update, inventory, player);
                for (int i = 0; bResult && i < update.Subs.Count; ++i)
                    bResult = job.BuildMoveInStorage(update.Subs[i], inventory, player);
                break;
            case StorageOp.ChestMove:
                bResult = job.BuildMoveInStorage(update, player.Chest, player);
                break;
            case StorageOp.GuildChestMove:
                bResult = job.BuildMoveInStorage(update, player.GuildChest, player);
                break;
            case StorageOp.InventoryToGuildChest:
            case StorageOp.GuildChestToInventory:
            case StorageOp.GuildChestDepositGold:
            case StorageOp.GuildChestWithdrawGold:
            case StorageOp.InventoryToChest:
            case StorageOp.ChestToInventory:
            // Operation 10 (the dropped gold) answers at once and posts no job; it builds here as in the original.
            case StorageOp.DropGold:
            case StorageOp.ChestWithdrawGold:
            case StorageOp.ChestDepositGold:
            case StorageOp.AvatarToInventory:
            case StorageOp.InventoryToAvatar:
                bResult = job.BuildChestMove(player);
                break;
            // 21 adds to a COS inventory (AddItem_EXT kind 2), 18 / 22 below delete from one.
            case StorageOp.Pick:
            case 0x0E:
            case StorageOp.PetPick:
            case 0x15:
            case 0x1C:
                bResult = job.BuildAddItem(player, inventory);
                break;
            case StorageOp.Drop:
            case 0x0F:
                bResult = job.BuildDeleteItem(player, player.Inventory, dwCharID);
                break;
            case StorageOp.PetDrop:
            case 0x16:
                bResult = job.BuildDeleteItem(player, inventory, dwCharID);
                break;
            // 19 / 20 buy into and sell from the cart (m_pPC2, the COS inventory).
            case StorageOp.Buy:
            case StorageOp.PetBuy:
                bResult = job.BuildAddItem(player, inventory);
                if (bResult)
                    player.Record.ClearDirty(3);
                break;
            case StorageOp.Sell:
            case StorageOp.PetSell:
                bResult = job.BuildDeleteItem(player, inventory, dwCharID);
                if (bResult)
                    player.Record.ClearDirty(3);
                break;
            case StorageOp.BuyBack:
                bResult = job.BuildRestoreSoldItem(player, player.Inventory, dwCharID);
                if (bResult)
                    player.Record.ClearDirty(3);
                break;
            case StorageOp.PushToLinkedStorage:
            case StorageOp.PopFromLinkedStorage:
                bResult = job.BuildLinkedStorageMoves(inventory);
                break;
            case StorageOp.DeleteLinkedItem:
                bResult = job.BuildLinkedStorageDelete(player, inventory);
                break;
            case StorageOp.CheckItemData:
                bResult = job.BuildAddLinkedStorage(player);
                break;
            default:
                Diagnostics.AssertFail("AQ_StorageUpdater::Init: operation " + byOperation);
                Diagnostics.Log(LogFlags.Fatal, "AQ_StorageUpdater::Init() Failed!! - Line: 317");
                return null;
        }
        if (!bResult)
            return null;
        if (job._queries.Count == 0)
            Diagnostics.AssertFail("AQ_StorageUpdater::Init: no statement");
        job.AcquireId();
        job.Init(owner);
        return job;
    }

    /// <summary>
    /// AQ_StorageUpdater::BuildMoveInStorage (0x656): the statement of a move inside one storage by
    /// its move type (the dirty group 2 of both items is cleared first): _STRG_MOVE_ITEM (types 0
    /// and 4), _STRG_MERGE_ITEM (1), _STRG_SPLIT_ITEM with the new ID64 and serial (2, no
    /// specialty goods) and _STRG_SWAP_ITEM (3, the target slot first). The Data of each slot is
    /// the stack count of the item after the update (0 for an empty slot).
    /// </summary>
    private bool BuildMoveInStorage(StorageUpdate sub, ItemStorage storage, PlayerCharacter player)
    {
        uint dwJID = player.JID;
        if (dwJID == 0 || CharID == 0)
            return Fail(896);
        InventoryItem? from = storage[sub.SrcSlot];
        InventoryItem? to = storage[sub.Slot];
        int nFromData = from?.Record.Data ?? 0;
        int nToData = to?.Record.Data ?? 0;
        from?.Record.ClearDirty(2);
        to?.Record.ClearDirty(2);
        uint dwGuildID = player.GuildID;
        string sql;
        switch (sub.Move)
        {
            case StorageUpdate.MoveType.Move:
            case StorageUpdate.MoveType.MoveFlagged:
            {
                if (to == null)
                    return false;
                int nFlag = sub.Move == StorageUpdate.MoveType.MoveFlagged ? 1 : 0;
                if (nFlag == 1 && storage.Type != StorageType.Inventory)
                    Diagnostics.AssertFail("AQ_StorageUpdater::BuildMoveInStorage: flagged move");
                sql = Format($"{{?=CALL _STRG_MOVE_ITEM ({sub.Operation},{dwJID},{CharID},{dwGuildID},{sub.SrcSlot},{sub.Slot},{nToData},{nFlag})}}");
                break;
            }
            case StorageUpdate.MoveType.Merge:
                if (to == null || nToData == 0)
                    return Fail(953);
                if (!to.IsExpendable)
                    return Fail(960);
                sql = Format($"{{?=CALL _STRG_MERGE_ITEM ({sub.Operation}, {dwJID},{CharID},{dwGuildID}, {sub.SrcSlot},{sub.Slot}, {nFromData},{nToData})}}");
                break;
            case StorageUpdate.MoveType.Split:
                if (from == null || to == null)
                    return Fail(980);
                if (!from.IsExpendable || !to.IsExpendable)
                    return Fail(987);
                if (from.IsSpecialty || to.IsSpecialty)
                {
                    Diagnostics.Log(LogFlags.Fatal, "AQ_StorageUpdater::Init() Failed! - Line: 995, Special Item can't split!!");
                    Diagnostics.AssertFail("AQ_StorageUpdater::BuildMoveInStorage: specialty split");
                    return false;
                }
                if (nFromData == 0 || nToData == 0)
                    return Fail(1002);
                sql = Format($"{{CALL _STRG_SPLIT_ITEM (?, ?, {sub.Operation}, {dwJID},{CharID}, {sub.SrcSlot},{sub.Slot}, {nFromData},{nToData})}}");
                _newItem = to;
                _serial = 0;
                break;
            case StorageUpdate.MoveType.Swap:
                if (from == null || to == null)
                    return Fail(1025);
                sql = Format($"{{?=CALL _STRG_SWAP_ITEM ({sub.Operation}, {dwJID},{CharID},{dwGuildID}, {sub.Slot},{sub.SrcSlot}, {nFromData},{nToData})}}");
                break;
            default:
                return Fail(1041);
        }
        _queries.Add(sql);
        return true;
    }

    private static string Format(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);

    // LogFailure of BuildMoveInStorage: "AQ_StorageUpdater::Init() Failed! - Line: %d", asserted.
    private static bool Fail(int nLine)
    {
        Diagnostics.Log(LogFlags.Fatal, $"AQ_StorageUpdater::Init() Failed! - Line: {nLine}");
        Diagnostics.AssertFail("AQ_StorageUpdater::BuildMoveInStorage: line " + nLine);
        return false;
    }

    /// <inheritdoc/>
    public override bool Prepare() => true;

    /// <summary>
    /// AQ_StorageUpdater::Execute (0x1445). Without an item result each statement runs with an int
    /// return value: an ODBC error is logged and ends the run, a return value of 0 or less is logged
    /// and fails the job. With an item result the only statement runs with two bigint in/out
    /// parameters, the ID64 (a positive one succeeds) and the serial of the new item.
    /// </summary>
    /// <remarks>
    /// After the item result the binding options and the rent info of the new item are written
    /// (<see cref="AddItemExtras"/>). The cash item purchase (operation 24, DoWorkBuyCashItem) comes
    /// with the item mall.
    /// </remarks>
    public override bool Execute()
    {
        if (_queries.Count == 0)
        {
            Diagnostics.Log(LogFlags.Fatal, "AQ_StorageUpdater::DoWork() Failed! - 1731");
            return false;
        }
        if (Result != 0)
            Diagnostics.AssertFail("AQ_StorageUpdater::Execute: result set");
        Result = 0;

        if (!HasItemResult)
        {
            int nDone = 0;
            foreach (string sql in _queries)
            {
                _countQuery?.Invoke();
                Result = 0;
                int nResult = _db.ExecuteWithReturnValue(sql, out int nValue);
                if ((nResult & ~1) != 0)
                {
                    Diagnostics.Log(LogFlags.Fatal, $"DB Query Error({nResult}): {sql}");
                    break;
                }
                Result = nValue;
                if (nValue <= 0)
                {
                    Diagnostics.Log(LogFlags.Fatal, $"Stroage Query is failed!!: [rvalue: {nValue}][{sql}]");
                    return false;
                }
                ++nDone;
            }
            if (_queries.Count <= 1)
                return (int)Result > 0;
            return nDone == _queries.Count;
        }

        if (_queries.Count != 1)
            Diagnostics.AssertFail("AQ_StorageUpdater::Execute: one statement");
        string query = _queries[0];
        DBParam[] parameters =
        [
            new() { Type = DBParamType.BigInt, IOType = DBParamIO.InputOutput },
            new() { Type = DBParamType.BigInt, IOType = DBParamIO.InputOutput, Value = _serial },
        ];
        int nExec = _db.ExecuteWithParams(query, parameters);
        if ((nExec & ~1) != 0)
        {
            Diagnostics.Log(LogFlags.Fatal, $"DB Query Error({nExec}): {query}");
            return false;
        }
        Result = parameters[0].Value;
        if (Result <= 0)
            return false;
        _serial = parameters[1].Value;
        Update.ItemSerial = _serial;
        return AddItemExtras();
    }

    /// <summary>
    /// AQ_StorageUpdater::OnComplete (0x1706): with a positive result the new item of a split gets
    /// its ID64 and serial (<see cref="SetItemDBID"/>; a failure disconnects the player), then the
    /// player gets the answer.
    /// </summary>
    public override bool OnComplete()
    {
        if (Result > 0)
            Host?.OnStorageJobDone(this, true);
        return true;
    }

    /// <summary>
    /// AQ_StorageUpdater::OnFail (0x1758): "Storage Operation Failed!!!" with the result and each
    /// statement, then the player gets the failure.
    /// </summary>
    public override bool OnFail()
    {
        Diagnostics.Log(LogFlags.Fatal, HasItemResult
            ? $"Storage Operation Failed!!! [OperationType: {Update.Operation}, ErrorCode: {Result}]"
            : $"Storage Operation Failed!!! [OperationType: {Update.Operation}, ErrorCode: {(int)Result}]");
        foreach (string sql in _queries)
            Diagnostics.Log(LogFlags.Warning, $"Query: {sql}");
        Host?.OnStorageJobDone(this, false);
        return true;
    }

    /// <summary>
    /// The storage whose target slot holds the new item of the update (OnComplete's switch): the
    /// inventory for a split of operation 0 and for the operations 6, 14 and 28, the chest for a
    /// split of operation 1 and, as in the original (AsyncQuery_Storage.cpp:1734), of operation
    /// 29 (the guild chest move, which also looks into the account chest; 21 the COS's), the
    /// inventory for a buy back (34) and for the linked storage of a storage item (42); null when
    /// the update makes no item. A COS owner: <see cref="ItemResultStorage(Objects.Cos.CosObject)"/>.
    /// </summary>
    public ItemStorage? ItemResultStorage(PlayerCharacter owner) => Update.Operation switch
    {
        StorageOp.InventoryMove when Update.Move == StorageUpdate.MoveType.Split => owner.Inventory,
        StorageOp.ChestMove when Update.Move == StorageUpdate.MoveType.Split => owner.Chest,
        StorageOp.GuildChestMove when Update.Move == StorageUpdate.MoveType.Split => owner.Chest,
        StorageOp.Pick or 0x0E or 0x1C or StorageOp.BuyBack or StorageOp.CheckItemData => owner.Inventory,
        _ => null,
    };

    /// <summary>
    /// OnComplete's switch for a COS owner: its inventory for a split of operation 0x10 and for
    /// the operations 0x11 / 0x15 (and 6 / 14 / 28, which the original also maps to the owner's inventory).
    /// </summary>
    public ItemStorage? ItemResultStorage(Objects.Cos.CosObject owner) => Update.Operation switch
    {
        StorageOp.InventoryMove or StorageOp.PetMove when Update.Move == StorageUpdate.MoveType.Split => owner.Inventory,
        StorageOp.Pick or 0x0E or StorageOp.PetPick or 0x15 or 0x1C => owner.Inventory,
        _ => null,
    };

    /// <summary>
    /// AQ_StorageUpdater::SetItemDBID (0x1659): the item of the target slot must be the job's new
    /// item (the split or added one); it gets the ID64 and the serial; for operation 42 the storage
    /// item loads its empty linked storage instead (<see cref="StorageItem.LoadEmptyStorage"/>).
    /// The failures are logged; false disconnects.
    /// </summary>
    public bool SetItemDBID(ItemStorage storage, CharacterObject owner, ServerCommon.Reference.ReferenceData? refData = null)
    {
        if (_queries.Count != 1)
            Diagnostics.AssertFail("AQ_StorageUpdater::SetItemDBID: one statement");
        InventoryItem? item = storage[Update.Slot];
        if (item == null)
        {
            Diagnostics.Log(LogFlags.Fatal,
                $"There are no Item to set DBID! SP operation[{Update.Operation}] sub operation[{Update.Move}]");
            Diagnostics.Log(LogFlags.FatalToFile, $"StorageOwner : RefID({owner.Ref?.ID ?? 0}), CharName({(owner switch { PlayerCharacter pc => pc.Name, Objects.Npc.NpcObject npc => npc.Name, _ => string.Empty })})");
            Diagnostics.Log(LogFlags.FatalToFile, $"QueryOwner CharID({CharID})");
            return false;
        }
        if (_newItem == null)
        {
            Diagnostics.Log(LogFlags.Fatal, "Itemp Pointer is NULL for Integrity Check!!");
            return false;
        }
        if (!ReferenceEquals(item, _newItem))
        {
            Diagnostics.Log(LogFlags.Fatal, "There are different item to set Item DBID");
            return false;
        }
        if (Result == 0)
        {
            Diagnostics.Log(LogFlags.Fatal, "Setting Item DBID is 0!: 0");
            return false;
        }
        if (Update.Operation == StorageOp.CheckItemData)
            return item is StorageItem storageItem && refData != null && owner is PlayerCharacter pcOwner
                   && storageItem.LoadEmptyStorage(Result, new StorageOwner(pcOwner.Name, pcOwner.CharID, true, pcOwner.TypeID), refData);
        item.Record.ID64 = Result;
        item.Record.Serial64 = _serial;
        return true;
    }

    /// <inheritdoc/>
    public override void ReturnToPool()
    {
        base.ReturnToPool();
        _queries.Clear();
        _newItem = null;
        _bindQueries.Clear();
        _bindOptions.Clear();
        _rentQueries.Clear();
        Result = 0;
    }
}

