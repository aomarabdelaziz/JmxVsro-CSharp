using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.GatewayServer.Protocol;

/// <summary>Opcodes the GatewayServer handles or sends.</summary>
public static class GatewayOpcodes
{
    // Client
    public const ushort VersionReq = 0x6100;        // BYTE content, module name, DWORD version
    public const ushort VersionAck = 0xA100;        // massive
    public const ushort ShardListReq = 0x6101;
    public const ushort ShardListAck = 0xA101;
    public const ushort LoginReq = 0x6102;          // BYTE content, account, password, WORD shard
    public const ushort LoginAck = 0xA102;
    public const ushort NoticeReq = 0x6104;         // [BYTE article type]
    public const ushort NoticeAck = 0xA104;         // massive
    public const ushort FarmManagerReq = 0x6106;
    public const ushort FarmManagerAck = 0xA106;
    public const ushort CaptchaAnswerReq = 0x6323;  // the typed code
    public const ushort CaptchaAnswerAck = 0xA323;

    // GlobalManager
    public const ushort ShardUserCounts = 0x6105;   // BYTE n, n × (WORD shard, WORD users)
    public const ushort FindUserAck = 0xA200;       // answer of 0x6200
    public const ushort ValidationFailReq = 0x6111;
    public const ushort ValidationFailAck = 0xA111;
    public const ushort ValidationOkReq = 0x6112;
    public const ushort ValidationOkAck = 0xA112;

    // AgentServer
    public const ushort AgentLoginReq = 0x6203;     // relayed
    public const ushort AgentLoginAck = 0xA203;

    // Service management (relayed)
    public const ushort ModuleVersionAck = 0xA306;  // massive, from the DivisionManager
    public const ushort ReloadNoticesReq = 0x6307;
    public const ushort ReloadNoticesAck = 0xA307;
    public const ushort PatchDoneReq = 0x6308;
    public const ushort PatchDoneAck = 0xA309;
    public const ushort ShardServiceReq = 0x6312;   // WORD shard (0: all)
    public const ushort ShardServiceAck = 0xA312;
}

/// <summary>The second byte of a refused version check (0xA100 {2, code}).</summary>
public enum VersionRefusal : byte
{
    UnknownClient = 1,
    PatchNeeded = 2,
    NoPatchServer = 3,
    NotInService = 4,
    TooOld = 5,
}

/// <summary>The second byte of a refused login (0xA102 {2, code, ...}).</summary>
public enum LoginRefusal : byte
{
    WrongPassword = 1,          // + DWORD failures, DWORD maximum
    Blocked = 2,                // + BYTE reason ...
    AlreadyLoggedIn = 3,
    Unavailable = 6,
    BadRequest = 7,
    ServerFull = 8,
    AddressLimit = 9,
}

/// <summary>Answers of the GatewayServer's login (no state).</summary>
public static class GatewayReplies
{
    /// <summary>0xA102 {2, code}.</summary>
    public static Msg LoginRefused(LoginRefusal code, bool encrypted = true) =>
        new Msg(GatewayOpcodes.LoginAck, encrypted).WriteByte(2).WriteByte((byte)code);

    /// <summary>0xA102 {2, ...} for an error of the GlobalManager's user check (0xA200 {.., 2, error}).</summary>
    public static Msg FindUserFailure(byte error)
    {
        Msg reply = new Msg(GatewayOpcodes.LoginAck, true).WriteByte(2);
        switch (error)
        {
            case 1: reply.WriteByte((byte)LoginRefusal.AlreadyLoggedIn); break;
            case 2: reply.WriteByte((byte)LoginRefusal.ServerFull); break;
            case 3: reply.WriteByte((byte)LoginRefusal.Blocked).WriteByte(2); break;
            case 4: reply.WriteByte((byte)LoginRefusal.Blocked).WriteByte(4); break;
            case 5: reply.WriteByte((byte)LoginRefusal.Unavailable); break;
            case 6: reply.WriteByte((byte)LoginRefusal.AddressLimit); break;
            default:
                Log.Warning($"FIND_CONTENT_USER_ACK: Unknown ErrorCode : {error}");
                reply.WriteByte((byte)LoginRefusal.Unavailable);
                break;
        }
        return reply;
    }

    /// <summary>Clients in 192.168.0.x get the AgentServer's private address.</summary>
    public static bool UsePrivateAddress(uint clientIP) => (clientIP & 0xFFFFFF) == 0xA8C0;

    /// <summary>The typed captcha code: up to the first NUL, at most 255 characters (MultiByteToWideChar).</summary>
    public static string DecodeCaptchaAnswer(byte[] bytes, System.Text.Encoding? codePage)
    {
        string answer = (codePage ?? Ansi.Encoding).GetString(bytes);
        int end = answer.IndexOf('\0');
        if (end >= 0)
            answer = answer[..end];
        return answer.Length > 255 ? answer[..255] : answer;
    }
}
