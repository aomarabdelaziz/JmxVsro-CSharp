using JmxVsro.GameServer.Login;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Items;

/// <summary>
/// The database jobs of the storage updates (STORAGE_UPDATE::Post): the update, the player and
/// the owner of the storage, and the main task's side of the answer.
/// </summary>
public abstract class StorageJob(StorageUpdate update) : OverlapJobLocal
{
    /// <summary>m_Update: the update (the port keeps the request's update: it is not used again).</summary>
    public StorageUpdate Update { get; } = update;
    /// <summary>m_dwJID: the account of the player.</summary>
    public uint JID { get; protected set; }
    /// <summary>m_dwOwnerID: the game ID of the owner of the storage (the player, or its COS).</summary>
    public uint OwnerID { get; protected set; }
    /// <summary>AQ_Base::m_nType: the job type CGObjPC::OnQuerySucceeded / OnQueryFailed switch on.</summary>
    public abstract int QueryType { get; }
    /// <summary>OnPost / OnUnpost set and clear the player's async-query flag (AQ_SlotUpdater's are empty).</summary>
    public abstract bool HoldsPlayer { get; }
    /// <summary>The main task's side of the answer, set when the job is posted; null: the answer goes nowhere.</summary>
    public IStorageJobHost? Host { get; set; }

    /// <inheritdoc/>
    public override void ReturnToPool()
    {
        base.ReturnToPool();
        JID = 0;
        OwnerID = 0;
    }
}

/// <summary>The main task's side of a storage job (CGame and CGObjPC::OnAsyncQueryResult).</summary>
public interface IStorageJobHost
{
    /// <summary>The job is done: succeeded (OnComplete) or failed (OnFail).</summary>
    void OnStorageJobDone(StorageJob job, bool bSucceeded);
}

/// <summary>
/// AQ_SlotUpdater (AsyncQuery_Storage.cpp, job type 8): the update of an update whose Params[0]
/// is 1. For an inventory merge that keeps its source stack no statement runs (the stacks are
/// saved with the character data); for the other operations it is the UPDATE of the item's
/// group 2.
/// </summary>
public sealed class StorageSlotJob : StorageJob
{
    private readonly List<string> _queries = [];
    private readonly IShardQueries _db;
    private readonly Action? _countQuery;

    private StorageSlotJob(IShardQueries db, StorageUpdate update, Action? countQuery) : base(update)
    {
        _db = db;
        _countQuery = countQuery;
    }

    /// <inheritdoc/>
    public override int QueryType => 8;
    /// <inheritdoc/>
    public override bool HoldsPlayer => false;
    /// <summary>m_listQuery: the statements.</summary>
    public IReadOnlyList<string> Queries => _queries;

    /// <summary>
    /// AQ_SlotUpdater::Init (0x45D9E0): the statements of the update of
    /// <paramref name="player"/>; null (logged and asserted) when the update is not usable.
    /// </summary>
    /// <remarks>
    /// Operations 6 / 0x11 / 0x1C update the stack the pick up merged into (in the inventory of
    /// m_pPC2, the player or a COS) when it is full, or a cash, quest or gold item. Operations
    /// 9 / 0x14 (a part of a stack sold to an NPC, from the player or a pet) update the stack of
    /// the source slot.
    /// </remarks>
    public static StorageSlotJob? Create(ProcessTask? owner, IShardQueries db, PlayerCharacter player,
                                         StorageUpdate update, Action? countQuery = null)
    {
        if (update.Params[0] == 0)
            return Fail(2314);
        Objects.Cos.CosObject? cos = update.PC2 as Objects.Cos.CosObject;
        if (update.Operation is >= 16 and <= 20 && cos == null)
            return Fail(2330);
        if ((cos != null ? unchecked((uint)cos.Record.ID) : player.CharID) == 0)
            return Fail(2338);
        ItemStorage inventory = cos?.Inventory ?? player.Inventory;
        StorageSlotJob job = new(db, update, countQuery) { JID = player.JID, OwnerID = cos?.GameID ?? player.GameID };
        InventoryItem? item = null;
        switch (update.Operation)
        {
            case StorageOp.InventoryMove:
            case StorageOp.ChestMove:
            case StorageOp.PetMove:
                if (update.Move != StorageUpdate.MoveType.Merge)
                {
                    Diagnostics.AssertFail("AQ_SlotUpdater::Init: not a merge");
                    return null;
                }
                break;
            case StorageOp.Sell:
            case StorageOp.PetSell:
                item = inventory[update.SrcSlot];
                break;
            case StorageOp.Pick:
            case StorageOp.PetPick:
            case 0x1C:
                // A stack that is not full yet keeps no statement (the cash, quest / event and
                // type 1 gold items always do).
                item = inventory[update.Slot];
                if (item != null && !item.IsCashItem && !RefTypeID.Is(item.TypeID, 0, 3, 3, 9) && !item.IsGoldType1
                    && item.StockCount < item.MaxStack)
                    item = null;
                break;
            default:
                Diagnostics.AssertFail("AQ_SlotUpdater::Init: operation " + update.Operation);
                return null;
        }
        if (item != null)
        {
            if (!item.HasID64)
                Diagnostics.AssertFail("AQ_SlotUpdater::Init: item not in the database");
            else
            {
                item.Record.BuildUpdate(out string sql, 2);
                job._queries.Add(sql);
            }
        }
        job.AcquireId();
        job.Init(owner);
        return job;
    }

    private static StorageSlotJob? Fail(int nLine)
    {
        Diagnostics.Log(LogFlags.Fatal, $"AQ_SlotUpdater::Init() Failed! - Line: {nLine}");
        Diagnostics.AssertFail("AQ_SlotUpdater::Init: line " + nLine);
        return null;
    }

    /// <inheritdoc/>
    public override bool Prepare() => true;

    /// <summary>AQ_SlotUpdater::Execute (0x45DC80): every statement on connection 0; false at the first error (logged).</summary>
    public override bool Execute()
    {
        foreach (string sql in _queries)
        {
            _countQuery?.Invoke();
            int nResult = _db.Execute(sql);
            if ((nResult & ~1) != 0)
            {
                Diagnostics.Log(LogFlags.Fatal, $"AQ_SlotUpdater::DB Query Error({nResult}): {sql}");
                return false;
            }
        }
        return true;
    }

    /// <summary>AQ_SlotUpdater::OnComplete (0x45DD50): the player gets the answer.</summary>
    public override bool OnComplete()
    {
        Host?.OnStorageJobDone(this, true);
        return true;
    }

    /// <summary>AQ_SlotUpdater::OnFail (0x45DD90): the player gets the failure.</summary>
    public override bool OnFail()
    {
        Host?.OnStorageJobDone(this, false);
        return true;
    }

    /// <inheritdoc/>
    public override void ReturnToPool()
    {
        base.ReturnToPool();
        _queries.Clear();
    }
}
