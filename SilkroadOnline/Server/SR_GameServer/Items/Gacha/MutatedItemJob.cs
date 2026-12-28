using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerFramework;

namespace JmxVsro.GameServer.Items.Gacha;

/// <summary>
/// AQ_MutatedItem (AsyncQuery_MutatedItem.cpp; job type 14): the database update of an inventory
/// item whose record changed in place (a gacha ticket that became a capsule, a capsule that
/// became its ticket again). The statement is built on the main task (<see cref="Init"/>), run on
/// the second overlap task, and the player of the JID gets the result
/// (<see cref="PlayerCharacter.OnItemMutated"/>).
/// </summary>
/// <remarks>The original keeps the job in a class pool; the port makes one per update.</remarks>
public sealed class MutatedItemJob(Game game) : OverlapJobLocal
{
    /// <summary>AQ_TYPE_MUTATED_ITEM.</summary>
    public const int QueryType = 14;
    /// <summary>MUTATED_ITEM_REFITEMID: the reference of the item changed.</summary>
    public const byte FlagRefItemID = 0x01;

    /// <summary>m_dwJID: the player.</summary>
    public uint JID { get; private set; }
    /// <summary>m_bySlot: the inventory slot of the item.</summary>
    public byte Slot { get; private set; }
    /// <summary>m_byFlags: the parts that changed (the 0x3040 mask).</summary>
    public byte Flags { get; private set; }
    /// <summary>m_dw28: what follows the update (1 the gacha notice, 2 nothing).</summary>
    public uint Kind { get; private set; }
    /// <summary>m_w50: the TypeID of the item before the change.</summary>
    public ushort OldTypeID { get; private set; }
    /// <summary>m_dw54: the gacha reward of kind 1 (null for none).</summary>
    public ServerCommon.Reference.RefGachaItemSet? Reward { get; private set; }
    /// <summary>m_strQuery.</summary>
    public string Query { get; private set; } = string.Empty;

    /// <summary>
    /// AQ_MutatedItem::Init (AsyncQuery_MutatedItem.cpp:38): the owner task and the statement
    /// (<see cref="BuildQuery"/>; false when it cannot be built), then the values.
    /// </summary>
    public bool Init(byte byFlags, uint dwJID, byte bySlot, InstanceItem item, uint dwKind, ushort wOldTypeID,
                     ServerCommon.Reference.RefGachaItemSet? reward)
    {
        Init(game.Services.HasMain ? game.Services.Main.MainTask : null);
        if (!BuildQuery(byFlags, item))
            return false;
        Slot = bySlot;
        JID = dwJID;
        Flags = byFlags;
        Reward = reward;
        Kind = dwKind;
        OldTypeID = wOldTypeID;
        AcquireId();
        return true;
    }

    /// <summary>
    /// AQ_MutatedItem::BuildQuery (AsyncQuery_MutatedItem.cpp:53): no flags asserts; only the
    /// reference gives "UPDATE _ITEMS SET REFITEMID = %d WHERE ID64 = %I64d"; otherwise the update
    /// of the record's dirty columns, with " REFITEMID=%d, " after its "SET" when the reference
    /// changed too.
    /// </summary>
    private bool BuildQuery(byte byFlags, InstanceItem item)
    {
        Query = string.Empty;
        if (byFlags == 0)
        {
            Diagnostics.AssertFail("AQ_MutatedItem::BuildQuery: no flags");
            return false;
        }
        if (byFlags == FlagRefItemID)
        {
            Query = FormattableString.Invariant($"UPDATE _ITEMS SET REFITEMID = {item.RefItemID} WHERE ID64 = {item.ID64}");
            return Query.Length != 0;
        }
        if (item.BuildUpdate(out string sql, -1) == 0 || sql.Length == 0)
            return false;
        if ((byFlags & FlagRefItemID) != 0)
        {
            int nPos = sql.IndexOf("SET", StringComparison.Ordinal);
            if (nPos < 0)
                return false;
            string head = sql[..(nPos + 3)];
            string tail = sql[(nPos + 3)..];
            sql = FormattableString.Invariant($"{head} REFITEMID={item.RefItemID}, {tail}");
        }
        Query = sql;
        return Query.Length != 0;
    }

    /// <inheritdoc/>
    public override bool Prepare() => true;

    /// <summary>
    /// AQ_MutatedItem::Execute (AsyncQuery_MutatedItem.cpp:86): the statement; an ODBC error logs
    /// "DB Query Error(%d): %s".
    /// </summary>
    public override bool Execute()
    {
        game.CountQuery();
        int nResult = game.Services.Queries.ExecuteWithReturnValue(Query, out _);
        if ((nResult & ~1) == 0)
            return true;
        Diagnostics.Log(LogFlags.Fatal, $"DB Query Error({nResult}): {Query}");
        return false;
    }

    /// <summary>AQ_MutatedItem::OnComplete: the player of the JID gets the result (succeeded). True.</summary>
    public override bool OnComplete()
    {
        if (game.FindPlayerByJID(JID) is { } pc)
            pc.OnMutatedItemJobResult(game, this, true);
        return true;
    }

    /// <summary>AQ_MutatedItem::OnFail: the player of the JID gets the result (failed). True.</summary>
    public override bool OnFail()
    {
        if (game.FindPlayerByJID(JID) is { } pc)
            pc.OnMutatedItemJobResult(game, this, false);
        return true;
    }

    /// <summary>AQ_MutatedItem::OnPost: the player of the JID is busy (a JID of 0 asserts).</summary>
    public void OnPost()
    {
        if (JID == 0)
            Diagnostics.AssertFail("AQ_MutatedItem::OnPost: no JID");
        game.FindPlayerByJID(JID)?.SetAsyncQueryPending(1);
    }

    /// <summary>AQ_MutatedItem::OnUnpost (sub_465670): the player of the JID is free again.</summary>
    public void OnUnpost() => game.FindPlayerByJID(JID)?.SetAsyncQueryPending(0);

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
