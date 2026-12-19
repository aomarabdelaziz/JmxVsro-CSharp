using OpenVSRO.ServerCommon.Guilds;
using OpenVSRO.ShardManager.Guilds;
using OpenVSRO.ShardManager.Protocol;

namespace OpenVSRO.ShardManager.Votes;

/// <summary>The ballot of one voter (CVoteResult, Vote.h; 0x14 bytes, pool "CVoteResult").</summary>
public sealed class VoteResult : PooledObject
{
    /// <summary>+08 m_dwVoteID.</summary>
    public uint VoteID { get; set; }
    /// <summary>+0C m_dwCharID.</summary>
    public uint CharID { get; set; }
    /// <summary>+10 m_byChoice.</summary>
    public byte Choice { get; set; }

    /// <inheritdoc/>
    protected override string PoolName => "CVoteResult";

    /// <summary>The inlined reset of CVoteResult::Release (0x461440).</summary>
    protected override void ResetForPool()
    {
        VoteID = 0;
        CharID = 0;
        Choice = 0;
    }
}

/// <summary>
/// A guild master vote (CVote, Vote.cpp; 0x50 bytes, pool "CVote"): the candidates (the choices),
/// the tally per choice and the ballots by voter. A choice with 60 percent of the number of
/// choices decides the vote; otherwise it expires after its duration.
/// </summary>
public sealed class Vote(VoteManager manager) : PooledObject, IGuildVote
{
    /// <summary>VOTE_KIND_GUILD_MASTER.</summary>
    public const byte KindGuildMaster = 0;
    /// <summary>VOTE_RESULT_DECIDED: the result of a ballot that decided the vote.</summary>
    public const ushort ResultDecided = 0x5007;
    /// <summary>The share of the number of choices a choice needs to win.</summary>
    public const double WinPercent = 60.0;
    /// <summary>The milliseconds after the start from which every update sends the remaining time.</summary>
    public const uint ProgressAfterMs = 60000;

    /// <summary>+24 m_mapResult: the ballots by voter CharID.</summary>
    private readonly Dictionary<uint, VoteResult> _results = [];

    /// <summary>+08 m_dwID.</summary>
    public uint ID { get; set; }
    /// <summary>+0C m_byKind (CVote::GetKind).</summary>
    public byte Kind { get; set; }
    /// <summary>+10 m_dwGuildID.</summary>
    public uint GuildID { get; set; }
    /// <summary>+14 m_byWinner: the deciding choice, 0xFF while open.</summary>
    public byte Winner { get; set; } = 0xFF;
    /// <summary>+18 m_dw18.</summary>
    public uint Dw18 { get; set; }
    /// <summary>+1C m_dwEndTick.</summary>
    public uint EndTick { get; set; }
    /// <summary>+20 m_dwStartTick.</summary>
    public uint StartTick { get; set; }
    /// <summary>+30 m_vecTally: the votes per choice.</summary>
    public List<byte> Tally { get; } = [];
    /// <summary>+40 m_vecChoice: the candidate CharIDs.</summary>
    public List<uint> Choices { get; } = [];

    /// <summary>The ballots by voter CharID.</summary>
    public IReadOnlyDictionary<uint, VoteResult> Results => _results;

    /// <inheritdoc/>
    protected override string PoolName => "CVote";

    /// <summary>The ResetForPool of the pool: <see cref="Reset"/>.</summary>
    protected override void ResetForPool() => Reset();

    /// <summary>CVote::Reset (0x4612d0): the values cleared (no winner), the ballots released, the tally and choices emptied.</summary>
    public void Reset()
    {
        ID = 0;
        Kind = 0;
        GuildID = 0;
        Dw18 = 0;
        EndTick = 0;
        StartTick = 0;
        Winner = 0xFF;
        ClearResults();
        Tally.Clear();
        Choices.Clear();
    }

    /// <summary>CVote::FindVoter (0x461350).</summary>
    public VoteResult? FindVoter(uint dwCharID) => _results.GetValueOrDefault(dwCharID);

    /// <summary>CVote::vf02 Start (0x461610): ID, kind, guild and the end tick (the start tick plus the duration).</summary>
    public void Start(uint dwID, byte byKind, uint dwGuildID, uint dwDuration, uint dwTick)
    {
        ID = dwID;
        Kind = byKind;
        GuildID = dwGuildID;
        StartTick = dwTick;
        EndTick = dwDuration + dwTick;
    }

    /// <summary>CVote::AddChoice (0x461640): a candidate with a tally of 0.</summary>
    public void AddChoice(uint dwCharID)
    {
        if (Choices.Count != Tally.Count)
            Diagnostics.AssertFail("CVote::AddChoice: tally");
        Choices.Add(dwCharID);
        Tally.Add(0);
    }

    /// <summary>
    /// CVote::vf03 Update (0x4616a0): a minute after the start every update sends the remaining
    /// time; at the end tick the vote times out (-1), otherwise 0.
    /// </summary>
    public int Update(uint dwTick)
    {
        if (dwTick - StartTick > ProgressAfterMs)
            SendProgress(dwTick);
        if (dwTick < EndTick)
            return 0;
        OnTimeout();
        return -1;
    }

    /// <summary>CVote::SendProgress (CVote::SendNotify3908, 0x4616e0): 0x3908 {5, vote, remaining milliseconds} to every game server.</summary>
    public void SendProgress(uint dwTick)
    {
        uint dwLeft = EndTick > dwTick ? EndTick - dwTick : 0;
        manager.Broadcast(VoteMessages.Progress(ID, dwLeft));
    }

    /// <summary>CVote::vf04 OnTimeout (0x4617a0): <see cref="OnExpired"/>.</summary>
    public void OnTimeout() => OnExpired();

    /// <summary>CVote::vf05 ClearResults (0x4618e0): the ballots back to their pool.</summary>
    public void ClearResults()
    {
        foreach (VoteResult value in _results.Values)
        {
            VoteResult? result = value;
            FreePtr(ref result);
        }
        _results.Clear();
    }

    /// <summary>
    /// CVote::vf06 OnDecided (0x4617b0): the vote is no longer a candidate vote of the guild; a
    /// winner other than the master becomes guild master (_Guild_Delegate_Master, 0x38F5 subtype
    /// 19). Another kind asserts.
    /// </summary>
    public void OnDecided()
    {
        if (Kind != KindGuildMaster)
        {
            Diagnostics.AssertFail("CVote::OnDecided: kind");
            return;
        }
        Guild? guild = manager.Services.Guilds.FindGuildT(GuildID);
        if (guild == null)
            return;
        guild.RemoveMasterCandidate(ID);
        uint dwOldMaster = (uint)guild.MasterRecord!.CharID;
        uint dwWinner = Choices[Winner];
        if (dwOldMaster == dwWinner)
            return;
        GuildMember? oldMember = guild.FindMember(dwOldMaster);
        GuildMember? newMember = guild.FindMember(dwWinner);
        if (oldMember == null || newMember == null)
            return;
        if (guild.DelegateMaster(newMember.Record, oldMember.Record) == GuildResults.Ok)
            manager.Services.Guilds.SendMasterDelegated(guild.GetID(), dwWinner, dwOldMaster);
    }

    /// <summary>
    /// CVote::vf07 OnExpired (0x461870): no winner: the vote is no longer a candidate vote of the
    /// guild and 0x3908 {3, vote, 2} goes to every game server (nothing without guild). Another
    /// kind asserts.
    /// </summary>
    public void OnExpired()
    {
        if (Kind != KindGuildMaster)
        {
            Diagnostics.AssertFail("CVote::OnExpired: kind");
            return;
        }
        GuildCommon? guild = manager.Services.Guilds.FindGuild(GuildID);
        if (guild == null)
            return;
        guild.RemoveMasterCandidate(ID);
        manager.Broadcast(VoteMessages.Result(ID, 2, 0));
    }

    /// <summary>CVote::vf08 WriteToMsg (0x461990): ID, kind, guild, BYTE choice count and the choices.</summary>
    public void WriteToMsg(Msg msg)
    {
        msg.WriteUInt32(ID).WriteByte(Kind).WriteUInt32(GuildID).WriteByte((byte)Choices.Count);
        foreach (uint dwChoice in Choices)
            msg.WriteUInt32(dwChoice);
    }

    /// <summary>
    /// CVote::CastBallot (0x461a50): the voter (a candidate himself) votes for the choice, or moves
    /// his ballot to it. <see cref="ResultDecided"/> once the choice has 60 percent of the number
    /// of choices (the winner is set), 1 otherwise, 2 for an invalid ballot (another kind, no
    /// guild, an unknown choice or voter, a full tally).
    /// </summary>
    public ushort CastBallot(uint dwCharID, byte byChoice)
    {
        if (Kind != KindGuildMaster || manager.Services.Guilds.FindGuild(GuildID) == null || byChoice >= Choices.Count ||
            byChoice >= Tally.Count || !Choices.Contains(dwCharID))
            return 2;
        VoteResult? result = FindVoter(dwCharID);
        if (Tally[byChoice] == 0xFF && (result == null || result.Choice != byChoice))
            return 2;
        if (result != null)
        {
            byte byOld = result.Choice;
            if (byOld >= Tally.Count || Tally[byOld] == 0)
                return 2;
            result.Choice = byChoice;
            --Tally[byOld];
        }
        else
        {
            result = new VoteResult { VoteID = ID, CharID = dwCharID, Choice = byChoice };
            _results.Add(dwCharID, result);
        }
        ++Tally[byChoice];

        // The share is taken of the number of choices, not of the ballots.
        int nVotes = Tally[byChoice];
        float fPercent = (float)(nVotes * 100.0 / Choices.Count);
        if (fPercent < WinPercent)
            return 1;
        Winner = byChoice;
        return ResultDecided;
    }
}
