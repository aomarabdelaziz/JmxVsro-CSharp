using OpenVSRO.BSNet;
using OpenVSRO.GlobalManager.Users;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.GlobalManager.Billing;

/// <summary>
/// The protocol of the standard billing server (CStandardBillingMgr).
/// </summary>
/// <remarks>
/// This server certifies itself (0x2001) and the billing server answers 0x4001; then the logged-in
/// users are sent (0x8007, unless the billing server does not want them) and a heartbeat
/// (0x2003 / 0x4003) runs every 30 s, with a reconnect 10 s after a lost connection. Logins,
/// logouts and the other user events are forwarded; the billing server's answers go back to the
/// AgentServers and shard managers.
/// </remarks>
public sealed class StandardBillingManager : BillingServerConnection
{
    // "아~~ 큰일이다.. OverlapJob 정보가 없다.. ㅠㅠ": the user of the billing answer is not logged in.
    private const string NoUser = "아~~ 큰일이다.. OverlapJob 정보가 없다.. ㅠㅠ";
    private const int UsersPerListPacket = 90;

    private bool _noActiveUserList;

    public StandardBillingManager(ServerProcessBase owner, ContentUserRegistry users) : base(owner, users)
    {
        SetHandler(0x4001, OnCertifyAck);
        SetHandler(0x4002, OnLoginAck);
        SetHandler(0x4003, _ => DeactivateTimer(HeartBeatAckTimer));
        SetHandler(0x8004, packet => OnBillingChanged(packet, kind: 2, store: true));
        SetHandler(0x8005, packet => OnBillingChanged(packet, kind: 1, store: false));
        SetHandler(0x4006, OnUserInfoAck);
        SetHandler(0x8009, OnBillingEnded);
        SetHandler(0x200B, OnOnlineStatusReq);
    }

    public override string Name => "standard billing server";

    // ---------------------------------------------------------------------------------------
    // Life cycle

    public override bool Initialize(BillingSettings settings)
    {
        if (!base.Initialize(settings))
        {
            BillingLog(Log.FatalFlags, "Failed To Initialize!");
            return false;
        }
        TimerIndex[HeartBeatTimer] = CreateTimer(30000);
        TimerIndex[HeartBeatAckTimer] = CreateTimer(3000);
        TimerIndex[ReconnectTimer] = CreateTimer(10000);
        return true;
    }

    public override bool Start()
    {
        if (!ResumeWorker())
        {
            BillingLog(Log.FatalFlags, "Failed m_pEventNotifier->ResumeTask()!");
            return false;
        }
        if (!Connect())
        {
            BillingLog(Log.FatalFlags, "Failed ActivateNetwork()!");
            return false;
        }
        return true;
    }

    public override void Stop()
    {
        State = StateStopping;
        DeactivateTimer(HeartBeatTimer);
        DeactivateTimer(HeartBeatAckTimer);
        DeactivateTimer(ReconnectTimer);
        CloseSession();
        SuspendWorker();
        State = StateIdle;
    }

    // ---------------------------------------------------------------------------------------
    // Requests of the main process

    /// <summary>0x2002 {JID, IP, content, shard, MAC}; the answer (0x4002) comes later.</summary>
    public override BillingDecision UserLoggedIn(ContentUser user)
    {
        BillingPacket packet = new() { Opcode = 0x2002 };
        packet.WriteUInt32(user.JID);
        packet.WriteUInt32(user.IP);
        packet.WriteUInt32(user.ContentId);
        packet.WriteUInt32(user.ShardId);
        packet.WriteString(user.MAC);
        SendPacket(packet);
        return BillingDecision.Pending;
    }

    /// <summary>0x8008 {1, JID} or {2, WORD count, JIDs}.</summary>
    public override void UsersLoggedOut(ReadOnlySpan<uint> jids, bool single)
    {
        BillingPacket packet = new() { Opcode = 0x8008 };
        if (single)
        {
            packet.WriteByte(1);
            packet.WriteUInt32(jids[0]);
        }
        else
        {
            packet.WriteByte(2);
            packet.WriteUInt16((ushort)jids.Length);
            foreach (uint jid in jids)
                packet.WriteUInt32(jid);
        }
        SendPacket(packet);
    }

    public override void ShardUsersAdded() => SendActiveUserList();

    /// <summary>0x2006 {JID} of a logged-in user; the answer (0x4006) comes later.</summary>
    public override BillingDecision RequestUserInfo(uint jid)
    {
        if (Users.Find(jid) is not null)
        {
            BillingPacket packet = new() { Opcode = 0x2006 };
            packet.WriteUInt32(jid);
            SendPacket(packet);
        }
        return BillingDecision.Pending;
    }

    /// <summary>0x800A {DWORD, BYTE, DWORD}.</summary>
    public override BillingDecision ForwardUserEvent(uint first, uint second, uint third)
    {
        BillingPacket packet = new() { Opcode = 0x800A };
        packet.WriteUInt32(first);
        packet.WriteByte((byte)second);
        packet.WriteUInt32(third);
        SendPacket(packet);
        return BillingDecision.Pending;
    }

    // ---------------------------------------------------------------------------------------
    // Worker events: timers and the connection

    protected override void OnTimer(uint index)
    {
        switch ((int)index)
        {
            case HeartBeatTimer:
                SendHeartBeat();
                break;
            case HeartBeatAckTimer:
                BillingLog(Log.WarningFlags, "Heartbeat Timeout!");
                DeactivateTimer(HeartBeatTimer);
                DeactivateTimer(HeartBeatAckTimer);
                CloseSession();
                if (State != StateStopping)
                    ActivateTimer(ReconnectTimer);
                break;
            case ReconnectTimer:
                if (State == StateIdle && !Connect())
                    BillingLog(Log.FatalFlags, "Failed ActivateNetwork()!");
                break;
        }
    }

    /// <summary>"Session Established!", then 0x2001 {DWORD 103}.</summary>
    protected override void OnConnected()
    {
        DeactivateTimer(ReconnectTimer);
        State = StateConnected;
        BillingPacket packet = new() { Opcode = 0x2001 };
        packet.WriteUInt32(103);
        SendPacket(packet);
        BillingLog(Log.NotifyFlags, "Session Established!");
    }

    protected override void OnDisconnected()
    {
        int state = State;
        BillingLog(Log.FatalFlags, state is StateActivated or StateConnected
            ? "Billing Server Session Closed!"
            : "Failed To Connect Billing Server!");
        if (state == StateStopping)
            return;
        State = StateIdle;
        DeactivateTimer(HeartBeatTimer);
        DeactivateTimer(HeartBeatAckTimer);
        ActivateTimer(ReconnectTimer);
    }

    // 0x2003 {BYTE 0}, then the answer timer.
    private void SendHeartBeat()
    {
        BillingPacket packet = new() { Opcode = 0x2003 };
        packet.WriteByte(0);
        SendPacket(packet);
        ActivateTimer(HeartBeatAckTimer);
    }

    // ---------------------------------------------------------------------------------------
    // Packets of the billing server (main process thread)

    /// <summary>0x4001 {BYTE result, BYTE no user list}: activated, or stopped when refused.</summary>
    private void OnCertifyAck(BillingPacket packet)
    {
        byte result = packet.ReadByte();
        if (result != 0)
        {
            packet.Skip(1);
            Stop();
            BillingLog(Log.FatalFlags, $"Billing server refused the certification ({result})");
            return;
        }
        _noActiveUserList = packet.ReadByte() == 1;
        State = StateActivated;
        BillingLog(Log.NotifyFlags, "Service Activated");
        SendActiveUserList();
        SendHeartBeat();
        ActivateTimer(HeartBeatTimer);
    }

    /// <summary>
    /// 0x4002 {JID, BYTE result[, BYTE]}: 0xA201 to the AgentServer of the login
    /// ({JID, 1, address kind, WORD play time} or {JID, 2, 6}); a refused user is removed.
    /// </summary>
    private void OnLoginAck(BillingPacket packet)
    {
        uint jid = packet.ReadUInt32();
        byte result = packet.ReadByte();
        if (Users.Find(jid) is not { } user)
        {
            BillingLog(Log.FatalFlags, NoUser);
            return;
        }

        Msg reply = new Msg(GlobalOpcodes.UserLoginAck).WriteUInt32(jid);
        if (result != 0)
        {
            packet.Skip(1);
            reply.WriteByte(2).WriteByte((byte)LoginRefusal.BillingRefused);
            Users.Unregister(jid);
        }
        else
        {
            user.BillingState = 1;
            reply.WriteByte(1).WriteByte((byte)user.AddressKind).WriteUInt16(user.PlayTime.EarlierSeconds);
        }
        Owner.SendRelayReply(user.RequestSessionId, user.RequestRelayId, reply);
    }

    /// <summary>
    /// 0x8004 / 0x8005 {JID, BYTE, DWORD}: 0x6902 {JID, kind, BYTE, DWORD} to the user's
    /// AgentServer; 0x8004 also stores the values.
    /// </summary>
    private void OnBillingChanged(BillingPacket packet, byte kind, bool store)
    {
        uint jid = packet.ReadUInt32();
        byte billingKind = packet.ReadByte();
        uint value = packet.ReadUInt32();
        if (Users.Find(jid) is not { } user)
            return;
        if (store)
        {
            user.BillingKind = billingKind;
            user.BillingValue = value;
        }
        Owner.RelayMsgToBody(new Msg(0x6902).WriteUInt32(jid).WriteByte(kind).WriteByte(billingKind).WriteUInt32(value),
                             user.AgentBodyId, 0, 0, 0);
    }

    /// <summary>
    /// 0x4006: 0xA900 to the AgentServer of the request, then 0x6905 (ended) or 0x6902 (changed)
    /// to the AgentServer and 0x6903 to the shard manager.
    /// </summary>
    private void OnUserInfoAck(BillingPacket packet)
    {
        uint jid = packet.ReadUInt32();
        byte ended = packet.ReadByte();
        if (Users.Find(jid) is not { } user)
        {
            BillingLog(Log.FatalFlags, NoUser);
            return;
        }

        Msg reply = new Msg(GlobalOpcodes.BillingInfoAck).WriteUInt32(jid).WriteByte(ended);
        if (ended != 0)
        {
            reply.WriteByte(packet.ReadByte());
            Owner.SendRelayReply(user.RequestSessionId, user.RequestRelayId, reply);
            Owner.RelayMsgToBody(new Msg(0x6905).WriteUInt32(jid), user.AgentBodyId, 0, 0, 0);
            return;
        }

        byte type = packet.ReadByte();
        byte billingKind = packet.ReadByte();
        uint value = packet.ReadUInt32();
        byte extra = packet.ReadByte();
        reply.WriteByte(type).WriteByte(billingKind).WriteUInt32(value).WriteUInt32(extra);
        Owner.SendRelayReply(user.RequestSessionId, user.RequestRelayId, reply);

        if (type != 1)
        {
            Owner.RelayMsgToBody(new Msg(0x6902).WriteUInt32(jid).WriteByte(0).WriteByte(billingKind).WriteUInt32(value),
                                 user.AgentBodyId, 0, 0, 0);
        }
        user.BillingKind = billingKind;
        user.BillingValue = value;
        user.BillingSinceTick = (uint)Environment.TickCount;
        user.BillingExtra = extra;
        user.BillingState = 2;
        if (extra != 0 && ServerArch.FindShard(user.ShardId) is { } shard)
            Owner.RelayMsgToBody(new Msg(0x6903).WriteUInt32(jid).WriteUInt32(extra), shard.ManagerId, 0, 0, 0);
    }

    /// <summary>0x8009 {JID, BYTE}: 0x6905 {JID} to the user's AgentServer.</summary>
    private void OnBillingEnded(BillingPacket packet)
    {
        uint jid = packet.ReadUInt32();
        packet.Skip(1);
        if (Users.Find(jid) is { } user)
            Owner.RelayMsgToBody(new Msg(0x6905).WriteUInt32(jid), user.AgentBodyId, 0, 0, 0);
    }

    /// <summary>0x200B {JID}: 0x400B {JID, 0, IP, content, shard, MAC} or {JID, 1}.</summary>
    private void OnOnlineStatusReq(BillingPacket packet)
    {
        uint jid = packet.ReadUInt32();
        BillingPacket answer = new() { Opcode = 0x400B };
        answer.WriteUInt32(jid);
        if (Users.Find(jid) is { } user)
        {
            answer.WriteByte(0);
            answer.WriteUInt32(user.IP);
            answer.WriteUInt32(user.ContentId);
            answer.WriteUInt32(user.ShardId);
            answer.WriteString(user.MAC);
        }
        else
        {
            answer.WriteByte(1);
        }
        SendPacket(answer);
    }

    /// <summary>The logged-in users in 0x8007 packets of up to 90 users.</summary>
    private void SendActiveUserList()
    {
        if (_noActiveUserList)
            return;
        MassiveMsg list = new(MassiveMode.Write);
        Users.WriteBillingUserList(list);
        list.BeginRead();
        ushort left = list.ReadUInt16();
        BillingPacket packet = new();
        while (left != 0)
        {
            ushort count = Math.Min(left, (ushort)UsersPerListPacket);
            packet.Reset();
            packet.Opcode = 0x8007;
            packet.WriteUInt16(count);
            for (int i = 0; i < count; i++)
            {
                uint ip = list.ReadUInt32();
                uint jid = list.ReadUInt32();
                uint content = list.ReadUInt32();
                uint shard = list.ReadUInt32();
                byte billingKind = list.ReadByte();
                uint extra = list.ReadUInt32();
                uint elapsed = list.ReadUInt32();
                string mac = GmUtil.ReadMassiveString(list);
                packet.WriteUInt32(jid);
                packet.WriteUInt32(ip);
                packet.WriteUInt32(content);
                packet.WriteUInt32(shard);
                packet.WriteByte(billingKind);
                packet.WriteUInt32(extra);
                packet.WriteUInt32(elapsed);
                packet.WriteString(mac);
            }
            SendPacket(packet);
            BillingLog(Log.NotifyFlags, $"RefreshActiveUserList Sent!! [Data Size: {packet.Size}Bytes]");
            left -= count;
        }
        list.ReleaseMsgs();
    }
}
