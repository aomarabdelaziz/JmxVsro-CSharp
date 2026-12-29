using JmxVsro.BSLib.DB;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerFramework;

namespace JmxVsro.GameServer.Items.Consumables;

/// <summary>
/// AQ_AvatarSpecial (AsyncQuery_LogWriter.cpp:51; job type 26): the database update of an avatar
/// item whose period changed (CGItemEquip::ActivateAvatarItem, UseMiscItem TypeID4 16). The
/// statement is built on the main task (<see cref="Init"/>), run on the second overlap task, and
/// the player of the JID gets the result (<see cref="OnResult"/>).
/// </summary>
/// <remarks>The original keeps the job in a class pool; the port makes one per update.</remarks>
public sealed class AvatarSpecialJob(Game game) : OverlapJobLocal
{
    /// <summary>AQ_TYPE_AVATAR_SPECIAL.</summary>
    public const int QueryType = 26;
    /// <summary>m_dw2C 1: the period of a 3-1-14 item was extended (item log 0x98).</summary>
    public const uint KindPeriod = 1;
    /// <summary>m_dw2C 2: an avatar item was activated (item log 0x97).</summary>
    public const uint KindActivate = 2;
    /// <summary>The item log operation of <see cref="KindPeriod"/>.</summary>
    public const byte LogOpPeriod = 0x98;
    /// <summary>The item log operation of <see cref="KindActivate"/>.</summary>
    public const byte LogOpActivate = 0x97;

    /// <summary>m_dwJID: the player.</summary>
    public uint JID { get; private set; }
    /// <summary>m_dw2C: what the update was (<see cref="KindPeriod"/> / <see cref="KindActivate"/>).</summary>
    public uint Kind { get; private set; }
    /// <summary>m_byOp: 0x10.</summary>
    public byte Op { get; private set; }
    /// <summary>m_pItem: the avatar item.</summary>
    public InventoryItem? Item { get; private set; }
    /// <summary>m_strQuery.</summary>
    public string Query { get; private set; } = string.Empty;

    /// <summary>
    /// AQ_AvatarSpecial::Init (sub_439520): the owner task and the update of every dirty group of
    /// <paramref name="record"/> (false when there is none), then the values (m_byOp 0x10).
    /// </summary>
    public bool Init(uint dwJID, DBRecord record, uint dwKind, InventoryItem? item)
    {
        Init(game.Services.HasMain ? game.Services.Main.MainTask : null);
        Query = string.Empty;
        if (record.BuildUpdate(out string sql, -1) == 0 || sql.Length == 0)
            return false;
        Query = sql;
        Kind = dwKind;
        Op = 0x10;
        JID = dwJID;
        Item = item;
        AcquireId();
        return true;
    }

    /// <inheritdoc/>
    public override bool Prepare() => true;

    /// <summary>
    /// sub_4395C0 (AQ_AvatarSpecial::Execute): the statement; an ODBC error logs "DB Query
    /// Error(%d): %s".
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

    /// <summary>sub_44E310: the player of the JID gets the result (succeeded). True.</summary>
    public override bool OnComplete()
    {
        if (game.FindPlayerByJID(JID) is { } pc)
            OnResult(pc, true);
        return true;
    }

    /// <summary>sub_44E340: the player of the JID gets the result (failed). True.</summary>
    public override bool OnFail()
    {
        if (game.FindPlayerByJID(JID) is { } pc)
            OnResult(pc, false);
        return true;
    }

    /// <summary>
    /// CGObjPC::OnAsyncQueryResult for type 26. Succeeded (OnAvatarSpecialDone, GObjPC.cpp:1539):
    /// item log 0x98 (kind 1) or 0x97 (kind 2; another kind asserts) with the job as its item, then
    /// the player is free again (OnUnpost). Failed (OnQueryFailed, no case of its own): "AQ Failed!
    /// Log out!! [AQType: 26]" and the player is disconnected (4).
    /// </summary>
    /// <remarks>
    /// The original passes the job as the log's item, whose serial and RefObjID slots read the
    /// avatar item (GetItemSerial / GetItemRefObjID); the port passes the avatar item.
    /// </remarks>
    private void OnResult(PlayerCharacter pc, bool bSucceeded)
    {
        if (!bSucceeded)
        {
            Diagnostics.Log(LogFlags.Warning, $"AQ Failed! Log out!! [AQType: {QueryType}]");
            game.DisconnectPlayer(pc, 4);
            return;
        }
        byte byOperation;
        if (Kind == KindPeriod)
            byOperation = LogOpPeriod;
        else if (Kind == KindActivate)
            byOperation = LogOpActivate;
        else
        {
            Diagnostics.AssertFail("OnAvatarSpecialDone: kind " + Kind);
            OnUnpost();
            return;
        }
        game.Services.Log.LogItem(pc, null, byOperation, 0xFF, 0xFF, 0, 0, Item, null, 0);
        OnUnpost();
    }

    /// <summary>AQ_AvatarSpecial::OnPost (vf09, 0x439640): the player of the JID is busy (a JID of 0 asserts).</summary>
    public void OnPost()
    {
        if (JID == 0)
            Diagnostics.AssertFail("AQ_AvatarSpecial::OnPost: no JID");
        game.FindPlayerByJID(JID)?.SetAsyncQueryPending(1);
    }

    /// <summary>sub_44E390 (AQ_AvatarSpecial::OnUnpost): the player of the JID is free again.</summary>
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

    /// <summary>AQ_AvatarSpecial::ReleaseId (vf02, 0x439500): the statement, the JID, the op and the item are cleared.</summary>
    public override void ReturnToPool()
    {
        Query = string.Empty;
        JID = 0;
        Op = 0;
        Item = null;
        base.ReturnToPool();
    }
}
