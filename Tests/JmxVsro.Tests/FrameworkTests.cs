using System.Buffers.Binary;
using JmxVsro.BSNet;
using JmxVsro.ServerFramework;

namespace JmxVsro.Tests;

/// <summary>Tests of the refactored engine and framework parts that need no network.</summary>
internal static class FrameworkTests
{
    private static void Check(bool condition, string what)
    {
        if (!condition)
            throw new Exception("check failed: " + what);
    }

    // -------------------------------------------------------------------------------------------
    // Packed records of a small architecture

    private static CertModule Module(byte id, string name)
    {
        CertModule m = new();
        m.Raw[0] = id;
        Ansi.SetFixedString(m.Raw.AsSpan(1, 64), name);
        return m;
    }

    private static ServerBody Body(ushort id, byte module, ushort parent, ushort shard = 0, byte division = 1, byte farm = 0)
    {
        ServerBody b = new();
        BinaryPrimitives.WriteUInt16LittleEndian(b.Raw.AsSpan(0), id);
        b.Raw[2] = division;
        b.Raw[3] = farm;
        BinaryPrimitives.WriteUInt16LittleEndian(b.Raw.AsSpan(4), shard);
        BinaryPrimitives.WriteUInt32LittleEndian(b.Raw.AsSpan(6), 1);     // machine 1
        b.Raw[10] = module;
        BinaryPrimitives.WriteUInt16LittleEndian(b.Raw.AsSpan(12), parent);
        BinaryPrimitives.WriteUInt16LittleEndian(b.Raw.AsSpan(14), (ushort)(39000 + id));
        return b;
    }

    private static ServerCord Cord(uint id, ushort from, ushort to)
    {
        ServerCord c = new();
        BinaryPrimitives.WriteUInt32LittleEndian(c.Raw.AsSpan(0), id);
        BinaryPrimitives.WriteUInt16LittleEndian(c.Raw.AsSpan(4), from);
        BinaryPrimitives.WriteUInt16LittleEndian(c.Raw.AsSpan(6), to);
        c.Raw[8] = 1;
        return c;
    }

    private static CertificationLists Lists(ushort fmShard)
    {
        CertDivision division = new();
        division.Raw[0] = 1;
        CertFarm farm = new();
        farm.Raw[0] = 1;
        farm.Raw[1] = 1;
        CertShard shard = new();
        BinaryPrimitives.WriteUInt16LittleEndian(shard.Raw.AsSpan(0), 64);
        shard.Raw[2] = 1;
        CertMachine machine = new();
        BinaryPrimitives.WriteUInt32LittleEndian(machine.Raw.AsSpan(0), 1);
        machine.Raw[4] = 1;
        Ansi.SetFixedString(machine.Raw.AsSpan(37, 16), "127.0.0.1");
        Ansi.SetFixedString(machine.Raw.AsSpan(53, 16), "127.0.0.1");

        // Self: the GlobalManager (2). Certification (1) and FarmManager (4) are its peers; the
        // shard manager (5) and an AgentServer (6) hang off the FarmManager; the GatewayServer (9)
        // has no cord at all.
        return new CertificationLists(
            [Module(1, "Certification"), Module(2, "GlobalManager"), Module(4, "FarmManager"),
             Module(6, "SR_ShardManager"), Module(7, "AgentServer"), Module(9, "GatewayServer")],
            [], [division], [farm], [], [shard], [machine],
            [Body(2, 2, 1), Body(1, 1, 0), Body(4, 4, 1, fmShard, farm: 1), Body(5, 6, 4, 64, farm: 1),
             Body(6, 7, 4, 64, farm: 1), Body(9, 9, 1)],
            [Cord(10, 2, 1), Cord(11, 4, 2), Cord(12, 5, 4), Cord(13, 6, 4)]);
    }

    /// <summary>Linking, indexes, the route table and the notify targets of the architecture model.</summary>
    public static void Architecture()
    {
        ServerArchitecture? arch = ServerArchitecture.Build(Lists(fmShard: 0));
        Check(arch != null, "architecture built");
        Check(arch!.Self.Id == 2, "self is the first body");
        Check(arch.Divisions[0].GlobalManagerId == 2, "division's GlobalManager linked");
        Check(arch.FindBody(5)?.Shard?.Id == 64 && arch.FindBody(5)?.Module?.Name == "SR_ShardManager", "body records linked");
        Check(arch.FindModule("farmmanager")?.Id == 4 && arch.FindModule("FARMMANAGER")?.Id == 4, "module by name, ASCII case ignored");
        Check(arch.FindModule("Farm") == null, "no partial module names");
        Check(arch.CordsOf(4).Select(c => c.Id).SequenceEqual([11u, 12u, 13u]), "cords of a body in list order");

        Check(arch.FindRoute(1)?.Id == 10, "direct route to the certification server");
        Check(arch.FindRoute(4)?.Id == 11, "direct route to the FarmManager");
        Check(arch.FindRoute(5)?.Id == 11 && arch.FindRoute(6)?.Id == 11, "bodies behind the FarmManager routed through its cord");
        Check(arch.FindRoute(9) == null, "no route to a body without cords");
        Check(arch.FindRoute(2) == null, "no route to self");

        Check(arch.NotifyBodies.SequenceEqual([(ushort)1, (ushort)4]), "the peers get the state changes");


        // A common manager (module 2..5) with a shard is a license error.
        Check(ServerArchitecture.Build(Lists(fmShard: 64)) == null, "FarmManager with a shard refused");
        Check(ServerArchitecture.Build(Lists(fmShard: 0) with { Bodies = [] }) == null, "no bodies refused");
    }

    /// <summary>The engine helpers: ASCII comparer, task registry, Msg string writing.</summary>
    public static void EngineHelpers()
    {
        IEqualityComparer<string> ascii = Ansi.AsciiIgnoreCase;
        Check(ascii.Equals("GatewayServer", "gatewayserver") && ascii.GetHashCode("GatewayServer") == ascii.GetHashCode("GATEWAYSERVER"), "ASCII letters fold");
        Check(!ascii.Equals("É", "é"), "only A..Z fold, like ToLowerAscii");

        TaskRegistry tasks = new();
        List<int> stopped = [];
        ProcessTask first = new(1, new StopRecorder(stopped, 1));
        ProcessTask second = new(2, new StopRecorder(stopped, 2));
        Check(tasks.Add(1, first) && tasks.Add(2, second) && !tasks.Add(1, second), "IDs are unique");
        Check(tasks.Find(2) == second && tasks.Find(3) == null, "find by ID");
        tasks.StopAll();
        Check(stopped.SequenceEqual([2, 1]) && tasks.Find(1) == null, "stopped in reverse order and removed");

        Msg msg = new(0x1234);
        msg.WriteString("hello").WriteString(null);
        Check(msg.PayloadSize == 9 && msg.Data[Msg.HeaderSize] == 5 && msg.ReadString() == "hello" && msg.ReadString() == string.Empty,
              "WORD length + characters, written straight into the buffer");

        // A string that does not fit is cut to the capacity (CMsg::StringLength).
        Msg full = new(0x1234);
        full.WriteBytes(new byte[Msg.InlineCapacity - Msg.HeaderSize - 5]);
        full.WriteString("abcdef");
        Check(full.WritePos == Msg.InlineCapacity && full.Data[Msg.InlineCapacity - 1] == (byte)'c', "string cut to the room left");
        bool bThrew = false;
        try
        {
            full.WriteByte(1);
        }
        catch (MsgWriteException)
        {
            bThrew = true;
        }
        Check(bThrew, "a write past the capacity throws");
    }

    /// <summary>The PublicIP setting of Server.cfg replaces the detected address text only when valid.</summary>
    public static void ConfiguredPublicAddress()
    {
        try
        {
            ServerGlobals.Extra["PublicIP"] = "203.0.113.10";
            if (!PublicAddress.TryFind(out string text, out _))
                return;     // no network adapter with an address here
            Check(text == "203.0.113.10", "configured address used");
            foreach (string bad in new[] { "1.2.3.256", "1.2.3", "1.2.3.4.", "1..2.3", "1234.1.1.1", "a.b.c.d" })
            {
                ServerGlobals.Extra["PublicIP"] = bad;
                PublicAddress.TryFind(out text, out _);
                Check(text != bad, $"invalid address {bad} ignored");
            }
        }
        finally
        {
            ServerGlobals.Extra.Clear();
        }
    }

    /// <summary>
    /// Several instances of a module: the Server.cfg block an instance reads, the MachineManager
    /// copy suffix and the program it starts.
    /// </summary>
    public static void ModuleInstances()
    {
        byte[] cfg = System.Text.Encoding.ASCII.GetBytes(
            "Common { PublicIP \"1.2.3.4\" }\r\nAgentServer { Certification \"10.0.0.1\",15882 }\r\n" +
            "AgentServer_2 { Certification \"10.0.0.1\",15882 BindIP \"192.168.2.121\" // AgentServer_3 {\r\n}\r\n");
        Check(ServerConfig.SelectBlock(cfg, "AgentServer", "AgentServer") == "AgentServer", "the plain exe reads the module block");
        Check(ServerConfig.SelectBlock(cfg, "AgentServer", "AgentServer_2") == "AgentServer_2", "a copy reads its own block");
        Check(ServerConfig.SelectBlock(cfg, "AgentServer", "AgentServer_3") == "AgentServer", "a copy without a block (a comment does not count) reads the module block");
        Check(ServerConfig.SelectBlock(cfg, "AgentServer", "") == "AgentServer", "no instance name");
        Check(!ServerConfig.HasBlock(cfg, "Certification"), "a key inside a block is not a block");

        static bool? UI(string text, string module) => ServerConfig.ReadServerUIWindow(System.Text.Encoding.ASCII.GetBytes(text), module);
        const string ui = "common { ServerUI \"window\" }\r\nAgentServer { ServerUI \"console\" }\r\nGatewayServer { PublicIP \"1.2.3.4\" }";
        Check(UI(ui, "AgentServer") == false && UI(ui, "GatewayServer") == true, "ServerUI: the module's block over the common one");
        Check(UI("AgentServer { ServerUI \"window\" }", "GatewayServer") is null && UI("common { ServerUI \"x\" }", "AgentServer") is null,
              "ServerUI: another module's or an unknown value does not count");

        try
        {
            ServerConfig.Parse(cfg, "AgentServer_2");
            Check(ServerGlobals.FindExtraValue("BindIP") == "192.168.2.121" && ServerGlobals.FindExtraValue("PublicIP") == "1.2.3.4",
                  "the instance block's keys and the common block's");
            Check(PublicAddress.IsIPv4Text("192.168.2.121") && !PublicAddress.IsIPv4Text("192.168.2") && !PublicAddress.IsIPv4Text("host"),
                  "BindIP must be an a.b.c.d address");
        }
        finally
        {
            ServerGlobals.Extra.Clear();
            ServerGlobals.CertificationIP = string.Empty;
            ServerGlobals.CertificationPort = 0;
        }

        Check(MachineManager.Processes.ModuleProcessManager.SuffixOf("MachineManager_2", "MachineManager") == "_2"
              && MachineManager.Processes.ModuleProcessManager.SuffixOf("MachineManager", "MachineManager") == "", "MachineManager copy suffix");
        string folder = Path.Combine(Path.GetTempPath(), "jmxvsro_instances_" + Environment.ProcessId);
        Directory.CreateDirectory(folder);
        try
        {
            File.WriteAllBytes(Path.Combine(folder, "AgentServer_2.exe"), []);
            MachineManager.Processes.ModuleProcessManager processes = new(folder, MachineManager.MachineManagerOptions.Default) { InstanceSuffix = "_2" };
            Check(processes.ResolveInstance("AgentServer") == "AgentServer_2", "the copy of the MachineManager's suffix is used");
            Check(processes.ResolveInstance("SR_GameServer") == "SR_GameServer", "without such a copy the module itself");
            MachineManager.Processes.ModuleProcessManager plain = new(folder, MachineManager.MachineManagerOptions.Default) { InstanceSuffix = "" };
            Check(plain.ResolveInstance("AgentServer") == "AgentServer", "the plain MachineManager starts the plain module");
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    private sealed class StopRecorder(List<int> stopped, int id) : ServiceObject
    {
        public override void Run(ProcessTask task, int nIndex)
        {
        }

        public override void SignalStop()
        {
            lock (stopped)
                stopped.Add(id);
        }
    }
}
