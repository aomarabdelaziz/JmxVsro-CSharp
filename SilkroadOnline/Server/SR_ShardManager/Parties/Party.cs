using OpenVSRO.ServerCommon.Parties;
using OpenVSRO.ShardManager.Protocol;
using OpenVSRO.ShardManager.Users;

namespace OpenVSRO.ShardManager.Parties;

/// <summary>A party of the shard (CParty, PartyManager.cpp; 28 bytes, CChunkAllocatorST&lt;CParty&gt;).</summary>
public sealed class Party
{
    /// <summary>+0x00 m_dwID.</summary>
    public uint ID { get; set; }
    /// <summary>+0x04 m_dwMasterJID.</summary>
    public uint MasterJID { get; set; }
    /// <summary>+0x08 m_byType (bit 0: eight members).</summary>
    public byte Type { get; set; }
    /// <summary>+0x0C m_vecMember: the members in joining order; the first one is the master after a leave.</summary>
    public List<User> Members { get; } = new(8);

    /// <summary>The member count.</summary>
    public int MemberCount => Members.Count;

    /// <summary>CParty::IsCompatibleType (0x44ed20): types 1 and 3 go together, 2 and 4 only with themselves.</summary>
    public static bool IsCompatibleType(byte byType, byte byOther)
    {
        switch (byType)
        {
            case 1:
            case 3:
                return byOther == 3 || byOther == 1;
            case 2:
                return byOther == 2;
            case 4:
                return byOther == 4;
            default:
                return false;
        }
    }

    /// <summary>CParty::Clear (0x44e070): the values zero, every member's party data cleared, the member list emptied.</summary>
    public void Clear()
    {
        Type = 0;
        MasterJID = 0;
        ID = 0;
        foreach (User member in Members)
            member.PartyMember.Clear();
        Members.Clear();
    }

    /// <summary>CParty::HasMember (0x44de10).</summary>
    public bool HasMember(User user) => Members.Contains(user);

    /// <summary>CParty::IsFull (0x44de70): eight members with type bit 0, otherwise four.</summary>
    public bool IsFull() => (Type & 1) != 0 ? Members.Count >= 8 : Members.Count >= 4;

    /// <summary>The full error of the party: 0x2C13 for eight members, 0x2C14 for four.</summary>
    public ushort FullResult => (Type & 1) != 0 ? PartyResults.Full8 : PartyResults.Full4;

    /// <summary>CParty::InitWithTwoMembers (0x44e100): ID, master and type; adds the master and then the invitee.</summary>
    public ushort InitWithTwoMembers(User master, uint dwID, User invitee, byte byType)
    {
        ID = dwID;
        MasterJID = master.JID;
        Type = byType;
        ushort wResult = AddMember(master);
        if (wResult == PartyResults.Ok)
            wResult = AddMember(invitee);
        return wResult;
    }

    /// <summary>CParty::AddMember (0x44e140): 1 or an error code; sets the user's party ID.</summary>
    public ushort AddMember(User user)
    {
        if (HasMember(user))
            return PartyResults.AlreadyMember;
        if (IsFull())
            return FullResult;
        Members.Add(user);
        user.PartyMember.PartyID = ID;
        return PartyResults.Ok;
    }

    /// <summary>
    /// CParty::RemoveMemberAndNotify (0x44e1a0): removes the user (only with more than two
    /// members); the first member becomes the master and takes over the user's matching entry
    /// (0x3864 subtype 18 to him). Returns the member count.
    /// </summary>
    public int RemoveMemberAndNotify(User? user, PartyManager manager)
    {
        int nIndex = user != null ? Members.IndexOf(user) : -1;
        if (user == null || nIndex < 0 || Members.Count <= 2)
            return Members.Count;
        user.PartyMember.Clear();

        uint dwEntryID = user.MatchEntryID;
        Members.RemoveAt(nIndex);
        User master = Members[0];
        MasterJID = master.JID;
        if (dwEntryID != 0)
        {
            PartyRegData? entry = manager.FindMatchEntry(dwEntryID);
            if (entry == null || entry.MasterJID != user.JID)
            {
                user.MatchEntryID = 0;
                return Members.Count;
            }
            if (entry.Party != this)
                return Members.Count;
            entry.MasterJID = master.JID;
            master.MatchEntryID = dwEntryID;
            user.MatchEntryID = 0;
            manager.Send(master.SessionID, PartyMessages.MatchMasterChanged(ID, entry.MasterJID, dwEntryID));
        }
        return Members.Count;
    }

    /// <summary>CParty::WriteToMsg (0x44e3b0): ID, master, type, BYTE count and the members (mask 0xFF).</summary>
    public void WriteToMsg(Msg msg)
    {
        msg.WriteUInt32(ID).WriteUInt32(MasterJID).WriteByte(Type).WriteByte((byte)Members.Count);
        foreach (User member in Members)
            member.PartyMember.Write(msg, PartyMemberFields.All);
    }

    /// <summary>CParty::FindMemberByJID (0x44e500).</summary>
    public User? FindMemberByJID(uint dwJID)
    {
        foreach (User member in Members)
        {
            if (member.JID == dwJID)
                return member;
        }
        return null;
    }
}

/// <summary>
/// An entry of the party matching board (PartyRegData, PartyManager.h; 56 bytes,
/// CChunkAllocatorST&lt;PartyRegData&gt;): the settings and the party, master, time and pending flag.
/// </summary>
public sealed class PartyRegData : PartyMatchEntryData
{
    /// <summary>+0x28 m_pParty (null for a user without party).</summary>
    public Party? Party { get; set; }
    /// <summary>+0x2C m_dwMasterJID.</summary>
    public uint MasterJID { get; set; }
    /// <summary>+0x30 m_dwRegTime: time() of the registration / last change.</summary>
    public uint RegTime { get; set; }
    /// <summary>+0x34 m_bJoinPending: a matching join waits for the master's answer.</summary>
    public bool JoinPending { get; set; }

    /// <summary>PartyRegData::Reset (0x44dec0).</summary>
    public void Reset()
    {
        Party = null;
        MasterJID = 0;
        RegTime = 0;
        JoinPending = false;
        Title = string.Empty;
        MaxLevel = 0;
        MinLevel = 0;
        Purpose = 0;
        PartyType = 0;
        PartyID = 0;
        ID = 0;
    }

    /// <summary>
    /// PartyRegData::WriteToMsg (0x44f640): ID, registration time, the master's name (the party
    /// master's member name for purposes 2 and 3, or the matching name without party; the
    /// character name otherwise), the master's country, member count, type, purpose, levels and
    /// title. False, with nothing written, when the master or the party no longer match the entry.
    /// </summary>
    public bool WriteToMsg(Msg msg, ClientManager users)
    {
        User? master = users.FindUserByJID(MasterJID);
        if (master == null || master.MatchEntryID != ID)
            return false;
        if (Party != null && (PartyID == 0 || Party.ID != PartyID || Party.MasterJID != MasterJID))
            return false;

        string name;
        if (Purpose == 2 || Purpose == 3)
        {
            if (Party != null)
            {
                User? partyMaster = Party.FindMemberByJID(Party.MasterJID);
                if (partyMaster == null)
                    return false;
                name = partyMaster.PartyMember.Name;
                if (name.Length == 0)
                    Diagnostics.AssertFail("PartyRegData::WriteToMsg: no party master name");
            }
            else
            {
                name = master.MatchName;
                if (name.Length == 0)
                    Diagnostics.AssertFail("PartyRegData::WriteToMsg: no matching name");
            }
        }
        else
        {
            name = master.CharName;
        }
        msg.WriteUInt32(ID).WriteUInt32(RegTime).WriteString(name);
        byte byCount = Party != null ? (byte)Party.Members.Count : (byte)1;
        msg.WriteByte(master.Country).WriteByte(byCount).WriteByte(PartyType).WriteByte(Purpose).WriteByte(MinLevel)
            .WriteByte(MaxLevel).WriteString(Title);
        return true;
    }
}
