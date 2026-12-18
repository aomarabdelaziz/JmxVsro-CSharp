using OpenVSRO.BSLib.DB;
using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.GlobalManager.Jobs;

/// <summary>
/// Every 10 seconds: the state and user ratio of every shard into _Shard (account DB), for the
/// server list of the launcher and the web site.
/// </summary>
public sealed class SaveShardStatusJob : GlobalJob
{
    private (ushort ShardId, byte Status, byte Ratio)[] _shards = [];

    /// <summary>
    /// Takes the state of every shard now: status 0 no body up, 1 some, 2 all (state 4 or 5);
    /// ratio 100 × users / limit (0 for the limit 0).
    /// </summary>
    public static SaveShardStatusJob Create(ProcessTask? owner)
    {
        SaveShardStatusJob job = Create<SaveShardStatusJob>(owner);
        IReadOnlyList<ServerBody> bodies = ServerArch.Bodies ?? [];
        job._shards = [.. (ServerArch.Shards ?? []).Select(shard =>
        {
            int total = 0;
            int up = 0;
            foreach (ServerBody body in bodies)
            {
                if (body.Shard != shard)
                    continue;
                total++;
                if (body.State is 4 or 5)
                    up++;
            }
            byte status = up == 0 ? (byte)0 : up == total ? (byte)2 : (byte)1;
            byte ratio = shard.MaxUser != 0 ? (byte)(100 * shard.CurrentUsers / shard.MaxUser) : (byte)0;
            return (shard.Id, status, ratio);
        })];
        return job;
    }

    /// <summary>"update _Shard ..." for every shard; false when one fails.</summary>
    public override bool Execute()
    {
        DBQuery query = new(GmDB.Account, 0, 1);
        foreach ((ushort shardId, byte status, byte ratio) in _shards)
        {
            if (query.ExecuteFormat($"update _Shard set nStatus = {status}, nCurrentUserRatio = {ratio} where nID = {shardId}") < 0)
                return false;
        }
        return true;
    }
}

/// <summary>Every 5 minutes: the user count of every shard into the division DB (_AddCurrentUserCount).</summary>
public sealed class SaveShardUserCountJob : GlobalJob
{
    private (ushort ShardId, ushort Users)[] _shards = [];

    public static SaveShardUserCountJob Create(ProcessTask? owner)
    {
        SaveShardUserCountJob job = Create<SaveShardUserCountJob>(owner);
        job._shards = [.. (ServerArch.Shards ?? []).Select(shard => (shard.Id, shard.CurrentUsers))];
        return job;
    }

    public override bool Execute()
    {
        DBQuery query = new(GmDB.Default, 0, 1);
        string time = GmUtil.FormatTimestamp(GmUtil.LocalTimestamp());
        foreach ((ushort shardId, ushort users) in _shards)
        {
            if (query.ExecuteFormat($"exec _AddCurrentUserCount {shardId}, {users}, '{time}'") < 0)
                return false;
        }
        return true;
    }
}

/// <summary>
/// Every 5 seconds: the silk changes made on the web (SK_SilkChange_BY_Web, silk DB) are read and
/// deleted, and the shard of every logged-in user they concern is told (0x6A00).
/// </summary>
public sealed class ApplyWebSilkChangesJob : GlobalJob
{
    private const int RowSize = 18;

    /// <summary>A row of SK_SilkChange_BY_Web.</summary>
    private readonly record struct SilkChange(uint Id, uint JID, uint First, uint Second, byte Third, byte Fourth);

    private readonly List<SilkChange> _changes = [];
    private Func<uint, ushort?> _shardOfUser = _ => null;

    /// <param name="shardOfUser">The shard of a logged-in user, null when the user is not logged in.</param>
    public static ApplyWebSilkChangesJob Create(ProcessTask? owner, Func<uint, ushort?> shardOfUser)
    {
        ApplyWebSilkChangesJob job = Create<ApplyWebSilkChangesJob>(owner);
        job._shardOfUser = shardOfUser;
        return job;
    }

    /// <summary>"select * from SK_SilkChange_BY_Web", then the IDs from the first to the last row are deleted.</summary>
    public override bool Execute()
    {
        DBQuery query = new(GmDB.Silk, 0, RowSize)
        {
            Trigger = q =>
            {
                if (q.Param == 1)
                    return true;
                if (!q.RowFetched)
                {
                    Array.Clear(q.Buffer);
                    return true;
                }
                DBRowReader row = q.Row();
                _changes.Add(new SilkChange(row.ReadUInt32(), row.ReadUInt32(), row.ReadUInt32(), row.ReadUInt32(),
                                            row.ReadByte(), row.ReadByte()));
                return true;
            },
        };
        if (query.ExecuteFormat("select * from SK_SilkChange_BY_Web") < 0)
            return false;
        if (_changes.Count == 0)
            return true;

        query.Trigger = null;
        query.Buffer = new byte[0x104];
        query.BufferOffset = 0;
        query.RowSize = 0x104;
        query.BufferSize = 0x104;
        query.Param = 1;
        return query.ExecuteFormat($"delete SK_SilkChange_BY_Web where ID between {(int)_changes[0].Id} and {(int)_changes[^1].Id}") >= 0;
    }

    /// <summary>0x6A00 {JID, DWORD, DWORD, BYTE, BYTE} to the shard manager of every logged-in user of a row.</summary>
    public override bool OnComplete()
    {
        foreach (SilkChange change in _changes)
        {
            if (_shardOfUser(change.JID) is not ushort shardId)
                continue;
            if (ServerArch.FindShard(shardId) is not { } shard)
            {
                Log.Fatal($"cannot find shard : {shardId}");
                continue;
            }
            Msg msg = new Msg(0x6A00).WriteUInt32(change.JID).WriteUInt32(change.First).WriteUInt32(change.Second)
                                     .WriteByte(change.Third).WriteByte(change.Fourth);
            Process?.RelayMsgToBody(msg, shard.ManagerId, 0, 0, 0);
        }
        _changes.Clear();
        return true;
    }

    public override bool OnFail()
    {
        _changes.Clear();
        return true;
    }
}
