using OpenVSRO.BSLib.DB;
using OpenVSRO.ServerCommon.Db;
using OpenVSRO.ServerCommon.Guilds;
using OpenVSRO.ServerCommon.Records;
using OpenVSRO.ShardManager.Users;

namespace OpenVSRO.ShardManager.Guilds;

/// <summary>
/// A guild of the shard (CGuild, Guild.cpp; 0x50 bytes): the DB side of the guild operations on
/// top of <see cref="GuildCommon"/>. The operations run their statements on the main thread
/// (<see cref="GuildSql"/>), as the original does.
/// </summary>
/// <remarks>
/// Split by topic: this file has the record binding of GuildCommonShard.cpp (Initialize, Clear,
/// PopGPHistory); <c>Guild.Members.cs</c> the member operations, <c>Guild.Records.cs</c> the
/// guild record operations, <c>Guild.SiegeAuthority.cs</c> GuildSiegeAuthority.cpp.
/// </remarks>
public sealed partial class Guild(ShardServices services) : GuildCommon
{
    /// <summary>The services of the shard.</summary>
    public ShardServices Services => services;

    private GuildManager Manager => services.Guilds;
    private GuildSql Sql => services.Guilds.Sql;

    private DBTable? Table(ShardTableSlot slot) => services.Db.GetTable(slot);

    /// <summary>
    /// CGuildCommon::vf01 (0x4401f0, GuildCommonShard.cpp): binds the record (a bound guild or ID 0
    /// asserts), loads the members (class 0 is the master), runs _DeleteGPHistory (its -3 / -1 are
    /// logged; the guild still loads) and loads the GP history of the last 30 days (newest first).
    /// False when a table is missing or a select or the statement fails.
    /// </summary>
    public override bool Initialize(InstanceGuild record)
    {
        if (Record != null || record.ID == 0)
        {
            Diagnostics.AssertFail("CGuildCommon::Initialize: bound or ID 0");
            return false;
        }
        Record = record;

        DBTable? memberTable = Table(ShardTableSlot.GuildMember);
        if (memberTable == null)
        {
            Diagnostics.AssertFail("CGuildCommon::Initialize: no member table");
            return false;
        }
        List<InstanceGuildMember> members = [];
        if (memberTable.SelectWhere(GuildSql.WhereGuildID(record.ID), GuildSql.SelectConn, members, 0) == 0)
        {
            memberTable.FreeRecords(members);
            return false;
        }
        foreach (InstanceGuildMember member in members)
        {
            AddMember(1, member, null);
            if (member.MemberClass == 0)
            {
                if (MasterRecord != null)
                    Diagnostics.AssertFail("CGuildCommon::Initialize: second master");
                MasterRecord = member;
            }
        }

        DBTable? historyTable = Table(ShardTableSlot.GPHistory);
        if (historyTable == null)
        {
            Diagnostics.AssertFail("CGuildCommon::Initialize: no GP history table");
            return false;
        }
        int nExec = Sql.ExecDirectWithReturnValue(GuildSql.DeleteGPHistory(record.ID), true, out long value);
        if ((nExec & ~1) != 0)
        {
            Diagnostics.AssertFail("CGuildCommon::Initialize: _DeleteGPHistory");
            return false;
        }
        // Not in the original (fix, as the C++): both failures are logged; the guild still loads.
        int nResult = (int)value;
        if (nResult == -3)
            Log.Printf(LogFlags.FatalToFile, $"Failed to delete gp history. Unknown DB Error[{nExec}]. GuildID[{record.ID}]");
        if (nResult == -1)
            Log.Printf(LogFlags.FatalToFile, $"Failed to delete gp history. Not found guild[{record.ID}]");

        List<InstanceGPHistory> history = [];
        if (historyTable.SelectCustom(GuildSql.SelectGPHistory(record.ID), GuildSql.SelectConn, history, 0) == 0)
        {
            historyTable.FreeRecords(history);
            Diagnostics.AssertFail("CGuildCommon::Initialize: GP history select");
            return false;
        }
        for (int i = 0; i < history.Count; ++i)
        {
            if (!AddGPHistory(history[i], 0))
            {
                for (int j = i; j < history.Count; ++j)
                    historyTable.FreeRecord(history[j]);
                Diagnostics.AssertFail("CGuildCommon::Initialize: GP history entry");
                return false;
            }
        }
        return true;
    }

    /// <summary>
    /// CGuildCommon::vf02 (0x43ff50, GuildCommonShard.cpp): frees the members, removes the
    /// candidate votes from the vote manager, clears the hostile entries and frees the GP history
    /// and the record.
    /// </summary>
    public override void Clear()
    {
        foreach (GuildMember value in Members.Values)
        {
            GuildMember? member = value;
            PooledObject.FreePtr(ref member);
        }
        Members.Clear();
        foreach (IGuildVote vote in Candidates)
            services.Votes.RemoveVote(vote);
        Candidates.Clear();
        Hostile.Clear();
        DBTable? historyTable = Table(ShardTableSlot.GPHistory);
        foreach (InstanceGPHistory history in GPHistory)
            historyTable?.FreeRecord(history);
        GPHistory.Clear();
        if (Record != null)
        {
            Table(ShardTableSlot.Guild)?.FreeRecord(Record);
            Record = null;
        }
    }

    /// <summary>
    /// CGuildCommon::PopGPHistory (0x440f60, GuildCommonShard.cpp): frees the <paramref name="bCount"/>
    /// oldest entries; 0, an empty list or more than it holds (its size as a BYTE) assert.
    /// </summary>
    public override void PopGPHistory(byte bCount)
    {
        if (bCount == 0)
        {
            Diagnostics.AssertFail("CGuildCommon::PopGPHistory: 0");
            return;
        }
        byte bySize = (byte)GPHistory.Count;
        if (bySize == 0 || bCount > bySize)
        {
            Diagnostics.AssertFail("CGuildCommon::PopGPHistory: count");
            return;
        }
        DBTable? historyTable = Table(ShardTableSlot.GPHistory);
        for (byte i = 0; i < bCount; ++i)
        {
            historyTable?.FreeRecord(GPHistory.Last!.Value);
            GPHistory.RemoveLast();
        }
    }

    /// <summary>The user of a member while it is logged in (GuildMember.m_pUser).</summary>
    internal static User? UserOf(GuildMember member) => member.User as User;
}
