using JmxVsro.GameServer.Social.Guilds;
using JmxVsro.ServerCommon.Guilds;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.GameServer.Social.Votes;

/// <summary>
/// A vote (CVote, Vote.cpp; pooled): the guild master vote of a guild (kind 0, the only kind):
/// its candidates, their tallies and the ballots of the voters. The shard manager counts it; the
/// game server keeps the copy its guild members see.
/// </summary>
/// <remarks>
/// Deviation: the votes and ballots are plain objects, not taken from the pools CVote /
/// CVoteResult (500 per chunk).
/// </remarks>
public sealed class Vote : IGuildVote
{
    private readonly Dictionary<uint, byte> _results = [];
    private readonly List<byte> _tally = [];
    private readonly List<uint> _candidates = [];

    /// <summary>+08 m_dwID.</summary>
    public uint ID { get; private set; }
    /// <summary>+0C m_byKind: 0 the guild master vote.</summary>
    public byte Kind { get; private set; }
    /// <summary>+10 m_dw10: the guild ID of the vote.</summary>
    public uint GuildID { get; private set; }
    /// <summary>+14 m_dw14: the value of the vote (600000 when created; 0x3908 kind 5 changes it).</summary>
    public uint Value { get; set; }
    /// <summary>The candidates (CharIDs).</summary>
    public IReadOnlyList<uint> Candidates => _candidates;
    /// <summary>The tallies of the candidates.</summary>
    public IReadOnlyList<byte> Tally => _tally;

    /// <summary>CVote::vf02 Init (0x5E7850): ID, kind, guild, value.</summary>
    public void Init(uint dwID, byte byKind, uint dwGuildID, uint dwValue)
    {
        ID = dwID;
        Kind = byKind;
        GuildID = dwGuildID;
        Value = dwValue;
    }

    /// <summary>CVote::Reset (sub_5E74E0): everything 0, no ballots, tallies or candidates.</summary>
    public void Reset()
    {
        ID = 0;
        Kind = 0;
        GuildID = 0;
        Value = 0;
        _results.Clear();
        _tally.Clear();
        _candidates.Clear();
    }

    /// <summary>CVote::AddCandidate (sub_5E7920): a tally of 0 and the CharID.</summary>
    public void AddCandidate(uint dwCharID)
    {
        _tally.Add(0);
        _candidates.Add(dwCharID);
    }

    /// <summary>CVote::IsCandidate (sub_5E7C80).</summary>
    public bool IsCandidate(uint dwCharID) => _candidates.Contains(dwCharID);

    /// <summary>CVote::Serialize (sub_5E7950): ID, kind, value.</summary>
    public void Serialize(ByteStream stream) => stream.WriteDword(ID).WriteByte(Kind).WriteDword(Value);

    /// <summary>CVote::WriteInfo (sub_5E7980): ID, kind, value.</summary>
    public void WriteInfo(Msg msg) => msg.WriteUInt32(ID).WriteByte(Kind).WriteUInt32(Value);

    /// <summary>CVote::WriteCandidates (sub_5E79C0): the value, the count (BYTE), each candidate and its tally.</summary>
    public void WriteCandidates(Msg msg)
    {
        msg.WriteUInt32(Value);
        byte byCount = (byte)_candidates.Count;
        msg.WriteByte(byCount);
        for (int i = 0; i < byCount; ++i)
            msg.WriteUInt32(_candidates[i]).WriteByte(_tally[i]);
    }

    /// <summary>CVote::SendBallot (sub_5E7FF0): 0x7908 {2, vote ID, kind, CharID, choice} to the shard manager.</summary>
    public void SendBallot(Game game, uint dwCharID, byte byChoice)
    {
        Msg msg = new(GuildOpcodes.ShardVote);
        msg.WriteByte(VoteManager.ShardBallot).WriteUInt32(ID).WriteByte(Kind).WriteUInt32(dwCharID).WriteByte(byChoice);
        game.ShardManagerSender(msg);
    }

    /// <summary>CVote::vf04 ClearResults (0x5E7870): the ballots go.</summary>
    public void ClearResults() => _results.Clear();

    /// <summary>
    /// CVote::OnBallot (sub_5E7A70): the ballot of the voter for the choice: false for a choice
    /// out of range, for a full tally (0xFF) the voter does not already hold, or for an old choice
    /// out of range or without a vote; else the tallies move and the guild (kind 0, asserted) gets
    /// 0x3908 {4, vote ID, old choice (0xFF: none), choice, tally}.
    /// </summary>
    public bool OnBallot(Game game, uint dwCharID, byte byChoice)
    {
        byte byOldChoice = 0xFF;
        if (byChoice >= _candidates.Count || byChoice >= _tally.Count)
            return false;
        bool bHasResult = _results.TryGetValue(dwCharID, out byte byResult);
        if (_tally[byChoice] == 0xFF && (!bHasResult || byResult != byChoice))
            return false;
        if (bHasResult)
        {
            byOldChoice = byResult;
            if (byOldChoice >= _tally.Count || _tally[byOldChoice] == 0)
                return false;
            _results[dwCharID] = byChoice;
            _tally[byOldChoice] = unchecked((byte)(_tally[byOldChoice] - 1));
            _tally[byChoice] = unchecked((byte)(_tally[byChoice] + 1));
        }
        else
        {
            _tally[byChoice] = unchecked((byte)(_tally[byChoice] + 1));
            _results.Add(dwCharID, byChoice);
        }
        Guild? guild = Kind == 0 ? game.Guilds.FindGuild(GuildID) as Guild : null;
        if (guild == null)
        {
            Util.Diagnostics.AssertFail("CVote::OnBallot: no guild");
            return false;
        }
        Msg msg = new(GuildOpcodes.VoteNotify);
        msg.WriteByte(4).WriteUInt32(ID).WriteByte(byOldChoice).WriteByte(byChoice).WriteByte(_tally[byChoice]);
        return guild.BroadcastToLocalMember(game, msg, 0);
    }
}
