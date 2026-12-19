using OpenVSRO.ServerCommon.Guilds;
using OpenVSRO.ShardManager.Protocol;

namespace OpenVSRO.ShardManager.Votes;

/// <summary>
/// The guild master votes (CVoteManager, Vote.cpp; static object 0x89a884, g_pVoteManager
/// 0x8a8934). Ballots come from the game servers with 0x7908; progress and results go to every
/// game server as 0x3908. Everything runs on the main thread.
/// </summary>
public sealed class VoteManager(ShardServices services)
{
    /// <summary>The milliseconds of a guild master vote (ten minutes).</summary>
    public const uint GuildMasterVoteDuration = 600000;

    /// <summary>+04 m_IDPool: the vote IDs.</summary>
    private readonly IdPool _idPool = new();
    /// <summary>+24 m_mapVote: the votes by ID (ordered: the updates follow the ID order).</summary>
    private readonly SortedDictionary<uint, Vote> _votes = [];

    /// <summary>The services of the shard.</summary>
    public ShardServices Services => services;

    /// <summary>The votes by ID.</summary>
    public IReadOnlyDictionary<uint, Vote> Votes => _votes;

    /// <summary>GetTickCount: the milliseconds of the vote times. Not in the original: settable for the tests.</summary>
    internal Func<uint> TickCount { get; set; } = () => (uint)Environment.TickCount;

    /// <summary>
    /// Every message the votes broadcast. Not in the original: an observer for the tests.
    /// </summary>
    internal Action<Msg>? SentMessages { get; set; }

    /// <summary>Broadcast (Vote.cpp): BroadcastToGameServers.</summary>
    internal void Broadcast(Msg msg)
    {
        SentMessages?.Invoke(msg);
        if (services.HasMain)
            services.Main.BroadcastToGameServers(msg, 0);
    }

    /// <summary>
    /// CVoteManager::CreateVote (0x461d60, CGuildManager::OnMasterVoteStart): a guild master vote
    /// of ten minutes with a new ID; null (asserted) when no ID is left or the ID is in use.
    /// </summary>
    public Vote? CreateVote(uint dwGuildID)
    {
        Vote? vote = new(this);
        vote.Reset();
        uint dwID = _idPool.Alloc();
        if (dwID == 0)
        {
            PooledObject.FreePtr(ref vote);
            Diagnostics.AssertFail("CVoteManager::CreateVote: no ID");
            return null;
        }
        vote.Start(dwID, Vote.KindGuildMaster, dwGuildID, GuildMasterVoteDuration, TickCount());
        if (!InsertVote(vote))
        {
            Diagnostics.AssertFail("CVoteManager::CreateVote: insert");
            PooledObject.FreePtr(ref vote);
            return null;
        }
        return vote;
    }

    /// <summary>CVoteManager::FindOrEraseVote (0x461dd0): the vote, erased from the map with <paramref name="bErase"/>.</summary>
    public Vote? FindVote(uint dwVoteID, bool bErase)
    {
        if (!_votes.TryGetValue(dwVoteID, out Vote? vote))
            return null;
        if (bErase)
            _votes.Remove(dwVoteID);
        return vote;
    }

    /// <summary>CVoteManager::InsertVote (0x461fc0): false (asserted) for an ID in use.</summary>
    public bool InsertVote(Vote vote)
    {
        if (!_votes.TryAdd(vote.ID, vote))
        {
            Diagnostics.AssertFail("CVoteManager::InsertVote: ID in use");
            return false;
        }
        return true;
    }

    /// <summary>
    /// CVoteManager::RemoveVote (0x462120; CGuildCommon::Clear, CGuildManager::OnMasterVoteStart):
    /// the vote leaves the map and goes back to its pool. Its ID is not returned (only an
    /// expired vote returns it, <see cref="Update"/>).
    /// </summary>
    public void RemoveVote(IGuildVote vote)
    {
        FindVote(vote.ID, true);
        if (vote is Vote pooled)
        {
            Vote? freed = pooled;
            PooledObject.FreePtr(ref freed);
        }
    }

    /// <summary>
    /// CVoteManager::OnBallot (CMainProcess::OnMsg_7908, 0x461e40): {BYTE 2, vote, BYTE kind, CharID,
    /// BYTE choice} (another subtype or an unknown vote asserts; another kind is ignored). An
    /// invalid ballot is ignored; a counted one is broadcast as 0x3908 {2, ...}; a deciding one as
    /// {3, vote, 1, winner}, then the vote ends (<see cref="Vote.OnDecided"/>) and is removed.
    /// </summary>
    public void OnBallot(Msg msg)
    {
        byte bySubType = msg.ReadByte();
        if (bySubType != VoteNotifyTypes.BallotCast)
        {
            Diagnostics.AssertFail($"CVoteManager::OnBallot: subtype {bySubType}");
            return;
        }
        uint dwVoteID = msg.ReadUInt32();
        byte byKind = msg.ReadByte();
        uint dwCharID = msg.ReadUInt32();
        byte byChoice = msg.ReadByte();
        Vote? vote = FindVote(dwVoteID, false);
        if (vote == null)
        {
            Diagnostics.AssertFail("CVoteManager::OnBallot: no vote");
            return;
        }
        if (vote.Kind != byKind)
            return;
        ushort wResult = vote.CastBallot(dwCharID, byChoice);
        if (wResult == 2)
            return;
        if (wResult != Vote.ResultDecided)
        {
            Broadcast(VoteMessages.BallotCast(vote.ID, dwCharID, byChoice));
            return;
        }
        Broadcast(VoteMessages.Result(vote.ID, 1, vote.Choices[byChoice]));
        vote.OnDecided();
        RemoveVote(vote);
    }

    /// <summary>
    /// CVoteManager::Update (CMainProcess_TickVoteManager, every 10 s, 0x462030): every vote
    /// updates (progress after a minute); an expired vote returns its ID and is removed.
    /// </summary>
    public void Update()
    {
        uint dwTick = TickCount();
        List<Vote>? expired = null;
        foreach (Vote vote in _votes.Values)
        {
            if (vote.Update(dwTick) >= 0)
                continue;
            expired ??= [];
            expired.Add(vote);
        }
        if (expired == null)
            return;
        foreach (Vote vote in expired)
        {
            if (vote.ID != 0)
                _idPool.Free(vote.ID);
            RemoveVote(vote);
        }
    }
}
