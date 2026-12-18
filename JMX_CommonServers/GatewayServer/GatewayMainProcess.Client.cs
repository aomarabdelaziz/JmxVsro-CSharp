using OpenVSRO.BSNet;
using OpenVSRO.GatewayServer.Protocol;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.GatewayServer;

// The client's requests before and at the login: version check, shard list, notices, the
// FarmManagers, and the login request itself.
public sealed partial class GatewayMainProcess
{
    private const int InServiceState = 5;

    private void RegisterClientHandlers()
    {
        HandlePacket(GatewayOpcodes.VersionReq, OnVersionCheck);
        HandlePacket(GatewayOpcodes.ShardListReq, OnShardList);
        HandlePacket(GatewayOpcodes.NoticeReq, OnNotices);
        HandlePacket(GatewayOpcodes.FarmManagerReq, OnFarmManagers);
        HandlePacket(GatewayOpcodes.LoginReq, OnLoginRequest);
    }

    /// <summary>
    /// 0x6100 {BYTE content, module, DWORD version}: (massive) 0xA100 {1} when the client is
    /// current; {2, 2, DownloadServer address, WORD port, DWORD latest version, patch files} when
    /// it needs a patch; otherwise {2, <see cref="VersionRefusal"/>}.
    /// </summary>
    private void OnVersionCheck(Msg msg)
    {
        uint sessionId = msg.SessionId;
        if (msg.UnreadSize < 1)
        {
            InvalidVersionRequest(msg, 0);
            return;
        }
        byte contentId = msg.ReadByte();
        if (msg.UnreadSize < 3)
        {
            InvalidVersionRequest(msg, 1);
            return;
        }
        string module = msg.ReadString();
        if (msg.UnreadSize < 4)
        {
            InvalidVersionRequest(msg, 2);
            return;
        }
        uint version = msg.ReadUInt32();

        MassiveMsg reply = new(MassiveMode.Write) { Opcode = GatewayOpcodes.VersionAck };
        WriteVersionAnswer(reply, sessionId, contentId, module, version);
        reply.SendTo(sessionId, false);
    }

    private static void WriteVersionAnswer(MassiveMsg reply, uint sessionId, byte contentId, string module, uint version)
    {
        if (ServerArch.SelfBody is not { } self)
        {
            reply.WriteByte(2).WriteByte((byte)VersionRefusal.NotInService);
            return;
        }
        GatewayData.GetSessionPeerAddress(sessionId, out string ip, out uint ipValue, out _);
        if (PrivilegedIPManager.IsPrivilegedIP(ipValue))
        {
            Log.Printf(Log.FatalToFileFlags, $"[GatewaySvr] Official IP Detected, Official IP Pass the 'In Service' Check ({GatewayData.IPv4ToString(ipValue)})");
        }
        else if (self.State != InServiceState)
        {
            reply.WriteByte(2).WriteByte((byte)VersionRefusal.NotInService);
            return;
        }

        if (ServerArch.FindModuleByName(module) is not { } certModule || version == 0)
        {
            Log.Notify($"someone tried to login with unknown client: [content id: {contentId}, module name: {module}]");
            reply.WriteByte(2).WriteByte((byte)VersionRefusal.UnknownClient);
            Log.Printf(Log.FatalToFileFlags, $"source ip for trying to exploit : {GatewayData.IPv4ToString(ipValue)}");
            return;
        }

        uint latest = ModuleVersion.GetLatest(certModule.Id);
        if (GatewayData.ClientVersionIsBelowRequired(certModule, version))
        {
            reply.WriteByte(2).WriteByte((byte)VersionRefusal.TooOld);
        }
        else if (version > latest)
        {
            Log.Notify("client requested higher version than the latest version known to server! about to exploit?: " +
                       $"[contents: {contentId}, module: {module}, requested ver: {version}, latest ver: {latest}");
            reply.WriteByte(2).WriteByte((byte)VersionRefusal.UnknownClient);
            Log.Printf(Log.FatalToFileFlags, $"source ip for trying to exploit : {ip}");
        }
        else if (version < latest)
        {
            if (GatewayData.SelectPatchServer() is not { } server)
            {
                Log.Notify("can't find any available patch server!!!");
                reply.WriteByte(2).WriteByte((byte)VersionRefusal.NoPatchServer);
                return;
            }
            reply.WriteByte(2).WriteByte((byte)VersionRefusal.PatchNeeded)
                 .WriteString(server.Machine?.PublicIP ?? string.Empty).WriteUInt16(server.Port).WriteUInt32(latest);
            ModuleVersion.WritePatchFiles(reply, certModule.Id, version);
        }
        else
        {
            reply.WriteByte(1);
        }
    }

    private static void InvalidVersionRequest(Msg msg, int step)
    {
        Log.Warning($"certificate client module : invalid msg data ({step})");
        msg.SkipRemaining();
        Disconnect(msg.SessionId);
    }

    /// <summary>0x6101: 0xA101 {farms as (BYTE 1, BYTE ID, name)..., BYTE 0, then the shards}.</summary>
    private static void OnShardList(Msg msg)
    {
        Msg reply = new(GatewayOpcodes.ShardListAck);
        foreach (CertFarm farm in ServerArch.Farms ?? [])
            reply.WriteByte(1).WriteByte(farm.Id).WriteString(farm.Name);
        reply.WriteByte(0);
        GatewayData.GetSessionPeerAddress(msg.SessionId, out uint ip);
        ShardConditionManager.WriteShardList(reply, PrivilegedIPManager.IsPrivilegedIP(ip));
        Engine.SendMsg(msg.SessionId, reply);
    }

    /// <summary>
    /// 0x6104 [BYTE type]: (massive) 0xA104 with the notices of the type; without one the type of
    /// the division (1 for division 1, 2 otherwise).
    /// </summary>
    private static void OnNotices(Msg msg)
    {
        byte type = msg.UnreadSize >= 1 ? msg.ReadByte() : (byte)(ServerArch.SelfBody?.DivisionId != 1 ? 2 : 1);
        MassiveMsg reply = new(MassiveMode.Write) { Opcode = GatewayOpcodes.NoticeAck };
        ArticleManager.Instance.WriteArticles(reply, type);
        reply.SendTo(msg.SessionId, false);
    }

    /// <summary>0x6106: 0xA106 {BYTE count, (BYTE farm, DWORD address) per FarmManager}.</summary>
    private static void OnFarmManagers(Msg msg)
    {
        int count = Math.Min(GatewayData.FarmManagerAddrs.Count, 255);
        Msg reply = new Msg(GatewayOpcodes.FarmManagerAck).WriteByte((byte)count);
        for (int i = 0; i < count; i++)
            reply.WriteByte(GatewayData.FarmManagerAddrs[i].FarmId).WriteUInt32(GatewayData.FarmManagerAddrs[i].IP);
        Engine.SendMsg(msg.SessionId, reply);
    }

    /// <summary>
    /// 0x6102 {BYTE content, account, password, WORD shard}: the login goes to a certifier process
    /// (no answer here) or is refused with 0xA102: {2, 7} unknown shard or content, or no client
    /// address; {2, 6} address blocked for failed captchas or no certifier; {2, 2, 2} the shard is
    /// not in service and the client is not privileged.
    /// </summary>
    private void OnLoginRequest(Msg msg)
    {
        uint sessionId = msg.SessionId;
        byte contentId = msg.ReadByte();
        string account = Ansi.ToLowerAscii(GatewayData.ReplaceQuotesWithSpace(msg.ReadString()));
        string password = msg.ReadString();
        ushort shardId = msg.ReadUInt16();

        Msg reply = new(GatewayOpcodes.LoginAck);
        if (ServerArch.FindShard(shardId) is not { } shard || shard.ContentId != contentId
            || ShardConditionManager.Find(shardId) is not { } condition
            || !GatewayData.GetSessionPeerAddress(sessionId, out uint ip))
        {
            reply.WriteByte(2).WriteByte((byte)LoginRefusal.BadRequest);
        }
        else if (IBUVIPBlockMgr.Instance.IsBlocked(ip))
        {
            reply.WriteByte(2).WriteByte((byte)LoginRefusal.Unavailable);
        }
        else if (!PrivilegedIPManager.IsPrivilegedIP(ip) && condition.ServiceType != ShardCondition.ServiceOperating)
        {
            reply.WriteByte(2).WriteByte((byte)LoginRefusal.Blocked).WriteByte(2);
        }
        else
        {
            if (UserCertifier.StartJob(this, Owner!, sessionId, account, password, contentId, shardId) == 0)
                return;
            reply.WriteByte(2).WriteByte((byte)LoginRefusal.Unavailable);
        }
        Engine.SendMsg(sessionId, reply);
    }
}
