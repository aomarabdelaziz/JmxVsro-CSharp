using System.Buffers.Binary;
using OpenVSRO.BSLib.DB;
using OpenVSRO.BSNet;
using OpenVSRO.GlobalManager.Jobs;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.GlobalManager;

// Overlap jobs of the service manager (and the module data job of the main process). Most of
// them run one query on the overlap process and answer the SMC with a massive message: the
// answer starts with BYTE 1, every row follows as BYTE 1 + raw row, BYTE 0 ends the rows; a
// failed query answers {2} (some {2, error}).
//
// Texts of the SMC go into the SQL text with their quotes doubled (GmUtil.Sql).

internal static class SMJobUtil
{
    // Row sizes of the result sets (the packed rows the original sent on as they are).
    public const int ModuleRowSize = ModuleVersionRecord.Size;     // 332
    public const int FileRowSize = ModuleVersionFile.Size;         // 550
    public const int UserRecordSize = 0x206;                       // SM_USER_RECORD
    public const int LogRowSize = 401;
    public const int ContentAccountRowSize = 165;
    public const int PunishmentRowSize = 2124;
    public const int CharOwnerRowSize = 194;
    public const int UserInfoRowSize = 128;
    public const int ArticleRowSize = 1125;
    public const int ConcurrentUserRowSize = 38;

    public static MassiveMsg NewReply(ushort wOpcode) => new(MassiveMode.Write) { Opcode = wOpcode };

    // A new reply {2} to the session.
    public static void SendFailure(ushort wOpcode, uint dwSessionId)
    {
        MassiveMsg msg = NewReply(wOpcode);
        msg.WriteByte(2);
        msg.SendTo(dwSessionId, false);
    }

    public static void Send(uint dwSessionId, Msg msg) => NetEngine.Current?.SendMsg(dwSessionId, msg);

    public static bool IsSessionOpen(uint dwSessionId) => NetEngine.Current?.GetSessionSocketState(dwSessionId) != -1;

    // The row trigger of the SMC queries: before a row the buffer is cleared, after it BYTE 1
    // and the row go to the reply.
    public static Func<DBQuery, bool> RowsToReply(MassiveMsg reply, int nSize) => q =>
    {
        if (q.RowFetched)
        {
            reply.WriteByte(1);
            reply.Write(q.Buffer.AsSpan(q.BufferOffset, nSize));
        }
        else
        {
            Array.Clear(q.Buffer);
        }
        return true;
    };

    // A query on the session (connection 0) with a row of nSize bytes and the trigger.
    public static DBQuery Query(DBSessionMgr? session, int nSize, Func<DBQuery, bool>? trigger = null) =>
        new(session, 0, nSize) { Trigger = trigger };

    // A TIMESTAMP_STRUCT read from 16 bytes (the 0x7408 request: the SMC's dates are formatted
    // as TIMESTAMP_STRUCT).
    public static DBTimestamp ReadTimestamp(ReadOnlySpan<byte> b) =>
        new(BinaryPrimitives.ReadInt16LittleEndian(b), BinaryPrimitives.ReadUInt16LittleEndian(b[2..]),
            BinaryPrimitives.ReadUInt16LittleEndian(b[4..]), BinaryPrimitives.ReadUInt16LittleEndian(b[6..]),
            BinaryPrimitives.ReadUInt16LittleEndian(b[8..]), BinaryPrimitives.ReadUInt16LittleEndian(b[10..]),
            BinaryPrimitives.ReadUInt32LittleEndian(b[12..]));

    // SM_FormatDateTime: "%d-%02d-%02d %02d:%02d:%02d".
    public static string FormatDateTime(DBTimestamp t) =>
        $"{t.Year}-{t.Month:D2}-{t.Day:D2} {t.Hour:D2}:{t.Minute:D2}:{t.Second:D2}";

    // Length of the NUL-terminated text at the start of the field.
    public static int CStrLen(ReadOnlySpan<byte> field)
    {
        int n = field.IndexOf((byte)0);
        return n < 0 ? field.Length : n;
    }

    // Writes WORD length and the raw text bytes of a NUL-terminated field.
    public static void WriteFieldString(MassiveMsg msg, ReadOnlySpan<byte> field)
    {
        int nLen = CStrLen(field);
        msg.WriteUInt16((ushort)nLen);
        if (nLen != 0)
            msg.Write(field[..nLen]);
    }

    // The security descriptions of the division DB (settings, groups, group addresses).
    public static bool LoadSecurityRecords(DBSessionMgr? session, int nSession, out List<CertDataSetting> settings,
                                           out List<CertDataGroup> groups, out List<CertDataGroupIP> groupIPs)
    {
        settings = [];
        groups = [];
        groupIPs = [];
        return LoadRecords(session, nSession, "select * from _SecurityDescription with (NOLOCK)", settings)
            && LoadRecords(session, nSession, "select * from _SecurityDescriptionGroup with (NOLOCK)", groups)
            && LoadRecords(session, nSession, "select * from _SecurityDescriptionGroupAssign with (NOLOCK)", groupIPs);
    }

    private static bool LoadRecords<T>(DBSessionMgr? session, int nSession, string text, List<T> list)
        where T : PackedRecord, new()
    {
        int nSize = new T().Raw.Length;
        DBQuery query = new(session, nSession, nSize)
        {
            Trigger = q =>
            {
                if (!q.RowFetched)
                {
                    Array.Clear(q.Buffer);
                    return true;
                }
                T record = new();
                q.Buffer.AsSpan(q.BufferOffset, nSize).CopyTo(record.Raw);
                list.Add(record);
                return true;
            },
        };
        return query.ExecuteFormat(text) >= 0;
    }
}

// The base of the service manager jobs: a job ID and the owner's process.
public abstract class SMJob : OverlapJobLocal
{
    protected ServerProcessBase? Process => JobOwner.Process(this);

    // Takes a job ID; the job is then set up with Init(task) and posted.
    protected static T New<T>() where T : SMJob, new()
    {
        T job = new();
        job.AcquireId();
        return job;
    }
}

// COverlapJob_ModuleVersionData: the valid module versions and files (0xA306) to a
// GatewayServer or DownloadServer after a patch was recorded.
public sealed class OverlapJobModuleVersionData : SMJob
{
    public uint SessionId;
    public MassiveMsg Reply = SMJobUtil.NewReply(0xA306);

    public static OverlapJobModuleVersionData Alloc() => New<OverlapJobModuleVersionData>();

    public void Setup(ProcessTask? task, uint dwSessionId)
    {
        Init(task);
        SessionId = dwSessionId;
        Reply = SMJobUtil.NewReply(0xA306);
    }

    // The session must be open (else OnFail frees the reply).
    public override bool Prepare() => SMJobUtil.IsSessionOpen(SessionId);

    public override bool Execute()
    {
        Reply.WriteByte(1);
        DBQuery query = SMJobUtil.Query(GmDB.Default, SMJobUtil.ModuleRowSize,
                                        SMJobUtil.RowsToReply(Reply, SMJobUtil.ModuleRowSize));
        if (query.ExecuteFormat("select * from _ModuleVersion with (NOLOCK) where nValid = 1") < 0)
            return false;
        Reply.WriteByte(0);
        query = SMJobUtil.Query(GmDB.Default, SMJobUtil.FileRowSize, SMJobUtil.RowsToReply(Reply, SMJobUtil.FileRowSize));
        if (query.ExecuteFormat("select * from _ModuleVersionFile with (NOLOCK) where nValid = 1") < 0)
            return false;
        Reply.WriteByte(0);
        return true;
    }

    public override bool OnComplete()
    {
        if (!SMJobUtil.IsSessionOpen(SessionId))
        {
            Reply.ReleaseMsgs();
            return false;
        }
        Reply.SendTo(SessionId, false);
        return true;
    }

    public override bool OnFail()
    {
        Reply.ReleaseMsgs();
        return true;
    }
}

// COverlapJob_SM_ModuleVersion: 0x7003, the valid module versions (0xB003).
public sealed class OverlapJobSMModuleVersion : SMJob
{
    public uint SessionId;
    public MassiveMsg Reply = SMJobUtil.NewReply(0xB003);

    public static OverlapJobSMModuleVersion Alloc() => New<OverlapJobSMModuleVersion>();

    public void Setup(ProcessTask? task, uint dwSessionId)
    {
        Init(task);
        SessionId = dwSessionId;
        Reply = SMJobUtil.NewReply(0xB003);
    }

    public override bool Prepare() => true;

    public override bool Execute()
    {
        DBQuery query = SMJobUtil.Query(GmDB.Default, SMJobUtil.ModuleRowSize,
                                        SMJobUtil.RowsToReply(Reply, SMJobUtil.ModuleRowSize));
        Reply.WriteByte(1);
        if (query.ExecuteFormat("select * from _ModuleVersion with (NOLOCK) where nValid = 1") < 0)
            return false;
        Reply.WriteByte(0);
        return true;
    }

    public override bool OnComplete()
    {
        Reply.SendTo(SessionId, false);
        return true;
    }

    public override bool OnFail()
    {
        Reply.ReleaseMsgs();
        SMJobUtil.SendFailure(0xB003, SessionId);
        return true;
    }
}

// COverlapJob_SM_ModuleVersionFile: 0x7004, the valid files of a module (0xB004).
public sealed class OverlapJobSMModuleVersionFile : SMJob
{
    public uint SessionId;
    public byte ModuleId;
    public byte ContentId;
    public MassiveMsg Reply = SMJobUtil.NewReply(0xB004);

    public static OverlapJobSMModuleVersionFile Alloc() => New<OverlapJobSMModuleVersionFile>();

    public void Setup(ProcessTask? task, uint dwSessionId, byte byModuleId, byte byContentId)
    {
        Init(task);
        SessionId = dwSessionId;
        ModuleId = byModuleId;
        ContentId = byContentId;
        Reply = SMJobUtil.NewReply(0xB004);
    }

    public override bool Prepare() => true;

    public override bool Execute()
    {
        DBQuery query = SMJobUtil.Query(GmDB.Default, SMJobUtil.FileRowSize,
                                        SMJobUtil.RowsToReply(Reply, SMJobUtil.FileRowSize));
        Reply.WriteByte(1);
        if (query.ExecuteFormat($"select * from _ModuleVersionFile with (NOLOCK) where nModuleID = {ModuleId} and nContentID = {ContentId} and nValid = 1") < 0)
            return false;
        Reply.WriteByte(0);
        return true;
    }

    public override bool OnComplete()
    {
        Reply.SendTo(SessionId, false);
        return true;
    }

    public override bool OnFail()
    {
        Reply.ReleaseMsgs();
        SMJobUtil.SendFailure(0xB004, SessionId);
        return true;
    }
}

// COverlapJob_RecordPatchData: an uploaded patch to _ModuleVersionFile and _ModuleVersion (old
// rows invalidated); progress 0x3101 {2, 2, percent} and the result 0x3102 to the SMC; on
// success the module data is sent again to every GatewayServer and DownloadServer.
public sealed class OverlapJobRecordPatchData : SMJob
{
    public ModuleVersionRecord? Module;
    public List<ModuleVersionFile>? Files;
    public uint SessionId;      // 0: no SMC to tell

    public static OverlapJobRecordPatchData Alloc() => New<OverlapJobRecordPatchData>();

    public void Setup(ProcessTask? task, ModuleVersionRecord module, List<ModuleVersionFile>? files, uint dwSessionId)
    {
        Init(task);
        Module = module;
        Files = files;
        SessionId = dwSessionId;
    }

    public override bool Prepare() => true;

    private static byte B(byte[] raw, int n) => raw[n];
    private static ushort W(byte[] raw, int n) => BinaryPrimitives.ReadUInt16LittleEndian(raw.AsSpan(n));
    private static uint D(byte[] raw, int n) => BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(n));

    // False when a query fails or the SMC's session closed (then the session is forgotten).
    public override bool Execute()
    {
        DBQuery query = new(GmDB.Default, 0, 0x104);
        List<ModuleVersionFile> files = Files ?? [];
        int nCount = files.Count;
        byte byPercent = 0;
        int nDone = 0;
        foreach (ModuleVersionFile file in files)
        {
            if (!SMJobUtil.IsSessionOpen(SessionId))
            {
                SessionId = 0;
                return false;
            }
            byte[] r = file.Raw;
            // The client root is stored as "".
            string path = file.FilePath.Length != 0 ? file.FilePath : ".";
            if (query.ExecuteFormat($"update _ModuleVersionFile set nValid = 0 where nModuleID = {file.ModuleId} and nContentID = {file.B9} and szFilename = '{GmUtil.Sql(file.Name)}' and szPath = '{GmUtil.Sql(path)}' and nValid = 1") < 0)
                return false;
            if (query.ExecuteFormat(
                    $"insert _ModuleVersionFile values( {(int)file.Version}, {B(r, 8)}, {file.B9}, {file.ModuleId}, '{GmUtil.Sql(file.Name)}', '{GmUtil.Sql(path)}', " +
                    $"{(int)D(r, 0x20B)}, {B(r, 0x20F)}, {(int)D(r, 0x210)}, {B(r, 0x214)}, " +
                    $"'{(short)W(r, 0x215):D4}-{W(r, 0x217):D2}-{W(r, 0x219):D2} {W(r, 0x21B):D2}:{W(r, 0x21D):D2}:{W(r, 0x21F):D2}.000', 1)") < 0)
            {
                return false;
            }
            nDone += 100;
            int nPercent = nDone / nCount;
            if (Math.Abs(nPercent - byPercent) > 1)
            {
                Msg msg = new(0x3101);
                msg.WriteByte(2);
                msg.WriteByte(2);
                byPercent = (byte)nPercent;
                msg.WriteByte(byPercent);
                SMJobUtil.Send(SessionId, msg);
            }
        }
        if (!SMJobUtil.IsSessionOpen(SessionId))
        {
            SessionId = 0;
            return false;
        }
        byte[] m = Module!.Raw;
        if (query.ExecuteFormat($"update _ModuleVersion set nValid = 0 where nModuleID = {Module.ModuleId} and nContentID = {m[5]}") < 0)
            return false;
        return query.ExecuteFormat(
                   $"insert _ModuleVersion values( {m[4]}, {m[5]}, {Module.ModuleId}, {(int)Module.Version}, '{GmUtil.Sql(Module.VersionText)}', '{GmUtil.Sql(Module.Desc)}', 1)") >= 0;
    }

    public override bool OnComplete()
    {
        ModuleVersion.FreeAllData();
        ServerProcessBase? process = Process;
        CertModule? gateway = ServerArch.FindModuleByName("GatewayServer");
        CertModule? download = ServerArch.FindModuleByName("DownloadServer");
        foreach (ServerBody body in ServerArch.Bodies ?? [])
        {
            if (body.Module != gateway && body.Module != download)
                continue;
            ServerCord? cord = ServerArch.FindRoute(body.Id);
            if (cord != null && cord.SessionId != 0)
            {
                OverlapJobModuleVersionData job = OverlapJobModuleVersionData.Alloc();
                job.Setup(Owner, cord.SessionId);
                process?.SendOverlapJob(job, null);
            }
            else
            {
                Log.Printf(0x1000000, $"cannot send latest module data to {body.Id}:{body.Module?.Name}");
            }
        }
        if (SessionId != 0)
        {
            Msg msg = new(0x3102);
            msg.WriteByte(1);
            SMJobUtil.Send(SessionId, msg);
        }
        return true;
    }

    public override bool OnFail()
    {
        ModuleVersion.FreeAllData();
        if (SessionId != 0)
        {
            Msg msg = new(0x3102);
            msg.WriteByte(2);
            msg.WriteByte(4);
            SMJobUtil.Send(SessionId, msg);
        }
        return true;
    }
}

// COverlapJob_RefreshSecurityData_n_SendToSM: reloads the security descriptions and the
// privileged addresses, then sends them (0x3306) to the SMC.
public sealed class OverlapJobRefreshSecurityData : SMJob
{
    public uint SessionId;

    public static OverlapJobRefreshSecurityData Alloc() => New<OverlapJobRefreshSecurityData>();

    public void Setup(ProcessTask? task, uint dwSessionId)
    {
        Init(task);
        SessionId = dwSessionId;
    }

    public override bool Prepare() => true;

    public override bool Execute()
    {
        if (!SMJobUtil.LoadSecurityRecords(GmDB.Default, 0, out List<CertDataSetting> settings,
                                           out List<CertDataGroup> groups, out List<CertDataGroupIP> groupIPs))
        {
            return false;
        }
        CertData.FreeAll();
        CertData.BuildPrivilegedIPMaps(groups, settings, groupIPs);
        return true;
    }

    public override bool OnComplete()
    {
        MassiveMsg msg = SMJobUtil.NewReply(0x3306);
        msg.WriteByte(1);
        CertData.SerializeRecordLists(msg);
        msg.SendTo(SessionId, false);
        return true;
    }

    public override bool OnFail()
    {
        SMJobUtil.SendFailure(0x3306, SessionId);
        return true;
    }
}

// The SMC queries with one result set: the rows go to the reply through the trigger; a failed
// query frees the reply. OnComplete ends the rows with BYTE 0 and sends the reply.
public abstract class SMReplyQueryJob : SMJob
{
    public uint SessionId;
    public MassiveMsg? Reply;

    protected void SetupReply(ProcessTask? task, uint dwSessionId, ushort wOpcode)
    {
        Init(task);
        SessionId = dwSessionId;
        Reply = SMJobUtil.NewReply(wOpcode);
        Reply.WriteByte(1);
    }

    public override bool Prepare() => true;

    // Runs the query with its rows to the reply; frees the reply when it fails.
    protected bool Run(DBSessionMgr? session, int nRowSize, string text)
    {
        DBQuery query = SMJobUtil.Query(session, nRowSize, SMJobUtil.RowsToReply(Reply!, nRowSize));
        if (query.ExecuteFormat(text) >= 0)
            return true;
        FreeReply();
        return false;
    }

    protected void FreeReply()
    {
        Reply?.ReleaseMsgs();
        Reply = null;
    }

    public override bool OnComplete()
    {
        Reply!.WriteByte(0);
        Reply.SendTo(SessionId, false);
        return true;
    }
}

// COverlapJob_QueryUser: 0x7400, an SMC account (0xB400, SM_USER_RECORD rows).
public sealed class OverlapJobQueryUser : SMReplyQueryJob
{
    public string UserId = string.Empty;

    public static OverlapJobQueryUser Alloc() => New<OverlapJobQueryUser>();

    public void Setup(ProcessTask? task, string userId, uint dwSessionId)
    {
        SetupReply(task, dwSessionId, 0xB400);
        UserId = userId;
    }

    public override bool Execute() => Run(GmDB.Default, SMJobUtil.UserRecordSize, $"exec _QueryUser '{GmUtil.Sql(UserId)}'");

    public override bool OnFail()
    {
        MassiveMsg msg = SMJobUtil.NewReply(0xB400);
        msg.WriteByte(2);
        msg.WriteByte(1);
        msg.SendTo(SessionId, false);
        return true;
    }
}

// COverlapJob_SMLog: one line of the SMC log (_SMCLog). The result is not checked.
public sealed class OverlapJobSMLog : SMJob
{
    public string UserId = string.Empty;
    public byte Type;
    public string Text = string.Empty;

    public static OverlapJobSMLog Alloc() => New<OverlapJobSMLog>();

    public void Setup(ProcessTask? task, string userId, byte byType, string text)
    {
        Init(task);
        UserId = userId;
        Type = byType;
        Text = text;
    }

    public override bool Prepare() => true;

    public override bool Execute()
    {
        DBQuery query = new(GmDB.Default, 0, 0x104);
        query.ExecuteFormat($"insert _SMCLog values ('{GmUtil.Sql(UserId)}', {Type}, '{GmUtil.Sql(Text)}', default)");
        return true;
    }

    public override bool OnComplete() => true;

    public override bool OnFail() => true;
}

// COverlapJob_QuerySMLog: 0x7404, lines of the SMC log (0xB404).
public sealed class OverlapJobQuerySMLog : SMReplyQueryJob
{
    public string UserId = string.Empty;
    public byte Type;
    public string Begin = string.Empty;
    public string End = string.Empty;

    public static OverlapJobQuerySMLog Alloc() => New<OverlapJobQuerySMLog>();

    public void Setup(ProcessTask? task, string begin, string end, uint dwSessionId, string userId, byte byType)
    {
        SetupReply(task, dwSessionId, 0xB404);
        UserId = userId;
        Type = byType;
        Begin = begin;
        End = end;
    }

    public override bool Execute() =>
        Run(GmDB.Default, SMJobUtil.LogRowSize,
            $"exec _GetSMLog {Type}, '{GmUtil.Sql(UserId)}', '{GmUtil.Sql(Begin)}', '{GmUtil.Sql(End)}'");

    public override bool OnFail()
    {
        SMJobUtil.SendFailure(0xB404, SessionId);
        return true;
    }
}

// COverlapJob_QueryContentUserAccount: 0x7405, game accounts (0xB406).
public sealed class OverlapJobQueryContentUserAccount : SMReplyQueryJob
{
    public byte Type;
    public string QueryText = string.Empty;

    public static OverlapJobQueryContentUserAccount Alloc() => New<OverlapJobQueryContentUserAccount>();

    public void Setup(ProcessTask? task, string query, uint dwSessionId, byte byType)
    {
        SetupReply(task, dwSessionId, 0xB406);
        QueryText = query;
        Type = byType;
    }

    public override bool Execute() =>
        Run(GmDB.Account, SMJobUtil.ContentAccountRowSize, $"exec _ViewContentUser {Type},'{GmUtil.Sql(QueryText)}'");

    public override bool OnFail()
    {
        SMJobUtil.SendFailure(0xB406, SessionId);
        return true;
    }
}

// COverlapJob_QueryPunishment: 0x7407, an account and its punishments (0xB407).
public sealed class OverlapJobQueryPunishment : SMReplyQueryJob
{
    public string UserId = string.Empty;

    public static OverlapJobQueryPunishment Alloc() => New<OverlapJobQueryPunishment>();

    public void Setup(ProcessTask? task, string userId, uint dwSessionId)
    {
        SetupReply(task, dwSessionId, 0xB407);
        UserId = userId;
    }

    // The field bounds of the _GetUserInfo row; field 1 is written twice (GM-006: the native
    // TelP/Tel mapping).
    private static readonly int[] s_infoBounds = [0, 0x14, 0x2A, 0x3A, SMJobUtil.UserInfoRowSize];

    public override bool Execute()
    {
        // -1 when the procedure answers without a row.
        DBQuery query = new(GmDB.Account, 0, 4);
        BinaryPrimitives.WriteUInt32LittleEndian(query.Buffer, 0xFFFFFFFF);
        if (query.ExecuteFormat($"exec _GetUserJID '{GmUtil.Sql(UserId)}'") >= 0)
        {
            uint dwJID = BinaryPrimitives.ReadUInt32LittleEndian(query.Buffer);
            if (dwJID != 0xFFFFFFFF)
            {
                query = new DBQuery(GmDB.Account, 0, SMJobUtil.UserInfoRowSize);
                if (query.ExecuteFormat($"exec _GetUserInfo {(int)dwJID}") >= 0)
                {
                    Reply!.WriteUInt32(dwJID);
                    for (int i = 0; i + 1 < s_infoBounds.Length; ++i)
                    {
                        ReadOnlySpan<byte> field = query.Buffer.AsSpan(s_infoBounds[i], s_infoBounds[i + 1] - s_infoBounds[i]);
                        SMJobUtil.WriteFieldString(Reply, field);
                        if (i == 1)
                            SMJobUtil.WriteFieldString(Reply, field);
                    }
                    return Run(GmDB.Account, SMJobUtil.PunishmentRowSize, $"select * from _Punishment where UserJID = {(int)dwJID}");
                }
            }
        }
        FreeReply();
        return false;
    }

    public override bool OnFail()
    {
        SMJobUtil.SendFailure(0xB407, SessionId);
        return true;
    }
}

// COverlapJob_PunishmentJob: 0x7408, registers (job 0) or updates (job 1) a punishment; 0xB408
// {1, job} or {2, job, error}. Error: 1 query failed or the procedure returned another negative
// value, 2 / 3 it returned -1 (register / update), 4 unknown job.
public sealed class OverlapJobPunishment : SMJob
{
    public byte Job;
    public uint SessionId;
    public uint Serial;
    public uint JID;
    public byte Type;
    public string Str1 = string.Empty;
    public ushort ShardId;
    public string Str2 = string.Empty;
    public string Str3 = string.Empty;
    public string Str4 = string.Empty;
    public string Str5 = string.Empty;
    public string Str6 = string.Empty;
    public DBTimestamp T1;
    public DBTimestamp T2;      // begin of the punishment
    public DBTimestamp T3;      // end of the punishment
    public DBTimestamp T4;
    public byte Error;

    public static OverlapJobPunishment Alloc() => New<OverlapJobPunishment>();

    public void Setup(ProcessTask? task, string s1, string s2, uint dwSessionId, byte byJob, uint dwSerial, uint dwJID,
                      byte byType, ushort wShardId, string s3, string s4, string s5, string s6,
                      DBTimestamp t1, DBTimestamp t2, DBTimestamp t3, DBTimestamp t4)
    {
        Init(task);
        Job = byJob;
        SessionId = dwSessionId;
        Serial = dwSerial;
        JID = dwJID;
        Type = byType;
        Str1 = s1;
        ShardId = wShardId;
        Str2 = s2;
        Str3 = s3;
        Str4 = s4;
        Str5 = s5;
        Str6 = s6;
        T1 = t1;
        T2 = t2;
        T3 = t3;
        T4 = t4;
    }

    public override bool Prepare() => true;

    public override bool Execute()
    {
        // -1 (failure) when the procedure answers without a row.
        DBQuery query = new(GmDB.Account, 0, 4);
        BinaryPrimitives.WriteInt32LittleEndian(query.Buffer, -1);
        string t1 = SMJobUtil.FormatDateTime(T1);
        string t2 = SMJobUtil.FormatDateTime(T2);
        string t3 = SMJobUtil.FormatDateTime(T3);
        string t4 = SMJobUtil.FormatDateTime(T4);
        int nRet;
        switch (Job)
        {
            case 0:
                nRet = query.ExecuteFormat(
                    $"EXEC _RegisterPunishment {(int)JID},{Type},'{GmUtil.Sql(Str1)}',{ShardId},'{GmUtil.Sql(Str2)}','{GmUtil.Sql(Str3)}'," +
                    $"'{GmUtil.Sql(Str4)}','{GmUtil.Sql(Str5)}','{GmUtil.Sql(Str6)}','{t1}','{t2}','{t3}','{t4}'");
                break;
            case 1:
                nRet = query.ExecuteFormat(
                    $"EXEC _UpdatePunishment {(int)Serial},{(int)JID},{Type},'{GmUtil.Sql(Str1)}', {ShardId}, '{GmUtil.Sql(Str2)}', " +
                    $"'{GmUtil.Sql(Str3)}', '{GmUtil.Sql(Str4)}', '{GmUtil.Sql(Str5)}', '{GmUtil.Sql(Str6)}', '{t1}', '{t2}', '{t3}', '{t4}'");
                break;
            default:
                Error = 4;
                return false;
        }
        if (nRet < 0)
        {
            Error = 1;
            return false;
        }
        int nResult = BinaryPrimitives.ReadInt32LittleEndian(query.Buffer);
        if (nResult < 0)
        {
            Error = nResult == -1 ? (byte)(Job == 0 ? 2 : 3) : (byte)1;
            return false;
        }
        return true;
    }

    // The answer, then the punishment manager gets the punishment.
    public override bool OnComplete()
    {
        Msg msg = new(0xB408, true);
        msg.WriteByte(1);
        msg.WriteByte(Job);
        SMJobUtil.Send(SessionId, msg);
        GlobalManagerMainProcess.Current?.Punishments.Add(JID, Type, T2, T3);
        Log.Printf(0, "New Punishment inserted!");
        return true;
    }

    public override bool OnFail()
    {
        Msg msg = new(0xB408);
        msg.WriteByte(2);
        msg.WriteByte(Job);
        msg.WriteByte(Error);
        SMJobUtil.Send(SessionId, msg);
        return true;
    }
}

// COverlapJob_AutomatedPunishmentJob: a punishment registered by the user validation (no
// answer). The result is logged when the query or the procedure fails.
public sealed class OverlapJobAutomatedPunishment : SMJob
{
    public int Result;
    public string UserId = string.Empty;
    public string Punisher = string.Empty;
    public string Guide = string.Empty;
    public string Description = string.Empty;
    public uint BlockMinutes;

    public static OverlapJobAutomatedPunishment Alloc() => New<OverlapJobAutomatedPunishment>();

    public void Setup(ProcessTask? task, string userId, string punisher, string guide, string desc, uint dwBlockMin)
    {
        Init(task);
        Result = 0;
        UserId = userId;
        Punisher = punisher;
        Guide = guide;
        Description = desc;
        BlockMinutes = dwBlockMin;
    }

    public override bool Prepare() => true;

    public override bool Execute()
    {
        DBQuery query = new(GmDB.Account, 0, 4);
        BinaryPrimitives.WriteInt32LittleEndian(query.Buffer, -1);
        string text = $"EXEC _RegisterAutomatedPunishment '{GmUtil.Sql(UserId)}',1,'{GmUtil.Sql(Punisher)}','{GmUtil.Sql(Guide)}','{GmUtil.Sql(Description)}',{(int)BlockMinutes}";
        if (query.ExecuteFormat(text) < 0)
        {
            Log.Printf(0x1000000, $"Query failed!: [{text}]");
            return false;
        }
        int nResult = BinaryPrimitives.ReadInt32LittleEndian(query.Buffer);
        if (nResult < 0)
        {
            if (nResult != -1)
                Log.Printf(0x1000000, $"_RegisterAutomatedPunishment Query failed!: [ret: {nResult}, User: {UserId}]");
            return false;
        }
        Result = nResult;
        return true;
    }

    public override bool OnComplete() => true;

    public override bool OnFail() => true;
}

// COverlapJob_QueryCharOwnedUser: 0x7409, the account of a character (0xB409).
public sealed class OverlapJobQueryCharOwnedUser : SMReplyQueryJob
{
    public string Name = string.Empty;

    public static OverlapJobQueryCharOwnedUser Alloc() => New<OverlapJobQueryCharOwnedUser>();

    public void Setup(ProcessTask? task, string name, uint dwSessionId)
    {
        SetupReply(task, dwSessionId, 0xB409);
        Name = name;
    }

    public override bool Execute() =>
        Run(GmDB.Account, SMJobUtil.CharOwnerRowSize, $"exec _QueryCharOwnedUser '{GmUtil.Sql(Name)}'");

    public override bool OnFail()
    {
        SMJobUtil.SendFailure(0xB409, SessionId);
        return true;
    }
}

// COverlapJob_QueryUserByUserID: 0x7410, an account by name. BUG(GM-008): the answer has the
// opcode of 0x7409's answer (0xB409), kept for the SMC.
public sealed class OverlapJobQueryUserByUserID : SMReplyQueryJob
{
    public string UserId = string.Empty;

    public static OverlapJobQueryUserByUserID Alloc() => New<OverlapJobQueryUserByUserID>();

    public void Setup(ProcessTask? task, string userId, uint dwSessionId)
    {
        SetupReply(task, dwSessionId, 0xB409);
        UserId = userId;
    }

    public override bool Execute() =>
        Run(GmDB.Account, SMJobUtil.CharOwnerRowSize, $"exec _QueryUserByUserID '{GmUtil.Sql(UserId)}'");

    public override bool OnFail()
    {
        SMJobUtil.SendFailure(0xB409, SessionId);
        return true;
    }
}

// COverlapJob_PreparePatch: 0x7104, the latest version and files of a module
// (0xB104 {1, version rows, 0, file rows, 0}; {2, 3} on failure).
public sealed class OverlapJobPreparePatch : SMJob
{
    public uint SessionId;
    public byte ModuleId;
    public byte ContentId;
    public MassiveMsg? Reply;
    public bool Found;          // a row was written

    public static OverlapJobPreparePatch Alloc() => New<OverlapJobPreparePatch>();

    public void Setup(ProcessTask? task, uint dwSessionId, byte byModuleId, byte byContentId)
    {
        Init(task);
        SessionId = dwSessionId;
        ModuleId = byModuleId;
        ContentId = byContentId;
        Reply = SMJobUtil.NewReply(0xB104);
        Reply.WriteByte(1);
        Found = false;
    }

    // The session must still be open.
    public override bool Prepare() => SMJobUtil.IsSessionOpen(SessionId);

    private DBQuery PatchQuery(int nSize) => SMJobUtil.Query(GmDB.Default, nSize, q =>
    {
        if (!q.RowFetched)
        {
            Array.Clear(q.Buffer);
            return true;
        }
        Reply!.WriteByte(1);
        Reply.Write(q.Buffer.AsSpan(q.BufferOffset, nSize));
        Found = true;
        return true;
    });

    private void FreeReply()
    {
        Reply?.ReleaseMsgs();
        Reply = null;
    }

    public override bool Execute()
    {
        if (PatchQuery(SMJobUtil.ModuleRowSize).ExecuteFormat(
                $"select * from _ModuleVersion with(NOLOCK) where nModuleID = {ModuleId} and nContentID = {ContentId} and nValid = 1") < 0)
        {
            Log.Printf(0x2000000, $"an error occured during select _ModuleVersion data from DB [ContentID: {ContentId}, ModuleID: {ModuleId}]");
            FreeReply();
            return false;
        }
        if (!Found)
        {
            FreeReply();        // OnFail sends a new one
            Log.Printf(0x2000000, $"can't find any version info from table _ModuleVersion [ContentID: {ContentId}, ModuleID: {ModuleId}]");
            return false;
        }
        Reply!.WriteByte(0);
        Found = false;
        if (PatchQuery(SMJobUtil.FileRowSize).ExecuteFormat(
                $"select * from _ModuleVersionFile with(NOLOCK) where nModuleID = {ModuleId} and nContentID = {ContentId} and nValid = 1") < 0)
        {
            Log.Printf(0x2000000, $"an error occured during select _ModuleVersionFile data from DB [ContentID: {ContentId}, ModuleID: {ModuleId}]");
            FreeReply();
            return false;
        }
        Reply!.WriteByte(0);
        return true;
    }

    public override bool OnComplete()
    {
        Reply!.SendTo(SessionId, false);
        return true;
    }

    public override bool OnFail()
    {
        FreeReply();
        MassiveMsg msg = SMJobUtil.NewReply(0xB104);
        msg.WriteByte(2);
        msg.WriteByte(3);
        msg.SendTo(SessionId, false);
        return true;
    }
}

// COverlapJob_ArticleJob: the articles (_Notice) of a content: type 0 query (massive 0xB206),
// 1 add (0xB207), 2 delete (0xB208), 3 edit (0xB209).
public sealed class OverlapJobArticle : SMJob
{
    public uint SessionId;
    public byte ContentId;
    public byte Type;
    public uint ArticleId;
    public string Title = string.Empty;
    public string Text = string.Empty;
    public MassiveMsg? Reply;   // type 0 only

    public static OverlapJobArticle Alloc() => New<OverlapJobArticle>();

    public void Setup(ProcessTask? task, byte byType, string? title, uint dwSessionId, byte byContentId, uint dwArticleId,
                      string? text)
    {
        Init(task);
        SessionId = dwSessionId;
        ContentId = byContentId;
        Type = byType;
        ArticleId = dwArticleId;
        Title = title ?? string.Empty;
        Text = text ?? string.Empty;
        Reply = null;
        if (byType == 0)
        {
            Reply = SMJobUtil.NewReply(0xB206);
            Reply.WriteByte(1);
        }
    }

    public override bool Prepare() => true;

    // String_ReplaceQuotesWithSpace: every quote becomes a space.
    private static string ReplaceQuotesWithSpace(string text) => text.Replace('\'', ' ').Replace('"', ' ');

    // Article row: DWORD ID, BYTE, title (80), text (1024), TIMESTAMP_STRUCT edit date.
    private bool OnArticleRow(DBQuery q)
    {
        if (!q.RowFetched)
        {
            Array.Clear(q.Buffer);
            return true;
        }
        ReadOnlySpan<byte> row = q.Buffer.AsSpan(q.BufferOffset, SMJobUtil.ArticleRowSize);
        Reply!.WriteByte(1);
        Reply.Write(row[..4]);
        Reply.Write(row.Slice(4, 1));
        SMJobUtil.WriteFieldString(Reply, row.Slice(5, 80));
        SMJobUtil.WriteFieldString(Reply, row.Slice(85, 1024));
        Reply.Write(row.Slice(1109, 16));
        return true;
    }

    public override bool Execute()
    {
        DBQuery query = new(GmDB.Default, 0, SMJobUtil.ArticleRowSize);
        Title = ReplaceQuotesWithSpace(Title);
        Text = ReplaceQuotesWithSpace(Text);
        int nResult;
        switch (Type)
        {
            case 0:
                query.Trigger = OnArticleRow;
                nResult = query.ExecuteFormat($"select * from _Notice where ContentID = {ContentId} order by EditDate desc");
                break;
            case 1:
                nResult = query.ExecuteFormat($"exec _AddArticleData {ContentId},'{GmUtil.Sql(Title)}','{GmUtil.Sql(Text)}'");
                break;
            case 2:
                nResult = query.ExecuteFormat($"exec _DeleteArticleData {(int)ArticleId}");
                break;
            case 3:
                nResult = query.ExecuteFormat($"exec _UpdateArticleData {(int)ArticleId},'{GmUtil.Sql(Title)}','{GmUtil.Sql(Text)}'");
                break;
            default:
                return true;
        }
        return nResult >= 0;
    }

    // The answer of types 1..3; other types keep the opcode 0 of the new message.
    private void Answer(byte byResult)
    {
        ushort wOpcode = Type switch { 1 => 0xB207, 2 => 0xB208, 3 => 0xB209, _ => 0 };
        Msg msg = new(wOpcode);
        msg.WriteByte(byResult);
        SMJobUtil.Send(SessionId, msg);
    }

    public override bool OnComplete()
    {
        if (Type != 0)
        {
            Answer(1);
            return true;
        }
        Reply!.WriteByte(0);
        Reply.SendTo(SessionId, false);
        return true;
    }

    public override bool OnFail()
    {
        if (Type != 0)
        {
            Answer(2);
            return true;
        }
        Reply?.ReleaseMsgs();
        Reply = null;
        SMJobUtil.SendFailure(0xB206, SessionId);
        return true;
    }
}

// COverlapJob_ConcurrentUserLogJob: 0x7412, the concurrent user log of a shard
// (0xB412 {WORD shard, rows of 38 bytes, 0}).
public sealed class OverlapJobConcurrentUserLog : SMJob
{
    public uint SessionId;
    public MassiveMsg Reply = new(MassiveMode.Write);
    public ushort ShardId;
    public byte Type;
    public string Begin = string.Empty;
    public string End = string.Empty;

    public static OverlapJobConcurrentUserLog Alloc() => New<OverlapJobConcurrentUserLog>();

    public void Setup(ProcessTask? task, uint dwSessionId, ushort wShardId, byte byType, string begin, string end)
    {
        Init(task);
        SessionId = dwSessionId;
        ShardId = wShardId;
        Type = byType;
        Begin = begin;
        End = end;
        Reply = new MassiveMsg(MassiveMode.Write);
    }

    public override bool Prepare() => true;

    public override bool Execute()
    {
        Reply.Opcode = 0xB412;
        Reply.WriteUInt16(ShardId);
        DBQuery query = SMJobUtil.Query(GmDB.Default, SMJobUtil.ConcurrentUserRowSize,
                                        SMJobUtil.RowsToReply(Reply, SMJobUtil.ConcurrentUserRowSize));
        if (query.ExecuteFormat($"exec _GetConcurrentUserLog {ShardId}, {Type}, '{GmUtil.Sql(Begin)}', '{GmUtil.Sql(End)}' ") < 0)
            return false;
        Reply.WriteByte(0);
        return true;
    }

    public override bool OnComplete()
    {
        Reply.SendTo(SessionId, false);
        return true;
    }

    // BYTE 0 and the reply as it is.
    public override bool OnFail()
    {
        Reply.WriteByte(0);
        Reply.SendTo(SessionId, false);
        return true;
    }
}
