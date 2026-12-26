using JmxVsro.GameServer.Login;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Items;

/// <summary>
/// AQ_CharDataLoader of the target CHAR_DATA_LOAD_CHEST (AsyncQuery_CharDataLoader.cpp; job type
/// 0): the chest of the account a storage NPC opens (NPCReq_LoadStorage, GObjNPCNPC.cpp:227).
/// The chest gold, the chest items and the COS / linked storages of its items are read on the
/// first overlap task; the player gets the chest on the main task (CGObjPC::OnChestLoaded).
/// </summary>
/// <remarks>The original keeps the job in a class pool; the port makes a job per request.</remarks>
public sealed class ChestLoadJob(Game game) : OverlapJobLocal
{
    /// <summary>The query type of the character data loader (OnQuerySucceeded case 0).</summary>
    public const int QueryType = 0;

    /// <summary>+m_dwJID: the account.</summary>
    public uint JID { get; private set; }
    /// <summary>+m_dwCharID: the character.</summary>
    public uint CharID { get; private set; }
    /// <summary>+m_dw34: the NPC of the request (its game ID; the original keeps the pointer).</summary>
    public uint NpcID { get; private set; }
    /// <summary>+m_Data: the loaded chest items.</summary>
    public CharacterData Data { get; } = new();
    /// <summary>m_Data.m_dwGoldLow / m_dwGoldHigh: the chest gold (_GET_USER_GOLD).</summary>
    public long Gold { get; private set; }

    /// <summary>
    /// AQ_CharDataLoader::Init (sub_43D140, target 1): the JID and the CharID (both asserted), the
    /// NPC; the job is owned by the main task.
    /// </summary>
    public void Init(uint dwJID, uint dwCharID, uint dwNpcID)
    {
        if (dwJID == 0 || dwCharID == 0)
            Diagnostics.AssertFail("AQ_CharDataLoader::Init: JID / CharID 0");
        Init(game.Services.HasMain ? game.Services.Main.MainTask : null);
        AcquireId();
        JID = dwJID;
        CharID = dwCharID;
        NpcID = dwNpcID;
    }

    /// <inheritdoc/>
    public override bool Prepare() => true;

    /// <summary>
    /// AQ_CharDataLoader::Execute, CHAR_DATA_LOAD_CHEST: "{CALL _GET_USER_GOLD (%d, ?)}" with the JID
    /// (the bigint output; an ODBC error is logged "DB Query Error(%d): %s" and fails), the chest of
    /// the JID (CharData::LoadStorage, kind 1), then LoadCOS (NULL, FALSE).
    /// </summary>
    public override bool Execute()
    {
        game.CountQuery();
        string sql = $"{{CALL _GET_USER_GOLD ({unchecked((int)JID)}, ?)}}";
        int nResult = game.Services.Queries.CallWithReturnValue(sql, true, out long nGold);
        if ((nResult & ~1) != 0)
        {
            Diagnostics.Log(LogFlags.Fatal, $"DB Query Error({nResult}): {sql}");
            return false;
        }
        Gold = nGold;
        CharacterLoader loader = new(game.Services.Queries, game.Services.RefData, game.CountQuery, game.LocalNow);
        if (!loader.LoadStorage(StorageKind.Chest, JID, Data))
            return false;
        return loader.LoadCos(null, false, Data);
    }

    /// <summary>AQ_CharDataLoader::OnPost (chest target): the player of the JID is busy (asserted without one).</summary>
    public void OnPost()
    {
        if (game.FindPlayerByJID(JID) is { } pc)
            pc.SetAsyncQueryPending(1);
        else
            Diagnostics.AssertFail("AQ_CharDataLoader::OnPost: no player");
    }

    /// <summary>AQ_CharDataLoader::OnUnpost (chest target): the player of the JID is free again (asserted without one).</summary>
    public void OnUnpost()
    {
        if (game.FindPlayerByJID(JID) is { } pc)
            pc.SetAsyncQueryPending(0);
        else
            Diagnostics.AssertFail("AQ_CharDataLoader::OnUnpost: no player");
    }

    /// <summary>
    /// AQ_CharDataLoader::OnComplete (chest target): CGObjPC::OnAsyncQueryResult (job, TRUE) of the
    /// player of the JID. OnQuerySucceeded, case 0 (OnCharDataLoaded, GObjPC.cpp:855; the NPC is
    /// asserted): CGObjNPCNPC::OnStorageLoaded gives the player the chest
    /// (<see cref="PlayerCharacter.OnChestLoaded"/>); done unposts the job, a failure logs "AQ
    /// succeeded but AsyncQueryCompleted() error occurred [AQType: 0]" and disconnects (4).
    /// </summary>
    public override bool OnComplete()
    {
        if (game.FindPlayerByJID(JID) is not { } pc)
            return true;
        if (NpcID == 0)
            Diagnostics.AssertFail("OnCharDataLoaded: no NPC");
        if (pc.OnChestLoaded(game, Data, Gold))
        {
            OnUnpost();
            return true;
        }
        Diagnostics.Log(LogFlags.Warning, $"AQ succeeded but AsyncQueryCompleted() error occurred [AQType: {QueryType}]");
        game.DisconnectPlayer(pc, 4);
        return true;
    }

    /// <summary>
    /// AQ_CharDataLoader::OnFail (chest target): "Chest Data Loading Failed[JID: %d, CharID: %d]",
    /// then CGObjPC::OnAsyncQueryResult (job, FALSE): OnQueryFailed logs "AQ Failed! Log out!!
    /// [AQType: 0]" and disconnects the player (4).
    /// </summary>
    public override bool OnFail()
    {
        Diagnostics.Log(LogFlags.Warning, $"Chest Data Loading Failed[JID: {unchecked((int)JID)}, CharID: {unchecked((int)CharID)}]");
        if (game.FindPlayerByJID(JID) is { } pc)
        {
            Diagnostics.Log(LogFlags.Warning, $"AQ Failed! Log out!! [AQType: {QueryType}]");
            game.DisconnectPlayer(pc, 4);
        }
        return true;
    }
}
