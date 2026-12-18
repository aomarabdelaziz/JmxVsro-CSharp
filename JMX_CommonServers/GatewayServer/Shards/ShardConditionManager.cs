using OpenVSRO.BSLib.DB;
using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.GatewayServer;

// One shard the gateway offers to clients (sShardCondition): its server bodies, its
// AgentServers (logins are spread over them round-robin) and its service type from
// _ShardService.
public sealed class ShardCondition(CertShard shard)
{
    public const byte ServiceOperating = 0;
    public const byte ServiceExamination = 1;   // shown, but as not ready to non-privileged clients
    public const byte ServiceHidden = 2;        // shown to privileged clients only

    public CertShard Shard { get; } = shard;
    public List<ServerBody> Agents { get; } = [];
    public List<ServerBody> Bodies { get; } = [];
    public byte ServiceType = ServiceExamination;
    public int NextAgent = -1;      // -1: at the end of the list
}

// The shards by ID (CShardConditionManager). Used by the main process only, except the
// service type refresh at start-up.
public static class ShardConditionManager
{
    private static readonly SortedDictionary<ushort, ShardCondition> s_shards = [];

    public static IReadOnlyDictionary<ushort, ShardCondition> Shards => s_shards;

    // ShardService_BuildMap: certified shards without an AgentServer are skipped.
    public static void BuildMap()
    {
        IReadOnlyList<CertShard> shards = ServerArch.Shards ?? [];
        if (shards.Count == 0)
        {
            Log.Printf(0x2000000, "there is no shard to service");
            return;
        }
        CertModule? agentModule = ServerArch.FindModuleByName("AgentServer");
        foreach (CertShard shard in shards)
        {
            Log.Printf(0, $"shard service : {shard.Id},{shard.ContentId}");
            ShardCondition condition = new(shard);
            foreach (ServerBody body in ServerArch.Bodies ?? [])
            {
                if (body.ShardId == shard.Id)
                    condition.Bodies.Add(body);
                if (body.Module == agentModule && body.ShardId == shard.Id)
                    condition.Agents.Add(body);
            }
            if (condition.Agents.Count == 0)
            {
                Log.Printf(0x2000000, $"there is unfurnished shard does not have any agent server : {shard.Id} - {shard.Name}");
                continue;
            }
            Log.Printf(0, $"shard {shard.Name} is ready for gateway service");
            s_shards.TryAdd(shard.Id, condition);
        }
        RecomputeReadyFlags();
    }

    public static void DestroyAll() => s_shards.Clear();

    // ShardMap_RecomputeReadyFlags: the shard's ready flag (B556) is 1 when every body of the
    // shard is in state 5.
    public static void RecomputeReadyFlags()
    {
        foreach (ShardCondition condition in s_shards.Values)
            condition.Shard.B556 = (byte)(condition.Bodies.All(b => b.State == 5) ? 1 : 0);
    }

    public static ShardCondition? Find(ushort wShardId) => s_shards.GetValueOrDefault(wShardId);

    // ShardService_PickAgentServerRR: the next AgentServer of the shard in state 5, null for
    // unknown shards or when three rounds found none.
    public static ServerBody? PickAgentServer(ushort wShardId)
    {
        if (!s_shards.TryGetValue(wShardId, out ShardCondition? condition))
            return null;
        List<ServerBody> list = condition.Agents;
        if (list.Count == 0)
            return null;
        if (condition.NextAgent < 0 || condition.NextAgent >= list.Count)
            condition.NextAgent = 0;
        int i = condition.NextAgent;
        int nRounds = 0;
        do
        {
            ++i;
            if (i == list.Count)
            {
                i = 0;
                ++nRounds;
            }
            if (list[i].State == 5)
            {
                condition.NextAgent = i;
                return list[i];
            }
        } while (nRounds < 3);
        return null;
    }

    // ShardList_WriteA101: per shard (hidden ones only for privileged clients) BYTE 1, WORD ID,
    // string name, WORD users, WORD user limit, BYTE ready (0 for examination shards and
    // non-privileged clients), BYTE farm in some divisions; then BYTE 0.
    public static void WriteShardList(Msg msg, bool bPrivileged)
    {
        byte byDivision = ServerArch.SelfBody?.DivisionId ?? 0;
        foreach (ShardCondition condition in s_shards.Values)
        {
            if (condition.ServiceType == ShardCondition.ServiceHidden && !bPrivileged)
                continue;
            CertShard shard = condition.Shard;
            msg.WriteByte(1);
            msg.WriteUInt16(shard.Id);
            msg.WriteString(shard.Name);
            msg.WriteUInt16(shard.CurrentUsers);
            msg.WriteUInt16(shard.MaxUser);
            byte byReady = shard.B556;
            if (byReady == 1 && condition.ServiceType == ShardCondition.ServiceExamination && !bPrivileged)
                byReady = 0;
            msg.WriteByte(byReady);
            if (WritesFarmId(byDivision))
                msg.WriteByte(shard.FarmId);
        }
        msg.WriteByte(0);
    }

    public static bool WritesFarmId(byte byDivision) =>
        byDivision is 3 or 5 or 9 or 10 or 21 or 22 or 23 or 26 or 28 or 34;

    public static string ServiceTypeName(byte byType) => byType switch
    {
        ShardCondition.ServiceOperating => "Operating",
        ShardCondition.ServiceExamination => "Examination",
        ShardCondition.ServiceHidden => "Hidden",
        _ => "Unknown",
    };

    // DB_RefreshShardServiceType: service types of _ShardService {WORD shard, BYTE type} (one
    // shard, 0: all). False when the query fails.
    public static bool RefreshServiceType(ushort wShardId)
    {
        DBQuery query = new(GatewayData.GatewayDB, 0, 3)
        {
            Trigger = q =>
            {
                if (!q.RowFetched)
                {
                    Array.Clear(q.Buffer);
                    return true;
                }
                DBRowReader row = q.Row();
                ushort wShard = row.ReadUInt16();
                byte byType = row.ReadByte();
                if (s_shards.TryGetValue(wShard, out ShardCondition? condition))
                {
                    condition.ServiceType = byType;
                    Log.Printf(0, $"shard service type refreshed : [{condition.Shard.Id}]{condition.Shard.Name} -> {ServiceTypeName(byType)}");
                }
                return true;
            },
        };
        int nResult = wShardId == 0
            ? query.ExecuteFormat("select * from _ShardService")
            : query.ExecuteFormat($"select * from _ShardService where ShardID = {wShardId}");
        if (nResult < 0)
        {
            Log.Printf(0x2000000, "refresh shard service type failed!!!");
            return false;
        }
        return true;
    }
}
