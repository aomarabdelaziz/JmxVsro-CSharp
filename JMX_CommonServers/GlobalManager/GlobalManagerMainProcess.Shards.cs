using OpenVSRO.BSNet;
using OpenVSRO.GlobalManager.Jobs;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.GlobalManager;

// Requests of the shards and other servers: character names and changes, punishments,
// broadcasts, module versions and the silk history.
public sealed partial class GlobalManagerMainProcess
{
    /// <summary>0x620B: a character name check (division DB, job).</summary>
    private void OnCheckCharName(Msg msg, uint relayId) =>
        SendOverlapJob(CheckCharacterNameJob.Create(Owner, msg, relayId), null);

    /// <summary>
    /// 0x620E / 0x620F / 0x6210 {WORD shard, JID, name[, new name]}: a character was created,
    /// deleted or renamed (account DB, job); {2} when the shard is unknown or a name is empty.
    /// </summary>
    private void OnCharacterChanged(Msg msg, uint relayId, CharacterChange change)
    {
        ushort shardId = msg.ReadUInt16();
        if (ServerArch.FindShard(shardId) is not null
            && ManageShardCharacterJob.TryCreate(Owner, msg, relayId, change, shardId) is { } job)
        {
            SendOverlapJob(job, null);
            return;
        }
        SendRelayReply(msg.SessionId, relayId, new Msg(ManageShardCharacterJob.AckOpcode(change)).WriteByte(2));
    }

    /// <summary>0x6318 {JID}: 0xA318 {JID, the block of the active punishments}.</summary>
    private void OnPunishmentQuery(Msg msg, uint relayId)
    {
        uint jid = msg.ReadUInt32();
        Msg reply = new Msg(GlobalOpcodes.PunishmentAck).WriteUInt32(jid);
        reply.WriteBytes(Punishments.GetActiveBlock(jid));
        SendRelayReply(msg.SessionId, relayId, reply);
    }

    /// <summary>0x2327 {WORD opcode, data}: &lt;opcode&gt; {data} relayed to every shard manager.</summary>
    private void OnBroadcastToShards(Msg msg)
    {
        ushort opcode = msg.ReadUInt16();
        // The same data for every shard (the request is not consumed further).
        ReadOnlySpan<byte> data = msg.UnreadSpan;
        foreach (CertShard shard in ServerArch.Shards ?? [])
        {
            Msg relay = new(opcode);
            relay.WriteBytes(data);
            RelayMsgToBody(relay, shard.ManagerId, 0, 0, 0);
        }
    }

    /// <summary>
    /// 0x6306: the module versions for a GatewayServer, DownloadServer or FarmManager, once this
    /// server is at least in state 4 (job of the service manager).
    /// </summary>
    private void OnModuleVersionRequest(Msg msg)
    {
        if (ServerArch.SelfBody is not { State: >= 4 })
            return;
        OverlapJobModuleVersionData job = OverlapJobModuleVersionData.Alloc();
        job.Setup(Owner, msg.SessionId);
        SendOverlapJob(job, null);
    }

    /// <summary>0x631A {DWORD, WORD body, 14 bytes}: a silk history request (DWORD 1) for the slave.</summary>
    private void OnSilkHistoryRequest(Msg msg)
    {
        uint kind = msg.ReadUInt32();
        ushort bodyId = msg.ReadUInt16();
        Span<byte> request = stackalloc byte[14];
        msg.ReadBytes(request);
        if (kind != 1)
            return;
        Msg job = new Msg(GlobalOpcodes.SlaveJob).WriteByte(1).WriteUInt16(bodyId);
        job.WriteBytes(request);
        PostToSlave(job);
    }

    /// <summary>0xA31C {string}: the last silk purchase number; enables the slave's poll.</summary>
    private void OnSilkHistoryParam(Msg msg) =>
        PostToSlave(new Msg(GlobalOpcodes.SlaveJob).WriteByte(2).WriteByte(0x10).WriteString(msg.ReadString()));
}
