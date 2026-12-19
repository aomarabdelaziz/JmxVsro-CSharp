using OpenVSRO.ServerCommon.Shard;
using OpenVSRO.ShardManager.Protocol;

namespace OpenVSRO.ShardManager.Maintenance;

/// <summary>
/// The guild and alliance crest uploads (CCrestUploader, CrestUploader.cpp; task 0x0100000D,
/// g_pCrestUploader): its own process that stores a new crest (256 bytes) as
/// .\Crest\&lt;name&gt;.crb and uploads it to the CREST_FTP server, then answers the main process.
/// Request and answer are both 0x380E:
/// <list type="bullet">
/// <item>request {WORD type (5 guild, 6 alliance), request ID, session, ID, revision, crest};</item>
/// <item>answer {WORD type, request ID, session, ID, revision, BYTE result (1 stored, 2 not)}, which
/// the main process passes to the guild manager (OnCrestRevUpdate / SendCrestError).</item>
/// </list>
/// The file name is "%c%u_%u_%u.crb": 'A' (alliance) or 'G', the shard ID, the ID and the revision.
/// </summary>
public sealed class CrestUploader(ShardServices services) : ServerProcessBase
{
    /// <summary>The local folder of the crest files.</summary>
    public const string LocalFolder = ".\\Crest";

    /// <summary>The services of the shard.</summary>
    public ShardServices Services => services;

    protected override string RuntimeClassName => "CCrestUploader";

    /// <summary>
    /// The FTP address of the uploads (the main process's CREST_FTP_URL). Not in the original: a
    /// test may set the address it reads.
    /// </summary>
    internal Func<string>? FtpAddress { get; set; }

    /// <summary>
    /// The answer of an upload goes here instead of the main process (not in the original: a test
    /// observes the answers). Null: the main process's queue.
    /// </summary>
    internal Action<Msg>? AnswerSink { get; set; }

    /// <summary>CCrestUploader::vf06 (0x40ac50): the framework's handlers and 0x380E.</summary>
    protected override void InitMsgHandlers()
    {
        base.InitMsgHandlers();
        HandlePacket(GuildOpcodes.CrestUpload, OnMsg_380E);
    }

    /// <summary>
    /// CCrestUploader::vf03 (0x40aca0): the messages of the queue until the task stops, then
    /// "CrestUploader Thread Closed!". Deviation: the queue is waited on instead of polled every
    /// millisecond.
    /// </summary>
    public override void Run(ProcessTask task, int nIndex)
    {
        base.Run(task, nIndex);
        Log.Printf(LogFlags.Fatal, "CrestUploader Thread Closed!");
    }

    /// <summary>0x40ac70: "CrestUploader::Unhandled Msg: 0x%x" with the opcode.</summary>
    protected override void OnUnhandledMsg(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        ushort wOpcode = msg?.Opcode ?? massive?.Opcode ?? 0;
        Log.Printf(LogFlags.Warning, $"CrestUploader::Unhandled Msg: 0x{wOpcode:x}");
        msg?.SkipRemaining();
        massive?.ReleaseMsgs();
    }

    /// <summary>CMainProcess_IsCrestFtpEnabled (0x40ac30): a CREST_FTP_URL is configured.</summary>
    public static bool IsCrestFtpEnabled(ShardInfo info) => info.CrestFtpUrl.Length != 0;

    /// <summary>The CREST_FTP_URL of the main process (empty without one).</summary>
    private string GetCrestFtpAddress() =>
        FtpAddress?.Invoke() ?? (services.HasMain ? services.Main.ShardInfo.CrestFtpUrl : string.Empty);

    /// <summary>The name of the crest file: "G" or "A" (type 6), the shard ID, the ID and the revision.</summary>
    public static string BuildFileName(ushort wType, ushort wShardID, uint dwID, uint dwCrestRev) =>
        $"{(wType != CrestTypes.Alliance ? 'G' : 'A')}{wShardID}_{dwID}_{dwCrestRev}.crb";

    /// <summary>
    /// CCrestUploader_PostUploadRequest (0x412050, the guild manager on the main thread): the
    /// request (<see cref="GuildMessages.CrestUploadRequest"/>; kind 1 a guild, else an alliance)
    /// into the uploader's queue. False when the uploader has no task.
    /// </summary>
    public bool PostUploadRequest(uint dwRequestID, uint dwSessionID, byte byKind, uint dwID, uint dwCrestRev, ReadOnlySpan<byte> crest)
    {
        Msg msg = GuildMessages.CrestUploadRequest(dwRequestID, dwSessionID, byKind, dwID, dwCrestRev, crest);
        return Owner?.Queue.Push(msg) ?? false;
    }

    /// <summary>
    /// CCrestUploader::OnMsg_380E (0x40b050): the crest is saved as a local copy (failure: result
    /// 2), then uploaded (a failed upload is logged; the revision is still updated, result 1). The
    /// answer goes into the main process's queue.
    /// </summary>
    private void OnMsg_380E(Msg msg)
    {
        ushort wType = msg.ReadUInt16();
        uint dw1 = msg.ReadUInt32();
        uint dw2 = msg.ReadUInt32();
        uint dw3 = msg.ReadUInt32();
        uint dw4 = msg.ReadUInt32();
        byte[] crest = GuildMessages.ReadCrest(msg);
        if (ServerArch.SelfBody == null)
            Diagnostics.AssertFail("CCrestUploader::OnMsg_380E: no self body");
        string fileName = BuildFileName(wType, ServerArch.SelfBody?.ShardId ?? 0, dw3, dw4);
        byte byResult;
        if (!SaveLocalCopy(fileName, crest))
        {
            Log.Printf(LogFlags.Warning, "failed to save local copy of crest!");
            byResult = 2;
        }
        else
        {
            if (!UploadFtp(fileName, crest))
                Log.Printf(LogFlags.Warning, $"Failed To Upload Crest File [{fileName}] But Revision Updated!");
            byResult = 1;
        }
        Msg answer = GuildMessages.CrestUploadAnswer(wType, dw1, dw2, dw3, dw4, byResult);
        if (AnswerSink != null)
            AnswerSink(answer);
        else if (services.HasMain)
            services.Main.Owner?.Queue.Push(answer);
    }

    /// <summary>
    /// CCrestUploader_UploadFtp (0x40ada0): replaces the file in the crest folder of the CREST_FTP
    /// server; false without an address or when a step fails (logged).
    /// </summary>
    private bool UploadFtp(string fileName, byte[] crest)
    {
        string address = GetCrestFtpAddress();
        if (address.Length == 0)
            return false;
        using SimpleFtp ftp = new();
        if (!ftp.Connect(address))
        {
            Log.Printf(LogFlags.Warning, "SimpleFTP: Cannot create ftp session");
            return false;
        }
        Log.Printf(LogFlags.Warning, $"Crest FTP : {address}");
        if (!ftp.ChangeToCrestDir())
        {
            Log.Printf(LogFlags.Warning, "SimpleFTP: Cannot change ftp folder for crest");
            return false;
        }
        ftp.DeleteRemoteFile(fileName);
        if (!ftp.UploadBuffer(fileName, crest))
        {
            Log.Printf(LogFlags.Warning, "SimpleFTP: Cannot upload crest data file");
            return false;
        }
        return true;
    }

    /// <summary>CCrestUploader_SaveLocalCopy (0x40af20): .\Crest\&lt;name&gt; with the 256 crest bytes; failures are logged.</summary>
    internal static bool SaveLocalCopy(string fileName, byte[] crest, string folder = LocalFolder)
    {
        try
        {
            Directory.CreateDirectory(folder);
        }
        catch (Exception)
        {
            Log.Printf(LogFlags.Warning, "Failed to create local crest folder!!");
            return false;
        }
        FileStream file;
        try
        {
            file = new FileStream(Path.Combine(folder, fileName), FileMode.Create, FileAccess.ReadWrite);
        }
        catch (Exception)
        {
            Log.Printf(LogFlags.Warning, "Failed to open new crest file!!");
            return false;
        }
        using (file)
        {
            try
            {
                file.Write(crest, 0, GuildMessages.CrestSize);
            }
            catch (Exception)
            {
                Log.Printf(LogFlags.Warning, "Failed to write new crest file!!");
                return false;
            }
        }
        return true;
    }
}
