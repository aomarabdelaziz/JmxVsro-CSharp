using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.GlobalManager.Smc;

// Shard settings: name and user limit (through the certification server) and service types.
public sealed partial class ServiceManager
{
    private const byte ShardSettingName = 0;
    private const int MaxShardNameBytes = 16;

    private void RegisterShardHandlers()
    {
        OnRequest(0x7010, OnChangeShardSetting);
        OnAnswer(0xA310, OnShardSettingAnswer);
        OnAnswer(0xA312, (msg, _) => msg.SkipRemaining());
        OnRequest(0x7011, OnChangeShardServiceType);
        OnRequest(0x7012, OnQueryShardServiceTypes);
    }

    /// <summary>
    /// 0x7010 {WORD shard, BYTE setting, name or WORD user limit}: 0x6310 to this server's parent
    /// (the certification server). The relay's context is the SMC session itself.
    /// </summary>
    private void OnChangeShardSetting(Msg msg)
    {
        ushort shardId = msg.ReadUInt16();
        byte setting = msg.ReadByte();
        Msg relay = new Msg(0x6310).WriteUInt16(shardId).WriteByte(setting);
        CertShard? shard = ServerArch.FindShard(shardId);
        if (setting == ShardSettingName)
        {
            string name = msg.ReadString();
            int length = Ansi.Encoding.GetByteCount(name);
            if (length > MaxShardNameBytes)
            {
                Log.Warning($"Changing Shard Name is Failed (length:{length})");
                shard = null;
            }
            else if (shard is not null)
            {
                Audit(msg.SessionId, SmcLogType.ServerControl, $"Change Shard Name {shard.Id} : {shard.Name} -> {name}");
                relay.WriteString(name);
            }
        }
        else
        {
            ushort maxUsers = msg.ReadUInt16();
            if (shard is not null)
            {
                Audit(msg.SessionId, SmcLogType.ServerControl, $"Change Shard Max User {shard.Id}[{shard.Name}] : {shard.MaxUser} -> {maxUsers}");
                relay.WriteUInt16(maxUsers);
            }
        }

        if (shard is null || !_main.RelayMsgToBody(relay, ServerArch.SelfBody!.ParentId, 0, 0, msg.SessionId))
            SendShardSettingFailure(msg.SessionId);
    }

    /// <summary>
    /// 0xA310 {BYTE result, WORD shard, BYTE setting, name or WORD limit}: the shard is changed
    /// here, told to the servers certified here (0x2311) and to every SMC (0xB010).
    /// </summary>
    private void OnShardSettingAnswer(Msg msg, uint smcSession)
    {
        if (msg.ReadByte() == 2)
        {
            SendShardSettingFailure(smcSession);
            return;
        }
        ushort shardId = msg.ReadUInt16();
        byte setting = msg.ReadByte();
        if (ServerArch.FindShard(shardId) is not { } shard)
        {
            msg.SkipRemaining();
            SendShardSettingFailure(smcSession);
            return;
        }

        Msg reply = new Msg(0xB010).WriteByte(1).WriteUInt16(shardId).WriteByte(setting);
        if (setting != ShardSettingName)
        {
            ushort maxUsers = msg.ReadUInt16();
            shard.MaxUser = maxUsers;
            SendToChildBodies(() => new Msg(0x2311).WriteUInt16(shardId).WriteByte(setting).WriteUInt16(maxUsers));
            reply.WriteUInt16(maxUsers);
        }
        else
        {
            // The original asserted names of 32 bytes and more; the field keeps what fits.
            shard.Name = msg.ReadString();
            string stored = shard.Name;
            SendToChildBodies(() => new Msg(0x2311).WriteUInt16(shardId).WriteByte(setting).WriteString(stored));
            reply.WriteString(stored);
        }
        BroadcastToConsoles(reply);
    }

    private static void SendShardSettingFailure(uint sessionId) => Send(sessionId, new Msg(0xB010).WriteByte(2));

    // A new message to every body certified by this server.
    private static void SendToChildBodies(Func<Msg> create)
    {
        ServerBody self = ServerArch.SelfBody!;
        foreach (ServerBody body in ServerArch.Bodies ?? [])
        {
            if (body != self && body.ParentId == self.Id)
                ServerArch.SendToBody(body.Id, create());
        }
    }

    /// <summary>
    /// 0x7011 {WORD shard, BYTE type}: _ShardService (division DB); every GatewayServer reloads
    /// it (0x6312) and every SMC gets 0xB011 {1, shard, type}; {2} when the update fails.
    /// </summary>
    private void OnChangeShardServiceType(Msg msg)
    {
        ushort shardId = msg.ReadUInt16();
        byte type = msg.ReadByte();
        Audit(msg.SessionId, SmcLogType.ServerControl, $"Change Shard Service Type : {shardId}, {type}");
        if (DivisionQuery().ExecuteFormat($"update _ShardService set ServiceType = {type} where ShardID = {shardId}") < 0)
        {
            Send(msg.SessionId, new Msg(0xB011).WriteByte(2));
            return;
        }
        CertModule? gateway = ServerArch.FindModuleByName("GatewayServer");
        foreach (ServerBody body in ServerArch.Bodies ?? [])
        {
            if (body.Module == gateway)
                _main.RelayMsgToBody(new Msg(0x6312).WriteUInt16(shardId), body.Id, 0, 0, 0);
        }
        BroadcastToConsoles(new Msg(0xB011).WriteByte(1).WriteUInt16(shardId).WriteByte(type));
    }

    /// <summary>0x7012: the service types, 0xB012 {1, (1, WORD shard, BYTE type)..., 0} or {2}.</summary>
    private static void OnQueryShardServiceTypes(Msg msg)
    {
        Msg reply = new Msg(0xB012).WriteByte(1);
        var query = DivisionQuery(3);
        query.Trigger = q =>
        {
            if (!q.RowFetched)
            {
                Array.Clear(q.Buffer);
                return true;
            }
            reply.WriteByte(1).WriteBytes(q.Buffer.AsSpan(q.BufferOffset, 3));
            return true;
        };
        if (query.ExecuteFormat("select * from _ShardService") >= 0)
            reply.WriteByte(0);
        else
            reply = new Msg(0xB012).WriteByte(2);
        Send(msg.SessionId, reply);
    }
}
