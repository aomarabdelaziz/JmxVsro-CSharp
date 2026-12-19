using OpenVSRO.ServerCommon.Shard;
using OpenVSRO.ShardManager.Protocol;
using OpenVSRO.ShardManager.Users;
using OpenVSRO.ShardManager.Util;

namespace OpenVSRO.ShardManager;

// The state changes of the server bodies and the requests of the GlobalManager, the SMC console,
// the billing and the one-by-one processor (MainProcessServer.cpp).
public sealed partial class ShardMainProcess
{
    /// <summary>0x3C03 {year, month, day, hour, minute, second}: the local time for the game servers.</summary>
    public static Msg BuildShardTime(DateTime t) =>
        new Msg(ShardOpcodes.ShardTime).WriteUInt16((ushort)t.Year).WriteUInt16((ushort)t.Month).WriteUInt16((ushort)t.Day)
            .WriteUInt16((ushort)t.Hour).WriteUInt16((ushort)t.Minute).WriteUInt16((ushort)t.Second);

    /// <summary>
    /// vf43 (0x4123d0): the GlobalManager coming up (state 4 / 5 from 0 / 3) gets the user list
    /// (massive 0x620C); a game server of the shard gets the time (state 4), the weather and the
    /// server event rewards (state 5) and the shard info (states 2 .. 5, with a locale).
    /// </summary>
    protected override void OnServerBodyStateChanged(ServerBody body, int nOldState)
    {
        if (body.Id == GlobalManagerID)
        {
            if (body.State is 5 or 4 && nOldState is 0 or 3)
            {
                MassiveMsg massive = new(MassiveMode.Write) { Opcode = ShardOpcodes.ShardUsersReq };
                if (Users.SerializeUserList(massive, ShardID))
                {
                    if (!RelayMassiveMsgToBody(massive, GlobalManagerID, 0, 0, 0))
                        Diagnostics.AssertFail("CMainProcess::OnServerBodyStateChanged: 0x620C");
                }
                else
                {
                    massive.ReleaseMsgs();
                }
            }
            return;
        }
        if (ServerArch.SelfBody is not { } self || body.Module != ServerArch.FindModuleByName("SR_GameServer") || body.ShardId != self.ShardId)
            return;
        if (ServerArch.FindRoute(body.Id) is not { SessionId: not 0 } cord)
            return;
        if (body.State == 4)
            SendToSession(cord.SessionId, BuildShardTime(DateTime.Now));
        if (body.State == 5)
        {
            BroadcastWeatherActive();
            if (ShardInfo.ServerEventSystem == 1)
                _services.ServerEvents.SendRewardListOnce();
        }
        if (body.State is 2 or 3 or 4 or 5 && ShardInfo.Locale != (int)ShardLocale.None)
        {
            Msg info = new(ShardOpcodes.ShardInfo);
            ShardInfo.Write(info);
            SendToSession(cord.SessionId, info);
        }
    }

    /// <summary>0xA20C: the GlobalManager took the user list.</summary>
    private void OnMsg_A20C(Msg msg, uint dwRelayID, uint dwContext)
    {
        msg.SkipRemaining();
        Log.Printf(LogFlags.Notify, "concurrent shard user info. has been successfully sent to global manager.");
    }

    /// <summary>
    /// 0x4004 {DWORD, string operator, string notice}: the notice goes to every game server as
    /// chat type 7 (0xB808 {0x7025, 7, notice}); the console gets 0x8004 {1, shard ID, notice}.
    /// </summary>
    private void OnMsg_4004(Msg msg, uint dwRelayID, uint dwContext)
    {
        if (ServerArch.SelfBody == null)
        {
            // Shard ID 0: the original reads it through the missing self body.
            SendRelayReply(msg.SessionId, dwRelayID, new Msg(ShardOpcodes.AqNoticeAck).WriteByte(2).WriteUInt16(0));
            return;
        }
        msg.ReadUInt32();
        msg.ReadString();
        string notice = msg.ReadString();
        BroadcastToGameServers(new Msg(ShardOpcodes.RelayToClients).WriteUInt16(ShardOpcodes.ChatInner).WriteByte(7).WriteString(notice), 0);
        SendRelayReply(msg.SessionId, dwRelayID, new Msg(ShardOpcodes.AqNoticeAck).WriteByte(1).WriteUInt16(ShardID).WriteString(notice));
    }

    /// <summary>
    /// 0x400A {DWORD, string, BYTE, string name}: 0x800A {"QueryOnlineCharJidReq", BYTE, name,
    /// JID of the online character or -1} (massive).
    /// </summary>
    private void OnMsg_400A(Msg msg, uint dwRelayID, uint dwContext)
    {
        msg.ReadUInt32();
        msg.ReadString();
        byte by = msg.ReadByte();
        string name = msg.ReadString();
        MassiveMsg reply = new(MassiveMode.Write) { Opcode = ShardOpcodes.AqOnlineCharJidAck };
        reply.WriteString("QueryOnlineCharJidReq");
        User? user = Users.FindUserByCharName(name);
        uint dwJID = user?.LoginInfo.JID ?? uint.MaxValue;
        reply.WriteByte(by);
        reply.WriteString(name);
        reply.WriteUInt32(dwJID);
        SendRelayReplyMassive(msg.SessionId, dwRelayID, reply);
    }

    /// <summary>0x4009 {DWORD, string, string name}: 0x8009 {"QueryCharOnlineStatusReq", name, BYTE online} (massive).</summary>
    private void OnMsg_4009(Msg msg, uint dwRelayID, uint dwContext)
    {
        msg.ReadUInt32();
        msg.ReadString();
        string name = msg.ReadString();
        MassiveMsg reply = new(MassiveMode.Write) { Opcode = ShardOpcodes.AqCharOnlineStatusAck };
        reply.WriteString("QueryCharOnlineStatusReq");
        byte byOnline = 0;
        if (Users.FindUserByCharName(name) is { } user && user.StateKind == UserStates.StateInGame
            && string.Equals(user.LoginInfo.CharName, name, StringComparison.Ordinal))
        {
            byOnline = 1;
        }
        reply.WriteString(name);
        reply.WriteByte(byOnline);
        SendRelayReplyMassive(msg.SessionId, dwRelayID, reply);
    }

    /// <summary>
    /// 0x4014 {DWORD, string, DWORD command, [DWORD count, JIDs] for the commands 0 and 1}: the
    /// suspected user list; 0x8014 {"Invetigate Suspect User", DWORD result, WORD shard, command,
    /// count, JIDs}.
    /// </summary>
    private void OnMsg_4014(Msg msg, uint dwRelayID, uint dwContext)
    {
        msg.ReadUInt32();
        msg.ReadString();
        List<uint> jids = [];
        uint dwCommand = msg.ReadUInt32();
        if (dwCommand <= 1)
        {
            uint dwCount = msg.ReadUInt32();
            for (uint i = dwCount; i != 0; --i)
                jids.Add(msg.ReadUInt32());
        }
        Msg reply = new Msg(ShardOpcodes.AqSuspectUserAck).WriteString("Invetigate Suspect User");
        uint dwResult = SendSuspectedUserCommand(jids, dwCommand);
        reply.WriteUInt32(dwResult).WriteUInt16(ServerArch.SelfBody?.ShardId ?? 0).WriteUInt32(dwCommand).WriteUInt32((uint)jids.Count);
        foreach (uint dwJID in jids)
            reply.WriteUInt32(dwJID);
        SendRelayReply(msg.SessionId, dwRelayID, reply);
    }

    /// <summary>
    /// 0x4021 {DWORD, string, six WORDs}: sets the local time of the machine (only with
    /// OsTimeChangeState in Server.cfg) and gives the new time to the game servers (0x3C03); the
    /// console gets 0x8021 {"Schedule Prepare", 1, SYSTEMTIME} or {.., 2}.
    /// </summary>
    private void OnMsg_4021(Msg msg, uint dwRelayID, uint dwContext)
    {
        const string Title = "Schedule Prepare";
        if (ShardInfo.OsTimeChangeState == 0)
        {
            SendRelayReply(msg.SessionId, dwRelayID, new Msg(ShardOpcodes.AqOsTimeChangeAck).WriteString(Title).WriteByte(2));
            Log.Printf(LogFlags.FatalToFile, "Os Time Change is Failed ( Check to Server.cfg - OsTimeChangeState )");
            return;
        }
        DateTime old = DateTime.Now;
        msg.ReadUInt32();
        msg.ReadString();
        ushort wYear = msg.ReadUInt16();
        ushort wMonth = msg.ReadUInt16();
        ushort wDay = msg.ReadUInt16();
        ushort wHour = msg.ReadUInt16();
        ushort wMinute = msg.ReadUInt16();
        ushort wSecond = msg.ReadUInt16();
        if (!NativeTime.SetLocalTime(wYear, wMonth, wDay, wHour, wMinute, wSecond, out uint dwError))
        {
            SendRelayReply(msg.SessionId, dwRelayID, new Msg(ShardOpcodes.AqOsTimeChangeAck).WriteString(Title).WriteByte(2));
            Log.Printf(LogFlags.FatalToFile, $"SetLocalTime failed ({dwError})");
            return;
        }
        DateTime now = DateTime.Now;
        BroadcastToAllGameServers(BuildShardTime(now));
        Msg reply = new Msg(ShardOpcodes.AqOsTimeChangeAck).WriteString(Title).WriteByte(1);
        SystemTime.FromDateTime(now).Write(reply);
        SendRelayReply(msg.SessionId, dwRelayID, reply);
        Log.Printf(LogFlags.FatalToFile,
            $"Os Time Change is OK !! {old.Year:00}:{old.Month:00}:{old.Day:00} - {old.Hour:00}:{old.Minute:00}:{old.Second:00} -> "
            + $"{now.Year:00}:{now.Month:00}:{now.Day:00} - {now.Hour:00}:{now.Minute:00}:{now.Second:00}");
    }

    // -------------------------------------------------------------------------------------------
    // Billing and punishment

    /// <summary>
    /// 0x6A00 {DWORD JID, DWORD, DWORD, BYTE, BYTE} of the GlobalManager: acknowledged with
    /// 0xAA00, passed to the user's game server as 0xB808 {0xAA00, JID, ...}.
    /// </summary>
    private void OnMsg_6A00(Msg msg, uint dwRelayID, uint dwContext)
    {
        uint dwJID = msg.ReadUInt32();
        SendRelayReply(msg.SessionId, dwRelayID, new Msg(ShardOpcodes.BillingEventAck));
        User? user = Users.FindUserByJID(dwJID);
        if (user == null || user.LoginInfo.GameServerSession == 0)
        {
            msg.SkipRemaining();
            return;
        }
        uint dw1 = msg.ReadUInt32();
        uint dw2 = msg.ReadUInt32();
        byte by1 = msg.ReadByte();
        byte by2 = msg.ReadByte();
        Msg output = new Msg(ShardOpcodes.RelayToClients).WriteUInt16(ShardOpcodes.BillingEventAck).WriteUInt32(dwJID)
            .WriteUInt32(dw1).WriteUInt32(dw2).WriteByte(by1).WriteByte(by2);
        SendToSession(user.LoginInfo.GameServerSession, output);
    }

    /// <summary>0xA900 {DWORD JID, BYTE result}: a failed billing start is logged.</summary>
    private void OnMsg_A900(Msg msg, uint dwRelayID, uint dwContext)
    {
        uint dwJID = msg.ReadUInt32();
        byte byResult = msg.ReadByte();
        if (byResult == 2)
            Log.Printf(LogFlags.Warning, $"Failed To Start Billing For User[{(int)dwJID}]");
        msg.SkipRemaining();
    }

    /// <summary>0x6903 {DWORD JID, DWORD}: acknowledged with 0xA903, passed to the user's game server.</summary>
    private void OnMsg_6903(Msg msg, uint dwRelayID, uint dwContext)
    {
        uint dwJID = msg.ReadUInt32();
        uint dwValue = msg.ReadUInt32();
        SendRelayReply(msg.SessionId, dwRelayID, new Msg(ShardOpcodes.BillingNotifyAck));
        if (Users.FindUserByJID(dwJID) is { LoginInfo.GameServerSession: not 0 } user)
            SendToSession(user.LoginInfo.GameServerSession, new Msg(ShardOpcodes.BillingNotify).WriteUInt32(dwJID).WriteUInt32(dwValue));
    }

    /// <summary>0x6904 {DWORD JID, DWORD, DWORD} of a game server: relayed to the GlobalManager.</summary>
    private void OnMsg_6904(Msg msg, uint dwRelayID, uint dwContext)
    {
        uint dwJID = msg.ReadUInt32();
        uint dw1 = msg.ReadUInt32();
        uint dw2 = msg.ReadUInt32();
        RelayMsgToBody(new Msg(ShardOpcodes.BillingUserDataReq).WriteUInt32(dwJID).WriteUInt32(dw1).WriteUInt32(dw2), GlobalManagerID, 0, 0, dwJID);
    }

    /// <summary>
    /// 0x6317 {BYTE type, DWORD JID, BYTE slot, [16 bytes]}: a punishment was set (type 0) or
    /// lifted (type 1) for slot 3 or 4; the game server gets 0x3C04, the GlobalManager 0xA317
    /// {1 sent, else 2}.
    /// </summary>
    private void OnMsg_6317(Msg msg, uint dwRelayID, uint dwContext)
    {
        byte byResult = 2;
        byte byType = msg.ReadByte();
        uint dwJID = msg.ReadUInt32();
        byte bySlot = msg.ReadByte();
        User? user = Users.FindUserByJID(dwJID);
        if (user == null || bySlot < 3 || bySlot > 4)
        {
            msg.SkipRemaining();
        }
        else
        {
            Msg? output = null;
            if (byType == 0)
            {
                Span<byte> period = stackalloc byte[16];
                msg.ReadBytes(period);
                user.LoginInfo.SetPunishmentSlot(bySlot, period);
                output = new Msg(ShardOpcodes.Punishment).WriteUInt32(dwJID).WriteByte(1).WriteByte(bySlot);
                output.WriteBytes(period);
            }
            else if (byType == 1)
            {
                user.LoginInfo.ClearPunishmentSlot(bySlot);
                output = new Msg(ShardOpcodes.Punishment).WriteUInt32(dwJID).WriteByte(2).WriteByte(bySlot);
            }
            else
            {
                Log.Printf(LogFlags.Warning, $"Unknown({byType}) Punishment Notification");
            }
            if (output != null)
            {
                SendToSession(user.LoginInfo.GameServerSession, output);
                byResult = 1;
            }
        }
        SendRelayReply(msg.SessionId, dwRelayID, new Msg(ShardOpcodes.PunishmentNotifyAck).WriteByte(byResult));
    }

    // -------------------------------------------------------------------------------------------
    // Silk (one-by-one processor) and relays to the users

    /// <summary>The one-by-one processor's request message 0x791F.</summary>
    public const ushort OneByOneRequest = 0x791F;
    /// <summary>The one-by-one processor's result message 0xB91F.</summary>
    public const ushort OneByOneResult = 0xB91F;

    /// <summary>
    /// 0x711B {DWORD, DWORD, BYTE, BYTE operation}: a silk history request for the one-by-one
    /// processor: 0x791F {DWORD 1, BYTE 0 or 0xFF (cancel), session, DWORD, DWORD, BYTE, BYTE}.
    /// </summary>
    private void OnMsg_711B(Msg msg, uint dwRelayID, uint dwContext)
    {
        uint dw1 = msg.ReadUInt32();
        uint dw2 = msg.ReadUInt32();
        byte by1 = msg.ReadByte();
        byte byOperation = msg.ReadByte();
        Msg output = new Msg(OneByOneRequest).WriteUInt32(1).WriteByte(byOperation == 0xFF ? (byte)0xFF : (byte)0)
            .WriteUInt32(msg.SessionId).WriteUInt32(dw1).WriteUInt32(dw2).WriteByte(by1).WriteByte(byOperation);
        _services.OneByOne.PostMsg(output);
    }

    /// <summary>0xB11C {DWORD session, ...}: passed on as 0xB11B.</summary>
    private void OnMsg_B11C(Msg msg, uint dwRelayID, uint dwContext)
    {
        uint dwSession = msg.ReadUInt32();
        SendToSession(dwSession, new Msg(ShardOpcodes.SilkHistoryGsAck).AppendUnread(msg));
    }

    /// <summary>
    /// 0xA31A {DWORD request, DWORD session, DWORD, DWORD, ...}: 0xB11B {DWORD, DWORD, ...} to the
    /// session, and the silk job completed in the one-by-one processor (0xB91F {request, 0xA0,
    /// the two DWORDs}, the session as queue metadata).
    /// </summary>
    private void OnMsg_A31A(Msg msg, uint dwRelayID, uint dwContext)
    {
        uint dwRequest = msg.ReadUInt32();
        uint dwSession = msg.ReadUInt32();
        uint dw1 = msg.ReadUInt32();
        uint dw2 = msg.ReadUInt32();
        SendToSession(dwSession, new Msg(ShardOpcodes.SilkHistoryGsAck).WriteUInt32(dw1).WriteUInt32(dw2).AppendUnread(msg));
        Msg result = new Msg(OneByOneResult) { SessionId = dwSession }.WriteUInt32(dwRequest).WriteByte(0xA0).WriteUInt32(dw1).WriteUInt32(dw2);
        _services.OneByOne.PostMsg(result);
    }

    /// <summary>
    /// OnSR_RELAY_MSG_SM_TO_GS (0x3D02) / OnSR_RELAY_OPEN_MARKET_SOLD_ITEM_NOTICE (0x3510):
    /// {DWORD JID, ...} to the user's game server.
    /// </summary>
    private void RelayToUserGameServer(Msg msg, ushort wOpcode, string function)
    {
        uint dwJID = msg.ReadUInt32();
        User? user = Users.FindUserByJID(dwJID);
        if (user == null)
        {
            Log.Printf(LogFlags.Notify, $"[{function}] RelayToUser not exist ({(int)dwJID})");
            msg.SkipRemaining();
            return;
        }
        SendToSession(user.LoginInfo.GameServerSession, new Msg(wOpcode).WriteUInt32(dwJID).AppendUnread(msg));
    }
}
