using JmxVsro.BSNet;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.ServerCommon.Guilds;

/// <summary>
/// The guild (CGuildCommon, ServerCommon\GuildCommon.h; 0x50 bytes, ctor 0x43fd40): the _GUILD
/// record, the members by CharID, the GP history, the master vote candidates and the hostile
/// guilds. The shard manager's CGuild derives from it.
/// </summary>
/// <remarks>
/// Hooks the shard manager supplies (SR_ShardManager\GuildCommonShard.cpp):
/// <list type="bullet">
/// <item><see cref="Initialize"/> (vf01 0x4401f0): binds the record and loads the members and the GP
/// history from the shard DB;</item>
/// <item><see cref="Clear"/> (vf02 0x43ff50): releases the members, the candidate votes (vote
/// manager), the hostile entries, the GP history and the record;</item>
/// <item><see cref="PopGPHistory"/> (0x440f60): releases the oldest GP history entries.</item>
/// </list>
/// CGuildCommon::LoadMemberRecord (0x440b10, a static DB load) is the shard manager's too and is not
/// declared here. The game server's WriteGPHistoryList is
/// SR_GameServer\Social\Guilds\Guild.cs.
/// </remarks>
public abstract class GuildCommon
{
    /// <summary>CGuildCommon::ctor (0x43fd40): no records, no lock member.</summary>
    protected GuildCommon()
    {
    }

    /// <summary>+04 m_pRecord.</summary>
    public InstanceGuild? Record { get; set; }

    /// <summary>+08 m_pMasterRecord: the member record of class 0.</summary>
    public InstanceGuildMember? MasterRecord { get; set; }

    /// <summary>+0C m_pLockMember: the member that holds the guild lock.</summary>
    public GuildMember? LockMember { get; set; }

    /// <summary>+10 m_listGPHistory: newest first.</summary>
    public LinkedList<InstanceGPHistory> GPHistory { get; } = new();

    /// <summary>+1C m_mapMember: CharID -> member, in CharID order (the order of the member lists on the wire).</summary>
    public SortedDictionary<uint, GuildMember> Members { get; } = [];

    /// <summary>+28 m_dwLockCharID.</summary>
    public uint LockCharID { get; set; }

    /// <summary>+2C m_vecCandidate: the guild master votes.</summary>
    public List<IGuildVote> Candidates { get; } = [];

    /// <summary>+3C m_mapHostile: other guild ID -> war entry.</summary>
    public SortedDictionary<uint, GuildHostileEntry> Hostile { get; } = [];

    /// <summary>+48 m_dwMaxLevel (<see cref="CountMembers"/>).</summary>
    public uint MaxLevel { get; set; }

    /// <summary>+4C m_dwAvgLevel (<see cref="CountMembers"/>).</summary>
    public uint AvgLevel { get; set; }

    // -- hooks of the shard manager ---------------------------------------------------------------

    /// <summary>
    /// CGuildCommon::vf01 (0x4401f0, GuildCommonShard.cpp): binds the record, loads the members
    /// (<see cref="AddMember"/> with state 1; class 0 becomes <see cref="MasterRecord"/>) and the GP
    /// history of the last 30 days (after _DeleteGPHistory).
    /// </summary>
    public abstract bool Initialize(InstanceGuild record);

    /// <summary>
    /// CGuildCommon::vf02 (0x43ff50, GuildCommonShard.cpp): frees the members
    /// (<see cref="PooledObject.FreePtr"/>), removes every candidate vote from the vote manager,
    /// clears the hostile entries, frees the GP history and the record (nothing without the shard DB).
    /// </summary>
    public abstract void Clear();

    /// <summary>CGuildCommon::PopGPHistory (0x440f60, GuildCommonShard.cpp): frees the <paramref name="bCount"/> oldest entries.</summary>
    public abstract void PopGPHistory(byte bCount);

    // -- members ----------------------------------------------------------------------------------

    /// <summary>
    /// CGuildCommon::vf03 (0x440610): a new member for the record (a duplicate CharID asserts and
    /// keeps the old entry), then <see cref="CountMembers"/>; returns the average level.
    /// </summary>
    public virtual uint AddMember(uint dwState, InstanceGuildMember record, object? user)
    {
        GuildMember member = new() { State = dwState, Record = record, User = user };
        if (!Members.TryAdd((uint)record.CharID, member))
            ServerCommonDiagnostics.AssertFail("CGuildCommon::AddMember: duplicate CharID " + record.CharID);
        return CountMembers();
    }

    /// <summary>
    /// CGuildCommon::vf04 (0x440730): the guild record fields of <paramref name="bFlag"/>
    /// (<see cref="InstanceGuild.WriteToMsg"/>), the member count (BYTE) and every member in
    /// CharID order.
    /// </summary>
    public virtual void WriteToMsg(Msg msg, byte bFlag)
    {
        Record!.WriteToMsg(msg, bFlag);
        msg.WriteByte((byte)Members.Count);
        foreach (GuildMember member in Members.Values)
            member.WriteToMsg(msg);
    }

    /// <summary>CGuildCommon::vf05 (0x4406a0): <see cref="WriteToMsg"/> into a byte stream.</summary>
    public virtual void Serialize(ByteStream stream, byte bFlag)
    {
        Record!.Serialize(stream, bFlag);
        stream.WriteByte((byte)Members.Count);
        foreach (GuildMember member in Members.Values)
            member.Serialize(stream);
    }

    /// <summary>
    /// CGuildCommon::vf06 (0x4407d0): the ID, then by <paramref name="bMask"/>: 1 name, 2 level,
    /// 4 master name and RefObjID ("Unknown" and 0 without a master record, asserted), 8 member
    /// count (BYTE).
    /// </summary>
    public virtual void WriteInfo(Msg msg, byte bMask)
    {
        InstanceGuild record = Record!;
        msg.WriteInt32(record.ID);
        if ((bMask & 1) != 0)
            msg.WriteString(record.Name);
        if ((bMask & 2) != 0)
            msg.WriteByte(record.Lvl);
        if ((bMask & 4) != 0)
        {
            if (MasterRecord != null)
            {
                msg.WriteString(MasterRecord.CharName);
                msg.WriteInt32(MasterRecord.RefObjID);
            }
            else
            {
                ServerCommonDiagnostics.AssertFail("CGuildCommon::WriteInfo: no master record");
                msg.WriteString("Unknown");
                msg.WriteUInt32(0);
            }
        }
        if ((bMask & 8) != 0)
            msg.WriteByte((byte)Members.Count);
    }

    /// <summary>CGuildCommon::vf07 (0x440de0): there is a hostile entry for the guild.</summary>
    public virtual bool IsHostileGuild(uint dwGuildID) => FindHostileEntry(dwGuildID) != null;

    /// <summary>Guild_GetID_45E4F0 (0x45e4f0): the ID of the record, 0 without one.</summary>
    public uint GetID() => Record != null ? (uint)Record.ID : 0;

    /// <summary>Guild_GetName (0x4409a0): the name of the record into <paramref name="name"/> (unchanged without one).</summary>
    public void GetName(ref string name)
    {
        if (Record != null)
            name = Record.Name;
    }

    /// <summary>Guild_GetLevel_4409C0 (0x4409c0): the level of the record (which must exist).</summary>
    public byte GetLevel() => Record!.Lvl;

    /// <summary>Guild_GetAllianceID_4409D0 (0x4409d0): the alliance of the record (which must exist).</summary>
    public uint GetAllianceID() => (uint)Record!.Alliance;

    /// <summary>CGuildCommon::FindMember (0x4408a0): null for CharID 0 or an unknown member.</summary>
    public GuildMember? FindMember(uint dwCharID)
    {
        if (dwCharID == 0)
            return null;
        return Members.TryGetValue(dwCharID, out GuildMember? member) ? member : null;
    }

    /// <summary>
    /// CGuildCommon::GetMemberSession (0x440a70, misnamed): the member is the guild master (false
    /// when there is no such member; a member without record asserts).
    /// </summary>
    public bool IsMemberMaster(uint dwCharID)
    {
        GuildMember? member = FindMember(dwCharID);
        if (member == null)
            return false;
        if (member.Record == null)
            ServerCommonDiagnostics.AssertFail("CGuildCommon::IsMemberMaster: no record");
        return member.IsMaster;
    }

    /// <summary>
    /// CGuildCommon::MemberHasPermission8 (0x440aa0): the member's permission has bit 8 (false for
    /// no such member). Deviation: a member without record asserts and gives false (the original
    /// reads through the null record).
    /// </summary>
    public bool MemberHasPermission8(uint dwCharID)
    {
        GuildMember? member = FindMember(dwCharID);
        if (member == null)
            return false;
        InstanceGuildMember? record = member.Record;
        if (record == null)
        {
            ServerCommonDiagnostics.AssertFail("CGuildCommon::MemberHasPermission8: no record");
            return false;
        }
        return (record.Permission & 8) == 8;
    }

    /// <summary>CGuildCommon::HasMasterCandidate (0x440c80): a candidate vote of the kind exists.</summary>
    public bool HasMasterCandidate(byte bKey)
    {
        foreach (IGuildVote vote in Candidates)
        {
            if (vote.Kind == bKey)
                return true;
        }
        return false;
    }

    /// <summary>Guild_PushCandidate_440C60 (0x440c60): appends a candidate vote.</summary>
    public void PushCandidate(IGuildVote vote) => Candidates.Add(vote);

    /// <summary>CGuildCommon::RemoveMasterCandidate (0x440cd0): removes the first candidate vote with that ID.</summary>
    public void RemoveMasterCandidate(uint dwVoteID)
    {
        for (int i = 0; i < Candidates.Count; ++i)
        {
            if (Candidates[i].ID == dwVoteID)
            {
                Candidates.RemoveAt(i);
                return;
            }
        }
    }

    /// <summary>GuildMemberCursor_Find (0x440910): the member becomes the lock member; false for no such member.</summary>
    public bool SetLockMember(uint dwCharID)
    {
        GuildMember? member = FindMember(dwCharID);
        if (member == null)
            return false;
        LockMember = member;
        LockCharID = dwCharID;
        return true;
    }

    /// <summary>GuildMemberCursor_Reset (0x440930): no lock member.</summary>
    public void ResetLockMember()
    {
        LockMember = null;
        LockCharID = 0;
    }

    /// <summary>
    /// Guild_GetMemberSiegeAuthority (SR_ShardManager 0x440e70): the member's siege authority.
    /// Deviation: a missing member asserts and gives 0xFF (the original reads through null).
    /// </summary>
    public byte GetMemberSiegeAuthority(uint dwCharID)
    {
        GuildMember? member = FindMember(dwCharID);
        if (member == null)
        {
            ServerCommonDiagnostics.AssertFail("Guild_GetMemberSiegeAuthority: no member " + dwCharID);
            return 0xFF;
        }
        return member.GetSiegeAuthority();
    }

    /// <summary>CGuildCommon::CountMembersWithSiegeAuthority (SR_ShardManager 0x440e90).</summary>
    public uint CountMembersWithSiegeAuthority(byte byAuthority)
    {
        uint dwCount = 0;
        foreach (GuildMember member in Members.Values)
        {
            if (member.GetSiegeAuthority() == byAuthority)
                ++dwCount;
        }
        return dwCount;
    }

    /// <summary>
    /// CGuildCommon::CountMembers (0x4409e0): the highest and the average member level (the sum
    /// divided by the member count); returns the average. Deviation: with no members (the
    /// original divides by zero) both become 0.
    /// </summary>
    public uint CountMembers()
    {
        uint dwSum = 0;
        uint dwMax = 0;
        foreach (GuildMember member in Members.Values)
        {
            uint dwLevel = member.Record!.CharLevel;
            dwSum += dwLevel;
            if (dwLevel > dwMax)
                dwMax = dwLevel;
        }
        uint dwAvg = Members.Count != 0 ? dwSum / (uint)Members.Count : 0;
        MaxLevel = dwMax;
        AvgLevel = dwAvg;
        return dwAvg;
    }

    /// <summary>
    /// CGuildCommon::IsMemberCountFull (0x440ad0): the member count reached the limit of the guild
    /// level (<see cref="GuildConstants.MemberLimit"/>). Level 0 asserts and counts as level 1; a
    /// level above 5 asserts and (deviation: the original reads past the table) uses the limit of
    /// level 5.
    /// </summary>
    public bool IsMemberCountFull()
    {
        byte bLevel = Record!.Lvl;
        if (bLevel == 0)
        {
            ServerCommonDiagnostics.AssertFail("CGuildCommon::IsMemberCountFull: level 0");
            bLevel = 1;
        }
        int nIndex = bLevel - 1;
        if (nIndex >= 5)
        {
            ServerCommonDiagnostics.AssertFail("CGuildCommon::IsMemberCountFull: level " + bLevel);
            nIndex = 4;
        }
        return (uint)Members.Count >= GuildConstants.MemberLimit[nIndex];
    }

    // -- hostile guilds ---------------------------------------------------------------------------

    /// <summary>CGuildCommon::FindMemberEntry (0x435ce0): the hostile entry of the guild, null when there is none.</summary>
    public GuildHostileEntry? FindHostileEntry(uint dwGuildID) =>
        Hostile.TryGetValue(dwGuildID, out GuildHostileEntry? entry) ? entry : null;

    /// <summary>
    /// CGuildCommon::AddHostileGuild (0x440d30): the entry of the other guild of the war (side 1
    /// when this guild is not the war's first guild). An existing entry asserts and gives false.
    /// </summary>
    public bool AddHostileGuild(InstanceGuildWar war)
    {
        uint dwOther = (uint)GuildRecordColumns.GetWarGuild(war, 0);
        if (dwOther == GetID())
            dwOther = (uint)GuildRecordColumns.GetWarGuild(war, 1);
        if (Hostile.ContainsKey(dwOther))
        {
            ServerCommonDiagnostics.AssertFail("CGuildCommon::AddHostileGuild: entry exists " + dwOther);
            return false;
        }
        GuildHostileEntry entry = new()
        {
            Side = (uint)GuildRecordColumns.GetWarGuild(war, 0) != GetID() ? 1u : 0u,
            War = war,
        };
        Hostile.Add(dwOther, entry);
        return true;
    }

    /// <summary>CGuildCommon::RemoveHostileGuild (0x440e00): removes the entry of the other guild of the war; false when there is none.</summary>
    public bool RemoveHostileGuild(InstanceGuildWar war)
    {
        uint dwOther = (uint)GuildRecordColumns.GetWarGuild(war, 0);
        if (dwOther == (uint)Record!.ID)
            dwOther = (uint)GuildRecordColumns.GetWarGuild(war, 1);
        return Hostile.Remove(dwOther);
    }

    // -- GP history -------------------------------------------------------------------------------

    /// <summary>CGuildCommon::AddGPHistory (0x440f00): to the front (newest) with <paramref name="bFront"/> 1, else to the back; null asserts and gives false.</summary>
    public bool AddGPHistory(InstanceGPHistory? record, byte bFront)
    {
        if (record == null)
        {
            ServerCommonDiagnostics.AssertFail("CGuildCommon::AddGPHistory: null record");
            return false;
        }
        if (bFront == 1)
            GPHistory.AddFirst(record);
        else
            GPHistory.AddLast(record);
        return true;
    }

    /// <summary>CGuildCommon::WriteLastGPHistory (0x441030): the newest entry (<see cref="InstanceGPHistory.WriteToMsg"/>), nothing when empty.</summary>
    public void WriteLastGPHistory(Msg msg)
    {
        if (GPHistory.First is { } node)
            node.Value.WriteToMsg(msg);
    }
}
