using OpenVSRO.ServerFramework;

namespace OpenVSRO.FarmManager;

/// <summary>A module of the farm with its route from this server.</summary>
public sealed record FarmModule(
    ushort BodyId, string Module, string Shard, string Machine, ushort Port, int State, FarmModuleRoute Route, uint CordId);

/// <summary>How this server reaches a module of the farm.</summary>
public enum FarmModuleRoute
{
    None,
    Self,
    CordUp,
    CordDown,
}

/// <summary>
/// A snapshot of this server's farm, its shards and its modules, from the certification data
/// (for the module window).
/// </summary>
public sealed record FarmOverview(
    CertFarm? Farm, CertDivision? Division, IReadOnlyList<CertShard> Shards, IReadOnlyList<FarmModule> Modules)
{
    public static readonly FarmOverview Empty = new(null, null, [], []);

    /// <summary>Modules in state 4 or 5.</summary>
    public int ModulesUp => Modules.Count(m => m.State is 4 or 5);

    /// <summary>Modules other than this one whose cord is up.</summary>
    public int CordsUp => Modules.Count(m => m.Route == FarmModuleRoute.CordUp);

    /// <summary>The farm of this server; empty before the certification.</summary>
    public static FarmOverview Capture()
    {
        if (ServerArch.SelfBody is not { FarmId: not 0 } self)
            return Empty;

        byte farmId = self.FarmId;
        CertShard[] shards = [.. (ServerArch.Shards ?? []).Where(s => s.FarmId == farmId).OrderBy(s => s.Id)];
        FarmModule[] modules = [.. (ServerArch.Bodies ?? []).Where(b => b.FarmId == farmId).OrderBy(b => b.Id).Select(body =>
        {
            ServerCord? cord = body.Id == self.Id ? null : ServerArch.FindRoute(body.Id);
            FarmModuleRoute route = body.Id == self.Id ? FarmModuleRoute.Self
                : cord is null ? FarmModuleRoute.None
                : cord.SessionId != 0 ? FarmModuleRoute.CordUp
                : FarmModuleRoute.CordDown;
            return new FarmModule(body.Id, body.Module?.Name ?? "?",
                body.Shard?.Name ?? (body.ShardId != 0 ? $"#{body.ShardId}" : "—"),
                body.Machine?.Name ?? "?", body.Port, body.State, route, cord?.Id ?? 0);
        })];
        return new FarmOverview(ServerArch.Farms?.FirstOrDefault(f => f.Id == farmId), self.Division, shards, modules);
    }
}
