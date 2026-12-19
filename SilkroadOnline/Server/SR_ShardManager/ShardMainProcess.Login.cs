using OpenVSRO.ServerCommon.Db;
using OpenVSRO.ShardManager.Jobs;
using OpenVSRO.ShardManager.Protocol;
using OpenVSRO.ShardManager.Users;

namespace OpenVSRO.ShardManager;

// The login sequence (MainProcessUser.cpp, ClientManagerWorld1.cpp):
//   agent 0x6204 -> GlobalManager 0x6318 -> 0xA318 -> agent 0xA204 {1}
//   client 0x7001 -> game server 0x7802 -> 0xB002 -> agent 0x6207 -> 0xA207
//   -> game server 0x7803 -> 0xB003 (in game)
// and the disconnects (0x6205, 0x7005, timeouts).
public sealed partial class ShardMainProcess
{
    /// <summary>
    /// 0x6204 (relayed from the agent): a new user. OK asks the GlobalManager for the
    /// punishments (0x6318 {JID}, the relay ID as context); an error is answered 0xA204 {2,
    /// BYTE error}.
    /// </summary>
    private void OnMsg_6204(Msg msg, uint dwRelayID, uint dwContext)
    {
        ushort wResult = Users.OnPrepareUser(msg, out uint dwJID);
        if (wResult == ShardResults.Ok)
        {
            Msg request = new Msg(ShardOpcodes.UserInfoReq).WriteUInt32(dwJID);
            RelayMsgToBody(request, GlobalManagerID, 0, 0, dwRelayID);
            return;
        }
        byte byError = 0;
        switch (wResult)
        {
            case ShardResults.PrepareDuplicated:
                byError = 2;
                break;
            case ShardResults.PrepareCreate:
                byError = 1;
                break;
            case ShardResults.PrepareMaxUser:
                byError = 3;
                break;
            default:
                Log.Printf(LogFlags.FatalToFile, $"PrepareUserLogin failed!!! Error[{wResult}] JID[{(int)dwJID}]");
                Diagnostics.AssertFail("CMainProcess::OnMsg_6204: result");
                break;
        }
        SendRelayReply(msg.SessionId, dwRelayID, new Msg(ShardOpcodes.PrepareUserAck).WriteByte(2).WriteByte(byError));
    }

    /// <summary>
    /// 0xA318 {DWORD JID, 272 bytes}: the punishment slots of a user that logs in; the agent gets
    /// 0xA204 {1} (relayed with the context of the request).
    /// </summary>
    private void OnMsg_A318(Msg msg, uint dwRelayID, uint dwContext)
    {
        uint dwJID = msg.ReadUInt32();
        User? user = Users.FindUserByJID(dwJID);
        if (user == null)
            return;
        msg.ReadBytes(user.LoginInfo.Punishments);
        SendRelayReply(user.LoginInfo.AgentSessionID, dwContext, new Msg(ShardOpcodes.PrepareUserAck).WriteByte(1));
    }

    /// <summary>0x6205 {DWORD JID}: the user left the agent; logged out of the game server when in game; 0xA205.</summary>
    private void OnMsg_6205(Msg msg, uint dwRelayID, uint dwContext)
    {
        uint dwJID = msg.ReadUInt32();
        if (Users.FindUserByJID(dwJID) is { } user)
            DisconnectUser(dwJID, user.StateKind != UserStates.StateInGame ? (byte)5 : (byte)1);
        SendRelayReply(msg.SessionId, dwRelayID, new Msg(ShardOpcodes.UserLogoutAck));
    }

    /// <summary>
    /// CMainProcess::EnterGameWorld_7802 (0x40e6b0): selects the character (or the context of a
    /// world switch) and sends 0x7802 {mode, login info, extra, [party, match entry for the modes
    /// 2 / 3]} to the user's game server. 2 without user, the select error, 0x402 when the game
    /// server is not reachable (the user is disconnected), else 0x401.
    /// </summary>
    public ushort EnterGameWorld(User? user, string? name, byte byMode, Msg extra)
    {
        if (user == null)
            return 2;
        if (!Users.RegisterCharacter(user, name, byMode, extra, out ushort wResult))
            return wResult;
        user.SetState(UserStates.StepPrepare);
        Msg msg = new Msg(ShardOpcodes.EnterGameReq).WriteByte(byMode);
        user.LoginInfo.Write(msg);
        msg.AppendUnread(extra);
        if (byMode is 2 or 3)
            msg.WriteUInt32(user.PartyMember.PartyID).WriteUInt32(user.MatchEntryID);
        if (!SendToServerBody(msg, user.LoginInfo.GameServerBodyID, user.LoginInfo.JID))
        {
            DisconnectUser(user.LoginInfo.JID, 0xFF);
            return 0x402;
        }
        return ShardResults.Ok;
    }

    /// <summary>
    /// 0x7001 {string name, trailing JID}: the client selected a character. The enter starts
    /// (0x7802); an error is answered 0xB001 {2, WORD error} and the user disconnected (flags
    /// 6). Every outcome but the enter is logged (event 5, the error in the high WORD).
    /// </summary>
    private void OnMsg_7001(Msg msg, uint dwRelayID, uint dwContext)
    {
        uint dwJID = msg.PopTrailingUInt32();
        string name = msg.ReadString();
        uint dwCharID = 0;
        ushort wResult;
        ShardDb db = _services.Db;
        if (name.Length != 0)
        {
            User? user = Users.FindUserByJID(dwJID);
            if (user != null)
            {
                if (ShardDb.CheckSqlInjection(name, out string found) == 1)
                {
                    Log.Printf(LogFlags.FatalToFile,
                        $"Query injection attacker? JID: {(int)dwJID}, Account: {user.LoginInfo.AccountID}, CharName: {name}, FindWord: {found}");
                    wResult = ShardResults.InvalidName;
                }
                else if (user.FindCharacterByName(name) is not { } character)
                {
                    wResult = ShardResults.NoCharacter;
                }
                else if (character.IsDeleted)
                {
                    wResult = ShardResults.InvalidName;
                }
                else
                {
                    dwCharID = character.CharID;
                    if (user.State != 0)
                    {
                        wResult = ShardResults.Busy;
                    }
                    else
                    {
                        Msg extra = new Msg().WriteByte(1).WriteUInt32(0);
                        wResult = EnterGameWorld(user, name, 1, extra);
                        if (wResult == ShardResults.Ok)
                        {
                            _services.Messenger.OnCharLogin(user);
                            ShardDbQueries.AddLogChar(db, (int)dwCharID, 0, null, 4, (int)user.LoginInfo.Dw018);
                            return;
                        }
                    }
                }
            }
            else
            {
                wResult = ShardResults.NoUser;
            }
            if (user != null)
            {
                Msg reply = MsgExtensions.Build2209(ShardOpcodes.SelectCharAck, user.LoginInfo.ClientSessionID).WriteByte(2).WriteUInt16(wResult);
                SendToSession(msg.SessionId, reply);
                DisconnectUser(dwJID, 6);
            }
        }
        else
        {
            Log.Printf(LogFlags.FatalToFile, "There's someone trying login with empty char-name");
            wResult = ShardResults.InvalidName;
        }
        ShardDbQueries.AddLogChar(db, (int)dwCharID, (int)dwJID, null, 5, wResult << 16);
    }

    /// <summary>
    /// 0xB002 {DWORD JID, BYTE result, [BYTE error]} of the game server: the user is prepared.
    /// A switch on the same game server goes on with 0x7803; otherwise the agent switches the
    /// session (0x6207 {client session, JID, WORD game server body}).
    /// </summary>
    private void OnMsg_B002(Msg msg, uint dwRelayID, uint dwContext)
    {
        uint dwJID = msg.ReadUInt32();
        User? user = Users.FindUserByJID(dwJID);
        if (user == null)
            return;
        uint dwState = user.State;
        if (dwState != UserStates.StepPrepare)
        {
            Log.Printf(LogFlags.Notify,
                $"OnSR_PREPARE_USER_ACK() - login sequence of [{user.LoginInfo.CharName}] is broken. will be banned [desired: 1, cur_state: {UserStates.Step(dwState)}]");
            DisconnectUser(dwJID, 0xFF);
            return;
        }
        if (msg.ReadByte() != 1)
        {
            byte byError = msg.ReadByte();
            Log.Printf(LogFlags.Notify, $"OnSR_PREPARE_USER_ACK() - An error returned from GAMESERVER [{user.LoginInfo.CharName} >> error_code: {byError}]");
            DisconnectUser(dwJID, 6);
            return;
        }
        if (user.LoginInfo.PrevGameServerSession == user.LoginInfo.GameServerSession)
        {
            SendSwitchSession(user);
            return;
        }
        user.SetState(UserStates.StepSwitch);
        Msg request = new Msg(ShardOpcodes.SwitchSessionReq).WriteUInt32(user.LoginInfo.ClientSessionID).WriteUInt32(dwJID)
            .WriteUInt16(user.LoginInfo.GameServerBodyID);
        if (!SendToServerBody(request, user.LoginInfo.AgentBodyID, user.LoginInfo.JID))
        {
            Log.Printf(LogFlags.Notify, "OnSR_PREPARE_USER_ACK() - can't send switching session request to agent server!");
            DisconnectUser(dwJID, 0xFF);
        }
    }

    /// <summary>
    /// 0xA207 {DWORD JID, BYTE result, [BYTE error]} of the agent: the session was switched
    /// (result 1, or 2 with error 3); the game server gets 0x7803. Otherwise the user is closed.
    /// </summary>
    private void OnMsg_A207(Msg msg, uint dwRelayID, uint dwContext)
    {
        uint dwJID = msg.ReadUInt32();
        byte byResult = msg.ReadByte();
        byte byError = 0xFF;
        User? user = Users.FindUserByJID(dwJID);
        if (user == null)
            return;
        if (user.State != UserStates.StepSwitch)
        {
            Log.Printf(LogFlags.Notify,
                $"OnSR_PREPARE_USER_ACK() - login sequence of [{user.LoginInfo.CharName}] is broken. will be banned [desired: 4, cur_state: {UserStates.Step(user.State)}]");
            DisconnectUser(dwJID, 0xFF);
            return;
        }
        bool bOk;
        if (byResult == 2)
        {
            byError = msg.ReadByte();
            bOk = byError == 3;
        }
        else
        {
            bOk = byResult == 1;
        }
        if (bOk)
        {
            SendSwitchSession(user);
            return;
        }
        Log.Printf(LogFlags.Notify,
            $"CHANGE_CONTENT_SERVER_ACK() - agent returned error. session will be closed... [{user.LoginInfo.CharName} >> error_code: {byError}]");
        DisconnectUser(dwJID, 0xFF);
    }

    /// <summary>CMainProcess::SendSwitchSession (0x7803 {JID, WORD play time}): the user waits for 0xB003.</summary>
    public void SendSwitchSession(User user)
    {
        uint dwJID = user.LoginInfo.JID;
        user.SetState(UserStates.StepEnter);
        Msg msg = new Msg(ShardOpcodes.SwitchSessionGs).WriteUInt32(dwJID).WriteUInt16(user.LoginInfo.PlayTime);
        if (!SendToServerBody(msg, user.LoginInfo.GameServerBodyID, dwJID))
            DisconnectUser(dwJID, 0xFF);
    }

    /// <summary>
    /// 0xB003 {DWORD JID, BYTE result, [BYTE error] | BYTE play time} of the game server: the
    /// user is in game. It enters its game world layer, its guild and training camp see it
    /// online, the friends are told; the play time starts (1: 0x6900 to the GlobalManager, 0x2320,
    /// 0x3122) or is sent (2).
    /// </summary>
    private void OnMsg_B003(Msg msg, uint dwRelayID, uint dwContext)
    {
        uint dwJID = msg.ReadUInt32();
        User? user = Users.FindUserByJID(dwJID);
        if (user == null)
            return;
        uint dwState = user.State;
        if (dwState != UserStates.StepEnter)
        {
            // The answer of a disconnected user is not processed (the original goes on).
            Log.Printf(LogFlags.Notify,
                $"OnSR_PREPARE_USER_ACK() - login sequence of [{user.LoginInfo.CharName}] is broken. will be banned [desired: 2, cur_state: {UserStates.Step(dwState)}]");
            DisconnectUser(dwJID, 0xFF);
            return;
        }
        if (msg.ReadByte() != 1)
        {
            _services.GameWorlds.CancelReservation(user);
            byte byError = msg.ReadByte();
            Log.Printf(LogFlags.Notify, $"OnSR_ENTERGAME_ACK() - An error returned from GAMESERVER [{user.LoginInfo.CharName} >> error_code: {byError}]");
            DisconnectUser(dwJID, 6);
            return;
        }
        user.SetState(UserStates.InGame);
        if (_services.GameWorlds.EnterWorld(user, user.GameWorldID) != 1)
        {
            DisconnectUser(user.LoginInfo.JID, 6);
            return;
        }
        if (user.GuildID != 0)
            _services.Guilds.FindGuildT(user.GuildID)?.RefreshMemberStatus(user.LoginInfo.CharID, 2, 0, user);
        if (user.TrainingCampID != 0)
            _services.TrainingCamps.FindTrainingCamp(user.TrainingCampID)?.RefreshMemberStatus(user.LoginInfo.CharID, 1, 0, user);
        _services.Messenger.SendFriendLoggedOut(user);
        byte byPlayTime = msg.ReadByte();
        if (byPlayTime == 1)
        {
            RelayMsgToBody(new Msg(ShardOpcodes.BillingStartReq).WriteUInt32(dwJID), GlobalManagerID, 0, 0, dwJID);
            user.NotifyStartPlayTime();
            user.SendPlayTime();
        }
        else if (byPlayTime == 2)
        {
            user.SendPlayTime();
        }
    }

    /// <summary>
    /// 0x7005 {DWORD JID, BYTE migration type, [context]} of the game server: 2 / 3 move the
    /// user to another world (a new 0x7802), 4 ends the session; anything else is logged and
    /// disconnects the user.
    /// </summary>
    private void OnMsg_7005(Msg msg, uint dwRelayID, uint dwContext)
    {
        uint dwJID = msg.ReadUInt32();
        byte byType = msg.ReadByte();
        if (byType is 2 or 3)
        {
            if (Users.FindUserByJID(dwJID) is { } user)
            {
                _services.GameWorlds.OnUserLogout(user);
                if (EnterGameWorld(user, null, byType, msg) != ShardResults.Ok)
                    DisconnectUser(dwJID, 6);
            }
            return;
        }
        if (byType == 4)
        {
            _services.GameWorlds.CancelReservation(Users.FindUserByJID(dwJID));
            DisconnectUser(dwJID, 6);
            return;
        }
        Log.Printf(LogFlags.FatalToFile,
            $"OnSR_LOGOUT_REQ() - Unknown Migration Type is requested from GAMESERVER! [JID[{(int)dwJID}] >> migration: {byType}]");
        DisconnectUser(dwJID, 0xFF);
    }

    /// <summary>0xB004 {DWORD JID, BYTE result}: read and dropped.</summary>
    private void OnMsg_B004(Msg msg, uint dwRelayID, uint dwContext)
    {
        msg.ReadUInt32();
        msg.ReadByte();
    }

    /// <summary>0x231F {WORD} of the GlobalManager (the daily play time reset): every user gets the play time and sends it.</summary>
    private void OnMsg_231F(Msg msg, uint dwRelayID, uint dwContext) => Users.SetPlayTimeFlag(msg.ReadUInt16());

    /// <summary>
    /// CMainProcess::DisconnectUser (0x40e140): flag 1 logs the user out of its game server
    /// (0x7804; the user is removed when that fails), 4 removes it, 2 has the agent close the
    /// client (0x2206).
    /// </summary>
    public void DisconnectUser(uint dwJID, byte byFlags)
    {
        User? user = Users.FindUserByJID(dwJID);
        if (user == null)
            return;
        uint dwAgentSession = user.LoginInfo.AgentSessionID;
        uint dwClientSession = user.LoginInfo.ClientSessionID;
        if ((byFlags & 1) != 0)
        {
            user.SetState(UserStates.StepLogout);
            Msg msg = new Msg(ShardOpcodes.LogoutUserGs).WriteUInt32(dwJID);
            if (!SendToServerBody(msg, user.LoginInfo.GameServerBodyID, dwJID))
            {
                // The game server is gone: the user is removed whatever the flags say.
                Users.RemoveUserByJID(dwJID);
                return;
            }
        }
        if ((byFlags & 4) != 0)
            Users.RemoveUserByJID(dwJID);
        if ((byFlags & 2) != 0)
            SendToSession(dwAgentSession, new Msg(ShardOpcodes.AgentKick).WriteUInt16(1).WriteUInt32(dwClientSession));
    }
}
