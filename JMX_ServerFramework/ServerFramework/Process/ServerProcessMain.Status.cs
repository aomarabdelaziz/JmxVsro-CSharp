using OpenVSRO.BSNet;

namespace OpenVSRO.ServerFramework;

// Body states and cord statuses (0x2005 / 0x6005), the service mode (0x6300 / 0x6303) and shard
// changes (0x2311).
//
// The status lists are framed: BYTE flags (1: bodies, 2: cords), then per list
// 0, {1, entry}..., 2.
public partial class ServerProcessMain
{
    /// <summary>
    /// 0x2005 (massive) {flags, [0, {1, WORD body, int state}..., 2], [0, {1, DWORD cord,
    /// DWORD status}..., 2]}: states of other bodies and statuses of cords that do not touch
    /// this server; passed on to the notify targets except the sender.
    /// </summary>
    private void OnServerStatus(MassiveMsg? massive)
    {
        ServerBody? self = ServerArch.SelfBody;
        if (self == null || massive == null)
            return;

        byte bFlags = massive.ReadByte();
        if ((bFlags & 1) != 0)
        {
            massive.ReadByte();
            // The next mark is read before an entry is applied.
            for (byte bMark = massive.ReadByte(); bMark != 2;)
            {
                ushort wBodyId = massive.ReadUInt16();
                int nState = massive.ReadInt32();
                bMark = massive.ReadByte();
                if (wBodyId != self.Id)
                    ServerArch.SetBodyStateAndBroadcast(nState, wBodyId, massive.SessionId);
            }
        }
        if ((bFlags & 2) != 0)
        {
            massive.ReadByte();
            for (byte bMark = massive.ReadByte(); bMark != 2;)
            {
                uint dwCordId = massive.ReadUInt32();
                uint dwStatus = massive.ReadUInt32();
                bMark = massive.ReadByte();
                ServerCord? cord = ServerArch.FindCordById(dwCordId);
                if (cord != null && cord.ToId != self.Id && cord.FromId != self.Id)
                    ServerArch.UpdateCordStatusAndNotify(dwCordId, dwStatus, massive.SessionId);
            }
        }
    }

    /// <summary>0x6005 (massive): query of body states and cord statuses; answered with 0x2005 (unknown entries with 0).</summary>
    private void OnServerStatusQuery(MassiveMsg? massive)
    {
        if (massive == null)
            return;
        MassiveMsg reply = new(MassiveMode.Write) { Opcode = FrameworkOpcodes.ServerStatus };
        byte bFlags = massive.ReadByte();
        reply.WriteByte(bFlags);
        if ((bFlags & 1) != 0)
        {
            massive.ReadByte();
            reply.WriteByte(0);
            while (massive.ReadByte() != 2)
            {
                ushort wBodyId = massive.ReadUInt16();
                reply.WriteByte(1).WriteUInt16(wBodyId).WriteInt32(ServerArch.FindBody(wBodyId)?.State ?? 0);
            }
            reply.WriteByte(2);
        }
        if ((bFlags & 2) != 0)
        {
            massive.ReadByte();
            reply.WriteByte(0);
            while (massive.ReadByte() != 2)
            {
                uint dwCordId = massive.ReadUInt32();
                reply.WriteByte(1).WriteUInt32(dwCordId).WriteUInt32(ServerArch.FindCordById(dwCordId)?.Status ?? 0);
            }
            reply.WriteByte(2);
        }
        reply.SendTo(massive.SessionId, false);
    }

    /// <summary>0x6300 (relayed): answered with 0xA300 {1}.</summary>
    private void OnPing(Msg msg, uint dwRelayId) =>
        SendRelayReply(msg.SessionId, dwRelayId, FrameworkMessages.Byte(FrameworkOpcodes.PingAck, 1));

    /// <summary>
    /// 0x6303 {BYTE mode} (relayed): mode 1 → running, mode 2 → standby when
    /// <see cref="CheckModeChange"/> allows it; answered with 0xA303 {result, check, mode}.
    /// </summary>
    private void OnModeChange(Msg msg, uint dwRelayId)
    {
        byte byMode = msg.ReadByte();
        byte bCheck = CheckModeChange(byMode);
        byte bResult = 2;
        if (bCheck == 0)
        {
            if (byMode == 1)
                ServerApp.Current!.SetServerState(ServerState.Running);
            else if (byMode == 2)
                ServerApp.Current!.SetServerState(ServerState.Standby);
            bResult = 1;
        }
        Msg reply = new Msg(FrameworkOpcodes.ModeChangeAck).WriteByte(bResult).WriteByte(bCheck).WriteByte(byMode);
        SendRelayReply(msg.SessionId, dwRelayId, reply);
    }

    /// <summary>
    /// 0x2311 {WORD shard, BYTE type, string name | WORD max user}: a shard's name (type 0) or
    /// maximum of users changed; passed on to the bodies this server certifies.
    /// </summary>
    private void OnShardChanged(Msg msg)
    {
        ushort wShardId = msg.ReadUInt16();
        byte bType = msg.ReadByte();
        Msg change = new Msg(FrameworkOpcodes.ShardChanged).WriteUInt16(wShardId).WriteByte(bType);
        if (bType == 0)
        {
            string name = msg.ReadString();
            if (ServerArch.FindShard(wShardId) is not { } shard)
                return;
            Log.Notify($"shard [{shard.Id}] name changed : {shard.Name} -> {name}");
            shard.Name = name;
            change.WriteString(name);
        }
        else
        {
            ushort wMaxUser = msg.ReadUInt16();
            if (ServerArch.FindShard(wShardId) is not { } shard)
                return;
            Log.Notify($"shard [{shard.Name}] max user changed : {shard.MaxUser} -> {wMaxUser}");
            shard.MaxUser = wMaxUser;
            change.WriteUInt16(wMaxUser);
        }

        ServerBody self = ServerArch.SelfBody!;
        foreach (ServerBody body in ServerArch.Bodies ?? [])
        {
            if (body != self && body.ParentId == self.Id)
                ServerArch.SendToBody(body.Id, change);
        }
    }
}
