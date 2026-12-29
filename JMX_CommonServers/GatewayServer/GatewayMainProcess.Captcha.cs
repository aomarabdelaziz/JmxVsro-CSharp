using JmxVsro.BSNet;
using JmxVsro.GatewayServer.Protocol;
using JmxVsro.ServerFramework;

namespace JmxVsro.GatewayServer;

// The captcha ("IBUV", image based user validation) of a login: the image comes from the IBUV
// process, the client types the code, the GlobalManager counts the failures.
public sealed partial class GatewayMainProcess
{
    private void RegisterCaptchaHandlers()
    {
        HandlePacket(IBUVMsg.ImageAck, OnCaptchaImage);
        HandlePacket(GatewayOpcodes.CaptchaAnswerReq, OnCaptchaAnswer);
    }

    /// <summary>
    /// 0x6321 {context} to the IBUV process's queue (it makes the image). With IBUVEnabled "0" (not
    /// in the original) the login goes on as after the right code.
    /// </summary>
    private void RequestCaptcha(CertifyParam login)
    {
        if (!GatewayData.IBUVEnabled)
        {
            RelayValidationOk(login);
            return;
        }
        Msg request = new Msg(IBUVMsg.ImageReq).WriteUInt32(login.Handle);
        if (IBUVProcess.Instance?.Owner is not { } task || !task.Queue.Push(request))
            FailLogin(login, LoginRefusal.Unavailable);
    }

    /// <summary>0x6112 {account} to the GlobalManager, which answers with 0xA112; without a route the login fails with {2, 6}.</summary>
    private void RelayValidationOk(CertifyParam login)
    {
        Msg report = new Msg(GatewayOpcodes.ValidationOkReq).WriteString(login.Id);
        if (RelayMsgToBody(report, GatewayData.GlobalManagerBodyId, 0, 0, login.Handle))
            return;
        Log.Fatal("[OnFRAMEWORKMSG_IMAGE_BASED_USER_VALIDATE_REQ] RelayMsg Failed");
        FailLogin(login, LoginRefusal.Unavailable, encrypted: false);
    }

    /// <summary>
    /// The image of the IBUV process {DWORD context, BYTE result, (1:) BYTE, wide code, WORD size,
    /// image}: the code waits for the answer and the client gets 0x2322 {BYTE, WORD size, image};
    /// otherwise the login fails with {2, 6}.
    /// </summary>
    private void OnCaptchaImage(Msg msg)
    {
        uint context = msg.ReadUInt32();
        byte result = msg.ReadByte();
        if (CertifyParam.Find(context) is not { } login)
        {
            Log.Printf(Log.FatalToFileFlags, "Invalid CertParam Pointer in OnFRAMEWORKMSG_IBUV_GENERATE_ACK");
            msg.SkipRemaining();
            return;
        }
        if (result == 1)
        {
            byte kind = msg.ReadByte();
            login.IBUVCode = IBUVMsg.ReadWideString(msg);
            ushort size = msg.ReadUInt16();
            byte[] image = new byte[Math.Min((int)size, IBUVMsg.ImageSize)];
            msg.ReadBytes(image);
            msg.SkipRemaining();
            if (IBUVTemporalCertParamMgr.Instance.Register(login.SessionId, login))
            {
                Msg toClient = new Msg(IBUVMsg.ImageToUser).WriteByte(kind).WriteUInt16((ushort)image.Length);
                toClient.WriteBytes(image);
                Engine.SendMsg(login.SessionId, toClient);
                return;
            }
            Engine.SendMsg(login.SessionId, GatewayReplies.LoginRefused(LoginRefusal.Unavailable));
            Log.Printf(Log.FatalToFileFlags, $"Duplicated IBUV CertParam Registration Request!, User Info (Session: {login.SessionId}, Account: {login.Id})");
        }
        else
        {
            Engine.SendMsg(login.SessionId, GatewayReplies.LoginRefused(LoginRefusal.Unavailable));
            Log.Printf(Log.FatalToFileFlags, $"IBUV GENERATE Failed, User Info ({login.JID}, {login.Id})");
        }
        Disconnect(login.SessionId);
        login.Release();
    }

    /// <summary>
    /// 0x6323 {typed code}: right gives 0xA323 {1} and 0x6112 {account} to the GlobalManager;
    /// wrong counts a failure for the address and sends 0x6111 {account, 1}. The GlobalManager
    /// answers with 0xA112 / 0xA111. A failed relay gives 0xA102 {2, 6}.
    /// </summary>
    private void OnCaptchaAnswer(Msg msg)
    {
        uint sessionId = msg.SessionId;
        // The answer as bytes of the IBUV code page (1258), as the original converted it.
        int length = msg.ReadUInt16();
        byte[] answerBytes = new byte[Math.Min(length, msg.UnreadSize)];
        msg.ReadBytes(answerBytes);
        if (IBUVTemporalCertParamMgr.Instance.FindBySession(sessionId) is not { } login)
        {
            Engine.SendMsg(sessionId, GatewayReplies.LoginRefused(LoginRefusal.Unavailable));
            Log.Printf(Log.FatalToFileFlags, "FRAMEWORKMSG_IMAGE_BASED_USER_VALIDATE_REQ Failed, No Registered CertParam!!");
            Disconnect(sessionId);
            return;
        }
        IBUVTemporalCertParamMgr.Instance.Remove(login.SessionId);
        string code = login.IBUVCode;
        login.IBUVCode = string.Empty;
        bool right = code == GatewayReplies.DecodeCaptchaAnswer(answerBytes, IBUVProcess.Instance?.CodePageEncoding);

        Msg report;
        if (right)
        {
            IBUVIPBlockMgr.Instance.ClearFailures(login.ClientIP);
            Engine.SendMsg(sessionId, new Msg(GatewayOpcodes.CaptchaAnswerAck).WriteByte(1));
            report = new Msg(GatewayOpcodes.ValidationOkReq).WriteString(login.Id);
        }
        else
        {
            IBUVIPBlockMgr.Instance.AddFailure(login.ClientIP);
            report = new Msg(GatewayOpcodes.ValidationFailReq).WriteString(login.Id).WriteByte(ValidationKindCaptcha);
        }
        if (RelayMsgToBody(report, GatewayData.GlobalManagerBodyId, 0, 0, login.Handle))
            return;

        Log.Fatal("[OnFRAMEWORKMSG_IMAGE_BASED_USER_VALIDATE_REQ] RelayMsg Failed");
        Engine.SendMsg(login.SessionId, GatewayReplies.LoginRefused(LoginRefusal.Unavailable, encrypted: false));
        // As the original: the session is closed after a right code only.
        if (right)
            Disconnect(login.SessionId);
        login.Release();
    }
}
