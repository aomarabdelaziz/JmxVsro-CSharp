using System.Buffers.Binary;
using OpenVSRO.BSLib.DB;
using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.GlobalManager.Jobs.Smc;

/// <summary>
/// The valid module versions and patch files (0xA306) to a GatewayServer, DownloadServer or
/// FarmManager: at its request (0x6306) and after a patch was recorded.
/// </summary>
public sealed class SendModuleVersionsJob : GlobalJob
{
    private uint _sessionId;
    private MassiveMsg _reply = SmcReply.NewMassive(0xA306);

    public static SendModuleVersionsJob Create(ProcessTask? owner, uint sessionId)
    {
        SendModuleVersionsJob job = Create<SendModuleVersionsJob>(owner);
        job._sessionId = sessionId;
        return job;
    }

    // The session must be open (else OnFail drops the reply).
    public override bool Prepare() => SmcReply.IsSessionOpen(_sessionId);

    public override bool Execute()
    {
        _reply.WriteByte(1);
        if (SmcReply.Query(GmDB.Default, SmcReply.ModuleRowSize, SmcReply.RowsTo(_reply, SmcReply.ModuleRowSize))
                .ExecuteFormat("select * from _ModuleVersion with (NOLOCK) where nValid = 1") < 0)
        {
            return false;
        }
        _reply.WriteByte(0);
        if (SmcReply.Query(GmDB.Default, SmcReply.FileRowSize, SmcReply.RowsTo(_reply, SmcReply.FileRowSize))
                .ExecuteFormat("select * from _ModuleVersionFile with (NOLOCK) where nValid = 1") < 0)
        {
            return false;
        }
        _reply.WriteByte(0);
        return true;
    }

    public override bool OnComplete()
    {
        if (!SmcReply.IsSessionOpen(_sessionId))
        {
            _reply.ReleaseMsgs();
            return false;
        }
        _reply.SendTo(_sessionId, false);
        return true;
    }

    public override bool OnFail()
    {
        _reply.ReleaseMsgs();
        return true;
    }
}

/// <summary>0x7003: the valid module versions (0xB003).</summary>
public sealed class SmcModuleVersionsJob : SmcQueryJob
{
    public static SmcModuleVersionsJob Create(ProcessTask? owner, uint sessionId) =>
        Create<SmcModuleVersionsJob>(owner, sessionId, 0xB003);

    protected override ushort FailureOpcode => 0xB003;

    public override bool Execute() =>
        Run(GmDB.Default, SmcReply.ModuleRowSize, "select * from _ModuleVersion with (NOLOCK) where nValid = 1");
}

/// <summary>0x7004 {module, content}: the valid files of a module (0xB004).</summary>
public sealed class SmcModuleFilesJob : SmcQueryJob
{
    private byte _moduleId;
    private byte _contentId;

    public static SmcModuleFilesJob Create(ProcessTask? owner, uint sessionId, byte moduleId, byte contentId)
    {
        SmcModuleFilesJob job = Create<SmcModuleFilesJob>(owner, sessionId, 0xB004);
        job._moduleId = moduleId;
        job._contentId = contentId;
        return job;
    }

    protected override ushort FailureOpcode => 0xB004;

    public override bool Execute() =>
        Run(GmDB.Default, SmcReply.FileRowSize,
            $"select * from _ModuleVersionFile with (NOLOCK) where nModuleID = {_moduleId} and nContentID = {_contentId} and nValid = 1");
}

/// <summary>
/// 0x7104, after every front server confirmed: the latest version and files of a module
/// (0xB104 {1, version rows, 0, file rows, 0}; {2, 3} when there is none or a query fails).
/// </summary>
public sealed class PreparePatchJob : GlobalJob
{
    private uint _sessionId;
    private byte _moduleId;
    private byte _contentId;
    private MassiveMsg? _reply;
    private bool _found;

    public static PreparePatchJob Create(ProcessTask? owner, uint sessionId, byte moduleId, byte contentId)
    {
        PreparePatchJob job = Create<PreparePatchJob>(owner);
        job._sessionId = sessionId;
        job._moduleId = moduleId;
        job._contentId = contentId;
        job._reply = SmcReply.NewMassive(0xB104).WriteByte(1);
        return job;
    }

    public override bool Prepare() => SmcReply.IsSessionOpen(_sessionId);

    public override bool Execute()
    {
        string where = $"nModuleID = {_moduleId} and nContentID = {_contentId} and nValid = 1";
        if (RowsQuery(SmcReply.ModuleRowSize).ExecuteFormat($"select * from _ModuleVersion with(NOLOCK) where {where}") < 0)
            return Fail($"an error occured during select _ModuleVersion data from DB [ContentID: {_contentId}, ModuleID: {_moduleId}]");
        if (!_found)
            return Fail($"can't find any version info from table _ModuleVersion [ContentID: {_contentId}, ModuleID: {_moduleId}]");
        _reply!.WriteByte(0);
        if (RowsQuery(SmcReply.FileRowSize).ExecuteFormat($"select * from _ModuleVersionFile with(NOLOCK) where {where}") < 0)
            return Fail($"an error occured during select _ModuleVersionFile data from DB [ContentID: {_contentId}, ModuleID: {_moduleId}]");
        _reply!.WriteByte(0);
        return true;
    }

    public override bool OnComplete()
    {
        _reply!.SendTo(_sessionId, false);
        return true;
    }

    public override bool OnFail()
    {
        DropReply();
        SmcReply.NewMassive(0xB104).WriteByte(2).WriteByte(3).SendTo(_sessionId, false);
        return true;
    }

    private DBQuery RowsQuery(int rowSize) => SmcReply.Query(GmDB.Default, rowSize, q =>
    {
        if (!q.RowFetched)
        {
            Array.Clear(q.Buffer);
            return true;
        }
        _reply!.WriteByte(1).Write(q.Buffer.AsSpan(q.BufferOffset, rowSize));
        _found = true;
        return true;
    });

    private bool Fail(string text)
    {
        Log.Fatal(text);
        DropReply();
        return false;
    }

    private void DropReply()
    {
        _reply?.ReleaseMsgs();
        _reply = null;
    }
}

/// <summary>
/// An uploaded patch into _ModuleVersionFile and _ModuleVersion (the old rows invalidated);
/// progress 0x3101 {2, 2, percent} and the result 0x3102 to the SMC; on success every
/// GatewayServer and DownloadServer gets the module data again.
/// </summary>
public sealed class RecordPatchJob : GlobalJob
{
    private ModuleVersionRecord _module = new();
    private List<ModuleVersionFile> _files = [];
    private uint _sessionId;       // 0: no SMC to tell any more

    public static RecordPatchJob Create(ProcessTask? owner, ModuleVersionRecord module, List<ModuleVersionFile>? files, uint sessionId)
    {
        RecordPatchJob job = Create<RecordPatchJob>(owner);
        job._module = module;
        job._files = files ?? [];
        job._sessionId = sessionId;
        return job;
    }

    /// <summary>False when a query fails or the SMC's session closed (the session is then forgotten).</summary>
    public override bool Execute()
    {
        DBQuery query = new(GmDB.Default, 0, 0x104);
        byte percent = 0;
        int done = 0;
        foreach (ModuleVersionFile file in _files)
        {
            if (!SessionStillOpen())
                return false;
            if (!SaveFile(query, file))
                return false;
            done += 100;
            int now = done / _files.Count;
            if (Math.Abs(now - percent) > 1)
            {
                percent = (byte)now;
                SmcReply.Send(_sessionId, new Msg(0x3101).WriteByte(2).WriteByte(2).WriteByte(percent));
            }
        }
        if (!SessionStillOpen())
            return false;

        byte[] m = _module.Raw;
        if (query.ExecuteFormat($"update _ModuleVersion set nValid = 0 where nModuleID = {_module.ModuleId} and nContentID = {m[5]}") < 0)
            return false;
        return query.ExecuteFormat(
            $"insert _ModuleVersion values( {m[4]}, {m[5]}, {_module.ModuleId}, {(int)_module.Version}, " +
            $"'{GmUtil.Sql(_module.VersionText)}', '{GmUtil.Sql(_module.Desc)}', 1)") >= 0;
    }

    // The old row of the file is invalidated, the new one inserted (the client root is stored as ".").
    private static bool SaveFile(DBQuery query, ModuleVersionFile file)
    {
        byte[] r = file.Raw;
        string path = file.FilePath.Length != 0 ? file.FilePath : ".";
        string name = GmUtil.Sql(file.Name);
        if (query.ExecuteFormat(
                $"update _ModuleVersionFile set nValid = 0 where nModuleID = {file.ModuleId} and nContentID = {file.B9} " +
                $"and szFilename = '{name}' and szPath = '{GmUtil.Sql(path)}' and nValid = 1") < 0)
        {
            return false;
        }
        ushort W(int offset) => BinaryPrimitives.ReadUInt16LittleEndian(r.AsSpan(offset));
        int D(int offset) => BinaryPrimitives.ReadInt32LittleEndian(r.AsSpan(offset));
        string fileTime = $"{(short)W(0x215):D4}-{W(0x217):D2}-{W(0x219):D2} {W(0x21B):D2}:{W(0x21D):D2}:{W(0x21F):D2}.000";
        return query.ExecuteFormat(
            $"insert _ModuleVersionFile values( {(int)file.Version}, {r[8]}, {file.B9}, {file.ModuleId}, '{name}', '{GmUtil.Sql(path)}', " +
            $"{D(0x20B)}, {r[0x20F]}, {D(0x210)}, {r[0x214]}, '{fileTime}', 1)") >= 0;
    }

    private bool SessionStillOpen()
    {
        if (SmcReply.IsSessionOpen(_sessionId))
            return true;
        _sessionId = 0;
        return false;
    }

    public override bool OnComplete()
    {
        ModuleVersion.FreeAllData();
        CertModule? gateway = ServerArch.FindModuleByName("GatewayServer");
        CertModule? download = ServerArch.FindModuleByName("DownloadServer");
        foreach (ServerBody body in ServerArch.Bodies ?? [])
        {
            if (body.Module != gateway && body.Module != download)
                continue;
            if (ServerArch.FindRoute(body.Id) is { SessionId: not 0 } cord)
                Process?.SendOverlapJob(SendModuleVersionsJob.Create(Owner, cord.SessionId), null);
            else
                Log.Warning($"cannot send latest module data to {body.Id}:{body.Module?.Name}");
        }
        if (_sessionId != 0)
            SmcReply.Send(_sessionId, new Msg(0x3102).WriteByte(1));
        return true;
    }

    public override bool OnFail()
    {
        ModuleVersion.FreeAllData();
        if (_sessionId != 0)
            SmcReply.Send(_sessionId, new Msg(0x3102).WriteByte(2).WriteByte(4));
        return true;
    }
}

/// <summary>Reloads the security descriptions and privileged addresses, then sends them (0x3306) to the SMC.</summary>
public sealed class RefreshSecurityDataJob : GlobalJob
{
    private uint _sessionId;

    public static RefreshSecurityDataJob Create(ProcessTask? owner, uint sessionId)
    {
        RefreshSecurityDataJob job = Create<RefreshSecurityDataJob>(owner);
        job._sessionId = sessionId;
        return job;
    }

    public override bool Execute() => SecurityRecords.LoadAndApply(GmDB.Default, 0, replace: true);

    public override bool OnComplete()
    {
        MassiveMsg msg = SmcReply.NewMassive(0x3306).WriteByte(1);
        CertData.SerializeRecordLists(msg);
        msg.SendTo(_sessionId, false);
        return true;
    }

    public override bool OnFail()
    {
        SmcReply.SendFailure(0x3306, _sessionId);
        return true;
    }
}
