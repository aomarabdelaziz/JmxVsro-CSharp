namespace OpenVSRO.ShardManager.Protocol;

/// <summary>The opcodes of the votes (Vote.h).</summary>
public static class VoteOpcodes
{
    /// <summary>MSG_VOTE_NOTIFY: shard -&gt; game servers {BYTE subtype, ...}.</summary>
    public const ushort Notify = GuildOpcodes.VoteNotify;
    /// <summary>The ballot of a game server {BYTE subtype 2, vote, BYTE kind, CharID, BYTE choice}.</summary>
    public const ushort Ballot = 0x7908;
}

/// <summary>The subtypes of a vote notification 0x3908.</summary>
public static class VoteNotifyTypes
{
    /// <summary>{vote}: a vote started (CGuildManager::SendVoteStarted).</summary>
    public const byte Started = 1;
    /// <summary>{vote, CharID, BYTE choice}: a ballot was cast; the ballot request has the same subtype.</summary>
    public const byte BallotCast = 2;
    /// <summary>{vote, BYTE result[, DWORD winner with result 1]}: the vote ended (1 decided, 2 expired).</summary>
    public const byte Result = 3;
    /// <summary>{vote, DWORD remaining milliseconds}.</summary>
    public const byte Progress = 5;
}

/// <summary>The message builders of the votes.</summary>
public static class VoteMessages
{
    /// <summary>NewNotifyMsg (Vote.cpp): 0x3908 {BYTE subtype}.</summary>
    public static Msg Notify(byte bySubType) => new Msg(VoteOpcodes.Notify).WriteByte(bySubType);

    /// <summary>CVote::NotifyBallotCast (Vote_Notify3908_BallotCast, 0x462150): {2, vote, CharID, BYTE choice}.</summary>
    public static Msg BallotCast(uint dwVoteID, uint dwCharID, byte byChoice) =>
        Notify(VoteNotifyTypes.BallotCast).WriteUInt32(dwVoteID).WriteUInt32(dwCharID).WriteByte(byChoice);

    /// <summary>CVote::NotifyResult (Vote_Notify3908_Result, 0x4621e0): {3, vote, BYTE result[, winner only with result 1]}.</summary>
    public static Msg Result(uint dwVoteID, byte byResult, uint dwWinner)
    {
        Msg msg = Notify(VoteNotifyTypes.Result).WriteUInt32(dwVoteID).WriteByte(byResult);
        if (byResult == 1)
            msg.WriteUInt32(dwWinner);
        return msg;
    }

    /// <summary>CVote::SendProgress (CVote::SendNotify3908, 0x4616e0): {5, vote, DWORD remaining milliseconds}.</summary>
    public static Msg Progress(uint dwVoteID, uint dwLeft) =>
        Notify(VoteNotifyTypes.Progress).WriteUInt32(dwVoteID).WriteUInt32(dwLeft);
}
