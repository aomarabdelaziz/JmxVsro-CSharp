using OpenVSRO.BSLib.DB;
using OpenVSRO.BSNet;
using OpenVSRO.GlobalManager.Jobs;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.GlobalManager;

// CServiceManagerProcess: control of the server bodies and shards (0x7005..0x7012, 0x7202,
// 0x7203, 0x7308) and the answers of the relayed requests.
public sealed partial class ServiceManagerProcess
{
    // 0x7005 / 0xA300: ping a body (0x6300); the answer has the round trip time.
    private void OnMsg_7005(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        ushort wBodyId = msg!.ReadUInt16();
        SMRelayParam param = new() { SessionId = msg.SessionId, Dw8 = (uint)Environment.TickCount, BodyId = wBodyId };
        if (!RelayWithParam(NewMsg(0x6300), wBodyId, param))
        {
            Msg reply = NewMsg(0xB005);
            reply.WriteByte(2);
            reply.WriteUInt16(param.BodyId);
            Send(param.SessionId, reply);
        }
    }

    private void OnMsg_A300(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        msg!.ReadByte();
        SMRelayParam? param = TakeParam(dwContext);
        if (param == null)
            return;
        uint dwElapsed = (uint)Environment.TickCount - param.Dw8;
        Msg reply = NewMsg(0xB005);
        reply.WriteByte(1);
        reply.WriteUInt16(param.BodyId);
        reply.WriteUInt32(dwElapsed);
        Send(param.SessionId, reply);
    }

    // 0x7006 / 0x7007 / 0x7308: launch, shut down or stop a body (0x6301 / 0x6302 to its
    // MachineManager, 0x631D to the body).
    private void RelayToMachineManager(Msg msg, ushort wRelayOpcode, ushort wReplyOpcode, string logText)
    {
        ushort wBodyId = msg.ReadUInt16();
        WriteLog(msg.SessionId, 13, $"{logText} : {wBodyId}");
        ServerBody? body = ServerArch.FindBody(wBodyId);
        if (body == null)
        {
            Msg fail = NewMsg(wReplyOpcode);
            fail.WriteByte(2);
            fail.WriteByte(4);
            fail.WriteUInt16(wBodyId);
            Send(msg.SessionId, fail);
            return;
        }
        SMRelayParam param = new() { SessionId = msg.SessionId, BodyId = wBodyId };
        Msg relay = NewMsg(wRelayOpcode);
        relay.WriteByte(body.ModuleId);
        if (!RelayWithParam(relay, body.Machine?.MachineManagerId ?? 0, param))
        {
            Msg reply = NewMsg(wReplyOpcode);
            reply.WriteByte(2);
            reply.WriteByte(3);
            reply.WriteUInt16(wBodyId);
            Send(msg.SessionId, reply);
        }
    }

    private void OnMsg_7006(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive) =>
        RelayToMachineManager(msg!, 0x6301, 0xB006, "Launch Server REQ");

    private void OnMsg_7007(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive) =>
        RelayToMachineManager(msg!, 0x6302, 0xB007, "Shutdown Server REQ");

    private void OnMsg_7308(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        ushort wBodyId = msg!.ReadUInt16();
        WriteLog(msg.SessionId, 13, $"Shutdown Server REQ : {wBodyId}");
        if (ServerArch.FindBody(wBodyId) == null)
        {
            Msg fail = NewMsg(0xB308);
            fail.WriteByte(2);
            fail.WriteByte(4);
            fail.WriteUInt16(wBodyId);
            Send(msg.SessionId, fail);
            return;
        }
        SMRelayParam param = new() { SessionId = msg.SessionId, BodyId = wBodyId };
        if (!RelayWithParam(NewMsg(0x631D), wBodyId, param))
        {
            Msg reply = NewMsg(0xB308);
            reply.WriteByte(2);
            reply.WriteByte(3);
            reply.WriteUInt16(wBodyId);
            Send(msg.SessionId, reply);
        }
    }

    // The answers 0xA301 / 0xA302 / 0xA31D {BYTE result, BYTE error when 2}.
    private void AnswerBodyCommand(Msg msg, uint dwContext, ushort wReplyOpcode)
    {
        byte byResult = msg.ReadByte();
        Msg reply = NewMsg(wReplyOpcode);
        if (byResult == 2)
        {
            byResult = msg.ReadByte();
            reply.WriteByte(2);
            reply.WriteByte(byResult);
        }
        else
        {
            reply.WriteByte(1);
        }
        SMRelayParam? param = TakeParam(dwContext);
        if (param == null)
            return;
        reply.WriteUInt16(param.BodyId);
        Send(param.SessionId, reply);
    }

    private void OnMsg_A301(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive) => AnswerBodyCommand(msg!, dwContext, 0xB006);

    private void OnMsg_A302(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive) => AnswerBodyCommand(msg!, dwContext, 0xB007);

    private void OnMsg_A31D(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive) => AnswerBodyCommand(msg!, dwContext, 0xB308);

    // 0x7008 / 0xA303: service mode of a body (0x6303).
    private void OnMsg_7008(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        byte byOperation = msg!.ReadByte();
        ushort wBodyId = msg.ReadUInt16();
        WriteLog(msg.SessionId, 13, $"Operate Service REQ : operation[{byOperation}], server_id[{wBodyId}]");
        if (ServerArch.FindBody(wBodyId) == null)
        {
            Msg fail = NewMsg(0xB008);
            fail.WriteByte(2);
            fail.WriteByte(2);
            fail.WriteByte(byOperation);
            fail.WriteUInt16(wBodyId);
            Send(msg.SessionId, fail);
            return;
        }
        SMRelayParam param = new() { SessionId = msg.SessionId, Dw8 = byOperation, BodyId = wBodyId };
        Msg relay = NewMsg(0x6303);
        relay.WriteByte(byOperation);
        if (!RelayWithParam(relay, wBodyId, param))
        {
            Msg reply = NewMsg(0xB008);
            reply.WriteByte(2);
            reply.WriteByte(1);
            reply.WriteByte(byOperation);
            reply.WriteUInt16(wBodyId);
            Send(msg.SessionId, reply);
        }
    }

    private void OnMsg_A303(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        byte byResult = msg!.ReadByte();
        byte byCheck = msg.ReadByte();
        msg.ReadByte();         // mode
        SMRelayParam? param = TakeParam(dwContext);
        if (param == null)
            return;
        Msg reply = NewMsg(0xB008);
        reply.WriteByte(byResult);
        reply.WriteByte(byCheck);
        reply.WriteByte((byte)param.Dw8);
        reply.WriteUInt16(param.BodyId);
        Send(param.SessionId, reply);
    }

    // 0x7009 / 0xA304: status of a body in service (0x6304).
    private void OnMsg_7009(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        ushort wBodyId = msg!.ReadUInt16();
        ServerBody? body = ServerArch.FindBody(wBodyId);
        if (body == null || body.State != 5)
        {
            Msg fail = NewMsg(0xB009);
            fail.WriteByte(2);
            fail.WriteByte(1);
            fail.WriteUInt16(wBodyId);
            Send(msg.SessionId, fail);
            return;
        }
        SMRelayParam param = new() { SessionId = msg.SessionId, BodyId = wBodyId };
        if (!RelayWithParam(NewMsg(0x6304), wBodyId, param))
        {
            Msg reply = NewMsg(0xB009);
            reply.WriteByte(2);
            reply.WriteByte(2);
            reply.WriteUInt16(wBodyId);
            Send(msg.SessionId, reply);
        }
    }

    private void OnMsg_A304(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        byte byResult = msg!.ReadByte();
        SMRelayParam? param = TakeParam(dwContext);
        if (param == null)
        {
            msg.SkipRemaining();
            return;
        }
        Msg reply = NewMsg(0xB009);
        if (byResult == 2)
        {
            reply.WriteByte(2);
            reply.WriteByte(3);
            reply.WriteUInt16(param.BodyId);
        }
        else
        {
            reply.WriteByte(1);
            reply.WriteUInt16(param.BodyId);
            reply.WriteBytes(msg.UnreadSpan);
        }
        Send(param.SessionId, reply);
        msg.SkipRemaining();
    }

    // 0x7202 / 0xA307: 0x6307 to every GatewayServer.
    private void OnMsg_7202(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        CertModule? gateway = ServerArch.FindModuleByName("GatewayServer");
        foreach (ServerBody body in ServerArch.Bodies ?? [])
        {
            if (body.Module != gateway)
                continue;
            SMRelayParam param = new() { SessionId = msg!.SessionId, BodyId = body.Id };
            if (!RelayWithParam(NewMsg(0x6307), body.Id, param))
            {
                Msg reply = NewMsg(0xB202);
                reply.WriteUInt16(body.Id);
                reply.WriteByte(2);
                Send(msg.SessionId, reply);
            }
        }
    }

    private void OnMsg_A307(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        SMRelayParam? param = TakeParam(dwContext);
        if (param == null)
            return;
        Msg reply = NewMsg(0xB202);
        reply.WriteUInt16(param.BodyId);
        reply.WriteByte(1);
        Send(param.SessionId, reply);
    }

    // 0x7203: a request for a body, {WORD body, WORD opcode, data}; relayed as <opcode>
    // {DWORD account, string account name, data}. The answers go through OnUnhandledAnswer.
    private void OnMsg_7203(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        ushort wBodyId = msg!.ReadUInt16();
        ushort wOpcode = msg.ReadUInt16();
        SMUser? user = FindUser(msg.SessionId);
        if (user == null)
        {
            // The original asserted (requests come from logged-in SMCs only).
            msg.SkipRemaining();
            return;
        }
        Msg relay = NewMsg(wOpcode);
        relay.WriteUInt32(user.Id);
        relay.WriteString(user.UserId);
        relay.WriteBytes(msg.UnreadSpan);
        SMRelayParam param = new() { SessionId = msg.SessionId, Dw8 = wOpcode, BodyId = wBodyId };
        if (RelayWithParam(relay, wBodyId, param))
        {
            msg.SkipRemaining();
            return;
        }
        Msg reply = NewMsg(0xB203);
        reply.WriteByte(2);
        reply.WriteUInt16(wBodyId);
        reply.WriteUInt16(wOpcode);
        Send(param.SessionId, reply);
        msg.SkipRemaining();
    }

    // 0x7010 / 0xA310: shard name (type 0) or user limit; 0x6310 to the GlobalManager's
    // parent, whose answer is passed to the bodies certified here (0x2311) and to every SMC.
    // The relay's context is the SMC session.
    private void OnMsg_7010(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        ushort wShardId = msg!.ReadUInt16();
        byte byType = msg.ReadByte();
        ServerBody self = ServerArch.SelfBody!;
        if (byType == 0)
        {
            string name = msg.ReadString();
            int nLen = Ansi.Encoding.GetByteCount(name);
            if (nLen > 16)
            {
                Log.Printf(0x1000000, $"Changing Shard Name is Failed (length:{nLen})");
                SendShardSettingFailure(msg.SessionId);
                return;
            }
            CertShard? shard = ServerArch.FindShard(wShardId);
            if (shard == null)
            {
                SendShardSettingFailure(msg.SessionId);
                return;
            }
            WriteLog(msg.SessionId, 13, $"Change Shard Name {shard.Id} : {shard.Name} -> {name}");
            Msg relay = NewMsg(0x6310);
            relay.WriteUInt16(wShardId);
            relay.WriteByte(byType);
            relay.WriteString(name);
            if (Process?.RelayMsgToBody(relay, self.ParentId, 0, 0, msg.SessionId) != true)
                SendShardSettingFailure(msg.SessionId);
            return;
        }
        ushort wMaxUser = msg.ReadUInt16();
        CertShard? target = ServerArch.FindShard(wShardId);
        if (target != null)
        {
            WriteLog(msg.SessionId, 13, $"Change Shard Max User {target.Id}[{target.Name}] : {target.MaxUser} -> {wMaxUser}");
            Msg relay = NewMsg(0x6310);
            relay.WriteUInt16(wShardId);
            relay.WriteByte(byType);
            relay.WriteUInt16(wMaxUser);
            if (Process?.RelayMsgToBody(relay, self.ParentId, 0, 0, msg.SessionId) == true)
                return;
        }
        SendShardSettingFailure(msg.SessionId);
    }

    private static void SendShardSettingFailure(uint dwSessionId)
    {
        Msg reply = NewMsg(0xB010);
        reply.WriteByte(2);
        Send(dwSessionId, reply);
    }

    // Sends a new message to every body certified here except this one.
    private static void SendToChildBodies(Func<Msg> build)
    {
        ServerBody self = ServerArch.SelfBody!;
        foreach (ServerBody body in ServerArch.Bodies ?? [])
        {
            if (body == self || body.ParentId != self.Id)
                continue;
            ServerArch.SendToBody(body.Id, build());
        }
    }

    private void OnMsg_A310(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        byte byResult = msg!.ReadByte();
        if (byResult == 2)
        {
            SendShardSettingFailure(dwContext);
            return;
        }
        ushort wShardId = msg.ReadUInt16();
        byte byType = msg.ReadByte();
        CertShard? shard = ServerArch.FindShard(wShardId);
        if (shard == null)
        {
            msg.SkipRemaining();
            SendShardSettingFailure(dwContext);
            return;
        }
        Msg reply = NewMsg(0xB010);
        reply.WriteByte(1);
        reply.WriteUInt16(wShardId);
        reply.WriteByte(byType);
        if (byType != 0)
        {
            ushort wMaxUser = msg.ReadUInt16();
            shard.MaxUser = wMaxUser;
            SendToChildBodies(() =>
            {
                Msg m = NewMsg(0x2311);
                m.WriteUInt16(wShardId);
                m.WriteByte(byType);
                m.WriteUInt16(wMaxUser);
                return m;
            });
            reply.WriteUInt16(wMaxUser);
        }
        else
        {
            string name = msg.ReadString();
            // The original asserted names of 32 bytes and more and copied into the 32-byte field.
            shard.Name = name;
            string stored = shard.Name;
            SendToChildBodies(() =>
            {
                Msg m = NewMsg(0x2311);
                m.WriteUInt16(wShardId);
                m.WriteByte(byType);
                m.WriteString(stored);
                return m;
            });
            reply.WriteString(stored);
        }
        BroadcastToUsers(reply);
    }

    private void OnMsg_A312(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive) => msg?.SkipRemaining();

    // 0x7011 / 0x7012: shard service types (_ShardService of the division DB).
    private void OnMsg_7011(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        ushort wShardId = msg!.ReadUInt16();
        byte byType = msg.ReadByte();
        WriteLog(msg.SessionId, 13, $"Change Shard Service Type : {wShardId}, {byType}");
        if (NewQuery().ExecuteFormat($"update _ShardService set ServiceType = {byType} where ShardID = {wShardId}") < 0)
        {
            Msg fail = NewMsg(0xB011);
            fail.WriteByte(2);
            Send(msg.SessionId, fail);
            return;
        }
        CertModule? gateway = ServerArch.FindModuleByName("GatewayServer");
        foreach (ServerBody body in ServerArch.Bodies ?? [])
        {
            if (body.Module != gateway)
                continue;
            Msg relay = NewMsg(0x6312);
            relay.WriteUInt16(wShardId);
            Process?.RelayMsgToBody(relay, body.Id, 0, 0, 0);
        }
        Msg reply = NewMsg(0xB011);
        reply.WriteByte(1);
        reply.WriteUInt16(wShardId);
        reply.WriteByte(byType);
        BroadcastToUsers(reply);
    }

    // Each row {WORD shard, BYTE type} as BYTE 1 and the row.
    private void OnMsg_7012(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        Msg reply = NewMsg(0xB012);
        reply.WriteByte(1);
        DBQuery query = NewQuery(3);
        query.Trigger = q =>
        {
            if (!q.RowFetched)
            {
                Array.Clear(q.Buffer);
                return true;
            }
            reply.WriteByte(1);
            reply.WriteBytes(q.Buffer.AsSpan(q.BufferOffset, 3));
            return true;
        };
        if (query.ExecuteFormat("select * from _ShardService") >= 0)
        {
            reply.WriteByte(0);
        }
        else
        {
            reply = NewMsg(0xB012);
            reply.WriteByte(2);
        }
        Send(msg!.SessionId, reply);
    }
}
