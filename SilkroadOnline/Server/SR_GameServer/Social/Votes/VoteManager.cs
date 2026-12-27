using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Social.Guilds;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Social.Votes;

/// <summary>
/// CVoteManager (Vote.cpp; the singleton 0xD6A9A0): the game server's copies of the votes, kept by
/// the shard manager's notices 0x3908 (<see cref="OnShardMsg"/>); the candidates request 0x7106
/// and the ballot request 0x7107 of the players.
/// </summary>
public sealed class VoteManager(Game game)
{
    /// <summary>MSG_VOTE_CANDIDATES_ACK.</summary>
    public const ushort CandidatesAck = 0xB106;
    /// <summary>VOTE_ERROR_NO_VOTE / VOTE_ERROR_NO_CANDIDATE.</summary>
    public const ushort ErrorNoVote = 0x5006, ErrorNoCandidate = 0x5008;
    /// <summary>SM_VOTE_BALLOT: the kind of the ballot to the shard manager.</summary>
    public const byte ShardBallot = 2;
    /// <summary>The value of a new vote (CVoteManager::CreateVote).</summary>
    public const uint NewVoteValue = 600000;

    private readonly SortedDictionary<uint, Vote> _votes = [];

    /// <summary>The votes of the server.</summary>
    public int Count => _votes.Count;

    /// <summary>CVoteManager::FindVote: null for an unknown vote.</summary>
    public Vote? FindVote(uint dwVoteID) => _votes.GetValueOrDefault(dwVoteID);

    /// <summary>
    /// CVoteManager::SendCandidates (sub_5E7F00): 0xB106 {1, vote ID, the candidates
    /// (<see cref="Vote.WriteCandidates"/>)} to the player; 0x5006 for an unknown vote.
    /// </summary>
    public ushort SendCandidates(uint dwVoteID, PlayerCharacter pc)
    {
        Vote? vote = FindVote(dwVoteID);
        if (vote == null)
            return ErrorNoVote;
        if (pc.AllocClientMsg(CandidatesAck) is { } msg)
        {
            msg.WriteByte(1).WriteUInt32(vote.ID);
            vote.WriteCandidates(msg);
            pc.SendClientMsg(msg);
        }
        return 1;
    }

    /// <summary>
    /// CVoteManager::Vote (sub_5E7EA0): 0x5006 for an unknown vote; 0x5008 when the CharID is no
    /// candidate or the choice is out of range; else the ballot goes to the shard manager.
    /// </summary>
    public ushort CastVote(uint dwVoteID, uint dwCharID, byte byChoice)
    {
        Vote? vote = FindVote(dwVoteID);
        if (vote == null)
            return ErrorNoVote;
        if (!vote.IsCandidate(dwCharID) || byChoice >= vote.Candidates.Count || byChoice >= vote.Tally.Count)
            return ErrorNoCandidate;
        vote.SendBallot(game, dwCharID, byChoice);
        return 1;
    }

    /// <summary>
    /// CVoteManager::CreateVote (sub_5E7E20): a vote of the ID for the guild with the value
    /// 600000; another kind than 0 asserts and gives null.
    /// </summary>
    public Vote? CreateVote(uint dwVoteID, byte byKind, uint dwGuildID)
    {
        Vote vote = new();
        vote.Reset();
        if (byKind != 0)
        {
            Diagnostics.AssertFail("CVoteManager::CreateVote: kind " + byKind);
            return null;
        }
        vote.Init(dwVoteID, 0, dwGuildID, NewVoteValue);
        _votes.TryAdd(dwVoteID, vote);
        return vote;
    }

    /// <summary>
    /// CVoteManager::RemoveVote (sub_5E80B0): the ballots go and the vote leaves the manager; an
    /// unknown vote asserts (and is only reset).
    /// </summary>
    public void RemoveVote(Vote vote)
    {
        if (!_votes.Remove(vote.ID))
        {
            Diagnostics.AssertFail("CVoteManager::RemoveVote: unknown vote " + vote.ID);
            vote.Reset();
            return;
        }
        vote.ClearResults();
        vote.Reset();
    }

    /// <summary>
    /// CVoteManager::OnShardMsg (sub_5E8140; 0x3908): {kind, ...}: 1 a vote is created, 2 a
    /// ballot, 3 a vote is finished, 5 the value changed; another kind asserts. The rest is skipped.
    /// </summary>
    public void OnShardMsg(Msg msg)
    {
        byte byKind = msg.ReadByte();
        switch (byKind)
        {
            case 1:
                OnVoteCreatedMsg(msg);
                break;
            case 2:
                OnBallotMsg(msg);
                break;
            case 3:
                OnVoteFinishedMsg(msg);
                break;
            case 5:
                OnVoteValueChanged(msg);
                break;
            default:
                Diagnostics.AssertFail("CVoteManager::OnShardMsg: kind " + byKind);
                break;
        }
        msg.SkipRemaining();
    }

    // sub_5E82C0: {vote ID, kind, guild ID, BYTE count, CharIDs}; the guild of kind 0 hears of it
    // (CGuild::OnVoteNotify kind 1).
    private void OnVoteCreatedMsg(Msg msg)
    {
        uint dwVoteID = msg.ReadUInt32();
        byte byKind = msg.ReadByte();
        uint dwGuildID = msg.ReadUInt32();
        byte byCount = msg.ReadByte();
        Vote? vote = CreateVote(dwVoteID, byKind, dwGuildID);
        if (vote == null)
        {
            Diagnostics.AssertFail("CVoteManager::OnVoteCreatedMsg: no vote");
            return;
        }
        for (byte i = byCount; i != 0; --i)
            vote.AddCandidate(msg.ReadUInt32());
        if (byKind != 0)
        {
            Diagnostics.AssertFail("CVoteManager::OnVoteCreatedMsg: kind " + byKind);
            return;
        }
        if (game.Guilds.FindGuild(dwGuildID) is not Guild guild)
        {
            Diagnostics.AssertFail("CVoteManager::OnVoteCreatedMsg: no guild " + dwGuildID);
            return;
        }
        guild.OnVoteNotify(game, vote, 1, 0, 0);
    }

    // sub_5E8210: {vote ID, CharID, choice} (CVote::OnBallot).
    private void OnBallotMsg(Msg msg)
    {
        uint dwVoteID = msg.ReadUInt32();
        uint dwCharID = msg.ReadUInt32();
        byte byChoice = msg.ReadByte();
        Vote? vote = FindVote(dwVoteID);
        if (vote == null)
        {
            Diagnostics.AssertFail("CVoteManager::OnBallotMsg: no vote " + dwVoteID);
            return;
        }
        vote.OnBallot(game, dwCharID, byChoice);
    }

    // sub_5E8400: {vote ID, result, (result 1) DWORD}: the guild hears of it (kind 3), then the vote
    // goes. An unknown guild removes the vote once (the original twice, the second only asserting).
    private void OnVoteFinishedMsg(Msg msg)
    {
        uint dwVoteID = msg.ReadUInt32();
        byte byResult = msg.ReadByte();
        Vote? vote = FindVote(dwVoteID);
        if (vote == null)
        {
            Diagnostics.AssertFail("CVoteManager::OnVoteFinishedMsg: no vote " + dwVoteID);
            return;
        }
        if (vote.Kind != 0)
        {
            Diagnostics.AssertFail("CVoteManager::OnVoteFinishedMsg: kind " + vote.Kind);
            RemoveVote(vote);
            return;
        }
        if (game.Guilds.FindGuild(vote.GuildID) is not Guild guild)
        {
            RemoveVote(vote);
            Diagnostics.AssertFail("CVoteManager::OnVoteFinishedMsg: no guild");
            return;
        }
        uint dwValue = 0;
        if (byResult == 1)
            dwValue = msg.ReadUInt32();
        guild.OnVoteNotify(game, vote, 3, byResult, dwValue);
        RemoveVote(vote);
    }

    // sub_5E84E0: {vote ID, value}: the guild of a kind 0 vote hears of it (kind 5).
    private void OnVoteValueChanged(Msg msg)
    {
        uint dwVoteID = msg.ReadUInt32();
        uint dwValue = msg.ReadUInt32();
        Vote? vote = FindVote(dwVoteID);
        if (vote == null)
        {
            Diagnostics.AssertFail("CVoteManager::OnVoteValueChanged: no vote " + dwVoteID);
            return;
        }
        vote.Value = dwValue;
        if (vote.Kind != 0)
        {
            Diagnostics.AssertFail("CVoteManager::OnVoteValueChanged: kind " + vote.Kind);
            return;
        }
        if (game.Guilds.FindGuild(vote.GuildID) is not Guild guild)
        {
            Diagnostics.AssertFail("CVoteManager::OnVoteValueChanged: no guild");
            return;
        }
        guild.OnVoteNotify(game, vote, 5, 0, 0);
    }
}
