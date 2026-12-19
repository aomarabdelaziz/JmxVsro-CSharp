using OpenVSRO.BSNet;
using OpenVSRO.ServerCommon.Records;
using OpenVSRO.ServerCommon.Util;

namespace OpenVSRO.ServerCommon.Guilds;

/// <summary>
/// One guild member (GuildMember, ServerCommon\GuildCommon.h; 0x14 bytes, pooled; ctor 0x43fab0):
/// the _GUILDMEMBER record, the state and the user while the member is logged in.
/// </summary>
public sealed class GuildMember : PooledObject
{
    /// <summary>GuildMember_Alloc (0x43fae0) / ctor (0x43fab0): state -1, no record, no user, in use.</summary>
    public GuildMember()
    {
    }

    /// <summary>+04 m_dwState: -1 after construction (the low byte goes into the messages).</summary>
    public uint State { get; set; } = uint.MaxValue;

    /// <summary>+0C m_pRecord.</summary>
    public InstanceGuildMember? Record { get; set; }

    /// <summary>
    /// +10 m_pUser: the shard manager's user (CUser) while the member is logged in. Typed as object
    /// because the user class belongs to the shard manager.
    /// </summary>
    public object? User { get; set; }

    /// <inheritdoc/>
    protected override string PoolName => "GuildMember";

    /// <summary>The reset of Release / FreePtr: <see cref="ReleaseRecord"/>.</summary>
    protected override void ResetForPool() => ReleaseRecord();

    /// <summary>
    /// GuildMember::ReleaseRecord (0x43fb80, SR_ShardManager\GuildCommonShard.cpp): clears the
    /// user and the state and returns the record to its table (the guild member table of the
    /// shard DB; here the record's owner table).
    /// </summary>
    public void ReleaseRecord()
    {
        User = null;
        State = uint.MaxValue;
        if (Record == null)
            return;
        Record.Owner?.FreeRecord(Record);
        Record = null;
    }

    /// <summary>GuildMember_IsOffline (0x43fc10, misnamed): the member class of the record is 0 (the guild master); false without a record.</summary>
    public bool IsMaster => Record != null && Record.MemberClass == 0;

    /// <summary>GuildMember_GetField1C (0x43fc90): the CharID of the record, 0 without one.</summary>
    public uint CharID => Record != null ? (uint)Record.CharID : 0;

    /// <summary>The character name of the record, null without one.</summary>
    public string? CharName => Record?.CharName;

    /// <summary>The nickname of the record, null without one.</summary>
    public string? Nickname => Record?.Nickname;

    /// <summary>SR_ShardManager 0x43FCA0: the Nickname column (its update group); asserts without a record.</summary>
    public void SetNickname(string nickname)
    {
        if (Record != null)
            Record.Nickname = nickname;
        else
            ServerCommonDiagnostics.AssertFail("GuildMember::SetNickname: no record");
    }

    /// <summary>GuildMember::GetSiegeAuthority (SR_ShardManager 0x43fc30): 0xFF without a record.</summary>
    public byte GetSiegeAuthority() => Record != null ? Record.SiegeAuthority : (byte)0xFF;

    /// <summary>GuildMember::SetSiegeAuthority (SR_ShardManager 0x43fc50): the record column (update group 10); nothing without a record.</summary>
    public void SetSiegeAuthority(byte byAuthority)
    {
        if (Record != null)
            Record.SiegeAuthority = byAuthority;
    }

    /// <summary>GuildMember_WriteToMsgWithState (0x43fbe0): the record (<see cref="InstanceGuildMember.WriteToMsg"/>) and the state byte.</summary>
    public void WriteToMsg(Msg msg)
    {
        Record!.WriteToMsg(msg);
        msg.WriteByte((byte)State);
    }

    /// <summary>GuildMember_Serialize_43FBC0 (0x43fbc0): the record (<see cref="InstanceGuildMember.Serialize"/>) and the state byte.</summary>
    public void Serialize(ByteStream stream)
    {
        Record!.Serialize(stream);
        stream.WriteByte((byte)State);
    }
}

/// <summary>An entry of the hostile guild map of a guild (GUILD_HOSTILE_ENTRY): the guild war and the side of this guild.</summary>
public sealed class GuildHostileEntry
{
    /// <summary>+0 dwSide: 1 when this guild is the second guild of the war.</summary>
    public uint Side { get; set; }

    /// <summary>+4 pWar.</summary>
    public required InstanceGuildWar War { get; set; }
}

/// <summary>
/// A guild master vote as the guild sees it (the shard manager's CVote in m_vecCandidate). The
/// shard manager's vote class implements it.
/// </summary>
public interface IGuildVote
{
    /// <summary>CVote::GetKind: the key compared by <see cref="GuildCommon.HasMasterCandidate"/>.</summary>
    byte Kind { get; }

    /// <summary>CVote::m_dwID: the ID compared by <see cref="GuildCommon.RemoveMasterCandidate"/>.</summary>
    uint ID { get; }
}
