using OpenVSRO.BSNet;
using OpenVSRO.GatewayServer.Protocol;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.GatewayServer;

// Requests of the other servers: shard user counts, module versions, notice reload, patch
// preparation and shard service types.
public sealed partial class GatewayMainProcess
{
    private void RegisterServerHandlers()
    {
        HandlePacket(GatewayOpcodes.ShardUserCounts, OnShardUserCounts);
        RegisterHandler(GatewayOpcodes.ModuleVersionAck, (msg, _, _, massive) => OnModuleVersions(msg, massive));
        HandleRelayedPacket(GatewayOpcodes.ReloadNoticesReq, OnReloadNotices);
        HandleRelayedPacket(GatewayOpcodes.PatchDoneReq, OnPatchDone);
        HandleRelayedPacket(GatewayOpcodes.ShardServiceReq, OnShardServiceChanged);
    }

    /// <summary>0x6105 {BYTE n, n × (WORD shard, WORD users)}: the user counts of the shards (every second).</summary>
    private static void OnShardUserCounts(Msg msg)
    {
        for (int count = msg.ReadByte(); count > 0; count--)
        {
            ushort shardId = msg.ReadUInt16();
            ushort users = msg.ReadUInt16();
            if (ServerArch.FindShard(shardId) is { } shard)
                shard.CurrentUsers = users;
        }
    }

    /// <summary>
    /// 0xA306 (massive) {BYTE result (2: failed), module versions, patch files}: the versions the
    /// clients are checked against.
    /// </summary>
    private static void OnModuleVersions(Msg? msg, MassiveMsg? massive)
    {
        if (massive is null)
        {
            msg?.SkipRemaining();
            return;
        }
        if (massive.ReadByte() == 2)
        {
            Log.Fatal("cannot retrieve module version data from divisionmanager");
            return;
        }
        List<ModuleVersionRecord> modules = [];
        while (massive.ReadByte() != 0)
        {
            ModuleVersionRecord record = new();
            massive.Read(record.Raw);
            modules.Add(record);
        }
        List<ModuleVersionFile> files = [];
        while (massive.ReadByte() != 0)
        {
            ModuleVersionFile file = new();
            massive.Read(file.Raw);
            files.Add(file);
        }
        ModuleVersion.FreeAllData();
        ModuleVersion.StoreAndIndexLists(files, modules);
        Log.Notify("retrieve module version data from divisionmanager");
    }

    /// <summary>0x6307 (relayed): the notices are read again; 0xA307.</summary>
    private void OnReloadNotices(Msg msg, uint relayId)
    {
        ArticleManager.ReloadFromDB();
        SendRelayReply(msg.SessionId, relayId, new Msg(GatewayOpcodes.ReloadNoticesAck));
    }

    /// <summary>0x6308 (relayed): the patch files are ready; closed sessions are cleaned up, state 4, 0xA309 {1}.</summary>
    private void OnPatchDone(Msg msg, uint relayId)
    {
        Engine.CleanupDisconnectedSessions();
        ServerApp.Current!.SetServerState(4);
        SendRelayReply(msg.SessionId, relayId, new Msg(GatewayOpcodes.PatchDoneAck).WriteByte(1));
        Log.Notify("preparing patch is completed !!!");
    }

    /// <summary>0x6312 {WORD shard} (relayed): the service type of the shard (0: all) is read again; 0xA312 {1}.</summary>
    private void OnShardServiceChanged(Msg msg, uint relayId)
    {
        ShardConditionManager.RefreshServiceType(msg.ReadUInt16());
        SendRelayReply(msg.SessionId, relayId, new Msg(GatewayOpcodes.ShardServiceAck).WriteByte(1));
    }
}
