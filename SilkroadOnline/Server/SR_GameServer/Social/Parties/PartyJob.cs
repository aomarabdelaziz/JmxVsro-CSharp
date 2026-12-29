using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Trade;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Parties;

namespace JmxVsro.GameServer.Social.Parties;

/// <summary>
/// trs_sm_partyjob (Transaction.cpp): a party job to the shard manager, 0x7866 {query type, owner
/// game ID, ...}, answered by 0xB866 {job ID, result, ...}. The requester and target are JIDs.
/// Query types: 0 create a party, 2 join a party, 10 .. 13 the party matching (register, change,
/// delete, list).
/// </summary>
public sealed class PartyJob : WaitResponse
{
    /// <summary>Query type 0: a new party of the requester and the target.</summary>
    public const byte KindCreate = 0;
    /// <summary>Query type 2: the target joins the party of the subject ID.</summary>
    public const byte KindJoin = 2;
    /// <summary>Query type 10: a new matching entry.</summary>
    public const byte KindMatchingRegister = 10;
    /// <summary>Query type 11: the matching entry is changed.</summary>
    public const byte KindMatchingChange = 11;
    /// <summary>Query type 12: the matching entry is deleted.</summary>
    public const byte KindMatchingDelete = 12;
    /// <summary>Query type 13: a page of the matching list.</summary>
    public const byte KindMatchingList = 13;

    private Msg? _listPage;

    /// <summary>trs_sm_partyjob::ctor: owned by the game ID, answer 0xB866, 30 s.</summary>
    public PartyJob(Game game, uint dwOwnerID) : base(game, dwOwnerID, PartyOpcodes.JobAnswer)
    {
        Timeout = 30.0f;
    }

    /// <summary>+38 m_dwParam2: the requester's member of a create job (owned until the party takes it).</summary>
    public PartyMember? Member2 { get; set; }
    /// <summary>+3C m_dwParam3: the target's member of a create job.</summary>
    public PartyMember? Member3 { get; set; }
    /// <summary>m_Entry: the matching entry of query types 10 / 11.</summary>
    public PartyMatchEntryData Entry { get; } = new();
    /// <summary>m_strText: the nick name of a register job without a party.</summary>
    public string Text { get; set; } = string.Empty;
    /// <summary>m_Msg: the payload of the list answer (query type 13).</summary>
    public Msg? ListPage => _listPage;

    /// <summary>trs_sm_partyjob::OnTimeout: CPartyManager::OnTrsFailed with 0x2C10.</summary>
    public override void OnTimeout() => Game.Parties.OnTrsFailed(this, PartyError.TimedOut);

    /// <summary>trs_sm_partyjob::OnFailure: CPartyManager::OnTrsFailed with the error.</summary>
    public override void OnFailure(ushort wError) => Game.Parties.OnTrsFailed(this, wError);

    /// <summary>
    /// trs_sm_partyjob::OnSuccess: type 0 reads the party ID (the subject); 10 the entry ID (also
    /// the subject); 11 / 12 skip the rest; 13 copies the rest (the list page). A subject ID of 0
    /// asserts. Then CPartyManager::OnJobResult.
    /// </summary>
    public override void OnSuccess(Msg msg)
    {
        switch (QueryType)
        {
            case KindCreate:
                SubjectID = msg.ReadUInt32();
                break;
            case KindJoin:
                break;
            case KindMatchingRegister:
                Entry.ID = msg.ReadUInt32();
                SubjectID = Entry.ID;
                msg.SkipRemaining();
                break;
            case KindMatchingChange:
            case KindMatchingDelete:
                msg.SkipRemaining();
                break;
            case KindMatchingList:
                _listPage = new Msg();
                _listPage.WriteBytes(msg.UnreadSpan);
                msg.SkipRemaining();
                break;
            default:
                Diagnostics.AssertFail("trs_sm_partyjob::OnSuccess: query type " + QueryType);
                break;
        }
        if (SubjectID == 0)
            Diagnostics.AssertFail("trs_sm_partyjob::OnSuccess: no subject");
        Game.Parties.OnJobResult(this);
    }

    /// <summary>
    /// trs_sm_partyjob::Request: 0x7866 {type, owner, ...} to the shard manager: type 0 {party
    /// type BYTE, both members (all parts)}; 2 {party ID, the target's member}; 10 {requester, the
    /// entry, the text}; 11 {requester, the entry}; 12 {requester, entry ID}; 13 {requester, page
    /// BYTE}. 1.
    /// </summary>
    /// <remarks>
    /// The member of type 2 is a temporary one: its destructor (<see cref="PartyMember.Release"/>)
    /// clears the target's party state byte and matching ID, as the original's does.
    /// </remarks>
    public override int Request()
    {
        Msg msg = NewShardRequest(PartyOpcodes.JobRequest);
        switch (QueryType)
        {
            case KindCreate:
                msg.WriteByte((byte)Param1);
                if (Member2 == null || Member3 == null)
                {
                    Diagnostics.AssertFail("trs_sm_partyjob::Request: no members");
                    break;
                }
                Member2.Info.Write(msg, PartyMemberFields.All);
                Member3.Info.Write(msg, PartyMemberFields.All);
                break;
            case KindJoin:
            {
                msg.WriteUInt32(SubjectID);
                if (Member2 != null || Member3 != null)
                    Diagnostics.AssertFail("trs_sm_partyjob::Request: members on a join");
                PlayerCharacter? pc = Game.FindPlayerByJID(Target);
                if (pc == null)
                {
                    Diagnostics.AssertFail("trs_sm_partyjob::Request: no target");
                    break;
                }
                PartyMember member = PartyMember.FromPlayer(pc);
                member.Info.Write(msg, PartyMemberFields.All);
                member.Release(Game);
                break;
            }
            case KindMatchingRegister:
                msg.WriteUInt32(Requester);
                Entry.WriteToMsg(msg);
                msg.WriteString(Text);
                break;
            case KindMatchingChange:
                msg.WriteUInt32(Requester);
                Entry.WriteToMsg(msg);
                break;
            case KindMatchingDelete:
                msg.WriteUInt32(Requester).WriteUInt32(SubjectID);
                break;
            case KindMatchingList:
                msg.WriteUInt32(Requester).WriteByte((byte)Param1);
                break;
            default:
                Diagnostics.AssertFail("trs_sm_partyjob::Request: query type " + QueryType);
                break;
        }
        Game.ShardManagerSender(msg);
        return 1;
    }

    /// <summary>
    /// trs_sm_partyjob::Lock: the async query lock of the players: type 0 both (asserted), 2 the
    /// target, 10 .. 13 the requester (asserted).
    /// </summary>
    public override void Lock()
    {
        switch (QueryType)
        {
            case KindCreate:
            {
                PlayerCharacter? requester = Game.FindPlayerByJID(Requester);
                PlayerCharacter? target = Game.FindPlayerByJID(Target);
                if (requester == null || target == null)
                    Diagnostics.AssertFail("trs_sm_partyjob::Lock: no player");
                requester?.SetAsyncQueryPending(1);
                target?.SetAsyncQueryPending(1);
                break;
            }
            case KindJoin:
                LockAsserted(Target);
                break;
            case KindMatchingRegister:
            case KindMatchingChange:
            case KindMatchingDelete:
            case KindMatchingList:
                LockAsserted(Requester);
                break;
            default:
                Diagnostics.AssertFail("trs_sm_partyjob::Lock: query type " + QueryType);
                break;
        }
    }

    /// <summary>
    /// trs_sm_partyjob::Unlock: the lock of the players of <see cref="Lock"/> is taken off (the
    /// ones still online); then the members the job still owns are released (the destructor,
    /// which follows Unlock in the original).
    /// </summary>
    public override void Unlock()
    {
        switch (QueryType)
        {
            case KindCreate:
                Game.FindPlayerByJID(Requester)?.SetAsyncQueryPending(0);
                Game.FindPlayerByJID(Target)?.SetAsyncQueryPending(0);
                break;
            case KindJoin:
                Game.FindPlayerByJID(Target)?.SetAsyncQueryPending(0);
                break;
            case KindMatchingRegister:
            case KindMatchingChange:
            case KindMatchingDelete:
            case KindMatchingList:
                Game.FindPlayerByJID(Requester)?.SetAsyncQueryPending(0);
                break;
            default:
                Diagnostics.AssertFail("trs_sm_partyjob::Unlock: query type " + QueryType);
                break;
        }
        ReleaseMembers();
    }

    /// <summary>
    /// trs_sm_partyjob::~trs_sm_partyjob: a create job releases the members it still owns (their
    /// players leave any party, <see cref="PartyMember.Release"/>); other types own nothing.
    /// </summary>
    internal void ReleaseMembers()
    {
        if (QueryType == KindCreate)
        {
            Member2?.Release(Game);
            Member3?.Release(Game);
        }
        else if (QueryType is not (KindJoin or KindMatchingRegister or KindMatchingChange or KindMatchingDelete or KindMatchingList))
        {
            Diagnostics.AssertFail("trs_sm_partyjob::~trs_sm_partyjob: query type " + QueryType);
        }
        Member2 = null;
        Member3 = null;
    }

    private void LockAsserted(uint dwJID)
    {
        PlayerCharacter? pc = Game.FindPlayerByJID(dwJID);
        if (pc == null)
            Diagnostics.AssertFail("trs_sm_partyjob::Lock: no player");
        pc?.SetAsyncQueryPending(1);
    }
}
