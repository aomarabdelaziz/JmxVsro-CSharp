using OpenVSRO.BSLib.DB;
using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.GlobalManager;

// Overlap jobs of the GlobalManager main process (run on the overlap process, mostly database
// work). The jobs are taken with a job ID (Alloc), set up with the main process' task and sent
// with SendOverlapJob(job, null). The service manager's jobs are in ServiceManagerJobs.cs.

// The owner process of a job (the task's job).
internal static class JobOwner
{
    public static ServerProcessBase? Process(OverlapJob job) => job.Owner?.Job as ServerProcessBase;
}

// 0x620B from a shard, "exec _CheckCharName" on the division DB; the answer 0xA20B {1} or
// {2, error} goes back through the relay.
public sealed class OverlapJobCheckCharName : OverlapJobLocal
{
    public byte By20;           // first argument of the procedure
    public byte By21;
    public byte By22;
    public string Name = string.Empty;
    public uint SessionId;
    public uint RelayId;
    public byte Result;         // row of the query

    public static OverlapJobCheckCharName Alloc()
    {
        OverlapJobCheckCharName job = new();
        job.AcquireId();
        return job;
    }

    // Init, then BYTE, BYTE, BYTE and the name from the message.
    public void Setup(ProcessTask? task, Msg msg, uint dwSessionId, uint dwRelayId)
    {
        Init(task);
        By20 = msg.ReadByte();
        By21 = msg.ReadByte();
        By22 = msg.ReadByte();
        Name = msg.ReadString();
        SessionId = dwSessionId;
        RelayId = dwRelayId;
    }

    // The session must still be open.
    public override bool Prepare() => NetEngine.Current?.GetSessionSocketState(SessionId) != -1;

    // The result byte of the procedure; 2 when the query fails.
    public override bool Execute()
    {
        DBQuery query = new(GmDB.Default, 0, 1);
        if (query.ExecuteFormat($"exec _CheckCharName {By20},'{GmUtil.Sql(Name)}',{By21},{By22}") < 0)
            Result = 2;
        else
            Result = query.Buffer[0];
        return true;
    }

    // False when the session is closed, else the answer.
    public override bool OnComplete()
    {
        if (NetEngine.Current?.GetSessionSocketState(SessionId) == -1)
            return false;
        Msg msg = new(0xA20B);
        if (Result != 0)
        {
            msg.WriteByte(2);
            msg.WriteByte(Result);
        }
        else
        {
            msg.WriteByte(1);
        }
        JobOwner.Process(this)?.SendRelayReply(SessionId, RelayId, msg);
        return true;
    }

    public override bool OnFail() => true;
}

// A row of SK_SilkChange_BY_Web (18 bytes).
public sealed record CUCashChangedRow(uint Id, uint JID, uint Dw8, uint DwC, byte By10, byte By11)
{
    public const int Size = 18;
}

// Reads the silk changes made on the web (silk DB), deletes them and tells the shard of every
// logged-in user (0x6A00 relayed to the shard manager).
public sealed class OverlapJobRefreshCommercialUserCash : OverlapJobLocal
{
    public readonly List<CUCashChangedRow> Rows = [];

    public static OverlapJobRefreshCommercialUserCash Alloc()
    {
        OverlapJobRefreshCommercialUserCash job = new();
        job.AcquireId();
        return job;
    }

    public override bool Prepare() => true;

    // "select * from SK_SilkChange_BY_Web" into the list, then the IDs from the first to the
    // last row are deleted. False when a query fails.
    public override bool Execute()
    {
        DBQuery query = new(GmDB.Silk, 0, CUCashChangedRow.Size);
        query.Trigger = q =>
        {
            if (q.Param == 1)
                return true;
            if (!q.RowFetched)
            {
                Array.Clear(q.Buffer);
                return true;
            }
            DBRowReader row = q.Row();
            Rows.Add(new CUCashChangedRow(row.ReadUInt32(), row.ReadUInt32(), row.ReadUInt32(), row.ReadUInt32(),
                                          row.ReadByte(), row.ReadByte()));
            return true;
        };
        if (query.ExecuteFormat("select * from SK_SilkChange_BY_Web") < 0)
            return false;
        if (Rows.Count != 0)
        {
            query.Trigger = null;
            query.Buffer = new byte[0x104];
            query.BufferOffset = 0;
            query.RowSize = 0x104;
            query.BufferSize = 0x104;
            query.Param = 1;
            if (query.ExecuteFormat($"delete SK_SilkChange_BY_Web where ID between {(int)Rows[0].Id} and {(int)Rows[^1].Id}") < 0)
                return false;
        }
        return true;
    }

    // 0x6A00 {JID, DWORD, DWORD, BYTE, BYTE} to the shard manager of every row's user that is
    // logged in.
    public override bool OnComplete()
    {
        ServerProcessBase? process = JobOwner.Process(this);
        foreach (CUCashChangedRow row in Rows)
        {
            ContentUser? user = ContentUserManager.Instance.Find(row.JID);
            if (user == null)
                continue;
            CertShard? shard = ServerArch.FindShard(user.ShardId);
            if (shard == null)
            {
                Log.Printf(0x2000000, $"cannot find shard : {user.ShardId}");
                continue;
            }
            Msg msg = new(0x6A00);
            msg.WriteUInt32(row.JID);
            msg.WriteUInt32(row.Dw8);
            msg.WriteUInt32(row.DwC);
            msg.WriteByte(row.By10);
            msg.WriteByte(row.By11);
            process?.RelayMsgToBody(msg, shard.ManagerId, 0, 0, 0);
        }
        Rows.Clear();
        return true;
    }

    public override bool OnFail()
    {
        Rows.Clear();
        return true;
    }
}

// The state and user ratio of every shard to the account DB (_Shard), every 10 seconds.
public sealed class OverlapJobRefreshShardStatus : OverlapJobLocal
{
    // byStatus: 0 no body up, 1 some, 2 all bodies up (state 4 or 5); byRatio 100 * users / limit.
    public readonly List<(ushort ShardId, byte Status, byte Ratio)> Shards = [];

    public static OverlapJobRefreshShardStatus Alloc()
    {
        OverlapJobRefreshShardStatus job = new();
        job.AcquireId();
        return job;
    }

    // Init, then the state of every shard of the certification data.
    public void Setup(ProcessTask? owner)
    {
        Init(owner);
        Shards.Clear();
        foreach (CertShard shard in ServerArch.Shards ?? [])
        {
            int nBodies = 0;
            int nUp = 0;
            foreach (ServerBody body in ServerArch.Bodies ?? [])
            {
                if (body.Shard != shard)
                    continue;
                if (body.State == 5 || body.State == 4)
                    ++nUp;
                ++nBodies;
            }
            byte byStatus = nUp == 0 ? (byte)0 : nUp == nBodies ? (byte)2 : (byte)1;
            // A shard with the user limit 0 has the ratio 0.
            byte byRatio = shard.MaxUser != 0 ? (byte)(100 * shard.CurrentUsers / shard.MaxUser) : (byte)0;
            Shards.Add((shard.Id, byStatus, byRatio));
        }
    }

    public override bool Prepare() => true;

    // "update _Shard ..." for every shard; false when one fails.
    public override bool Execute()
    {
        DBQuery query = new(GmDB.Account, 0, 1);
        foreach ((ushort wShardId, byte byStatus, byte byRatio) in Shards)
        {
            if (query.ExecuteFormat($"update _Shard set nStatus = {byStatus}, nCurrentUserRatio = {byRatio} where nID = {wShardId}") < 0)
                return false;
        }
        Shards.Clear();
        return true;
    }

    public override bool OnComplete() => true;
    public override bool OnFail() => true;
}

// 0x620E / 0x620F / 0x6210 from a shard (character created, deleted, renamed), "exec
// _ManageShardCharName" on the account DB; answers 0xA20E / 0xA20F / 0xA210 {1} or {2} through
// the relay.
public sealed class OverlapJobManageShardCharacterData : OverlapJobLocal
{
    public uint SessionId;
    public uint RelayId;
    public byte Type;           // 0 create, 1 delete, 2 rename
    public ushort ShardId;
    public uint Dw2C;           // from the message (JID)
    public string Name = string.Empty;
    public string Name2 = string.Empty;     // type 2 only

    public static OverlapJobManageShardCharacterData Alloc()
    {
        OverlapJobManageShardCharacterData job = new();
        job.AcquireId();
        return job;
    }

    // Init and the data: DWORD and name from the message, for type 2 also the second name.
    // False when a name is empty or the type is not 0..2.
    public bool Setup(ProcessTask? task, Msg msg, uint dwRelayId, byte byType, ushort wShardId)
    {
        Init(task);
        Name = string.Empty;
        Name2 = string.Empty;
        RelayId = dwRelayId;
        SessionId = msg.SessionId;
        Type = byType;
        ShardId = wShardId;
        Dw2C = msg.ReadUInt32();
        Name = msg.ReadString();
        if (Name.Length == 0)
            return false;
        switch (Type)
        {
            case 0:
            case 1:
                return true;
            case 2:
                Name2 = msg.ReadString();
                return Name2.Length != 0;
        }
        return false;
    }

    public override bool Prepare() => true;

    public override bool Execute()
    {
        DBQuery query = new(GmDB.Account, 0, 1);
        return query.ExecuteFormat($"exec _ManageShardCharName {Type}, {(int)Dw2C}, {ShardId}, '{GmUtil.Sql(Name)}', '{GmUtil.Sql(Name2)}'") >= 0;
    }

    private void Answer(byte byResult)
    {
        ushort wOpcode;
        switch (Type)
        {
            case 0: wOpcode = 0xA20E; break;
            case 1: wOpcode = 0xA20F; break;
            case 2: wOpcode = 0xA210; break;
            default: return;
        }
        Msg msg = new(wOpcode);
        msg.WriteByte(byResult);
        JobOwner.Process(this)?.SendRelayReply(SessionId, RelayId, msg);
    }

    public override bool OnComplete()
    {
        Answer(1);
        return true;
    }

    public override bool OnFail()
    {
        Answer(2);
        return true;
    }
}

// The user count of every shard to the division DB ("exec _AddCurrentUserCount" with the local
// time).
public sealed class OverlapJobRefreshShardUser : OverlapJobLocal
{
    public readonly List<(ushort ShardId, ushort UserCount)> Shards = [];

    public static OverlapJobRefreshShardUser Alloc()
    {
        OverlapJobRefreshShardUser job = new();
        job.AcquireId();
        return job;
    }

    // Init, then the user count of every shard.
    public void Setup(ProcessTask? owner)
    {
        Init(owner);
        Shards.Clear();
        foreach (CertShard shard in ServerArch.Shards ?? [])
            Shards.Add((shard.Id, shard.CurrentUsers));
    }

    public override bool Prepare() => true;

    public override bool Execute()
    {
        DBQuery query = new(GmDB.Default, 0, 1);
        string time = GmUtil.FormatTimestamp(GmUtil.LocalTimestamp());
        foreach ((ushort wShardId, ushort wUsers) in Shards)
        {
            if (query.ExecuteFormat($"exec _AddCurrentUserCount {wShardId}, {wUsers}, '{time}'") < 0)
                return false;
        }
        Shards.Clear();
        return true;
    }

    public override bool OnComplete() => true;
    public override bool OnFail() => true;
}

// Writes the play time of a user that logged out to TB_USER.
public sealed class OverlapJobUpdatePlayTimeOfUser : OverlapJobLocal
{
    public uint JID;
    public ushort PlayTime;

    public static OverlapJobUpdatePlayTimeOfUser Alloc()
    {
        OverlapJobUpdatePlayTimeOfUser job = new();
        job.AcquireId();
        return job;
    }

    // Init with the main process' task, then the data.
    public void Setup(uint dwJID, ushort wPlayTime)
    {
        Init(GlobalManagerMainProcess.Instance?.Owner);
        JID = dwJID;
        PlayTime = wPlayTime;
    }

    public override bool Prepare() => true;

    // "update TB_USER set AccPlayTime = ..., LatestUpdateTime_ToPlayTime = <now> where JID =
    // ..." on the account DB (connection 3).
    public override bool Execute()
    {
        DBQuery query = new(GmDB.Account, 3, 1);
        return query.ExecuteFormat($"update TB_USER set AccPlayTime = {PlayTime}, LatestUpdateTime_ToPlayTime = {GmUtil.Now32()} where JID = {(int)JID}") >= 0;
    }

    public override bool OnComplete() => true;
    public override bool OnFail() => true;
}

// Reads (type 0) or writes (type 1) the time of the last daily play time reset
// (_WriteOutResetPlayTime, account DB, connection 3).
public sealed class OverlapJobResetPlayTimeOfGlobalServer : OverlapJobLocal
{
    public int Type;
    public string Query = string.Empty;
    public int Time;            // row of type 0
    private DBQuery _query = new();

    public static OverlapJobResetPlayTimeOfGlobalServer Alloc()
    {
        OverlapJobResetPlayTimeOfGlobalServer job = new();
        job.AcquireId();
        return job;
    }

    // Init with the main process' task and the query of the type; false for other types.
    public bool Setup(int nType, int dwTime)
    {
        Init(GlobalManagerMainProcess.Instance?.Owner);
        Type = nType;
        Time = 0;
        _query = new DBQuery(GmDB.Account, 3, 4);
        switch (nType)
        {
            case 0:
                Query = "select * from _WriteOutResetPlayTime";
                return true;
            case 1:
                Query = $"update _WriteOutResetPlayTime set LatestResetTime = {dwTime}";
                return true;
        }
        return false;
    }

    public override bool Prepare() => true;

    public override bool Execute()
    {
        bool bOk = _query.ExecuteFormat(Query) >= 0;
        if (Type == 0)
            Time = _query.Row().ReadInt32();
        return bOk;
    }

    // Type 0 stores the time read in the main process.
    public override bool OnComplete()
    {
        if (Type == 0 && GlobalManagerMainProcess.Instance != null)
            GlobalManagerMainProcess.Instance.LastPlayTimeReset = Time;
        return true;
    }

    public override bool OnFail() => true;
}

// "exec _AddLoginHistory" for every entry of the map. Nothing in GlobalManager.exe allocates
// the job; it is kept for completeness.
public sealed class OverlapJobCustomLoginJob : OverlapJobLocal
{
    public uint Dw20 = 0xFFFFFFFF;  // third argument of the procedure
    public readonly SortedDictionary<uint, uint> Map = [];

    public static OverlapJobCustomLoginJob Alloc()
    {
        OverlapJobCustomLoginJob job = new();
        job.AcquireId();
        return job;
    }

    public override bool Prepare() => true;

    // False when the map is empty or Dw20 is -1; the results are not checked.
    public override bool Execute()
    {
        if (Map.Count == 0 || Dw20 == 0xFFFFFFFF)
            return false;
        DBQuery query = new(GmDB.Account, 0, 1);
        foreach ((uint a, uint b) in Map)
            query.ExecuteFormat($"exec _AddLoginHistory {(int)a},{(int)b},{(int)Dw20}");
        Map.Clear();
        return true;
    }

    public override bool OnComplete() => true;
    public override bool OnFail() => true;
}
