using OpenVSRO.ShardManager.Protocol;
using OpenVSRO.ShardManager.Transactions;
using OpenVSRO.ShardManager.Users;

namespace OpenVSRO.ShardManager;

// The requests of the game servers that go to the subsystems or to other game servers
// (MainProcessRelay.cpp).
public sealed partial class ShardMainProcess
{
    /// <summary>0x3833 / 0x7832: one byte is read and dropped (CMsg_ReadByte_4352F0).</summary>
    private void OnMsg_3833(Msg msg, uint dwRelayID, uint dwContext) => msg.ReadByte();

    /// <summary>0xBC00 {DWORD job ID, ...}: the answer of a user to a transaction.</summary>
    private void OnMsg_BC00(Msg msg, uint dwRelayID, uint dwContext)
    {
        uint dwJobID = msg.ReadUInt32();
        _services.Transactions.OnAuthorizeAck(dwJobID, msg);
    }

    /// <summary>0x3167: the payload to every other running game server.</summary>
    private void OnMsg_3167(Msg msg, uint dwRelayID, uint dwContext)
    {
        uint dwSession = msg.SessionId;
        BroadcastToGameServers(new Msg(ShardOpcodes.RelayGameServers).AppendPayload(msg), dwSession);
    }

    /// <summary>
    /// 0x7C00 {DWORD JID, WORD opcode, ...}: a request that needs the answer of another user; the
    /// manager of the opcode starts the transaction. Any result but 1 is answered with 0x3C01
    /// {JID, opcode, WORD error}.
    /// </summary>
    private void OnMsg_7C00(Msg msg, uint dwRelayID, uint dwContext)
    {
        uint dwJID = msg.ReadUInt32();
        ushort wOpcode = msg.ReadUInt16();
        ushort wResult;
        switch (wOpcode)
        {
            case TransactionOpcodes.GuildWarDeclare:
            case TransactionOpcodes.GuildWarHostile:
                wResult = _services.Guilds.OnGuildWarHostileRequest(dwJID, wOpcode, msg);
                break;
            case TransactionOpcodes.PartyMatchJoin:
            case TransactionOpcodes.PartySummon:
                wResult = _services.Parties.OnPartyMatchJoinRequest(dwJID, wOpcode, msg);
                break;
            case TransactionOpcodes.CallUserMessenger:
            case TransactionOpcodes.CallUserGuild:
            case TransactionOpcodes.CallUserOne:
                wResult = _services.CallUsers.OnCallUserRequest(dwJID, wOpcode, msg);
                break;
            case TransactionOpcodes.MentorApply:
                wResult = _services.TrainingCamps.OnApplyToRecruit(dwJID, wOpcode, msg);
                break;
            case TransactionOpcodes.FriendAdd:
                wResult = _services.Messenger.OnFriendAddRequest(dwJID, wOpcode, msg);
                break;
            default:
                Diagnostics.AssertFail($"CMainProcess::OnMsg_7C00: 0x{wOpcode:X4}");
                return;
        }
        if (wResult != 1)
        {
            msg.SkipRemaining();
            SendToSession(msg.SessionId, new Msg(ShardOpcodes.AuthorizeFailed).WriteUInt32(dwJID).WriteUInt16(wOpcode).WriteUInt16(wResult));
        }
    }

    /// <summary>The experience of a mentor buff: the share of the amount (20 % mentor, 80 % apprentice).</summary>
    public static int MentorBuffAmount(uint dwExp, float fShare) => (int)((float)(int)dwExp * (double)fShare);

    /// <summary>
    /// 0x7C84 {string mentor, string apprentice, DWORD exp}: the first gets 20 %, the second 80 %
    /// of the experience as buff (0x7C85 to the game server of the other one); without the second
    /// the first gets 0xB483 {2}.
    /// </summary>
    private void OnMsg_7C84(Msg msg, uint dwRelayID, uint dwContext)
    {
        string first = msg.ReadString();
        string second = msg.ReadString();
        uint dwExp = msg.ReadUInt32();
        User? firstUser = Users.FindUserByCharName(first);
        User? secondUser = Users.FindUserByCharName(second);
        if (firstUser == null)
            return;
        if (secondUser == null)
        {
            Msg reply = MsgExtensions.Build2209(ShardOpcodes.MentorExpBuffAck, firstUser.LoginInfo.ClientSessionID).WriteByte(2);
            SendToSession(firstUser.LoginInfo.AgentSessionID, reply);
            return;
        }
        Msg buff = new Msg(ShardOpcodes.MentorExpBuff).WriteString(second).WriteUInt32(firstUser.LoginInfo.CharID)
            .WriteInt32(MentorBuffAmount(dwExp, 0.2f));
        if (!SendToServerBody(buff, secondUser.LoginInfo.GameServerBodyID, 0))
        {
            Log.Printf(LogFlags.Notify, $"OnSR_MENTOR_ACTIVATE_MENTOR_EXP_BUFF_REQ : Invalid GameServer MentorName({second})");
            DisconnectUser(secondUser.LoginInfo.JID, 0xFF);
        }
        buff = new Msg(ShardOpcodes.MentorExpBuff).WriteString(first).WriteUInt32(secondUser.LoginInfo.CharID)
            .WriteInt32(MentorBuffAmount(dwExp, 0.8f));
        if (!SendToServerBody(buff, firstUser.LoginInfo.GameServerBodyID, 0))
        {
            Log.Printf(LogFlags.Notify, $"OnSR_MENTOR_ACTIVATE_MENTOR_EXP_BUFF_REQ : Invalid GameServer MentorName({first})");
            DisconnectUser(firstUser.LoginInfo.JID, 0xFF);
        }
    }

    /// <summary>
    /// 0x7808 {WORD inner opcode, ...}: messages of a game server for the other game servers or a
    /// user: 0x7010 GM commands, 0x7025 chat, 0x300A a client notice, 0x302C the GM command log
    /// (0x6313 to the GlobalManager), 0x300C positions and texts; 0x7832 is dropped.
    /// </summary>
    private void OnMsg_7808(Msg msg, uint dwRelayID, uint dwContext)
    {
        ushort wOpcode = msg.ReadUInt16();
        if (wOpcode > ShardOpcodes.GMCommandInner)
        {
            if (wOpcode == ShardOpcodes.ChatInner)
                RelayChat(msg);
            else if (wOpcode != ShardOpcodes.CallUserResultAlt)
                Diagnostics.AssertFail($"CMainProcess::OnMsg_7808: 0x{wOpcode:X4}");
            return;
        }
        switch (wOpcode)
        {
            case ShardOpcodes.GMCommandInner:
                RelayGMCommand(msg);
                return;
            case 0x300A:
            {
                uint dwJID = msg.ReadUInt32();
                if (Users.FindUserByJID(dwJID) is { } user)
                    SendToSession(user.LoginInfo.AgentSessionID, MsgExtensions.Build2209(0x300A, user.LoginInfo.ClientSessionID));
                return;
            }
            case 0x302C:
                RelayMsgToBody(new Msg(ShardOpcodes.GMCommandLogReq).AppendUnread(msg), GlobalManagerID, 0, 0, 0);
                return;
            case 0x300C:
                break;
            default:
                Diagnostics.AssertFail($"CMainProcess::OnMsg_7808: 0x{wOpcode:X4}");
                return;
        }
        ushort wSub = msg.ReadUInt16();
        if (wSub == 0xC05)
        {
            uint dwID = msg.ReadUInt32();
            ushort wRegion = msg.ReadUInt16();
            uint x = msg.ReadUInt32();
            uint y = msg.ReadUInt32();
            uint z = msg.ReadUInt32();
            BroadcastToGameServers(new Msg(ShardOpcodes.RelayToClients).WriteUInt16(0x300C).WriteUInt16(0xC05).WriteUInt32(dwID)
                .WriteUInt16(wRegion).WriteUInt32(x).WriteUInt32(y).WriteUInt32(z), 0);
        }
        else if (wSub == 0xC06)
        {
            uint dwID = msg.ReadUInt32();
            string text = msg.ReadString();
            BroadcastToGameServers(new Msg(ShardOpcodes.RelayToClients).WriteUInt16(0x300C).WriteUInt16(0xC06).WriteUInt32(dwID).WriteString(text), 0);
        }
        else if (wSub == 0xC16)
        {
            string text = msg.ReadString();
            BroadcastToGameServers(new Msg(ShardOpcodes.RelayToClients).WriteUInt16(0x300C).WriteUInt16(0xC16).WriteString(text), 0);
        }
    }

    /// <summary>
    /// CMainProcess_RelayGMCommand_780B (0x410bd0): 0x780B {session, GM, WORD command, ...} to
    /// the game server of the target (1, 3, 8, 17) or to every game server (10, 18, 31).
    /// </summary>
    private void RelayGMCommand(Msg msg)
    {
        uint dwSession = msg.SessionId;
        uint dwGM = msg.ReadUInt32();
        ushort wCommand = msg.ReadUInt16();
        Msg output = new Msg(ShardOpcodes.GMCommandReq).WriteUInt32(dwSession).WriteUInt32(dwGM).WriteUInt16(wCommand);
        uint dwTarget = 0;
        Span<byte> pos = stackalloc byte[12];
        switch (wCommand)
        {
            case 1:
            case 3:
            case 8:
            {
                string name = msg.ReadString();
                if (Users.FindUserByCharName(name) is not { } user)
                    break;
                output.WriteString(name);
                dwTarget = user.LoginInfo.GameServerSession;
                break;
            }
            case 10:
                output.WriteByte(msg.ReadByte());
                BroadcastToGameServers(output, 0);
                return;
            case 17:
            {
                string target = msg.ReadString();
                ushort wRegion = msg.ReadUInt16();
                msg.ReadBytes(pos);
                uint dwParam = msg.ReadUInt32();
                if (Users.FindUserByCharName(target) is { StateKind: UserStates.StateInGame } user)
                {
                    output.WriteString(target).WriteUInt16(wRegion);
                    output.WriteBytes(pos);
                    output.WriteUInt32(dwParam);
                    dwTarget = user.LoginInfo.GameServerSession;
                }
                break;
            }
            case 18:
            {
                uint dwGuildID = msg.ReadUInt32();
                ushort wRegion = msg.ReadUInt16();
                msg.ReadBytes(pos);
                if (_services.Guilds.FindGuild(dwGuildID) == null)
                    break;
                output.WriteUInt32(dwGuildID).WriteUInt16(wRegion);
                output.WriteBytes(pos);
                BroadcastToGameServers(output, 0);
                return;
            }
            case 31:
                output.WriteString(msg.ReadString());
                BroadcastToGameServers(output, 0);
                return;
            case 33:
                msg.ReadByte();
                break;
        }
        if (dwTarget != 0)
        {
            if (dwTarget == uint.MaxValue)
            {
                BroadcastToGameServers(output, 0);
                return;
            }
            SendToSession(dwTarget, output);
        }
    }

    /// <summary>
    /// CMainProcess_RelayChat_B808 (0x410fe0): chat type 2 (a whisper to the target's game
    /// server, the sender gets 0xB025 {2, 1 | 3, ID, BYTE}), 6 and 7 (to every game server).
    /// </summary>
    private void RelayChat(Msg msg)
    {
        byte byType = msg.ReadByte();
        if (byType == 2)
        {
            uint dwID = msg.ReadUInt32();
            byte byParam = msg.ReadByte();
            string target = msg.ReadString();
            string sender = msg.ReadString();
            string text = msg.ReadString();
            ushort wResult;
            if (Users.FindUserByCharName(target) is { } user)
            {
                Msg output = new Msg(ShardOpcodes.RelayToClients).WriteUInt16(ShardOpcodes.ChatInner).WriteByte(2).WriteUInt32(user.LoginInfo.JID)
                    .WriteString(sender).WriteString(text);
                SendToSession(user.LoginInfo.GameServerSession, output);
                wResult = 1;
            }
            else
            {
                wResult = 3;
            }
            SendToSession(msg.SessionId, new Msg(ShardOpcodes.RelayToClients).WriteUInt16(ShardOpcodes.ChatAckInner).WriteByte(2)
                .WriteUInt16(wResult).WriteUInt32(dwID).WriteByte(byParam));
        }
        else if (byType == 6)
        {
            string sender = msg.ReadString();
            string text = msg.ReadString();
            BroadcastToGameServers(new Msg(ShardOpcodes.RelayToClients).WriteUInt16(ShardOpcodes.ChatInner).WriteByte(6)
                .WriteString(sender).WriteString(text), 0);
        }
        else if (byType == 7)
        {
            string text = msg.ReadString();
            BroadcastToGameServers(new Msg(ShardOpcodes.RelayToClients).WriteUInt16(ShardOpcodes.ChatInner).WriteByte(7).WriteString(text), 0);
        }
        else
        {
            Diagnostics.AssertFail("CMainProcess::RelayChat: type");
        }
    }

    /// <summary>
    /// 0xB80B {DWORD session, DWORD GM, WORD command, ...}: the answer of a GM command, sent as
    /// 0xB808 {0xB010, GM, command, ...} to the session that asked (commands 1, 8, 31).
    /// </summary>
    private void OnMsg_B80B(Msg msg, uint dwRelayID, uint dwContext)
    {
        uint dwTarget = msg.ReadUInt32();
        uint dwGM = msg.ReadUInt32();
        ushort wCommand = msg.ReadUInt16();
        Msg output = new Msg(ShardOpcodes.RelayToClients).WriteUInt16(ShardOpcodes.GMCommandAckInner).WriteUInt32(dwGM).WriteUInt16(wCommand);
        if (wCommand == 1)
        {
            output.WriteString(msg.ReadString());
            SendToSession(dwTarget, output);
        }
        else if (wCommand is 8 or 31)
        {
            ushort wRegion = msg.ReadUInt16();
            uint x = msg.ReadUInt32();
            uint y = msg.ReadUInt32();
            uint z = msg.ReadUInt32();
            ushort wWorld = msg.ReadUInt16();
            output.WriteUInt16(wRegion).WriteUInt32(x).WriteUInt32(y).WriteUInt32(z).WriteUInt16(wWorld);
            SendToSession(dwTarget, output);
        }
    }
}
