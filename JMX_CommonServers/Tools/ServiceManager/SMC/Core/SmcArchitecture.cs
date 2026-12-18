using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.SMC.Core;

// Response time of a body. ServerControl pings the bodies (0x7005) and keeps the result here.
public sealed class SmServerFaculty
{
    public uint ResponseTime;       // ms of the last answer
    public ushort Pending;          // pings without answer
}

// Runtime state of a division (user counts of 0xB204).
public sealed class SmDivisionStatus
{
    public uint UserCount;
    public bool AllRunning;         // every division body (no shard, MachineManager or Certification) in state 5
    public uint DailyVisitors;
    public uint TotalVisitors;
}

// Runtime state of a shard.
public sealed class SmShardStatus
{
    public uint UserCount;
    public uint Dw4;
    public uint Dw8;
    public uint DwC;
    public bool AllRunning;         // every body of the shard in state 5
}

// Runtime state of a machine; only the plugins write it (ServerControl's MachineManager figures).
public sealed class SmMachineStatus
{
    public readonly uint[] Values = new uint[8];
}

// The console's server architecture (CServerArchitecture): the record lists of the division
// manager's answer 0xB002, the security data of the login answer 0xB001 (and 0x3306), the body
// and cord states (0x2005) and the user counts (0xB204). Used on the UI thread only.
public sealed class SmcArchitecture
{
    public const int BodyStateRunning = 5;
    public const uint CordStatusDown = 5;
    public const byte ShardServiceOperating = 0;
    public const byte ShardServiceExamine = 1;
    public const byte ShardServiceHidden = 2;

    private readonly SmcSetting _setting;

    public List<CertModule> Modules { get; } = [];
    public List<CertContent> Contents { get; } = [];
    public List<CertDivision> Divisions { get; } = [];
    public List<CertFarm> Farms { get; } = [];
    public List<CertFarmContent> FarmContents { get; } = [];
    public List<CertShard> Shards { get; } = [];
    public List<CertMachine> Machines { get; } = [];
    public List<ServerBody> ServerBodies { get; } = [];
    public List<ServerCord> ServerCords { get; } = [];
    // Security data: the descriptions (Value is the ID), the groups and the group assignments
    // (GroupId, IP is the description ID).
    public List<CertDataSetting> SecurityDescs { get; } = [];
    public List<CertDataGroup> SecurityGroups { get; } = [];
    public List<CertDataGroupIP> SecurityGroupAssigns { get; } = [];

    private readonly SortedDictionary<byte, CertModule> _modules = [];
    private readonly SortedDictionary<string, CertModule> _modulesByName = new(StringComparer.Ordinal);
    private readonly SortedDictionary<uint, CertMachine> _machines = [];
    private readonly SortedDictionary<ushort, ServerBody> _bodies = [];
    private readonly SortedDictionary<uint, ServerCord> _cords = [];
    private readonly SortedDictionary<ushort, SmServerFaculty> _faculties = [];
    private readonly SortedDictionary<byte, SmDivisionStatus> _divisionStatus = [];
    private readonly SortedDictionary<ushort, SmShardStatus> _shardStatus = [];
    private readonly SortedDictionary<uint, SmMachineStatus> _machineStatus = [];
    private readonly SortedDictionary<byte, CertContent> _contents = [];
    private readonly SortedDictionary<ushort, CertShard> _shards = [];
    private readonly Dictionary<byte, HashSet<uint>> _groupDescs = [];
    private readonly Dictionary<byte, CertDataGroup> _groups = [];
    private readonly SortedDictionary<ushort, byte> _shardServiceTypes = [];

    private uint _peakUserCount;
    private long _lastConcurrentUserLogTick = long.MinValue / 2;

    public CertDivision? CurrentDivision { get; private set; }
    public List<CertContent> CurrentContents { get; } = [];
    public byte CurrentDivisionId { get; private set; }

    // Raised after the architecture was built (0xB002), the states changed (0x2005) or the user
    // counts arrived (0xB204).
    public event Action? Changed;

    public SmcArchitecture(SmcSetting setting)
    {
        _setting = setting;
    }

    public CertModule? FindModuleByName(string name) => _modulesByName.GetValueOrDefault(Ansi.ToLowerAscii(name));
    public CertModule? FindModuleById(byte byModuleId) => _modules.GetValueOrDefault(byModuleId);
    public CertMachine? FindMachine(uint dwMachineId) => _machines.GetValueOrDefault(dwMachineId);
    public ServerBody? FindServerBody(ushort wBodyId) => _bodies.GetValueOrDefault(wBodyId);
    public SmServerFaculty? GetServerFaculty(ushort wBodyId) => _faculties.GetValueOrDefault(wBodyId);
    public ServerCord? FindServerCord(uint dwCordId) => _cords.GetValueOrDefault(dwCordId);
    public SmDivisionStatus? GetDivisionStatus(byte byDivisionId) => _divisionStatus.GetValueOrDefault(byDivisionId);
    public SmShardStatus? GetShardStatus(ushort wShardId) => _shardStatus.GetValueOrDefault(wShardId);
    public SmMachineStatus? GetMachineStatus(uint dwMachineId) => _machineStatus.GetValueOrDefault(dwMachineId);
    public CertShard? FindShard(ushort wShardId) => _shards.GetValueOrDefault(wShardId);
    public CertContent? FindContent(byte byContentId) => _contents.GetValueOrDefault(byContentId);
    public CertDataGroup? FindSecurityGroup(byte byGroupId) => _groups.GetValueOrDefault(byGroupId);

    public void UpdateRunningState()
    {
        UpdateDivisionRunningState();
        UpdateShardRunningState();
    }

    // Every division body (no shard, MachineManager or Certification) in state 5.
    public void UpdateDivisionRunningState()
    {
        CertModule? machineManager = FindModuleByName("MachineManager");
        CertModule? certification = FindModuleByName("Certification");
        foreach ((byte byDivisionId, SmDivisionStatus status) in _divisionStatus)
        {
            status.AllRunning = !ServerBodies.Any(body =>
                body.Module != machineManager && body.Module != certification &&
                body.DivisionId == byDivisionId && body.Shard == null && body.State != BodyStateRunning);
        }
    }

    // Every body of the shard in state 5.
    public void UpdateShardRunningState()
    {
        foreach ((ushort wShardId, SmShardStatus status) in _shardStatus)
            status.AllRunning = !ServerBodies.Any(body => body.Shard?.Id == wShardId && body.State != BodyStateRunning);
    }

    // Cords that end at the body; those with status 0 or CordStatusDown count as down.
    public void CountServerCords(ushort wBodyId, out uint nCords, out uint nUp, out uint nDown)
    {
        List<ServerCord> cords = CollectServerCords(wBodyId);
        nCords = (uint)cords.Count;
        nDown = (uint)cords.Count(c => c.Status == 0 || c.Status == CordStatusDown);
        nUp = nCords - nDown;
    }

    // Every cord that ends at the body.
    public List<ServerCord> CollectServerCords(ushort wBodyId) =>
        ServerCords.Where(c => c.ToId == wBodyId || c.FromId == wBodyId).ToList();

    // Whether the security group has the description.
    public bool IsSecurityGroupAllowed(byte byGroupId, uint dwDescId) =>
        _groupDescs.TryGetValue(byGroupId, out HashSet<uint>? set) && set.Contains(dwDescId);

    // ID of the security description of that name (case-insensitive), 0 if none.
    public uint FindSecurityDescId(string name) =>
        SecurityDescs.FirstOrDefault(d => string.Equals(d.Name, name, StringComparison.OrdinalIgnoreCase))?.Value ?? 0;

    // Whether the logged-in user's security group has the description of that name; false for
    // an unknown name. "SMC_Plugin_<name>" decides whether the console shows a plugin.
    public bool HasPermission(string securityDesc)
    {
        uint dwDescId = FindSecurityDescId(securityDesc);
        return dwDescId != 0 && IsSecurityGroupAllowed(_setting.SecurityGroup, dwDescId);
    }

    public byte GetShardServiceType(ushort wShardId) =>
        _shardServiceTypes.TryGetValue(wShardId, out byte byType) ? byType : ShardServiceExamine;

    public void SetShardServiceType(ushort wShardId, byte byType) => _shardServiceTypes[wShardId] = byType;

    // (BYTE 1, record)... BYTE != 1.
    private static void ReadRecordList<T>(MassiveMsg msg, List<T> list) where T : PackedRecord, new()
    {
        while (msg.ReadByte() == 1)
        {
            T record = new();
            msg.Read(record.Raw);
            list.Add(record);
        }
    }

    // The security data of 0xB001 / 0x3306 (groups, descriptions, assignments, each as BYTE 0,
    // (BYTE 1, record)..., BYTE 2) and the description sets per group.
    public bool ReadSecurityData(MassiveMsg msg)
    {
        msg.ReadByte();
        ReadRecordList(msg, SecurityGroups);
        msg.ReadByte();
        ReadRecordList(msg, SecurityDescs);
        msg.ReadByte();
        ReadRecordList(msg, SecurityGroupAssigns);
        foreach (CertDataGroup group in SecurityGroups)
        {
            HashSet<uint> set = [.. SecurityGroupAssigns.Where(a => a.GroupId == group.Id).Select(a => a.IP)];
            _groupDescs.TryAdd(group.Id, set);
            _groups.TryAdd(group.Id, group);
        }
        return true;
    }

    public void ClearSecurityData()
    {
        _groups.Clear();
        SecurityDescs.Clear();
        SecurityGroups.Clear();
        SecurityGroupAssigns.Clear();
        _groupDescs.Clear();
    }

    // The division of the login answer; forgets the current division and contents.
    public void SetCurrentDivision(byte byDivisionId)
    {
        CurrentDivisionId = byDivisionId;
        CurrentDivision = null;
        CurrentContents.Clear();
    }

    // The record lists of 0xB002 (each as (BYTE 1, record)..., BYTE 0), the lookup maps and the
    // runtime states, the current division and the contents of its first farm. True.
    public bool Build(MassiveMsg msg)
    {
        ReadRecordList(msg, Modules);
        ReadRecordList(msg, Contents);
        ReadRecordList(msg, Divisions);
        ReadRecordList(msg, Farms);
        ReadRecordList(msg, FarmContents);
        ReadRecordList(msg, Shards);
        ReadRecordList(msg, Machines);
        ReadRecordList(msg, ServerBodies);
        ReadRecordList(msg, ServerCords);

        foreach (CertModule module in Modules)
        {
            _modules.TryAdd(module.Id, module);
            _modulesByName.TryAdd(Ansi.ToLowerAscii(module.Name), module);
        }
        foreach (CertFarmContent farmContent in FarmContents)
            farmContent.Farm = Farms.FirstOrDefault(f => f.Id == farmContent.FarmId);
        foreach (CertShard shard in Shards)
        {
            shard.Farm = Farms.FirstOrDefault(f => f.Id == shard.FarmId);
            _shards.TryAdd(shard.Id, shard);
        }
        foreach (CertContent content in Contents)
            _contents.TryAdd(content.Id, content);
        foreach (CertMachine machine in Machines)
        {
            _machines.TryAdd(machine.Id, machine);
            _machineStatus.TryAdd(machine.Id, new SmMachineStatus());
        }
        CertModule? globalManager = FindModuleByName("GlobalManager");
        CertModule? machineManager = FindModuleByName("MachineManager");
        foreach (ServerBody body in ServerBodies)
        {
            body.Module = FindModuleById(body.ModuleId);
            body.Machine = FindMachine(body.MachineId);
            body.Division = Divisions.FirstOrDefault(d => d.Id == body.DivisionId);
            body.Farm = Farms.FirstOrDefault(f => f.Id == body.FarmId);
            body.Shard = Shards.FirstOrDefault(s => s.Id == body.ShardId);
            if (body.DivisionId != 0 && body.FarmId == 0 && body.ShardId == 0 && body.Module == globalManager &&
                body.Division != null)
            {
                body.Division.GlobalManagerId = body.Id;
            }
            // As the original: only a machine that has a MachineManager ID already gets it.
            if (body.Machine != null && body.Machine.MachineManagerId != 0 && body.Module == machineManager)
                body.Machine.MachineManagerId = body.Id;
            _faculties.TryAdd(body.Id, new SmServerFaculty());
            _bodies.TryAdd(body.Id, body);
        }
        foreach (ServerCord cord in ServerCords)
        {
            cord.SessionId = 0;
            _cords.TryAdd(cord.Id, cord);
        }
        foreach (CertDivision division in Divisions)
            _divisionStatus.TryAdd(division.Id, new SmDivisionStatus());
        foreach (CertShard shard in Shards)
            _shardStatus.TryAdd(shard.Id, new SmShardStatus());
        UpdateRunningState();

        CurrentDivision = Divisions.FirstOrDefault(d => d.Id == CurrentDivisionId);
        if (CurrentDivision == null)
            SmcLog.Write(SmcLog.Fatal, $"the division of the login ({CurrentDivisionId}) is not in the architecture");
        CertFarm? currentFarm = Farms.FirstOrDefault(f => f.DivisionId == CurrentDivisionId);
        if (currentFarm == null)
        {
            SmcLog.Write(SmcLog.Fatal, $"the division of the login ({CurrentDivisionId}) has no farm");
        }
        else
        {
            foreach (CertFarmContent farmContent in FarmContents.Where(fc => fc.FarmId == currentFarm.Id))
            {
                CertContent? content = FindContent(farmContent.ContentId);
                if (content != null)
                    CurrentContents.Add(content);
            }
        }
        SmcLog.Write(SmcLog.Notify, "successfully retrieve server architecture information");
        Changed?.Invoke();
        return true;
    }

    // Frees every record and state (at exit).
    public void Clear()
    {
        _modules.Clear();
        _modulesByName.Clear();
        _machines.Clear();
        _bodies.Clear();
        _cords.Clear();
        _contents.Clear();
        _shards.Clear();
        _faculties.Clear();
        _divisionStatus.Clear();
        _shardStatus.Clear();
        _machineStatus.Clear();
        Modules.Clear();
        Contents.Clear();
        Divisions.Clear();
        Farms.Clear();
        FarmContents.Clear();
        Shards.Clear();
        Machines.Clear();
        ServerBodies.Clear();
        ServerCords.Clear();
        ClearSecurityData();
        CurrentContents.Clear();
        CurrentDivision = null;
        _shardServiceTypes.Clear();
    }

    // 0x2005 {BYTE flags; flags & 1: BYTE, (BYTE 1, WORD body, DWORD state)..., BYTE 2;
    // flags & 2: BYTE, (BYTE 1, DWORD cord, DWORD status)..., BYTE 2}.
    public void OnServerStatus(MassiveMsg msg)
    {
        byte byFlags = msg.ReadByte();
        if ((byFlags & 1) != 0)
        {
            msg.ReadByte();
            byte byMarker = msg.ReadByte();
            while (byMarker != 2)
            {
                ushort wBodyId = msg.ReadUInt16();
                int nState = msg.ReadInt32();
                byMarker = msg.ReadByte();
                ServerBody? body = FindServerBody(wBodyId);
                if (body != null)
                    body.State = nState;
            }
            UpdateRunningState();
        }
        if ((byFlags & 2) != 0)
        {
            msg.ReadByte();
            byte byMarker = msg.ReadByte();
            while (byMarker != 2)
            {
                uint dwCordId = msg.ReadUInt32();
                uint dwStatus = msg.ReadUInt32();
                byMarker = msg.ReadByte();
                ServerCord? cord = FindServerCord(dwCordId);
                if (cord != null)
                    cord.Status = dwStatus;
            }
        }
        Changed?.Invoke();
    }

    // 0xB204 {BYTE division, DWORD users, DWORD daily, DWORD total, BYTE count, (WORD shard,
    // WORD users)...}. With the "Detail_Statistics" permission a line goes to
    // ConcurrentUser_[y-m-d].txt once a minute.
    public void OnUserCount(Msg msg)
    {
        byte byDivisionId = msg.ReadByte();
        uint dwUserCount = msg.ReadUInt32();
        uint dwDailyVisitors = msg.ReadUInt32();
        uint dwTotalVisitors = msg.ReadUInt32();
        SmDivisionStatus? status = GetDivisionStatus(byDivisionId);
        if (status == null)
        {
            msg.SkipRemaining();
            return;
        }
        status.UserCount = dwUserCount;
        if (dwUserCount > _peakUserCount)
            _peakUserCount = dwUserCount;
        status.DailyVisitors = dwDailyVisitors;
        status.TotalVisitors = dwTotalVisitors;
        int nShards = msg.ReadByte();
        for (; nShards > 0; --nShards)
        {
            ushort wShardId = msg.ReadUInt16();
            ushort wUserCount = msg.ReadUInt16();
            SmShardStatus? shardStatus = GetShardStatus(wShardId);
            if (shardStatus != null)
                shardStatus.UserCount = wUserCount;
        }
        Changed?.Invoke();
        if (!HasPermission("Detail_Statistics"))
            return;
        if (Environment.TickCount64 - _lastConcurrentUserLogTick <= 60000)
            return;
        DateTime now = DateTime.Now;
        string fileName = $"ConcurrentUser_[{now.Year}-{now.Month}-{now.Day}].txt";
        try
        {
            File.AppendAllText(fileName,
                $"{now.Year}-{now.Month}-{now.Day}\t{now:HH:mm:ss}\t{status.UserCount}\t{_peakUserCount}\t" +
                $"{status.DailyVisitors}\t{status.TotalVisitors}\n");
        }
        catch (IOException)
        {
            return;
        }
        catch (UnauthorizedAccessException)
        {
            return;
        }
        _lastConcurrentUserLogTick = Environment.TickCount64;
    }
}
