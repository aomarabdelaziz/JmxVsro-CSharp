using OpenVSRO.ServerCommon.Parties;
using OpenVSRO.ShardManager.Protocol;
using OpenVSRO.ShardManager.Transactions;
using OpenVSRO.ShardManager.Users;

namespace OpenVSRO.ShardManager.Parties;

/// <summary>The party transactions of 0x7C00: the matching join 0x706D and the party member summon 0x7D1B (<see cref="PartyJob"/>).</summary>
public sealed partial class PartyManager
{
    /// <summary>The seconds the master of a matching entry has to answer a join.</summary>
    public const float MatchJoinTimeout = 15.0f;

    /// <summary>SendMatchJoinResult (PartyManager.cpp): 0x3864 {17, JID, kind, WORD code} to the user's game server.</summary>
    private void SendMatchJoinResult(User user, byte byKind, ushort wCode) =>
        Send(user.SessionID, PartyMessages.MatchJoinResult(user.JID, byKind, wCode));

    /// <summary>
    /// CPartyManager::OnPartyMatchJoinRequest (OnMsg_7C00 opcodes 0x706D / 0x7D1B, 0x44f850): 1
    /// when the <see cref="PartyJob"/> started, otherwise the error of the 0x3C01 answer (2 for
    /// no requester or a job that did not start).
    /// <para>0x706D {entry, DWORD, DWORD, BYTE type, member}: a requester without party or entry
    /// asks the master of the entry (15 s); the party must match the entry and have room and a
    /// compatible type, the purpose and level must fit, no other join may wait and the master
    /// must be online. The entry is marked pending until the answer.</para>
    /// <para>0x7D1B {world and layer, float timeout}: the party master summons every other member.</para>
    /// </summary>
    public ushort OnPartyMatchJoinRequest(uint dwRequesterJID, ushort wOpcode, Msg msg)
    {
        User? requester = Users.FindUserByJID(dwRequesterJID);
        if (requester == null)
            return PartyResults.Failed;
        PartyJob job = new(services);
        PartyRegData? pendingEntry = null;
        ushort wResult;

        if (wOpcode == PartyOpcodes.MatchJoinReq)
        {
            wResult = CheckMatchJoin(requester, job, msg, out PartyRegData? entry, out User? entryMaster);
            if (wResult != PartyResults.Ok)
            {
                job.Release();
                return wResult;
            }
            pendingEntry = entry!;
            entry!.JoinPending = true;
            job.Init(dwRequesterJID, wOpcode, entry.MasterJID, MatchJoinTimeout, 0, 0);
            job.TargetSessionID = entryMaster!.SessionID;
        }
        else if (wOpcode == PartyOpcodes.MatchInviteReq)
        {
            uint dwWorldLayer = msg.ReadUInt32();
            float fTimeout = msg.ReadSingle();
            Party? party = FindParty(requester.PartyMember.PartyID);
            if (party == null)
            {
                job.Release();
                return PartyResults.NoParty;
            }
            if (dwRequesterJID != party.MasterJID)
            {
                job.Release();
                return PartyResults.NoMaster;
            }
            job.Init(dwRequesterJID, wOpcode, 0, fTimeout, 0, 0);
            job.Summon.WorldLayer = dwWorldLayer;
            foreach (User member in party.Members)
            {
                if (dwRequesterJID != member.JID)
                    job.AddParticipantJID(member.JID);
            }
        }
        else
        {
            Diagnostics.AssertFail($"CPartyManager::OnPartyMatchJoinRequest: 0x{wOpcode:X4}");
            job.Release();
            return PartyResults.Failed;
        }

        if (services.Transactions.StartJob(job, requester, msg))
            return PartyResults.Ok;
        if (pendingEntry != null)
            pendingEntry.JoinPending = false;
        job.Release();
        return PartyResults.Failed;
    }

    /// <summary>The checks of a matching join 0x706D (part of OnPartyMatchJoinRequest): 1 with the entry and its master, or the error.</summary>
    private ushort CheckMatchJoin(User requester, PartyJob job, Msg msg, out PartyRegData? entry, out User? entryMaster)
    {
        entry = null;
        entryMaster = null;
        if (requester.PartyMember.PartyID != 0)
            return PartyResults.TargetInParty;
        if (requester.MatchEntryID != 0)
            return PartyResults.HasMatchEntry;
        PartyInfo info = job.Info;
        info.Reset();
        PartyMessages.ReadMatchJoinRequest(msg, info);
        entry = FindMatchEntry(info.PartyID);
        if (entry == null)
            return PartyResults.NoMatchEntry;
        Party? party = entry.Party;
        if (party != null)
        {
            if (party.ID != entry.PartyID || party.MasterJID != entry.MasterJID)
                return PartyResults.NoMatchEntry;
            if (party.IsFull())
                return party.FullResult;
            User? master = party.FindMemberByJID(party.MasterJID);
            if (master == null)
                return PartyResults.NoMatchEntry;
            if (!Party.IsCompatibleType(master.PartyMember.PartyType, info.Setting))
                return PartyResults.Type;
        }
        if (!PartyMatch.IsJoinAllowed(info.Setting, entry.Purpose))
            return PartyResults.Type;
        byte byLevel = info.Member.Level;
        if (entry.MinLevel > byLevel || entry.MaxLevel < byLevel)
            return PartyResults.Level;
        if (entry.JoinPending)
            return PartyResults.JoinPending;
        entryMaster = Users.FindUserByJID(entry.MasterJID);
        if (entryMaster == null)
            return PartyResults.NoMaster;
        return PartyResults.Ok;
    }

    /// <summary>
    /// CPartyManager::OnPartyMatchJoinAnswer (trs_party_job, 0x44fbe0): the answer of the entry's
    /// master (2: timeout). The entry is no longer pending. A refusal or timeout goes to the
    /// requester (0x3864 {17, JID, 1, answer}). An acceptance re-checks both users and the entry,
    /// then adds the requester to the master's party (subtype 16) or creates a party of the two
    /// (subtype 15); both get {17, JID, 1, 1}, failures {17, JID, 2, code}.
    /// </summary>
    public void OnPartyMatchJoinAnswer(PartyJob job, byte byAnswer)
    {
        // The transaction ends even if a user left or the party can no longer accept members.
        PartyRegData? entry = FindMatchEntry(job.Info.PartyID);
        if (entry != null)
            entry.JoinPending = false;

        if (byAnswer != 1)
        {
            if (byAnswer != 0 && byAnswer != 2)
            {
                Diagnostics.AssertFail($"CPartyManager::OnPartyMatchJoinAnswer: answer {byAnswer}");
                return;
            }
            User? requester = Users.FindUserByJID(job.RequesterJID);
            if (requester != null)
                SendMatchJoinResult(requester, 1, byAnswer);
            return;
        }

        User? user = Users.FindUserByJID(job.RequesterJID);
        User? master = Users.FindUserByJID(job.TargetJID);
        if (user == null && master != null)
        {
            SendMatchJoinResult(master, 2, PartyResults.NoUser);
            return;
        }
        if (master == null)
        {
            // With both users gone there is nobody to tell (the original reads the null requester).
            if (user != null)
                SendMatchJoinResult(user, 2, PartyResults.NoUser);
            return;
        }
        User joiner = user!;

        // The requester or the listing may have changed during the 15-second wait.
        ushort wError = 0;
        if (entry == null || entry.MasterJID != job.TargetJID || master.MatchEntryID != entry.ID)
            wError = PartyResults.NoMatchEntry;
        else if (joiner.PartyMember.PartyID != 0)
            wError = PartyResults.TargetInParty;
        else if (joiner.MatchEntryID != 0)
            wError = PartyResults.HasMatchEntry;
        else if (entry.PartyID != master.PartyMember.PartyID)
            wError = PartyResults.NoParty;
        if (wError != 0)
        {
            SendMatchJoinResult(joiner, 2, wError);
            SendMatchJoinResult(master, 2, wError);
            return;
        }

        if (master.PartyMember.PartyID != 0)
        {
            Party? party = FindParty(master.PartyMember.PartyID);
            if (party == null || party != entry!.Party || party.MasterJID != master.JID)
            {
                SendMatchJoinResult(joiner, 2, PartyResults.NoParty);
                SendMatchJoinResult(master, 2, PartyResults.NoParty);
                return;
            }
            ushort wAdd = party.AddMember(joiner);
            if (wAdd != PartyResults.Ok)
            {
                SendMatchJoinResult(joiner, 2, wAdd);
                SendMatchJoinResult(master, 2, wAdd);
                return;
            }
            job.Info.Member.PartyID = party.ID;
            joiner.PartyMember.CopyFrom(job.Info.Member);
            SendMatchJoinResult(joiner, 1, byAnswer);
            SendMatchJoinResult(master, 1, byAnswer);
            Broadcast(PartyMessages.MemberJoined(PartyNotifyTypes.MatchMemberJoined, party.ID, job.Info.Member), 0);
            RebuildMatchListCache();
            return;
        }

        joiner.PartyMember.CopyFrom(job.Info.Member);
        master.PartyMember.CopyFrom(job.Master);
        Party? created = CreateParty(master, joiner, entry!.PartyType, out ushort wResult);
        if (wResult != PartyResults.Ok || created == null)
        {
            SendMatchJoinResult(joiner, 2, wResult);
            SendMatchJoinResult(master, 2, wResult);
            return;
        }
        entry.Party = created;
        entry.PartyID = created.ID;
        SendMatchJoinResult(joiner, 1, byAnswer);
        SendMatchJoinResult(master, 1, byAnswer);
        Msg notify = PartyMessages.Notify(PartyNotifyTypes.MatchCreated);
        created.WriteToMsg(notify);
        Broadcast(notify, 0);
        RebuildMatchListCache();
    }
}
