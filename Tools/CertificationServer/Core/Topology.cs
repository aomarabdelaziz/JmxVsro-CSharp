using OpenVSRO.Certification.Net;

namespace OpenVSRO.Certification;

// The rows of the SRO_CERTIFICATION tables and their packed wire records
// (JMX_ServerFramework/ServerFramework/ServerBody.h: CERT_*, SERVER_BODY, SERVER_CORD).

public sealed record Module(byte Id, string Name)
{
    public const int Size = 65;

    // CERT_MODULE: BYTE id, char name[64].
    public void Write(PacketWriter w) => w.U8(Id).FixedString(Name, 64);
}

public sealed record Content(byte Id, string Name)
{
    public const int Size = 65;

    // CERT_CONTENT: BYTE id, char name[64].
    public void Write(PacketWriter w) => w.U8(Id).FixedString(Name, 64);
}

public sealed class Division
{
    public const int Size = 291;

    public byte Id { get; init; }
    public string Name { get; init; } = "";
    public string DBConfig { get; init; } = "";
    // Body of the division's GlobalManager (set after loading).
    public ushort GlobalManagerId { get; set; }

    // CERT_DIVISION: BYTE id, char name[32], char dbconfig[256], WORD GlobalManager body.
    public void Write(PacketWriter w) => w.U8(Id).FixedString(Name, 32).FixedString(DBConfig, 256).U16(GlobalManagerId);
}

public sealed record Farm(byte Id, byte DivisionId, string Name, string DBConfig)
{
    public const int Size = 290;

    // CERT_FARM: BYTE id, BYTE division, char name[32], char dbconfig[256].
    public void Write(PacketWriter w) => w.U8(Id).U8(DivisionId).FixedString(Name, 32).FixedString(DBConfig, 256);
}

public sealed record FarmContent(byte FarmId, byte ContentId)
{
    public const int Size = 6;

    // CERT_FARM_CONTENT: BYTE farm, BYTE content, 4 bytes pointer slot (zero).
    public void Write(PacketWriter w) => w.U8(FarmId).U8(ContentId).Zeros(4);
}

public sealed class Shard
{
    public const int Size = 559;

    public ushort Id { get; init; }
    public byte FarmId { get; init; }
    public byte ContentId { get; init; }
    public string Name { get; set; } = "";
    public string DBConfig { get; init; } = "";
    public string LogDBConfig { get; init; } = "";
    public ushort MaxUser { get; set; }
    public ushort ShardManagerId { get; init; }

    // CERT_SHARD: WORD id, BYTE farm, BYTE content, char name[32], char dbconfig[256],
    // char logdbconfig[256], WORD max user (+548), WORD shard manager body (+550), 7 bytes of local
    // data (zero).
    public void Write(PacketWriter w) =>
        w.U16(Id).U8(FarmId).U8(ContentId).FixedString(Name, 32).FixedString(DBConfig, 256)
         .FixedString(LogDBConfig, 256).U16(MaxUser).U16(ShardManagerId).Zeros(7);
}

public sealed class ServerMachine
{
    public const int Size = 71;

    public uint Id { get; init; }
    public byte DivisionId { get; init; }
    public string Name { get; init; } = "";
    public string PublicIP { get; init; } = "";
    public string PrivateIP { get; init; } = "";
    // Body of the machine's MachineManager (set after loading).
    public ushort MachineManagerId { get; set; }

    // ServerMachine.GetIP(BindType): 0 public, otherwise private.
    public string IP(byte bindType) => bindType != 0 ? PrivateIP : PublicIP;

    // CERT_MACHINE: DWORD id, BYTE division, char name[32], char public ip[16], char private ip[16],
    // WORD MachineManager body.
    public void Write(PacketWriter w) =>
        w.U32(Id).U8(DivisionId).FixedString(Name, 32).FixedString(PublicIP, 16).FixedString(PrivateIP, 16)
         .U16(MachineManagerId);
}

public sealed class ServerBody
{
    public const int Size = 40;

    public ushort Id { get; init; }
    public byte DivisionId { get; init; }
    public byte FarmId { get; init; }
    public ushort ShardId { get; init; }
    public uint MachineId { get; init; }
    public byte ModuleId { get; init; }
    public byte ModuleType { get; init; }
    public ushort CertifierId { get; init; }
    public ushort BindPort { get; init; }
    public uint State { get; set; }

    // SERVER_BODY: WORD id, BYTE division, BYTE farm, WORD shard, DWORD machine, BYTE module,
    // BYTE module type, WORD certifier (parent), WORD port, int state, 5 pointer slots (zero).
    public void Write(PacketWriter w) =>
        w.U16(Id).U8(DivisionId).U8(FarmId).U16(ShardId).U32(MachineId).U8(ModuleId).U8(ModuleType)
         .U16(CertifierId).U16(BindPort).U32(State).Zeros(20);
}

public sealed class ServerCord
{
    public const int Size = 17;

    public uint Id { get; init; }
    // The body that connects (SERVER_CORD::wFromID).
    public ushort ChildId { get; init; }
    // The body that listens (SERVER_CORD::wToID).
    public ushort ParentId { get; init; }
    // 0 public, 1 private addresses.
    public byte BindType { get; init; }
    public uint State { get; set; }

    // SERVER_CORD: DWORD id, WORD from (child), WORD to (parent), BYTE private, DWORD status,
    // DWORD session (zero).
    public void Write(PacketWriter w) => w.U32(Id).U16(ChildId).U16(ParentId).U8(BindType).U32(State).U32(0);
}

// Server body and cord states (Replace.Common ServerBodyState).
public static class BodyState
{
    public const uint None = 0;
    public const uint Wait = 1;
    public const uint Busy = 2;
    public const uint Cert = 3;
    public const uint Gray = 4;
    public const uint Blue = 5;
    public const uint Red = 6;
    public const uint Exit = 7;
    public const uint Hide = 8;

    // Up: Gray (running, service off) or Blue (service on).
    public static bool IsRunning(uint s) => s is Gray or Blue;

    public const uint CordBlind = 0;
    public const uint CordEstablished = 2;

    public static string Name(uint s) => s switch
    {
        0 => "None",
        1 => "Wait",
        2 => "Busy",
        3 => "Cert",
        4 => "Gray",
        5 => "Blue",
        6 => "Red",
        7 => "Exit",
        8 => "Hide",
        _ => "?",
    };

    public static string CordName(uint s) => s switch
    {
        0 => "Blind",
        2 => "Established",
        _ => "?",
    };
}

public sealed class TopologyException(string message) : Exception(message);

// The certification architecture and the answers built from it (0xA003, 0x2005). Not thread-safe:
// the host locks it.
public sealed class Topology
{
    public List<Module> Modules { get; init; } = [];
    public List<Content> Contents { get; init; } = [];
    public List<Division> Divisions { get; init; } = [];
    public List<Farm> Farms { get; init; } = [];
    public List<FarmContent> FarmContents { get; init; } = [];
    public List<Shard> Shards { get; init; } = [];
    public List<ServerMachine> Machines { get; init; } = [];
    public List<ServerBody> Bodies { get; init; } = [];
    public List<ServerCord> Cords { get; init; } = [];
    // Name of this server's module ("Certification").
    public string CertModuleName { get; init; } = "Certification";

    public string Summary =>
        $"{Modules.Count} modules, {Contents.Count} contents, {Divisions.Count} divisions, {Farms.Count} farms, " +
        $"{FarmContents.Count} farm contents, {Shards.Count} shards, {Machines.Count} machines, {Bodies.Count} bodies, " +
        $"{Cords.Count} cords";

    public Module? ModuleByName(string name) =>
        Modules.FirstOrDefault(m => m.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    public string ModuleName(byte id) => Modules.FirstOrDefault(m => m.Id == id)?.Name ?? "?";

    public Module? CertModule => ModuleByName(CertModuleName);

    public ServerBody? CertBody => CertModule is { } m ? Bodies.FirstOrDefault(b => b.ModuleId == m.Id) : null;

    public ServerMachine? CertMachine => CertBody is { } b ? Machines.FirstOrDefault(m => m.Id == b.MachineId) : null;

    public ServerBody? Body(ushort id) => Bodies.FirstOrDefault(b => b.Id == id);

    public ServerMachine? Machine(uint id) => Machines.FirstOrDefault(m => m.Id == id);

    // Checks the tables and links them like CertificationManager.Load: GlobalManager bodies set their
    // division's GlobalManagerId, MachineManager bodies their machine's MachineManagerId, the
    // certification body is moved to the end of the body list and set to state Blue. Returns
    // warnings for empty tables.
    public List<string> FinishLoad()
    {
        List<string> warnings = [];
        (string, int)[] counts =
        [
            ("_moduleList", Modules.Count), ("_contentList", Contents.Count), ("_divisionList", Divisions.Count),
            ("_farmList", Farms.Count), ("_farmContentList", FarmContents.Count), ("_shardList", Shards.Count),
            ("_serverMachineList", Machines.Count), ("_serverBodyList", Bodies.Count), ("_serverCordList", Cords.Count),
        ];
        foreach ((string name, int n) in counts)
        {
            if (n == 0)
                warnings.Add($"ValidateList: {name} is empty.");
        }

        if (ModuleByName("GlobalManager") is { } gm)
        {
            foreach (ServerBody b in Bodies.Where(b => b.ModuleId == gm.Id))
            {
                if (Divisions.FirstOrDefault(d => d.Id == b.DivisionId) is { } d)
                    d.GlobalManagerId = b.Id;
                else
                    warnings.Add($"GlobalManager body {b.Id} names unknown division {b.DivisionId}");
            }
        }
        if (ModuleByName("MachineManager") is { } mm)
        {
            foreach (ServerBody b in Bodies.Where(b => b.ModuleId == mm.Id))
            {
                if (Machine(b.MachineId) is { } m)
                    m.MachineManagerId = b.Id;
                else
                    warnings.Add($"MachineManager body {b.Id} names unknown machine {b.MachineId}");
            }
        }

        Module cert = CertModule ?? throw new TopologyException($"module '{CertModuleName}' not found in table Module");
        int pos = Bodies.FindIndex(b => b.ModuleId == cert.Id);
        if (pos < 0)
            throw new TopologyException($"no ServerBody of module '{CertModuleName}'");
        ServerBody body = Bodies[pos];
        Bodies.RemoveAt(pos);
        body.State = BodyState.Blue;
        Bodies.Add(body);
        if (CertMachine == null)
            throw new TopologyException("the certification body names an unknown machine");
        return warnings;
    }

    // Keeps the live states of the bodies and cords another topology knows (a reload).
    public void TakeStatesFrom(Topology old)
    {
        foreach (ServerBody b in Bodies)
        {
            if (old.Body(b.Id) is { } ob && !(CertBody?.Id == b.Id))
                b.State = ob.State;
        }
        foreach (ServerCord c in Cords)
        {
            if (old.Cords.FirstOrDefault(o => o.Id == c.Id) is { } oc)
                c.State = oc.State;
        }
    }

    // The body a 0x6003 request certifies (ServerInterface.OnCertificationRequest): a cord to the
    // certification body whose child runs the named module, is certified by the certification body
    // and whose machine has the given address for the cord's bind type.
    public ServerBody? FindCertifiableBody(string moduleName, string address)
    {
        if (ModuleByName(moduleName) is not { } module || CertBody is not { } cert)
            return null;
        foreach (ServerCord cord in Cords.Where(c => c.ParentId == cert.Id))
        {
            if (Body(cord.ChildId) is not { } body || body.ModuleId != module.Id || body.CertifierId != cert.Id)
                continue;
            if (Machine(body.MachineId) is { } machine && machine.IP(cord.BindType) == address)
                return body;
        }
        return null;
    }

    // Payload of the 0xA003 answer: BYTE 1 and the nine lists then BYTE 0 (no certification data),
    // or BYTE 2 alone when the body is unknown. Every table is sent in full like
    // Replace.Certification does; the requesting body goes first because the module takes the first
    // body of the list as its own (CertArch_BuildServerNotifyTargets). Each list is BYTE 0, then
    // (BYTE 1, record) per row, then BYTE 2.
    public byte[] CertificationAnswer(ushort? requester)
    {
        PacketWriter w = new();
        if (requester is not { } id)
            return w.U8(2).ToArray();
        w.U8(1);
        WriteList(w, Modules, (x, r) => r.Write(x));
        WriteList(w, Contents, (x, r) => r.Write(x));
        WriteList(w, Divisions, (x, r) => r.Write(x));
        WriteList(w, Farms, (x, r) => r.Write(x));
        WriteList(w, FarmContents, (x, r) => r.Write(x));
        WriteList(w, Shards, (x, r) => r.Write(x));
        WriteList(w, Machines, (x, r) => r.Write(x));
        WriteList(w, Bodies.Where(b => b.Id == id).Concat(Bodies.Where(b => b.Id != id)), (x, r) => r.Write(x));
        WriteList(w, Cords, (x, r) => r.Write(x));
        w.U8(0);
        return w.ToArray();
    }

    private static void WriteList<T>(PacketWriter w, IEnumerable<T> rows, Action<PacketWriter, T> write)
    {
        w.U8(0);
        foreach (T row in rows)
        {
            w.U8(1);
            write(w, row);
        }
        w.U8(2);
    }

    // 0x2005 (massive) received: BYTE flags; flag 1: body states {BYTE 0, (BYTE 1, WORD id,
    // DWORD state)..., BYTE 2}; flag 2: cord states {BYTE 0, (BYTE 1, DWORD id, DWORD status)...,
    // BYTE 2}. Returns log lines for the states that changed. The certification body and its cords
    // keep the states this server gives them (the answers of the status query name them too).
    public List<string> ApplyStatus(byte[] payload)
    {
        List<string> log = [];
        ushort certId = CertBody?.Id ?? 0;
        PacketReader r = new(payload);
        byte flags = r.U8();
        if ((flags & 1) != 0)
        {
            r.U8();
            while (r.U8() != 2)
            {
                ushort id = r.U16();
                uint st = r.U32();
                if (Body(id) is { } b)
                {
                    if (id == certId || b.State == st)
                        continue;
                    b.State = st;
                    log.Add($"ServerBody#{id} [{ModuleName(b.ModuleId)}] changed to {BodyState.Name(st)}");
                }
                else
                {
                    log.Add($"ServerBody#{id} (unknown) changed to {BodyState.Name(st)}");
                }
            }
        }
        if ((flags & 2) != 0)
        {
            r.U8();
            while (r.U8() != 2)
            {
                uint id = r.U32();
                uint st = r.U32();
                if (Cords.FirstOrDefault(c => c.Id == id) is { } c)
                {
                    if (c.ChildId == certId || c.ParentId == certId || c.State == st)
                        continue;
                    c.State = st;
                    log.Add($"ServerCord#{id} ({c.ChildId} -> {c.ParentId}) changed to {BodyState.CordName(st)}");
                }
                else
                {
                    log.Add($"ServerCord#{id} (unknown) changed to {BodyState.CordName(st)}");
                }
            }
        }
        return log;
    }

    // Payload of a 0x6005 query for every body and cord (BYTE 3, the body IDs, the cord IDs).
    public byte[] StatusQuery()
    {
        PacketWriter w = new();
        w.U8(3).U8(0);
        foreach (ServerBody b in Bodies)
            w.U8(1).U16(b.Id);
        w.U8(2).U8(0);
        foreach (ServerCord c in Cords)
            w.U8(1).U32(c.Id);
        w.U8(2);
        return w.ToArray();
    }

    // Answer to a 0x6005 query (CServerProcessMain::OnMsg_6005): massive 0x2005 with the flags echoed
    // and the state of each asked body / cord (0 when unknown).
    public Packet StatusAnswer(byte[] query)
    {
        PacketReader r = new(query);
        PacketWriter w = new();
        byte flags = r.U8();
        w.U8(flags);
        if ((flags & 1) != 0)
        {
            r.U8();
            w.U8(0);
            while (r.U8() != 2)
            {
                ushort id = r.U16();
                w.U8(1).U16(id).U32(Body(id)?.State ?? 0);
            }
            w.U8(2);
        }
        if ((flags & 2) != 0)
        {
            r.U8();
            w.U8(0);
            while (r.U8() != 2)
            {
                uint id = r.U32();
                w.U8(1).U32(id).U32(Cords.FirstOrDefault(c => c.Id == id)?.State ?? 0);
            }
            w.U8(2);
        }
        return new Packet(Opcode.ServerStatus) { Payload = w.ToArray(), Massive = true };
    }
}
