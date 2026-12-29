using JmxVsro.GameServer.Login;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Social.Guilds;

/// <summary>
/// AQ_CharDataLoader of the target CHAR_DATA_LOAD_GUILD_CHEST (5; AsyncQuery_CharDataLoader.cpp;
/// job type 0): the guild chest a guild NPC opens for the guild's lock member
/// (CGObjNPCNPC::OnAvatarStorageRequest, NPCReq_LoadStorage with interaction 15). The guild gold,
/// the guild chest items and the COS of its items are read on the first overlap task; the player
/// gets the guild chest on the main task (<see cref="PlayerCharacter.OnGuildChestLoaded"/>).
/// </summary>
/// <remarks>
/// The original reads the player's guild ID on the overlap task (CGame::FindPCByJID, no player
/// fails the job); the port takes it on the main task when the job is made, as the overlap task
/// may not touch the player. As the C++ OpenVSRO (not in the original, whose OnPost / OnUnpost do
/// nothing for this target), the player is busy while the job runs, like for the own chest. The
/// original keeps the job in a class pool; the port makes a job per request.
/// </remarks>
public sealed class GuildChestLoadJob(Game game) : OverlapJobLocal
{
    /// <summary>The query type of the character data loader (OnQuerySucceeded case 0).</summary>
    public const int QueryType = 0;
    /// <summary>CHAR_DATA_LOAD_GUILD_CHEST.</summary>
    public const int Target = 5;

    /// <summary>+m_dwJID: the account.</summary>
    public uint JID { get; private set; }
    /// <summary>+m_dwCharID: the character.</summary>
    public uint CharID { get; private set; }
    /// <summary>+m_dw34: the NPC of the request (its game ID; the original keeps the pointer).</summary>
    public uint NpcID { get; private set; }
    /// <summary>+0x38 m_dwShardID (0 after Init; only the failure log shows it).</summary>
    public uint ShardID { get; private set; }
    /// <summary>The guild of the player when the job was made (0: the job fails).</summary>
    public uint GuildID { get; private set; }
    /// <summary>+m_Data: the loaded guild chest items.</summary>
    public CharacterData Data { get; } = new();
    /// <summary>m_Data.m_dwGoldLow / m_dwGoldHigh: the guild gold (_GET_GUILD_GOLD).</summary>
    public long Gold { get; private set; }

    /// <summary>
    /// AQ_CharDataLoader::Init (sub_43D140, target 5): the JID and the CharID (both asserted), the
    /// NPC, the shard ID 0; the job is owned by the main task.
    /// </summary>
    public void Init(uint dwJID, uint dwCharID, uint dwNpcID, uint dwGuildID)
    {
        if (dwJID == 0 || dwCharID == 0)
            Diagnostics.AssertFail("AQ_CharDataLoader::Init: JID / CharID 0");
        Init(game.Services.HasMain ? game.Services.Main.MainTask : null);
        AcquireId();
        JID = dwJID;
        CharID = dwCharID;
        NpcID = dwNpcID;
        ShardID = 0;
        GuildID = dwGuildID;
    }

    /// <summary>
    /// GameDBJob_Post (job, 0): the job goes to the first overlap task (<see cref="Game.NpcJobPoster"/>);
    /// a job that is not posted lets the player go again and goes back to its pool.
    /// </summary>
    public static bool Post(Game game, GuildChestLoadJob job)
    {
        job.OnPost();
        if (game.NpcJobPoster?.Invoke(job) == true)
            return true;
        job.OnUnpost();
        job.ReturnToPool();
        return false;
    }

    /// <summary>AQ_CharDataLoader::OnPost: the player of the JID is busy (asserted without one).</summary>
    private void OnPost() => SetPlayerPending(1);

    /// <summary>AQ_CharDataLoader::OnUnpost: the player of the JID is free again (asserted without one).</summary>
    private void OnUnpost() => SetPlayerPending(0);

    private void SetPlayerPending(byte byPending)
    {
        if (game.FindPlayerByJID(JID) is { } pc)
            pc.SetAsyncQueryPending(byPending);
        else
            Diagnostics.AssertFail("AQ_CharDataLoader: no player for the guild chest");
    }

    /// <inheritdoc/>
    public override bool Prepare() => true;

    /// <summary>
    /// AQ_CharDataLoader::Execute, CHAR_DATA_LOAD_GUILD_CHEST (AsyncQuery_CharDataLoader.cpp:1032):
    /// "{CALL _GET_GUILD_GOLD (%d, ?)}" with the guild ID (the bigint output; an
    /// ODBC error is logged "DB Query Error(%d): %s" and fails), the guild chest of the guild
    /// (CharData::LoadStorage, kind 4), then LoadCOS (NULL, FALSE).
    /// </summary>
    public override bool Execute()
    {
        game.CountQuery();
        string sql = $"{{CALL _GET_GUILD_GOLD ({unchecked((int)GuildID)}, ?)}}";
        int nResult = game.Services.Queries.CallWithReturnValue(sql, true, out long nGold);
        if ((nResult & ~1) != 0)
        {
            Diagnostics.Log(LogFlags.Fatal, $"DB Query Error({nResult}): {sql}");
            return false;
        }
        Gold = nGold;
        CharacterLoader loader = new(game.Services.Queries, game.Services.RefData, game.CountQuery, game.LocalNow);
        if (!loader.LoadStorage(StorageKind.GuildChest, GuildID, Data))
            return false;
        return loader.LoadCos(null, false, Data);
    }

    /// <summary>
    /// AQ_CharDataLoader::OnComplete (guild chest target): CGObjPC::OnAsyncQueryResult (job, TRUE)
    /// of the player of the JID. OnQuerySucceeded, case 0 (OnCharDataLoaded, GObjPC.cpp:855; the
    /// NPC is asserted): CGObjNPCNPC::OnStorageLoaded case 5 gives the player the guild chest
    /// (<see cref="PlayerCharacter.OnGuildChestLoaded"/>); done unposts the job, a failure logs "AQ succeeded but
    /// AsyncQueryCompleted() error occurred [AQType: 0]" and disconnects (4).
    /// </summary>
    public override bool OnComplete()
    {
        if (game.FindPlayerByJID(JID) is not { } pc)
            return true;
        if (NpcID == 0)
            Diagnostics.AssertFail("OnCharDataLoaded: no NPC");
        if (pc.OnGuildChestLoaded(game, Data, Gold))
        {
            OnUnpost();
            return true;
        }
        Diagnostics.Log(LogFlags.Warning, $"AQ succeeded but AsyncQueryCompleted() error occurred [AQType: {QueryType}]");
        game.DisconnectPlayer(pc, 4);
        return true;
    }

    /// <summary>
    /// AQ_CharDataLoader::OnFail (guild chest target): "Guild Chest Data Loading Failed[JID: %d,
    /// CharID: %d, ShardID: %d]", then CGObjPC::OnAsyncQueryResult (job, FALSE): OnQueryFailed logs
    /// "AQ Failed! Log out!! [AQType: 0]" and disconnects the player (4).
    /// </summary>
    public override bool OnFail()
    {
        Diagnostics.Log(LogFlags.Warning,
            $"Guild Chest Data Loading Failed[JID: {unchecked((int)JID)}, CharID: {unchecked((int)CharID)}, ShardID: {unchecked((int)ShardID)}]");
        if (game.FindPlayerByJID(JID) is { } pc)
        {
            Diagnostics.Log(LogFlags.Warning, $"AQ Failed! Log out!! [AQType: {QueryType}]");
            game.DisconnectPlayer(pc, 4);
        }
        return true;
    }
}
