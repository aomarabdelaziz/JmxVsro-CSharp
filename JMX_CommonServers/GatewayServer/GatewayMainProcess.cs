using System.Buffers.Binary;
using JmxVsro.BSNet;
using JmxVsro.GatewayServer.Protocol;
using JmxVsro.ServerFramework;

namespace JmxVsro.GatewayServer;

/// <summary>
/// The GatewayServer's main process (task <see cref="ServerApp.TaskMain"/>): the client login and
/// the UDP ping service.
/// </summary>
/// <remarks>
/// The handlers are split into partial files: <c>.Client</c> (version check, shard list, notices,
/// the login request), <c>.Login</c> (the answers along the login), <c>.Captcha</c> and
/// <c>.Servers</c> (requests of the other servers).
/// <para>
/// The relays and captcha requests of a login carry the handle of its <see cref="CertifyParam"/>
/// (the original: its address). An answer whose login has ended already is dropped.
/// </para>
/// </remarks>
public sealed partial class GatewayMainProcess : ServerProcessMain
{
    private readonly UdpPingServer _udpPing = new();

    /// <summary>The running main process (the certifier jobs relay through it).</summary>
    public static GatewayMainProcess? Instance { get; private set; }

    /// <summary>The clients' UDP pings (port 15851). Read by the module window.</summary>
    public UdpPingServer UdpPing => _udpPing;

    // Name in the framework's log lines, as in the original.
    protected override string RuntimeClassName => "CGatewayMainProcess";

    /// <summary>The base initialisation, then the UDP ping service (a failure is only logged).</summary>
    public override bool Initialize(ProcessTask owner, object? param)
    {
        if (!base.Initialize(owner, param))
            return false;
        Instance = this;
        _udpPing.Open(string.Empty, UdpPingServer.Port);
        if (_udpPing.Resume())
            Log.Notify("UDP Ping Service was Started!");
        else
            Log.Fatal("Failed To Start UDP Ping Service!");
        return true;
    }

    public override void SignalStop()
    {
        _udpPing.Stop();
        base.SignalStop();
    }

    /// <summary>What a game client sends (the C++ OpenVSRO's IsClientRequestAllowed).</summary>
    protected override bool IsClientRequestAllowed(ushort opcode) => opcode is GatewayOpcodes.VersionReq
        or GatewayOpcodes.ShardListReq or GatewayOpcodes.LoginReq or GatewayOpcodes.NoticeReq
        or GatewayOpcodes.FarmManagerReq or GatewayOpcodes.CaptchaAnswerReq;

    protected override void InitMsgHandlers()
    {
        base.InitMsgHandlers();
        RegisterClientHandlers();
        RegisterLoginHandlers();
        RegisterCaptchaHandlers();
        RegisterServerHandlers();
    }

    // ---------------------------------------------------------------------------------------
    // Relay failures and sessions

    /// <summary>A relay of a login failed: 0xA102 {2, 6} to the client and the login ends.</summary>
    protected override void OnRelayFailed(ushort opcode, uint context)
    {
        switch (opcode)
        {
            case GatewayOpcodes.AgentLoginReq:
            case GatewayOpcodes.FindUserAck:
            // Not in the original: the relay of the login grant (0x6200) fails with its own
            // opcode, which the original only logged (the client waited, the record leaked).
            case UserCertifierJob.MsgLoginGrantReq:
                break;
            case GatewayOpcodes.ValidationFailReq:
                Log.Warning("Unhandled Process User Validation Failure Req!");
                break;
            case GatewayOpcodes.ValidationOkReq:
                Log.Warning("Unhandled Process User Validation Success Req!");
                break;
            default:
                Log.Warning($"unhandled relay msg error : wRealMsgID : 0x{opcode:X} : dwParam : 0x{context:X}");
                return;
        }
        if (CertifyParam.Find(context) is { } login)
            FailLogin(login, LoginRefusal.Unavailable);
    }

    protected override void OnSessionCreated(uint sessionId, uint role)
    {
        base.OnSessionCreated(sessionId, role);
        Interlocked.Increment(ref GatewayData.SessionCreated);
    }

    /// <summary>Counted; the session's waiting captcha is dropped and (not in the original) its login ended.</summary>
    protected override void OnSessionLost(uint sessionId, uint reason)
    {
        base.OnSessionLost(sessionId, reason);
        Interlocked.Increment(ref GatewayData.SessionLost);
        CertifyParam? waiting = IBUVTemporalCertParamMgr.Instance.FindBySession(sessionId);
        IBUVTemporalCertParamMgr.Instance.Remove(sessionId);
        waiting?.Release();
    }

    /// <summary>A shard's body changed its state: the shards' ready flags.</summary>
    protected override void OnServerBodyStateChanged(ServerBody body, int oldState)
    {
        if (body.Shard is not null)
            ShardConditionManager.RecomputeReadyFlags();
    }

    // ---------------------------------------------------------------------------------------
    // Helpers

    private static void Disconnect(uint sessionId) => Engine.DisconnectSession(sessionId, CloseReason.IntentionalKill);

    /// <summary>0xA102 {2, code} to the client, the session closed and the login ended.</summary>
    private static void FailLogin(CertifyParam login, LoginRefusal code, bool encrypted = true)
    {
        Engine.SendMsg(login.SessionId, GatewayReplies.LoginRefused(code, encrypted));
        Disconnect(login.SessionId);
        login.Release();
    }
}
