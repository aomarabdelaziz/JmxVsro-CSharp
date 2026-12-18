using OpenVSRO.BSNet;
using OpenVSRO.GatewayServer.Protocol;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.GatewayServer;

// The answers along a login (context: the handle of its CertifyParam).
//   certifier --0x6200--> GlobalManager --0xA200--> (captcha) --0x6112--> --0xA112-->
//   --0x6203--> AgentServer --0xA203--> 0xA102 {1, token, AgentServer address} to the client
public sealed partial class GatewayMainProcess
{
    private const byte ValidationKindPassword = 0;
    private const byte ValidationKindCaptcha = 1;

    private void RegisterLoginHandlers()
    {
        RegisterHandler(GatewayOpcodes.FindUserAck, (msg, _, context, _) => OnFindUserAnswer(msg!, context));
        RegisterHandler(GatewayOpcodes.ValidationFailAck, (msg, _, context, _) => OnValidationFailed(msg!, context));
        RegisterHandler(GatewayOpcodes.ValidationOkAck, (msg, _, context, _) => OnValidationPassed(msg!, context));
        RegisterHandler(GatewayOpcodes.AgentLoginAck, (msg, _, context, _) => OnAgentLoginAnswer(msg!, context));
    }

    /// <summary>0xA200 {DWORD, BYTE result}: 1 the account gets a captcha; else {BYTE error}, answered to the client.</summary>
    private void OnFindUserAnswer(Msg msg, uint context)
    {
        msg.ReadUInt32();
        byte result = msg.ReadByte();
        if (CertifyParam.Find(context) is not { } login)
        {
            msg.SkipRemaining();
            return;
        }
        if (result == 1)
        {
            RequestCaptcha(login);
            return;
        }
        Engine.SendMsg(login.SessionId, GatewayReplies.FindUserFailure(msg.ReadByte()));
        Disconnect(login.SessionId);
        login.Release();
    }

    /// <summary>
    /// 0xA111 {account, BYTE kind, BYTE close, DWORD failures, DWORD maximum}: kind 0 a wrong
    /// password (0xA102 {2, 1, failures, maximum}), kind 1 a wrong captcha (0xA323 {2, failures,
    /// maximum} and a new image unless the session is closed).
    /// </summary>
    private void OnValidationFailed(Msg msg, uint context)
    {
        msg.ReadString();
        byte kind = msg.ReadByte();
        bool close = msg.ReadByte() == 1;
        uint failures = msg.ReadUInt32();
        uint maximum = msg.ReadUInt32();
        if (CertifyParam.Find(context) is not { } login)
            return;
        switch (kind)
        {
            case ValidationKindPassword:
                Engine.SendMsg(login.SessionId, new Msg(GatewayOpcodes.LoginAck).WriteByte(2)
                    .WriteByte((byte)LoginRefusal.WrongPassword).WriteUInt32(failures).WriteUInt32(maximum));
                if (close)
                    Disconnect(login.SessionId);
                // The original kept the record of a login that stays open (the client logs in again
                // with a new request); it is released here either way.
                login.Release();
                break;
            case ValidationKindCaptcha:
                Engine.SendMsg(login.SessionId, new Msg(GatewayOpcodes.CaptchaAnswerAck).WriteByte(2).WriteUInt32(failures).WriteUInt32(maximum));
                if (close)
                {
                    Disconnect(login.SessionId);
                    login.Release();
                }
                else
                {
                    RequestCaptcha(login);
                }
                break;
            default:
                Log.Warning($"OnMsg_A111: unknown validation kind {kind}");
                break;
        }
    }

    /// <summary>
    /// 0xA112 {account}: the account is valid; the login goes to the AgentServer chosen for it
    /// (0x6203, relayed), or fails with 0xA102 {2, 6} when there is no route.
    /// </summary>
    private void OnValidationPassed(Msg msg, uint context)
    {
        string account = msg.ReadString();
        if (CertifyParam.Find(context) is not { } login)
            return;
        if (login.Id != account)
            Log.Warning($"OnMsg_A112: account mismatch ({login.Id}, {account})");

        Msg handOver = new Msg(GatewayOpcodes.AgentLoginReq).WriteUInt32(login.ClientIP).WriteString(login.Id)
            .WriteString(login.Password).WriteUInt32(login.JID).WriteByte(login.SecPrimary).WriteByte(login.SecContent)
            .WriteUInt16(login.W26C).WriteUInt32(login.Dw270);
        ushort agentId = login.AgentBody?.Id ?? 0;
        if (login.AgentBody is not null && RelayMsgToBody(handOver, agentId, 0, 0, login.Handle))
            return;
        Engine.SendMsg(login.SessionId, GatewayReplies.LoginRefused(LoginRefusal.Unavailable));
        Log.Printf(Log.FatalToFileFlags, $"OnFRAMEWORKMSG_PROCESS_USER_VALIDATION_SUCCESS_ACK RelayMsg Failed (AgentSvrBodyID : {agentId}, User Info ({login.JID}, {login.Id})");
        Disconnect(login.SessionId);
        login.Release();
    }

    /// <summary>
    /// 0xA203 of the AgentServer: {1, DWORD token, WORD body} gives the client 0xA102 {1, token,
    /// AgentServer address (the private one for 192.168.0.x clients), WORD port}; anything else
    /// 0xA102 {2, 6} and the session is closed.
    /// </summary>
    private void OnAgentLoginAnswer(Msg msg, uint context)
    {
        byte result = msg.ReadByte();
        if (CertifyParam.Find(context) is not { } login)
        {
            msg.SkipRemaining();
            return;
        }
        if (result == 1)
        {
            uint token = msg.ReadUInt32();
            ushort bodyId = msg.ReadUInt16();
            if (ServerArch.FindBody(bodyId) is { } agent)
            {
                string? address = GatewayReplies.UsePrivateAddress(login.ClientIP) ? agent.Machine?.PrivateIP : agent.Machine?.PublicIP;
                Engine.SendMsg(login.SessionId, new Msg(GatewayOpcodes.LoginAck, true).WriteByte(1).WriteUInt32(token)
                    .WriteString(address).WriteUInt16(agent.Port));
                login.Release();
                return;
            }
            Log.Warning($"OnMsg_A203: unknown AgentServer body {bodyId}");
        }
        FailLogin(login, LoginRefusal.Unavailable);
    }
}
