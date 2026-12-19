using OpenVSRO.BSNet;

namespace OpenVSRO.ServerFramework;

/// <summary>The record lists of a certification answer (0xA003), in their wire order.</summary>
public sealed record CertificationLists(
    List<CertModule> Modules,
    List<CertContent> Contents,
    List<CertDivision> Divisions,
    List<CertFarm> Farms,
    List<CertFarmContent> FarmContents,
    List<CertShard> Shards,
    List<CertMachine> Machines,
    List<ServerBody> Bodies,
    List<ServerCord> Cords);

/// <summary>
/// The server architecture this server was certified with (ServerBody.cpp, CertArch.cpp): the
/// records of the certification answer, linked to each other and indexed, the route table and
/// the bodies and sessions that get this server's state changes. Built once by
/// <see cref="Build"/>; the records' runtime fields (body state, cord status and session) change
/// afterwards on the main process thread. <see cref="ServerArch.Current"/> is the one in use.
/// </summary>
public sealed partial class ServerArchitecture
{
    private readonly Dictionary<byte, CertModule> _modulesById = [];
    private readonly Dictionary<string, CertModule> _modulesByName = new(Ansi.AsciiIgnoreCase);
    private readonly Dictionary<ushort, ServerBody> _bodies = [];
    private readonly Dictionary<uint, ServerCord> _cords = [];
    private readonly Dictionary<ushort, CertShard> _shards = [];
    private readonly Dictionary<uint, CertMachine> _machines = [];
    private readonly Dictionary<ushort, List<ServerCord>> _cordsByBody = [];
    private readonly Dictionary<uint, ServerCord> _sessionCords = [];

    private ServerArchitecture(CertificationLists lists)
    {
        Modules = lists.Modules;
        Contents = lists.Contents;
        Divisions = lists.Divisions;
        Farms = lists.Farms;
        FarmContents = lists.FarmContents;
        Shards = lists.Shards;
        Machines = lists.Machines;
        Bodies = lists.Bodies;
        Cords = lists.Cords;
        Self = lists.Bodies[0];
    }

    public IReadOnlyList<CertModule> Modules { get; }
    public IReadOnlyList<CertContent> Contents { get; }
    public IReadOnlyList<CertDivision> Divisions { get; }
    public IReadOnlyList<CertFarm> Farms { get; }
    public IReadOnlyList<CertFarmContent> FarmContents { get; }
    public IReadOnlyList<CertShard> Shards { get; }
    public IReadOnlyList<CertMachine> Machines { get; }
    public IReadOnlyList<ServerBody> Bodies { get; }
    public IReadOnlyList<ServerCord> Cords { get; }

    /// <summary>This server's body: the first one of the list.</summary>
    public ServerBody Self { get; }

    /// <summary>Bodies that get this server's state changes (0x2005), on their routes.</summary>
    public SortedSet<ushort> NotifyBodies { get; } = [];

    /// <summary>Sessions that get the state changes directly (the SMC consoles of the GlobalManager).</summary>
    public SortedSet<uint> NotifySessions { get; } = [];

    // -------------------------------------------------------------------------------------------
    // Lookups

    public ServerBody? FindBody(ushort wBodyId) => _bodies.GetValueOrDefault(wBodyId);
    public ServerCord? FindCord(uint dwCordId) => _cords.GetValueOrDefault(dwCordId);
    public CertShard? FindShard(ushort wShardId) => _shards.GetValueOrDefault(wShardId);
    public CertMachine? FindMachine(uint dwMachineId) => _machines.GetValueOrDefault(dwMachineId);
    public CertModule? FindModule(byte byModuleId) => _modulesById.GetValueOrDefault(byModuleId);

    /// <summary>The module of that name (ASCII letters in any case).</summary>
    public CertModule? FindModule(string name) => _modulesByName.GetValueOrDefault(name);

    /// <summary>Every cord that ends at the body (either side), in list order.</summary>
    public IReadOnlyList<ServerCord> CordsOf(ushort wBodyId) =>
        _cordsByBody.TryGetValue(wBodyId, out List<ServerCord>? cords) ? cords : [];

    /// <summary>The other end of a cord that touches the body.</summary>
    public ServerBody? PeerOf(ServerCord cord, ServerBody body) =>
        FindBody(cord.FromId == body.Id ? cord.ToId : cord.FromId);

    // -------------------------------------------------------------------------------------------
    // Building

    /// <summary>
    /// Links the records, builds the indexes, the route table and the set of bodies to notify.
    /// Null when the architecture is unusable (the reason is logged where the original logged it).
    /// </summary>
    public static ServerArchitecture? Build(CertificationLists lists)
    {
        if (lists.Modules.Count == 0 || lists.Bodies.Count == 0)
            return null;
        ServerArchitecture arch = new(lists);
        return arch.LinkRecords() && arch.FindNotifyBodies() ? arch : null;
    }

    private bool LinkRecords()
    {
        foreach (CertModule module in Modules)
        {
            _modulesById.TryAdd(module.Id, module);
            _modulesByName.TryAdd(module.Name, module);
        }
        foreach (CertFarmContent record in FarmContents)
            record.Farm = FindFarm(record.FarmId);
        foreach (CertShard record in Shards)
            record.Farm = FindFarm(record.FarmId);
        foreach (CertMachine machine in Machines)
            _machines.TryAdd(machine.Id, machine);

        CertModule? globalManager = FindModule("GlobalManager");
        CertModule? machineManager = FindModule("MachineManager");
        foreach (ServerBody body in Bodies)
        {
            body.Module = FindModule(body.ModuleId);
            if (body.Module == null)
                return Refuse($"body {body.Id} has module {body.ModuleId}, which is not in the module list");
            body.Machine = FindMachine(body.MachineId);
            body.Division = Divisions.FirstOrDefault(d => d.Id == body.DivisionId);
            body.Farm = FindFarm(body.FarmId);
            body.Shard = Shards.FirstOrDefault(s => s.Id == body.ShardId);

            // The division's GlobalManager and the machine's MachineManager.
            if (body.DivisionId != 0 && body.FarmId == 0 && body.ShardId == 0 && body.Module == globalManager)
            {
                if (body.Division == null)
                    return Refuse($"GlobalManager body {body.Id} has division {body.DivisionId}, which is not in the division list");
                body.Division.GlobalManagerId = body.Id;
            }
            if (body.Module == machineManager)
            {
                if (body.Machine == null)
                    return Refuse($"MachineManager body {body.Id} has machine {body.MachineId}, which is not in the machine list (a ServerMachine of another division?)");
                body.Machine.MachineManagerId = body.Id;
            }
            _bodies.TryAdd(body.Id, body);
        }

        foreach (ServerCord cord in Cords)
        {
            cord.SessionId = 0;
            _cords.TryAdd(cord.Id, cord);
            AddCordOf(cord.FromId, cord);
            if (cord.ToId != cord.FromId)
                AddCordOf(cord.ToId, cord);
        }

        BuildRouteTable();

        foreach (CertShard shard in Shards)
            _shards.TryAdd(shard.Id, shard);
        return true;
    }

    private CertFarm? FindFarm(byte byFarmId) => Farms.FirstOrDefault(f => f.Id == byFarmId);

    /// <summary>
    /// Not in the original (which only failed): why the architecture is unusable, logged as
    /// "certification answer refused : reason". False.
    /// </summary>
    private static bool Refuse(string reason)
    {
        Log.Warning($"certification answer refused : {reason}");
        return false;
    }

    private void AddCordOf(ushort wBodyId, ServerCord cord)
    {
        if (!_cordsByBody.TryGetValue(wBodyId, out List<ServerCord>? list))
            _cordsByBody[wBodyId] = list = [];
        list.Add(cord);
    }

    /// <summary>
    /// The peers of this server get its state changes, except the bodies of another shard of a
    /// shard server. A common manager (module 2..5) with a shard is a license error.
    /// </summary>
    private bool FindNotifyBodies()
    {
        foreach (ServerCord cord in CordsOf(Self.Id))
        {
            ServerBody? peer = PeerOf(cord, Self);
            if (peer == null)
                continue;

            byte byModuleId = peer.Module!.Id;
            if (byModuleId is 2 or 3 or 4 or 5 && peer.Shard != null)
            {
                Log.Fatal("kek!!! why did you assign shard to common manager server? -_-+ plz check out server license table !!!");
                return false;
            }

            if (Self.Shard != null && peer.Shard != null)
                continue;
            if (NotifyBodies.Contains(peer.Id))
                continue;
            Log.Notify($"Add ServerNotify : ({peer.Id}) - {peer.Module.Name}");
            NotifyBodies.Add(peer.Id);
        }

        if (NotifyBodies.Count == 0)
            Log.Fatal("There is no server notify target!!! (check whether Farm has assigned shard or not...)");
        return true;
    }

    // -------------------------------------------------------------------------------------------
    // Cord sessions

    public ServerCord? FindCordBySession(uint dwSessionId) => _sessionCords.GetValueOrDefault(dwSessionId);

    internal void BindSession(ServerCord cord, uint dwSessionId)
    {
        cord.SessionId = dwSessionId;
        _sessionCords.TryAdd(dwSessionId, cord);
    }

    internal void UnbindSession(uint dwSessionId) => _sessionCords.Remove(dwSessionId);
}
