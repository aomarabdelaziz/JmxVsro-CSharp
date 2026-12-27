using JmxVsro.GameServer.Trade;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Social.Messenger;

/// <summary>
/// trs_sm_messengerjob (Transaction.cpp; vftable 0xAE65AC, 0x9C bytes): a messenger job to the
/// shard manager, 0x7B06 {query type, owner game ID, ...}, answered by 0xBB06 {job ID, result,
/// ...}. The requester is the player's JID. Query types: 2 remove a friend, 3 a memo, 7 a memo to
/// several names (the guild mail).
/// </summary>
public sealed class MessengerJob : WaitResponse
{
    /// <summary>Query type 2: the friend <see cref="WaitResponse.Param1"/> (CharID) is removed.</summary>
    public const byte KindRemoveFriend = 2;
    /// <summary>Query type 3: a memo to <see cref="To"/> (Param1 the sender's RefObjID).</summary>
    public const byte KindMemo = 3;
    /// <summary>Query type 7: a memo to every name of <see cref="Names"/> (Param1 the sender's RefObjID).</summary>
    public const byte KindGroupMemo = 7;

    /// <summary>trs_sm_messengerjob::ctor (0x46E820): owned by the game ID, answer 0xBB06, 30 s.</summary>
    public MessengerJob(Game game, uint dwOwnerID) : base(game, dwOwnerID, MessengerOpcodes.JobAnswer)
    {
    }

    /// <summary>+54 m_strTo: the receiver of a memo (type 3).</summary>
    public string To { get; init; } = string.Empty;
    /// <summary>+70 m_strText: the text of a memo (types 3 and 7).</summary>
    public string Text { get; init; } = string.Empty;
    /// <summary>+8C m_vecName: the receivers of type 7.</summary>
    public IReadOnlyList<string> Names { get; init; } = [];

    /// <summary>trs_sm_messengerjob::OnTimeout (0x46EC90): CMessengerMgr::OnTrsFailed with 0x640A.</summary>
    public override void OnTimeout() => Game.Messengers.OnTrsFailed(this, MessengerError.TimedOut);

    /// <summary>trs_sm_messengerjob::OnFailure (0x46ECB0): CMessengerMgr::OnTrsFailed with the error.</summary>
    public override void OnFailure(ushort wError) => Game.Messengers.OnTrsFailed(this, wError);

    /// <summary>trs_sm_messengerjob::OnSuccess (0x46E9E0): CMessengerMgr::OnJobResult.</summary>
    public override void OnSuccess(Msg msg) => Game.Messengers.OnJobResult(this, msg);

    /// <summary>
    /// trs_sm_messengerjob::Request (0x46EA30): 0x7B06 {type, owner, ...} to the shard manager:
    /// type 2 {requester, CharID}; 3 {requester, RefObjID, receiver, text}; 7 {requester, RefObjID,
    /// BYTE count, the names, text}; another type asserts (the head is sent alone). 1.
    /// </summary>
    public override int Request()
    {
        Msg msg = NewShardRequest(MessengerOpcodes.ShardRequest);
        switch (QueryType)
        {
            case KindRemoveFriend:
                msg.WriteUInt32(Requester).WriteUInt32(Param1);
                break;
            case KindMemo:
                msg.WriteUInt32(Requester).WriteUInt32(Param1).WriteString(To).WriteString(Text);
                break;
            case KindGroupMemo:
                msg.WriteUInt32(Requester).WriteUInt32(Param1).WriteByte(unchecked((byte)Names.Count));
                foreach (string name in Names)
                    msg.WriteString(name);
                msg.WriteString(Text);
                break;
            default:
                Diagnostics.AssertFail("trs_sm_messengerjob::Request: query type " + QueryType);
                break;
        }
        Game.ShardManagerSender(msg);
        return 1;
    }

    /// <summary>trs_sm_messengerjob::vf06 (0x46EA10): only the query type check (2, 3 or 7).</summary>
    public override void Lock() => CheckQueryType("Lock");

    /// <summary>trs_sm_messengerjob::vf07 (0x46EA10): only the query type check (2, 3 or 7).</summary>
    public override void Unlock() => CheckQueryType("Unlock");

    private void CheckQueryType(string where)
    {
        if (QueryType is not (KindRemoveFriend or KindMemo or KindGroupMemo))
            Diagnostics.AssertFail($"trs_sm_messengerjob::{where}: query type {QueryType}");
    }
}
