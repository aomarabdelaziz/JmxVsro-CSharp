using System.Buffers.Binary;
using OpenVSRO.BSLib.DB;
using OpenVSRO.BSNet;
using OpenVSRO.GlobalManager.Jobs;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.GlobalManager;

// The account of a logged-in SMC (sServiceManagerUser).
public sealed class SMUser
{
    public uint Id;                 // nID of the account (_CertifyUser)
    public string UserId = string.Empty;
    public string Password = string.Empty;
    public uint SessionId;
    public byte Security;           // the byte after nID in the certification row
}

// Context of a relayed SMC request (sSMDefault_RelayMsg_Param): who asked and about what.
public sealed class SMRelayParam
{
    public uint SessionId;          // the SMC session
    public uint Dw8;                // tick of the request, operation, JID or opcode
    public ushort BodyId;           // target body
}

// A DownloadServer that gets an uploaded patch (SM_PATCH_TARGET).
public sealed class SMPatchTarget
{
    public required ServerBody Body;
    public uint SessionId;
    public ushort FilesLeft;        // files it has not confirmed yet
    public bool Sent;               // 0x6305 was sent
}

// CServiceManagerProcess: the requests of the service manager console (SMC): login, the
// architecture, launching and stopping server bodies, the service mode, shard settings, the
// content users, the security descriptions, the SMC accounts, articles, punishments and patches.
// Requests for other bodies are relayed (0x6008) with an SMRelayParam as context and answered to
// the SMC when the answer (0xA008) or the relay failure comes back. Requests 0x7xxx are answered
// with 0xBxxx.
//
// It is a member of the main process, which passes it the messages of its task (Dispatch), the
// closed sessions, the relay failures and the file transfer events. Everything runs on the main
// task.
//
// The original passed a pointer to the pooled parameter as the relay's DWORD context. Here the
// parameter is kept in a table and the context is its handle (0xC0000000 and up, so it cannot be
// mistaken for the raw contexts of 0x6308 (body ID) and 0x6310 (SMC session)).
public sealed partial class ServiceManagerProcess
{
    private delegate void SMHandler(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive);

    private const uint ParamHandleBase = 0xC0000000;

    private readonly Dictionary<ushort, SMHandler> _handlers = [];
    private readonly Dictionary<uint, SMRelayParam> _relayParams = [];
    private uint _nextParam;

    public readonly SortedDictionary<uint, SMUser> Users = [];     // by session
    public bool PatchUploading;
    public int PatchStep = -1;              // -1, 0 receiving, 1 delivering
    public SMUser? PatchUser;
    public ModuleVersionRecord PatchModule = new();
    public ushort PatchFileCount;
    public ushort PatchFilesLeft;           // files the SMC still sends
    public readonly SortedDictionary<uint, SMPatchTarget> PatchTargets = [];   // by session
    public bool PreparingPatch;
    public uint PrepareSession;             // SMC of the patch preparation
    public byte PrepareModule;
    public byte Prepare181;
    public readonly SortedSet<ushort> PrepareBodies = [];          // bodies that did not answer 0x6308 yet
    public ProcessTask? Task;

    private ServerProcessBase? Process => Task?.Job as ServerProcessBase;

    public ServiceManagerProcess()
    {
        _handlers[0x7001] = OnMsg_7001;
        _handlers[0x7002] = OnMsg_7002;
        _handlers[0x7003] = OnMsg_7003;
        _handlers[0x7004] = OnMsg_7004;
        _handlers[0x7005] = OnMsg_7005;
        _handlers[0x7006] = OnMsg_7006;
        _handlers[0x7007] = OnMsg_7007;
        _handlers[0xA300] = OnMsg_A300;
        _handlers[0xA301] = OnMsg_A301;
        _handlers[0xA302] = OnMsg_A302;
        _handlers[0x7308] = OnMsg_7308;
        _handlers[0xA31D] = OnMsg_A31D;
        _handlers[0x7008] = OnMsg_7008;
        _handlers[0xA303] = OnMsg_A303;
        _handlers[0x7009] = OnMsg_7009;
        _handlers[0xA304] = OnMsg_A304;
        _handlers[0x7100] = OnMsg_7100;
        _handlers[0xA305] = OnMsg_A305;
        _handlers[0x7104] = OnMsg_7104;
        _handlers[0xA308] = OnMsg_A308;
        _handlers[0x7200] = OnMsg_7200;
        _handlers[0x7201] = OnMsg_7201;
        _handlers[0x7202] = OnMsg_7202;
        _handlers[0xA307] = OnMsg_A307;
        _handlers[0x7203] = OnMsg_7203;
        _handlers[0x7204] = OnMsg_7204;
        _handlers[0xA20D] = OnMsg_A20D;
        _handlers[0x7300] = OnMsg_7300;
        _handlers[0x7301] = OnMsg_7301;
        _handlers[0x7302] = OnMsg_7302;
        _handlers[0x7303] = OnMsg_7303;
        _handlers[0x7304] = OnMsg_7304;
        _handlers[0x7305] = OnMsg_7305;
        _handlers[0x7307] = OnMsg_7307;
        _handlers[0x7400] = OnMsg_7400;
        _handlers[0x7401] = OnMsg_7401;
        _handlers[0x7402] = OnMsg_7402;
        _handlers[0x7403] = OnMsg_7403;
        _handlers[0x7404] = OnMsg_7404;
        _handlers[0x7405] = OnMsg_7405;
        _handlers[0x7407] = OnMsg_7407;
        _handlers[0x7408] = OnMsg_7408;
        _handlers[0x7409] = OnMsg_7409;
        _handlers[0x7410] = OnMsg_7410;
        _handlers[0x7205] = OnMsg_7205;
        _handlers[0x7010] = OnMsg_7010;
        _handlers[0xA310] = OnMsg_A310;
        _handlers[0x7206] = OnMsg_7206;
        _handlers[0x7207] = OnMsg_7207;
        _handlers[0x7208] = OnMsg_7208;
        _handlers[0x7209] = OnMsg_7209;
        _handlers[0x7011] = OnMsg_7011;
        _handlers[0xA312] = OnMsg_A312;
        _handlers[0x7012] = OnMsg_7012;
        _handlers[0x7411] = OnMsg_7411;
        _handlers[0x6313] = OnMsg_6313;
        _handlers[0x7412] = OnMsg_7412;
        _handlers[0x4023] = OnMsg_4023;
        _handlers[0x8023] = OnMsg_8023;
    }

    // The main process' task; no patch upload and no patch preparation in progress.
    public void Init(ProcessTask? task)
    {
        Task = task;
        PatchUser = null;
        PatchUploading = false;
        PreparingPatch = false;
        PatchStep = -1;
        PatchFilesLeft = 0;
        PatchFileCount = 0;
    }

    // ---------------------------------------------------------------------------------------
    // Relay parameters

    private uint AddParam(SMRelayParam param)
    {
        do
        {
            _nextParam = (_nextParam + 1) & ~ParamHandleBase;
        } while (_relayParams.ContainsKey(ParamHandleBase | _nextParam));
        uint dwHandle = ParamHandleBase | _nextParam;
        _relayParams[dwHandle] = param;
        return dwHandle;
    }

    // Takes the parameter out of the table (the original's Release).
    private SMRelayParam? TakeParam(uint dwContext)
    {
        if ((dwContext & ParamHandleBase) != ParamHandleBase)
            return null;
        return _relayParams.Remove(dwContext, out SMRelayParam? param) ? param : null;
    }

    // Relays the message with a new parameter; false (and the parameter dropped) when it failed.
    private bool RelayWithParam(Msg relay, ushort wBodyId, SMRelayParam param)
    {
        uint dwHandle = AddParam(param);
        if (Process?.RelayMsgToBody(relay, wBodyId, 0, 0, dwHandle) == true)
            return true;
        _relayParams.Remove(dwHandle);
        return false;
    }

    // ---------------------------------------------------------------------------------------
    // Dispatch

    // The handler of the message's opcode, else OnUnhandledAnswer. False for an unhandled
    // request (left to the caller).
    public bool Dispatch(Msg? msg, MassiveMsg? massive, uint dwRelayId, uint dwContext)
    {
        if (massive != null)
        {
            if (!_handlers.TryGetValue(massive.Opcode, out SMHandler? handler))
                return OnUnhandledAnswer(null, massive, dwContext);
            handler(null, dwRelayId, dwContext, massive);
            return true;
        }
        if (msg != null)
        {
            if (!_handlers.TryGetValue(msg.Opcode, out SMHandler? handler))
                return OnUnhandledAnswer(msg, null, dwContext);
            handler(msg, dwRelayId, dwContext, null);
        }
        return true;
    }

    // Requests (0x2xxx, 0x3xxx) are left to the caller.
    private static bool IsRequestOpcode(ushort wOpcode) => (wOpcode & 0x2000) != 0 || (wOpcode & 0x3000) == 0x3000;

    // The answer of a request relayed for the SMC (0x7203, 0x4023): 0xB203 {1, WORD opcode,
    // the answer without its leading account name}.
    private bool OnUnhandledAnswer(Msg? msg, MassiveMsg? massive, uint dwContext)
    {
        if (msg != null)
        {
            if (IsRequestOpcode(msg.Opcode))
                return false;
            SMRelayParam? param = TakeParam(dwContext);
            if (param == null)
            {
                // The original used the context as it was; there is no SMC to answer.
                msg.SkipRemaining();
                return true;
            }
            Msg reply = new(0xB203);
            reply.WriteByte(1);
            reply.WriteUInt16(msg.Opcode);
            string text = string.Empty;
            if (msg.Opcode != 0x8004)
                text = msg.ReadString();
            reply.WriteBytes(msg.UnreadSpan);
            byte byResult = msg.UnreadSize > 0 ? msg.ReadByte() : (byte)0;
            if (byResult != 2 && text.Length > 0)
                WriteAnswerLog(text, param.SessionId, GetAnswerLogType(msg.Opcode));
            SMJobUtil.Send(param.SessionId, reply);
            msg.SkipRemaining();
            return true;
        }
        if (massive == null)
            return false;
        if (IsRequestOpcode(massive.Opcode))
            return false;
        SMRelayParam? massiveParam = TakeParam(dwContext);
        if (massiveParam == null)
        {
            massive.ReleaseMsgs();
            return true;
        }
        MassiveMsg massiveReply = SMJobUtil.NewReply(0xB203);
        massiveReply.WriteByte(1);
        massiveReply.WriteUInt16(massive.Opcode);
        string massiveText = GmUtil.ReadMassiveString(massive);
        massiveReply.AppendFrom(massive, true);
        byte byMassiveResult = massive.UnreadSize > 0 ? massive.ReadByte() : (byte)0;
        if (byMassiveResult != 2)
            WriteAnswerLog(massiveText, massiveParam.SessionId, GetAnswerLogType(massive.Opcode));
        massiveReply.SendTo(massiveParam.SessionId, false);
        return true;
    }

    // A relay for the SMC failed: the failure answer of the request.
    public void OnRelayFailed(ushort wOpcode, uint dwContext)
    {
        Msg reply;
        SMRelayParam? param;
        switch (wOpcode)
        {
            case 0x6308:
            case 0x6312:
                // The patch preparation and the shard service relays have no parameter.
                return;
            case 0x6310:
            {
                // The context of the shard setting relay is the SMC session itself.
                reply = new Msg(0xB010);
                reply.WriteByte(2);
                SMJobUtil.Send(dwContext, reply);
                return;
            }
        }

        param = TakeParam(dwContext);
        if (param == null)
            return;
        switch (wOpcode)
        {
            case 0x620D:
                reply = new Msg(0xB201);
                reply.WriteByte(2);
                reply.WriteByte(2);
                break;
            case 0x6300:
                reply = new Msg(0xB005);
                reply.WriteByte(2);
                reply.WriteUInt16(param.BodyId);
                break;
            case 0x6301:
            case 0x6302:
            case 0x631D:
                reply = new Msg(wOpcode == 0x6301 ? (ushort)0xB006 : wOpcode == 0x6302 ? (ushort)0xB007 : (ushort)0xB308);
                reply.WriteByte(2);
                reply.WriteByte(3);
                reply.WriteUInt16(param.BodyId);
                break;
            case 0x6303:
                reply = new Msg(0xB008);
                reply.WriteByte(2);
                reply.WriteByte(1);
                reply.WriteByte((byte)param.Dw8);
                reply.WriteUInt16(param.BodyId);
                break;
            case 0x6304:
                reply = new Msg(0xB009);
                reply.WriteByte(2);
                reply.WriteByte(2);
                reply.WriteUInt16(param.BodyId);
                break;
            case 0x6307:
                reply = new Msg(0xB202);
                reply.WriteUInt16(param.BodyId);
                reply.WriteByte(2);
                break;
            default:
                // The original kept the parameter of a request opcode (no answer).
                if ((wOpcode & 0x2000) != 0)
                    return;
                reply = new Msg(0xB203);
                reply.WriteByte(2);
                reply.WriteUInt16(param.BodyId);
                reply.WriteUInt16((ushort)param.Dw8);
                break;
        }
        SMJobUtil.Send(param.SessionId, reply);
    }

    public void OnSessionClosed(uint dwSessionId)
    {
        if (!Users.TryGetValue(dwSessionId, out SMUser? user))
            return;
        ServerArch.NotifySessions.Remove(dwSessionId);
        Log.Printf(0, $"sm user logout : {user.UserId}");
        if (user == PatchUser && PatchUploading)
            CancelPatchUpload();
        if (dwSessionId == PrepareSession && PreparingPatch)
        {
            PreparingPatch = false;
            PrepareBodies.Clear();
        }
        WriteLog(dwSessionId, 9, $"Logout : {user.UserId}");
        Users.Remove(dwSessionId);
    }

    public SMUser? FindUser(uint dwSessionId) => Users.GetValueOrDefault(dwSessionId);

    public void BroadcastToUsers(Msg msg)
    {
        foreach (SMUser user in Users.Values)
            SMJobUtil.Send(user.SessionId, msg);
    }

    public bool PostJob(OverlapJobLocal job) => Process?.SendOverlapJob(job, null) ?? false;

    public void RefreshSecurityData(uint dwSessionId)
    {
        OverlapJobRefreshSecurityData job = OverlapJobRefreshSecurityData.Alloc();
        job.Setup(Task, dwSessionId);
        PostJob(job);
    }

    // A punishment of the user validation (_RegisterAutomatedPunishment).
    public bool RegisterAutomatedPunishment(string userId, string punisher, string guide, string desc, uint dwBlockMin)
    {
        OverlapJobAutomatedPunishment job = OverlapJobAutomatedPunishment.Alloc();
        job.Setup(Task, userId, punisher, guide, desc, dwBlockMin);
        if (PostJob(job))
            return true;
        Log.Printf(0x1000000, $"RegisterAutomatedServerPunishment Failed for User[{userId}]");
        return false;
    }

    public void CancelPatchUpload()
    {
        FileTransMgr.ClearPendingFiles();
        PatchUser = null;
        PatchUploading = false;
        PatchStep = -1;
        PatchFilesLeft = 0;
        PatchFileCount = 0;
        ModuleVersion.FreeAllData();
        PatchTargets.Clear();
        Log.Printf(0x1000000, "patch upload is canceled");
    }

    // ---------------------------------------------------------------------------------------
    // The SMC log: every line becomes an SMLog job (_SMCLog: account, type, text).

    public void WriteUserLog(string text, string userId)
    {
        OverlapJobSMLog job = OverlapJobSMLog.Alloc();
        job.Setup(Task, userId, 1, text);
        PostJob(job);
    }

    public void WriteAnswerLog(string text, uint dwSessionId, byte byType)
    {
        SMUser? user = FindUser(dwSessionId);
        if (user == null)
            return;
        OverlapJobSMLog job = OverlapJobSMLog.Alloc();
        job.Setup(Task, user.UserId, byType, text);
        PostJob(job);
    }

    // The original formatted into MAX_PATH characters.
    private static string Cut(string text) => text.Length > 259 ? text[..259] : text;

    public void WriteLog(uint dwSessionId, byte byType, string text) => WriteAnswerLog(Cut(text), dwSessionId, byType);

    public void WriteQueryLog(uint dwSessionId, string text) => WriteAnswerLog(Cut(text), dwSessionId, 0xFF);

    // SMLog_GetAnswerType
    public static byte GetAnswerLogType(ushort wOpcode) => wOpcode switch
    {
        0x8004 => 0x14,
        0x8001 or 0x800E => 0x17,
        0x8002 or 0x8005 or 0x8008 or 0x800C or 0x8010 => 0x15,
        0x8007 => 0x16,
        0x8009 or 0x800A => 0x10,
        _ => 0xFF,
    };

    // ---------------------------------------------------------------------------------------
    // Helpers

    // The query of the service manager handlers: the division DB, connection 1.
    private static DBQuery NewQuery(int nRowSize = 0x104) => new(GmDB.Default, 1, nRowSize);

    private static Msg NewMsg(ushort wOpcode) => new(wOpcode);

    private static void Send(uint dwSessionId, Msg msg) => SMJobUtil.Send(dwSessionId, msg);
}
