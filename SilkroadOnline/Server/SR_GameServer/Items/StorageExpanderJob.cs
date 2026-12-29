using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerFramework;

namespace JmxVsro.GameServer.Items;

/// <summary>
/// AQ_StorageExpander (AsyncQuery_Storage.cpp:1912; job type 17): the UPDATE statement of an
/// inventory that grows (kind 0, InventorySize of the character record, group 8) or of the chest
/// (kind 3, ChestSize of the _ChestInfo record, group 2). The record changes on the main task
/// (<see cref="Init"/>); the player of the JID gets the result
/// (<see cref="PlayerCharacter.OnStorageExpanderJobResult"/>).
/// </summary>
/// <remarks>The original keeps the job in a class pool; the port makes one per expansion.</remarks>
public sealed class StorageExpanderJob(Game game) : OverlapJobLocal
{
    /// <summary>AQ_TYPE_STORAGE_EXPANDER.</summary>
    public const int QueryType = 17;
    /// <summary>The kind of the inventory.</summary>
    public const int KindInventory = 0;
    /// <summary>The kind of the chest.</summary>
    public const int KindChest = 3;

    /// <summary>m_dwJID: the player.</summary>
    public uint JID { get; private set; }
    /// <summary>m_dwOwnerID: the game ID of the player.</summary>
    public uint OwnerID { get; private set; }
    /// <summary>m_nKind: 0 the inventory, 3 the chest.</summary>
    public int Kind { get; private set; }
    /// <summary>m_strQuery.</summary>
    public string Query { get; private set; } = string.Empty;

    /// <summary>
    /// AQ_StorageExpander::Init (sub_45DE20): the owner task, the player and the statement: kind 0
    /// adds <paramref name="nAmount"/> to InventorySize (group 8), kind 3 to the chest size (group
    /// 2). False without a player, for another kind or without statement.
    /// </summary>
    public bool Init(PlayerCharacter? pc, int nAmount, int nKind)
    {
        Init(game.Services.HasMain ? game.Services.Main.MainTask : null);
        if (pc == null)
            return false;
        JID = pc.JID;
        OwnerID = pc.GameID;
        Kind = nKind;
        string sql;
        if (nKind == KindInventory)
        {
            pc.Record.InventorySize += nAmount;
            if (pc.Record.BuildUpdate(out sql, 8) == 0)
                return false;
        }
        else if (nKind == KindChest)
        {
            if (pc.ChestInfo is not { } chest)
                return false;
            chest.AddChestSize((byte)nAmount);
            if (chest.BuildUpdate(out sql, 2) == 0)
                return false;
        }
        else
        {
            return false;
        }
        Query = sql;
        AcquireId();
        return Query.Length != 0;
    }

    /// <inheritdoc/>
    public override bool Prepare() => true;

    /// <summary>
    /// AQ_StorageExpander::Execute (vf06): the statement; an ODBC error logs
    /// "AQ_StorageExpander::DB Query Error(%d): %s".
    /// </summary>
    public override bool Execute()
    {
        game.CountQuery();
        int nResult = game.Services.Queries.ExecuteWithReturnValue(Query, out _);
        if ((nResult & ~1) == 0)
            return true;
        Diagnostics.Log(LogFlags.Fatal, $"AQ_StorageExpander::DB Query Error({nResult}): {Query}");
        return false;
    }

    /// <summary>AQ_StorageExpander::OnComplete (sub_450320): the player of the JID gets the result (succeeded). True.</summary>
    public override bool OnComplete()
    {
        if (game.FindPlayerByJID(JID) is { } pc)
            pc.OnStorageExpanderJobResult(game, this, true);
        return true;
    }

    /// <summary>AQ_StorageExpander::OnFail (vf08): the player of the JID gets the result (failed). True.</summary>
    public override bool OnFail()
    {
        if (game.FindPlayerByJID(JID) is { } pc)
            pc.OnStorageExpanderJobResult(game, this, false);
        return true;
    }

    /// <summary>AQ_StorageExpander::OnPost (vf09): the player of the JID is busy (a JID of 0 asserts).</summary>
    public void OnPost()
    {
        if (JID == 0)
            Diagnostics.AssertFail("AQ_StorageExpander::OnPost: no JID");
        game.FindPlayerByJID(JID)?.SetAsyncQueryPending(1);
    }

    /// <summary>AQ_StorageExpander::OnUnpost (vf10): the player of the JID is free again (a JID of 0 asserts).</summary>
    public void OnUnpost()
    {
        if (JID == 0)
            Diagnostics.AssertFail("AQ_StorageExpander::OnUnpost: no JID");
        game.FindPlayerByJID(JID)?.SetAsyncQueryPending(0);
    }

    /// <summary>
    /// GameDBJob_Post (task 1) of the job: OnPost holds the player, then the second overlap task;
    /// a job that is not posted lets the player go again. False then.
    /// </summary>
    public bool Post()
    {
        OnPost();
        if (game.PostTimedJob(this))
            return true;
        OnUnpost();
        ReturnToPool();
        return false;
    }
}
