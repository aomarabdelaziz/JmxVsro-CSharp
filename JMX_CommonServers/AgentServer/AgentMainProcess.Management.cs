using OpenVSRO.AgentServer.Protocol;
using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.AgentServer;

// Requests of the GlobalManager and the game servers about users: kicks, moves to another body,
// bans and billing notices.
public sealed partial class AgentMainProcess
{
    /// <summary>A move request (0x6207) waiting for the new body's answer (the context of the 0x6208 relay).</summary>
    private sealed record MoveRequest(uint RequestSession, uint RelayId, uint UserSession, uint JID, ushort BodyId);

    private readonly Dictionary<uint, MoveRequest> _moves = [];
    private uint _nextMoveHandle;

    private void RegisterManagementHandlers()
    {
        HandlePacket(AgentOpcodes.KickUsers, OnKickUsers);
        HandleRelayedPacket(AgentOpcodes.MoveUserReq, OnMoveUser);
        RegisterHandler(AgentOpcodes.MoveTargetAck, (msg, _, context, _) => OnMoveTargetAnswer(msg!, context));
        HandleRelayedPacket(AgentOpcodes.BanUserReq, (msg, relayId) => OnBan(msg, relayId, AgentOpcodes.BanUserAck, billing: false));
        HandleRelayedPacket(AgentOpcodes.BillingBanReq, (msg, relayId) => OnBan(msg, relayId, AgentOpcodes.BillingBanAck, billing: true));
        HandleRelayedPacket(AgentOpcodes.BillingNoticeReq, OnBillingNotice);
    }

    /// <summary>
    /// 0x2206 {WORD n, n × DWORD session}: the sessions are closed; their JIDs (0 for unknown
    /// sessions) are logged out at the GlobalManager.
    /// </summary>
    private void OnKickUsers(Msg msg)
    {
        ushort count = msg.ReadUInt16();
        MassiveMsg logout = new(MassiveMode.Write) { Opcode = AgentOpcodes.UserLogout };
        logout.WriteUInt16(count);
        for (int i = 0; i < count; i++)
        {
            uint sessionId = msg.ReadUInt32();
            if (Users.Find(sessionId) is not { } user)
            {
                logout.WriteUInt32(0);
                continue;
            }
            logout.WriteUInt32(user.JID);
            Disconnect(sessionId);
            Users.Unregister(sessionId);
        }
        RelayMassiveMsgToBody(logout, GlobalManagerId, 0, 0, 0);
    }

    /// <summary>
    /// 0x6207 {DWORD session, DWORD JID, WORD body} (relayed): the user's packets go to another
    /// body once that body agrees (0x6208 {JID, session}). 0xA207 {JID, 2, error}: 1 no user,
    /// 5 other JID, 3 already the body, 2 no route.
    /// </summary>
    private void OnMoveUser(Msg msg, uint relayId)
    {
        uint userSession = msg.ReadUInt32();
        uint jid = msg.ReadUInt32();
        ushort bodyId = msg.ReadUInt16();
        byte error = Users.Find(userSession) switch
        {
            null => 1,
            { JID: var userJid } when userJid != jid => 5,
            { TargetBodyId: var target } when target == bodyId => 3,
            _ => 0,
        };
        if (error != 0)
        {
            SendRelayReply(msg.SessionId, relayId, AgentProtocol.MoveFailure(jid, error));
            return;
        }

        uint handle = AddMove(new MoveRequest(msg.SessionId, relayId, userSession, jid, bodyId));
        if (RelayMsgToBody(new Msg(AgentOpcodes.MoveTargetReq).WriteUInt32(jid).WriteUInt32(userSession), bodyId, 0, 0, handle))
            return;
        _moves.Remove(handle);
        SendRelayReply(msg.SessionId, relayId, AgentProtocol.MoveFailure(jid, 2));
    }

    private uint AddMove(MoveRequest request)
    {
        do
        {
            if (++_nextMoveHandle == 0)
                ++_nextMoveHandle;
        } while (_moves.ContainsKey(_nextMoveHandle));
        _moves.Add(_nextMoveHandle, request);
        return _nextMoveHandle;
    }

    /// <summary>
    /// 0xA208 {BYTE result} of the new body (context = the move): 0xA207 {JID, 1} and the
    /// packets go to the new body; {JID, 2, 1} without the user, {JID, 2, 4} when refused.
    /// </summary>
    private void OnMoveTargetAnswer(Msg msg, uint context)
    {
        byte result = msg.ReadByte();
        if (!_moves.Remove(context, out MoveRequest? request))
            return;
        Msg reply;
        if (Users.Find(request.UserSession) is not { } user)
        {
            reply = AgentProtocol.MoveFailure(request.JID, 1);
        }
        else if (result != 1)
        {
            reply = AgentProtocol.MoveFailure(request.JID, 4);
        }
        else
        {
            user.TargetBodyId = request.BodyId;
            Users.MarkChanged();
            reply = new Msg(AgentOpcodes.MoveUserAck).WriteUInt32(request.JID).WriteByte(1);
        }
        SendRelayReply(request.RequestSession, request.RelayId, reply);
    }

    /// <summary>
    /// 0x620D / 0x6905 {DWORD JID} (relayed): the user's session is closed; {1}, or without the
    /// user {2, JID} (0xA20D) / {2} (0xA905).
    /// </summary>
    private void OnBan(Msg msg, uint relayId, ushort answerOpcode, bool billing)
    {
        uint jid = msg.ReadUInt32();
        Msg reply = new(answerOpcode);
        if (Users.FindByJid(jid) is { } user)
        {
            Disconnect(user.SessionId);
            Log.Notify(billing ? $"ban user from division manager<billing> : {user.Account}" : $"ban user from division manager : {user.Account}");
            reply.WriteByte(1);
        }
        else
        {
            reply.WriteByte(2);
            if (!billing)
                reply.WriteUInt32(jid);
        }
        SendRelayReply(msg.SessionId, relayId, reply);
    }

    /// <summary>0x6902 {DWORD JID, BYTE, BYTE, DWORD} (relayed): passed to the user's client as 0x6902 {BYTE, BYTE, DWORD}; 0xA902 {1}.</summary>
    private void OnBillingNotice(Msg msg, uint relayId)
    {
        uint jid = msg.ReadUInt32();
        byte first = msg.ReadByte();
        byte second = msg.ReadByte();
        uint value = msg.ReadUInt32();
        if (Users.FindByJid(jid) is { } user)
            Engine.SendMsg(user.SessionId, new Msg(AgentOpcodes.BillingNotice, true).WriteByte(first).WriteByte(second).WriteUInt32(value));
        SendRelayReply(msg.SessionId, relayId, new Msg(AgentOpcodes.BillingNoticeAck).WriteByte(1));
    }
}
