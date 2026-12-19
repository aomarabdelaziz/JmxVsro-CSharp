using OpenVSRO.AgentServer.Protocol;
using OpenVSRO.AgentServer.Tokens;
using OpenVSRO.AgentServer.Users;
using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.AgentServer;

// The login: the GatewayServer's token, the client's login with it, then the GlobalManager and
// the game server.
//   GatewayServer --0x6203--> token   client --0x6103--> user --0x6201--> GlobalManager
//   --0xA201--> 0x6204 --> game server --0xA204--> 0xA103 {1} to the client
public sealed partial class AgentMainProcess
{
    private const int CertifiedState = 5;

    private void RegisterLoginHandlers()
    {
        HandleRelayedPacket(AgentOpcodes.TokenReq, OnLoginToken);
        HandlePacket(AgentOpcodes.LoginReq, OnClientLogin);
        RegisterHandler(AgentOpcodes.UserLoginAck, (msg, _, context, _) => OnGlobalManagerLoginAnswer(msg!, context));
        RegisterHandler(AgentOpcodes.ShardLoginAck, (msg, _, context, _) => OnShardLoginAnswer(msg!, context));
        RegisterHandler(AgentOpcodes.UserLogoutAck, (msg, _, _, massive) =>
        {
            // The GlobalManager's answer to a logout, read and dropped.
            if (massive is not null)
                massive.ReadUInt16();
            else
                msg?.SkipRemaining();
        });
        HandlePacket(AgentOpcodes.ShardLogoutAck, _ => { });
    }

    /// <summary>
    /// 0x6203 (relayed from the GatewayServer) {DWORD client address, account, password, DWORD
    /// JID, BYTE, BYTE security groups, WORD, DWORD}: 0xA203 {1, DWORD token ID, WORD this body} or {2}.
    /// </summary>
    private void OnLoginToken(Msg msg, uint relayId)
    {
        LoginToken token = new()
        {
            TokenId = Tokens.NextId(),
            CreatedAt = Tokens.Clock(),
            ClientIP = msg.ReadUInt32(),
            Account = msg.ReadString(),
            Password = msg.ReadString(),
            JID = msg.ReadUInt32(),
            SecurityPrimary = msg.ReadByte(),
            SecurityContent = msg.ReadByte(),
            Extra1 = msg.ReadUInt16(),
            Extra2 = msg.ReadUInt32(),
        };
        Msg reply = new(AgentOpcodes.TokenAck);
        if (Tokens.Add(token))
            reply.WriteByte(1).WriteUInt32(token.TokenId).WriteUInt16(ServerArch.SelfBody!.Id);
        else
            reply.WriteByte(2);
        SendRelayReply(msg.SessionId, relayId, reply);
    }

    /// <summary>
    /// 0x6103 {DWORD token ID, account, password, BYTE content, 6 bytes MAC} from a client. A wrong
    /// content closes the session without answer. A refused login answers 0xA103 {2, error} and
    /// closes the session; an accepted one registers the user and asks the GlobalManager (0x6201).
    /// </summary>
    private void OnClientLogin(Msg msg)
    {
        uint sessionId = msg.SessionId;
        uint tokenId = msg.ReadUInt32();
        string account = msg.ReadString();
        string password = msg.ReadString();
        byte contentId = msg.ReadByte();
        uint macLow = msg.ReadUInt32();
        ushort macHigh = msg.ReadUInt16();

        ServerBody? self = ServerArch.SelfBody;
        if (self?.Shard is not { } shard || contentId != shard.ContentId)
        {
            Log.Printf(Log.FatalToFileFlags, "Someone tried to login using strange client that has another content id");
            Disconnect(sessionId);
            return;
        }

        LoginError error = TryLogin(sessionId, tokenId, account, password, contentId, macLow, macHigh, self, shard);
        if (error == 0)
            return;     // the GlobalManager's answer continues the login
        Engine.SendMsg(sessionId, AgentProtocol.LoginFailure(error));
        Disconnect(sessionId);
    }

    // 0 when the login went on to the GlobalManager, else the error of the answer.
    private LoginError TryLogin(uint sessionId, uint tokenId, string account, string password, byte contentId,
                                uint macLow, ushort macHigh, ServerBody self, CertShard shard)
    {
        // AS-005 of the C++ rewrite: without a peer address the login is refused.
        bool hasPeer = TryGetPeerAddress(sessionId, out _, out uint ip);
        if (self.State != CertifiedState || !hasPeer || !Tokens.TryGetExtras(tokenId, out ushort extra1, out uint extra2))
            return LoginError.Unavailable;
        if (Tokens.Redeem(tokenId, ip, account, password, LoginIPCheck) is not { } grant)
            return LoginError.TokenMismatch;

        long now = Environment.TickCount64;
        AgentUser user = new()
        {
            SessionId = sessionId,
            JID = grant.JID,
            Account = account,
            SecurityPrimary = grant.SecurityPrimary,
            SecurityContent = grant.SecurityContent,
            HomeBodyId = shard.ManagerId,
            TargetBodyId = shard.ManagerId,
            MacLow = macLow,
            MacHigh = macHigh,
            IP = ip,
        };
        user.RestartTrafficCount(now);
        if (XTrap.StartSession(user))
        {
            user.XTrapChallengedAt = now;
        }
        else if (XTrap.IsLoaded)
        {
            string text = KoreanTexts.XTrapSessionInitFailed + account + " ";
            Log.Fatal(text);
            Log.Printf(Log.FatalToFileFlags, text);
        }
        if (!Users.Register(user))
        {
            user.Dispose();
            return LoginError.AlreadyUser;
        }

        Msg login = new Msg(AgentOpcodes.UserLoginReq).WriteUInt32(ip).WriteUInt32(grant.JID).WriteString(account)
            .WriteByte(contentId).WriteUInt16(shard.Id).WriteUInt16(self.Id).WriteUInt32(macLow).WriteUInt16(macHigh)
            .WriteUInt16(extra1).WriteUInt32(extra2);
        if (RelayMsgToBody(login, GlobalManagerId, 0, 0, sessionId))
            return 0;
        Users.Unregister(sessionId);
        Log.Fatal("You check the 'Cert', this problem is Cert's input sequence is wrong, check the Agent & GameServer Sequence");
        return LoginError.Unavailable;
    }

    /// <summary>
    /// 0xA201 {DWORD, BYTE result, ...} of the GlobalManager (context = the client session).
    /// Refused {2, error}: the client gets its error and the user is dropped. Accepted {BYTE, WORD}:
    /// the login goes to the game server (0x6204).
    /// </summary>
    private void OnGlobalManagerLoginAnswer(Msg msg, uint sessionId)
    {
        msg.ReadUInt32();
        byte result = msg.ReadByte();
        if (Users.Find(sessionId) is not { } user)
        {
            msg.SkipRemaining();
            return;
        }
        if (result == 2)
        {
            SendLoginFailure(user.SessionId, AgentProtocol.FromGlobalManagerError(msg.ReadByte()));
            Users.Unregister(user.SessionId);
            return;
        }

        user.LoginResult = msg.ReadByte();
        Msg login = new Msg(AgentOpcodes.ShardLoginReq).WriteUInt32(user.JID).WriteUInt32(user.SessionId)
            .WriteByte(user.SecurityPrimary).WriteByte(user.SecurityContent).WriteString(user.Account).WriteUInt32(user.IP)
            .WriteByte(user.LoginResult).WriteUInt32(user.MacLow).WriteUInt16(user.MacHigh).WriteUInt16(msg.ReadUInt16());
        if (RelayMsgToBody(login, user.HomeBodyId, 0, 0, user.SessionId))
            return;
        if (user.HomeBodyId == 0)
            Log.Fatal("there is no assigned startup server! This may occur C10 error code! plz contact to Joymax server license manager!");
        SendLoginFailure(user.SessionId, LoginError.Unavailable);
        SendLogoutToGlobalManager(user, logFailure: true);
        Users.Unregister(user.SessionId);
    }

    /// <summary>
    /// 0xA204 {BYTE result} of the game server (context = the client session): 0xA103 {1}; a
    /// refusal {2, error} answers the client's error, logs out, closes the session and drops the user.
    /// </summary>
    private void OnShardLoginAnswer(Msg msg, uint sessionId)
    {
        byte result = msg.ReadByte();
        if (Users.Find(sessionId) is not { } user)
        {
            msg.SkipRemaining();
            return;
        }
        if (result != 2)
        {
            Engine.SendMsg(user.SessionId, new Msg(AgentOpcodes.LoginAck, true).WriteByte(1));
            return;
        }
        SendLoginFailure(user.SessionId, AgentProtocol.FromShardError(msg.ReadByte()));
        SendLogoutToGlobalManager(user, logFailure: false);
        Disconnect(user.SessionId);
        Users.Unregister(user.SessionId);
    }
}
