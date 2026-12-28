using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Parties;

namespace JmxVsro.GameServer.Social.Parties;

/// <summary>
/// The game server's copy of a party (CParty, Party.cpp; 0x40 bytes): its ID, master, type and
/// members, the levels of the members and the quest shares. The shard manager owns the party; the
/// game server applies its notices (<see cref="PartyManager"/>).
/// </summary>
/// <remarks>
/// The original keeps a second list of the same members (+0x20, turned by
/// CParty::RotateMembers for the item share of GObjPC_StorageManipulator.cpp); the port keeps it
/// as <see cref="_rotation"/>. The parties come from a pool (CQue&lt;CParty&gt;, 500 a block) in
/// the original; the port allocates them.
/// </remarks>
public sealed partial class Party(Game game)
{
    /// <summary>Type bit 0: 8 members and the experience is shared (else 4 members).</summary>
    public const byte TypeShareExp = 0x01;
    /// <summary>Type bit 1: the items and the gold are shared.</summary>
    public const byte TypeShareItems = 0x02;
    /// <summary>Type bit 2: every member may invite.</summary>
    public const byte TypeAnyInvites = 0x04;

    private readonly List<PartyMember> _members = [];
    private readonly List<PartyMember> _rotation = [];

    /// <summary>+08 m_dwID.</summary>
    public uint ID { get; private set; }
    /// <summary>+0C m_dwMasterJID.</summary>
    public uint MasterJID { get; private set; }
    /// <summary>+10 m_byType: <see cref="TypeShareExp"/>, <see cref="TypeShareItems"/>, <see cref="TypeAnyInvites"/>.</summary>
    public byte Type { get; private set; }
    /// <summary>+2C m_dwMaxLevel (<see cref="CountMembers"/>).</summary>
    public uint MaxLevel { get; private set; }
    /// <summary>+30 m_dwAvgLevel.</summary>
    public uint AvgLevel { get; private set; }
    /// <summary>+14 m_listMember, in join order.</summary>
    public IReadOnlyList<PartyMember> Members => _members;
    /// <summary>The member count (CParty::GetMemberCount).</summary>
    public int MemberCount => _members.Count;
    /// <summary>The most members of the type (8 with <see cref="TypeShareExp"/>, else 4).</summary>
    public int MaxMembers => (Type & TypeShareExp) != 0 ? 8 : 4;
    /// <summary>The party shares the experience and the items (both type bits; the quest shares need both).</summary>
    private bool SharesAll => (Type & TypeShareExp) != 0 && (Type & TypeShareItems) != 0;

    /// <summary>CParty::Init (sub_5BB340): the ID, type and master.</summary>
    public void Init(uint dwID, byte byType, uint dwMasterJID)
    {
        ID = dwID;
        Type = byType;
        MasterJID = dwMasterJID;
    }

    /// <summary>
    /// CParty::LoadFromMsg (sub_5BB360; CPartyManager::OnPartyCreated): the ID, then master JID,
    /// type and the members (count BYTE, each a new member with its info, <see cref="AddMember"/>).
    /// A refused member asserts and is released: false.
    /// </summary>
    public bool LoadFromMsg(Msg msg, uint dwID) => Load(msg, dwID, bMatching: false);

    /// <summary>
    /// CParty::LoadFromMatchingMsg (sub_5BB460; CPartyManager::OnMatchingPartyCreated): the same,
    /// and every member online here gets 0xB060 {1, its JID} (the master) or 0xB067 {1, its JID}
    /// (the others) before <see cref="AddMember"/>.
    /// </summary>
    public bool LoadFromMatchingMsg(Msg msg, uint dwID) => Load(msg, dwID, bMatching: true);

    private bool Load(Msg msg, uint dwID, bool bMatching)
    {
        ID = dwID;
        MasterJID = msg.ReadUInt32();
        Type = msg.ReadByte();
        int nCount = msg.ReadByte();
        for (int i = 0; i < nCount; ++i)
        {
            PartyMember member = new();
            member.ReadInfo(msg);
            if (bMatching && game.FindPlayerByJID(member.JID) is { } pc)
                PartyManager.SendJoined(pc, member.JID == MasterJID ? PartyOpcodes.CreateAck : PartyOpcodes.JoinAck);
            if (AddMember(member) != 1)
            {
                Diagnostics.AssertFail("CParty::LoadFromMsg: member refused");
                member.Release(game);
                return false;
            }
        }
        return true;
    }

    /// <summary>
    /// CParty::IsCompatibleType (0x5BC1C0; the shard manager's 0x44ED20 has the same code): party
    /// types 1 and 3 go together, 2 and 4 only with themselves.
    /// </summary>
    public static bool IsCompatibleType(byte byType, byte byOther) => byType switch
    {
        1 or 3 => byOther is 1 or 3,
        2 => byOther == 2,
        4 => byOther == 4,
        _ => false,
    };

    /// <summary>
    /// CParty::AddMember (sub_5BC210): 2 for no member, 0x2C23 when its party type does not go
    /// with the first member's; else the member gets the party, 0x3864 {2, its info (mask 0xFF)}
    /// goes to the members (before it is in the lists), it joins both lists, the levels are
    /// counted, event 22 (2, its JID) of every member, and its player (when online) gets the party
    /// info and its shares; 1.
    /// </summary>
    public ushort AddMember(PartyMember? member)
    {
        if (member == null)
            return 2;
        if (_members.Count > 0 && !IsCompatibleType(member.Info.PartyType, _members[0].Info.PartyType))
            return PartyError.Type;
        member.SetParty(game, this);
        Msg notice = new(PartyOpcodes.ShardNotice);
        notice.WriteByte(PartyNotice.Join);
        member.Info.Write(notice, PartyMemberFields.All);
        BroadcastToLocalMembers(notice, 0);
        _members.Add(member);
        _rotation.Add(member);
        CountMembers();
        CallMembersEvent(2, member.JID);
        if (game.FindPlayerByJID(member.JID) is { } pc)
        {
            SendInfoTo(pc);
            AddMemberShares(game, pc);
        }
        return 1;
    }

    /// <summary>
    /// CParty::RemoveMember (sub_5BC390; CPartyManager::OnMemberLeft): nothing for an empty party.
    /// The member of the JID: 0x3864 {3, JID, reason} to the local members, event 22 (3, JID), it
    /// leaves both lists and is released. A master that left gives the master to the first member:
    /// 0x3864 {9, JID} and event 22 (9, JID). Then the levels are counted (not for the last member).
    /// </summary>
    /// <remarks>
    /// An online member clears the dungeon key of the instance record he entered last
    /// (<see cref="PlayerCharacter.ClearLastInstanceKey"/>).
    /// </remarks>
    public void RemoveMember(uint dwJID, byte byReason)
    {
        if (_members.Count == 0)
            return;
        bool bMaster = dwJID == MasterJID;
        int nIndex = _members.FindIndex(m => m.JID == dwJID);
        if (nIndex >= 0)
        {
            PartyMember member = _members[nIndex];
            Msg notice = new(PartyOpcodes.ShardNotice);
            notice.WriteByte(PartyNotice.Leave).WriteUInt32(dwJID).WriteByte(byReason);
            BroadcastToLocalMembers(notice, 0);
            CallMembersEvent(3, dwJID);
            int nOther = _rotation.FindIndex(m => m.JID == dwJID);
            if (nOther >= 0)
            {
                if (_rotation[nOther] != member)
                    Diagnostics.AssertFail("CParty::RemoveMember: the second list holds another member");
                _rotation.RemoveAt(nOther);
            }
            game.FindPlayerByJID(dwJID)?.ClearLastInstanceKey(game);
            member.Release(game);
            _members.RemoveAt(nIndex);
        }
        if (bMaster && _members.Count > 0)
        {
            MasterJID = _members[0].JID;
            Msg notice = new(PartyOpcodes.ShardNotice);
            notice.WriteByte(PartyNotice.Master).WriteUInt32(MasterJID);
            BroadcastToLocalMembers(notice, 0);
            CallMembersEvent(9, MasterJID);
        }
        if (_members.Count > 0)
            CountMembers();
    }

    /// <summary>
    /// CParty::UpdateMemberInfo (sub_5BDBD0; CPartyManager::OnMemberInfo): the JID and the info
    /// parts of the member (a level part recounts the levels); 0x3864 {6, JID, the parts} to the
    /// other members. Nothing for an unknown JID.
    /// </summary>
    public void UpdateMemberInfo(Msg msg)
    {
        uint dwJID = msg.ReadUInt32();
        if (GetMemberByJID(dwJID) is not { } member)
            return;
        PartyMemberFields mask = member.ReadInfo(msg);
        if ((mask & PartyMemberFields.Level) != 0)
            CountMembers();
        Msg notice = new(PartyOpcodes.ShardNotice);
        notice.WriteByte(PartyNotice.MemberInfo).WriteUInt32(dwJID);
        member.Info.Write(notice, mask);
        BroadcastToLocalMembers(notice, dwJID);
    }

    /// <summary>
    /// CParty::SendMemberInfoToShard (sub_5BC730; CGObjPC::NotifyRelations): the player's member
    /// info parts of the flags (<see cref="PartyMember.UpdateInfo"/>); a changed part goes to the
    /// shard manager as 0x3864 {6, party ID, JID, the parts}.
    /// </summary>
    public void SendMemberInfoToShard(PlayerCharacter pc, byte byFlags)
    {
        if (GetMemberByJID(pc.JID) is not { } member)
            return;
        PartyMemberFields mask = member.UpdateInfo(pc, byFlags);
        if (mask == PartyMemberFields.None)
            return;
        Msg msg = PartyManager.NewShardMsg(PartyNotice.MemberInfo);
        msg.WriteUInt32(ID).WriteUInt32(pc.JID);
        member.Info.Write(msg, mask);
        game.ShardManagerSender(msg);
    }

    /// <summary>
    /// CParty::NotifyDismiss (sub_5BB670; CPartyManager::DismissParty): 0x3864 {1, the reason
    /// WORD} to the members online here, then event 22 (1, 0) of each member's player.
    /// </summary>
    public void NotifyDismiss(ushort wReason)
    {
        Msg notice = new(PartyOpcodes.ShardNotice);
        notice.WriteByte(PartyNotice.Dismiss).WriteUInt16(wReason);
        BroadcastToLocalMembers(notice, 0);
        CallMembersEvent(1, 0);
    }

    /// <summary>
    /// CParty::ResetForPool (sub_5BABA0, the pool's free): every member is released and both lists
    /// are emptied.
    /// </summary>
    internal void Release()
    {
        foreach (PartyMember member in _members)
            member.Release(game);
        _members.Clear();
        _rotation.Clear();
        MaxLevel = 0;
        AvgLevel = 0;
    }

    /// <summary>CParty::GetMasterPC (sub_5BB650): the player of the master (an empty master asserts).</summary>
    public PlayerCharacter? GetMasterPC()
    {
        if (MasterJID == 0)
            Diagnostics.AssertFail("CParty::GetMasterPC: no master");
        return game.FindPlayerByJID(MasterJID);
    }

    /// <summary>GetMemberByJID (0x5BC5B0): the member of the JID, null without one.</summary>
    public PartyMember? GetMemberByJID(uint dwJID)
    {
        foreach (PartyMember member in _members)
        {
            if (member.JID == dwJID)
                return member;
        }
        return null;
    }

    /// <summary>
    /// CParty::CallMembersSlot419 (sub_5BB6D0): CGObjPC::vf419 of the player of every member that
    /// is online: event 22 of kind 1 (the player, the kind BYTE, the DWORD).
    /// </summary>
    private void CallMembersEvent(byte byKind, uint dwValue)
    {
        foreach (PartyMember member in _members.ToArray())
        {
            if (game.FindPlayerByJID(member.JID) is not { } pc)
                continue;
            // CGObjPC::vf419 (0x4EF120): unless the event is blocked.
            if (pc.IsEventBlocked(Events.GameEvents.KindNotify, Events.GameEvents.PartyMember))
                continue;
            Events.GameEventArg arg = new();
            arg.WriteObject(pc).WriteByte(byKind).WriteUInt32(dwValue);
            pc.FireEvent(Events.GameEvents.KindNotify, Events.GameEvents.PartyMember, arg);
        }
    }

    /// <summary>
    /// CParty::CountMembers (sub_5BC340): the highest member level and the average level (the
    /// list is never empty here). Returns the average.
    /// </summary>
    public uint CountMembers()
    {
        uint dwSum = 0;
        int nMax = 0;
        foreach (PartyMember member in _members)
        {
            int nLevel = member.Info.Level;
            dwSum += (uint)nLevel;
            if (nLevel > nMax)
                nMax = nLevel;
        }
        uint dwAvg = dwSum / (uint)_members.Count;
        MaxLevel = (uint)nMax;
        AvgLevel = dwAvg;
        return dwAvg;
    }

    /// <summary>
    /// CParty::WriteToMsg (sub_5BC650): the mask 0xFF, ID, master JID, type, the member count
    /// (asserted against the type's most members) and every member's info with mask 0xFF.
    /// </summary>
    public void WriteToMsg(Msg msg)
    {
        msg.WriteByte(0xFF);
        msg.WriteUInt32(ID).WriteUInt32(MasterJID).WriteByte(Type);
        byte byCount = (byte)_members.Count;
        if (byCount > MaxMembers)
            Diagnostics.AssertFail("CParty::WriteToMsg: too many members");
        msg.WriteByte(byCount);
        foreach (PartyMember member in _members)
            member.Info.Write(msg, PartyMemberFields.All);
    }

    /// <summary>CParty::SendInfoTo (sub_5BB930): 0x3065 with <see cref="WriteToMsg"/> to the player.</summary>
    public void SendInfoTo(PlayerCharacter? pc)
    {
        if (pc?.AllocClientMsg(PartyOpcodes.Info) is not { } msg)
            return;
        WriteToMsg(msg);
        pc.SendClientMsg(msg);
    }

    /// <summary>
    /// CParty::BroadcastToLocalMember (sub_5BB770): the message to the client of every member
    /// online on this server except <paramref name="dwExceptJID"/> (0: nobody is left out); a
    /// player without a client is logged. The message is marked read.
    /// </summary>
    /// <remarks>
    /// Deviation: the original's static agent message s_PartyAgentMsg is the game map's multicast
    /// here (the same lists, emptied by Send).
    /// </remarks>
    public void BroadcastToLocalMembers(Msg msg, uint dwExceptJID)
    {
        Net.AgentMulticast? multicast = game.Map?.Multicast;
        multicast?.Reset();
        int nCount = 0;
        foreach (PartyMember member in _members)
        {
            if (dwExceptJID != 0 && member.JID == dwExceptJID)
                continue;
            if (game.FindPlayerByJID(member.JID) is not { } pc)
                continue;
            if (pc.Client is { } client)
            {
                multicast?.AddTarget(client);
                ++nCount;
            }
            else
            {
                Diagnostics.Log(LogFlags.FatalToFile, "CParty::BroadcastToLocalMember() - Cant get client context from PC!!!");
            }
        }
        if (nCount > 0)
            multicast?.Send(msg);
        msg.SkipRemaining();
    }

    /// <summary>
    /// CParty::GetInfo (sub_5BDD70; CGObjPC::GetPartyInfo): the levels, the member count, the
    /// type, the master JID and the member JIDs.
    /// </summary>
    public PartyInfoSnapshot GetInfo() =>
        new(MaxLevel, AvgLevel, _members.Count, Type, MasterJID, _members.ConvertAll(m => m.JID));

    /// <summary>
    /// CParty::RotateMembers (sub_4D4840; the item share of the pick up): the second member list
    /// is turned by one, the first member going to the end; its JID, 0 for an empty list.
    /// </summary>
    public uint RotateMembers()
    {
        if (_rotation.Count == 0)
            return 0;
        PartyMember first = _rotation[0];
        _rotation.RemoveAt(0);
        _rotation.Add(first);
        return first.JID;
    }
}

/// <summary>PARTY_INFO (CGObjPC::GetPartyInfo, slot 76): the levels, the member count, the type, the master and the member JIDs.</summary>
public sealed record PartyInfoSnapshot(uint MaxLevel, uint AvgLevel, int MemberCount, byte Type, uint MasterJID, List<uint> MemberIDs);
