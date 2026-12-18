using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text;
using OpenVSRO.BSNet.Security;
using OpenVSRO.Certification;
using OpenVSRO.Certification.Data;
using OpenVSRO.Certification.Net;

namespace OpenVSRO.Tests;

// Tests of the certification server (Tools\CertificationServer): the cases of the Rust tool's unit
// and loopback tests.
internal static class CertificationTests
{
    private static void Check(bool condition, string what)
    {
        if (!condition)
            throw new Exception("check failed: " + what);
    }

    private static void Same(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b, string what) =>
        Check(a.SequenceEqual(b), $"{what}: {Convert.ToHexString(a)} != {Convert.ToHexString(b)}");

    // Certification (1), GlobalManager (2), MachineManager (3), GatewayServer (4), FarmManager (5),
    // SR_ShardManager (6); the certification body first in the table.
    private static Topology Sample()
    {
        Topology t = new()
        {
            Modules =
            {
                new(1, "Certification"), new(2, "GlobalManager"), new(3, "MachineManager"), new(4, "GatewayServer"),
                new(5, "FarmManager"), new(6, "SR_ShardManager"),
            },
            Contents = { new(1, "SR") },
            Divisions = { new Division { Id = 1, Name = "Division", DBConfig = "DB=acc" } },
            Farms = { new(1, 1, "Farm", "DB=f") },
            FarmContents = { new(1, 1) },
            Shards =
            {
                new Shard { Id = 64, FarmId = 1, ContentId = 1, Name = "TestShard", DBConfig = "DB=shard", LogDBConfig = "DB=log", MaxUser = 1000, ShardManagerId = 6 },
            },
            Machines = { new ServerMachine { Id = 1, DivisionId = 1, Name = "Machine", PublicIP = "192.0.2.1", PrivateIP = "127.0.0.1" } },
        };
        (ushort, byte, byte, byte, ushort, ushort, ushort)[] bodies =
            [(1, 1, 0, 0, 0, 0, 32000), (2, 2, 1, 0, 0, 1, 15880), (3, 3, 1, 0, 0, 2, 0), (4, 4, 1, 0, 0, 2, 15779),
             (5, 5, 1, 1, 0, 2, 15882), (6, 6, 1, 1, 64, 5, 0)];
        foreach ((ushort id, byte module, byte div, byte farm, ushort shard, ushort certifier, ushort port) in bodies)
        {
            t.Bodies.Add(new ServerBody
            {
                Id = id, ModuleId = module, DivisionId = div, FarmId = farm, ShardId = shard, MachineId = 1, CertifierId = certifier,
                BindPort = port,
            });
        }
        (uint, ushort, ushort)[] cords = [(1, 2, 1), (2, 3, 2), (3, 4, 2), (4, 5, 2), (5, 6, 5)];
        foreach ((uint id, ushort child, ushort parent) in cords)
            t.Cords.Add(new ServerCord { Id = id, ChildId = child, ParentId = parent, BindType = 1 });
        t.FinishLoad();
        return t;
    }

    private static byte[] Record(Action<PacketWriter> write)
    {
        PacketWriter w = new();
        write(w);
        return w.ToArray();
    }

    // -------------------------------------------------------------------------------------------

    public static void ConfigAndConnectionStrings()
    {
        const string sample = """
            <?xml version="1.0"?>
            <CertificationConfig xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance" xmlns:xsd="http://www.w3.org/2001/XMLSchema">
              <!-- CERTIFICATION DATABASE -->
              <CertificationConnectionString>Data Source=.\SQLEXPRESS;Initial Catalog=SRO_CERTIFICATION;User ID=USER;Password=PASSWORD</CertificationConnectionString>
              <Billing IP="192.0.2.10" Port="15778">
                <ConnectionString>Data Source=.\SQLEXPRESS;Initial Catalog=SRO_VT_ACCOUNT;User ID=USER;Password=PASSWORD</ConnectionString>
                <WhitelistHosts><string>localhost</string></WhitelistHosts>
                <WhitelistIPs><string>127.0.0.1</string><string>192.0.2.10</string></WhitelistIPs>
              </Billing>
              <Unknown>kept</Unknown>
            </CertificationConfig>
            """;
        CertificationConfig c = CertificationConfig.Parse(sample, @"C:\srv\Config\Certification.xml");
        Check(c.CertificationConnectionString.Contains("SRO_CERTIFICATION"), "connection string");
        Check(c.Billing is { IP: "192.0.2.10", Port: 15778 }, "billing address");
        Check(c.Billing!.WhitelistIPs.SequenceEqual(["127.0.0.1", "192.0.2.10"]), "white IPs");
        Check(c.Billing.WhitelistHosts.SequenceEqual(["localhost"]), "white hosts");
        Check(c.CertificationModule == "Certification" && c.SecurityMode == CertSecurityMode.None && c.ListenPort == null, "defaults");

        string ext = sample.Replace("</Billing>",
            "<SilkHashKeySource>..\\SR_GameServer.exe</SilkHashKeySource></Billing><Security Mode=\"Basic\" ConstantsSource=\"gw.exe\"/>" +
            "<Listen IP=\"0.0.0.0\" Port=\"32001\"/><CertificationOdbcDriver>ODBC Driver 17 for SQL Server</CertificationOdbcDriver>");
        c = CertificationConfig.Parse(ext, @"C:\srv\Config\Certification.xml");
        Check(c.SecurityMode == CertSecurityMode.Basic && c.ListenPort == 32001 && c.ListenIP == "0.0.0.0", "extensions");
        Check(c.ResolvePath(c.Billing!.SilkHashKeySource!) == @"C:\srv\SR_GameServer.exe", "relative path");
        Check(c.CertificationOdbcDriver == "ODBC Driver 17 for SQL Server", "driver");

        bool threw = false;
        try
        {
            CertificationConfig.Parse("<Other/>", "x.xml");
        }
        catch (ConfigException)
        {
            threw = true;
        }
        Check(threw, "wrong root rejected");

        // Save keeps comments and unknown elements and reads back the same values.
        string dir = Path.Combine(Path.GetTempPath(), "openvsro-cert-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string path = Path.Combine(dir, "Certification.xml");
            File.WriteAllText(path, sample);
            CertificationConfig s = CertificationConfig.Load(path);
            s.Billing!.WhitelistIPs.Add("10.0.0.5");
            s.ListenPort = 32010;
            s.Save();
            string text = File.ReadAllText(path);
            Check(text.Contains("CERTIFICATION DATABASE") && text.Contains("<Unknown>kept</Unknown>"), "comment and unknown element kept");
            CertificationConfig back = CertificationConfig.Load(path);
            Check(back.Billing!.WhitelistIPs.Count == 3 && back.ListenPort == 32010, "saved values");
        }
        finally
        {
            Directory.Delete(dir, true);
        }

        (string odbc, int timeout) = ConnectionStrings.ToOdbc(
            "Data Source=.\\INST;Initial Catalog=DB;User ID=u;Password=p;w;Connect Timeout=30", "ODBC Driver 17 for SQL Server");
        Check(odbc == "DRIVER=ODBC Driver 17 for SQL Server;SERVER=(local)\\INST;DATABASE=DB;UID=u;PWD=p;TrustServerCertificate=yes", odbc);
        Check(timeout == 30, "timeout");
        (odbc, _) = ConnectionStrings.ToOdbc("Server=tcp:(local),1433;Database=X;Integrated Security=SSPI;TrustServerCertificate=false", "D");
        Check(odbc == "DRIVER=D;SERVER=tcp:localhost,1433;DATABASE=X;Trusted_Connection=yes;TrustServerCertificate=no", odbc);
        (odbc, _) = ConnectionStrings.ToOdbc("Data Source=h;Password='a;b'", "D");
        Check(odbc.Contains("PWD={a;b}"), "quoted password: " + odbc);
        Check(ConnectionStrings.DatabaseName("Data Source=x;Initial Catalog=SRO_X;Password=secret") == "SRO_X", "database name");
        Check(ConnectionStrings.ToOdbc("Driver={SQL Server};Server=x").Odbc == "Driver={SQL Server};Server=x", "ODBC string kept");
    }

    public static void RecordsAndTopology()
    {
        Topology t = Sample();
        Check(Record(t.Modules[0].Write).Length == Module.Size, "module size");
        Check(Record(t.Contents[0].Write).Length == Content.Size, "content size");
        Check(Record(t.Divisions[0].Write).Length == Division.Size, "division size");
        Check(Record(t.Farms[0].Write).Length == Farm.Size, "farm size");
        Check(Record(t.FarmContents[0].Write).Length == FarmContent.Size, "farm content size");
        Check(Record(t.Machines[0].Write).Length == ServerMachine.Size, "machine size");
        Check(Record(t.Bodies[0].Write).Length == ServerBody.Size, "body size");
        Check(Record(t.Cords[0].Write).Length == ServerCord.Size, "cord size");
        byte[] shard = Record(t.Shards[0].Write);
        Check(shard.Length == Shard.Size, "shard size");
        // CERT_SHARD: name at +4, max user +548, manager +550
        Same(shard.AsSpan(4, 9), "TestShard"u8, "shard name");
        Check(BinaryPrimitives.ReadUInt16LittleEndian(shard.AsSpan(548)) == 1000, "max user");
        Check(BinaryPrimitives.ReadUInt16LittleEndian(shard.AsSpan(550)) == 6, "shard manager");
        // CERT_MACHINE: private ip +53, MachineManager +69; CERT_DIVISION: GlobalManager +289
        byte[] machine = Record(t.Machines[0].Write);
        Same(machine.AsSpan(53, 9), "127.0.0.1"u8, "private ip");
        Check(BinaryPrimitives.ReadUInt16LittleEndian(machine.AsSpan(69)) == 3, "machine manager");
        Check(BinaryPrimitives.ReadUInt16LittleEndian(Record(t.Divisions[0].Write).AsSpan(289)) == 2, "global manager");
        // SERVER_BODY: parent +12, port +14
        byte[] gm = Record(t.Body(2)!.Write);
        Check(BinaryPrimitives.ReadUInt16LittleEndian(gm.AsSpan(12)) == 1 && BinaryPrimitives.ReadUInt16LittleEndian(gm.AsSpan(14)) == 15880, "body fields");
        // ByValTStr: at most size-1 characters
        byte[] farm = Record(new Farm(1, 1, new string('x', 40), "").Write);
        Check(farm[33] == 0 && farm[32] == (byte)'x', "string cut");

        Check(t.Bodies[^1].Id == 1 && t.Bodies[^1].State == BodyState.Blue, "certification body last, Blue");
        Check(t.FindCertifiableBody("GlobalManager", "127.0.0.1")?.Id == 2, "GlobalManager certified");
        Check(t.FindCertifiableBody("GlobalManager", "192.0.2.1") == null, "wrong bind address");
        Check(t.FindCertifiableBody("GatewayServer", "127.0.0.1") == null, "not certified here");
        Same(t.CertificationAnswer(null), [2], "rejected answer");

        // 0x2005 {1, 0, 1, WORD 2, DWORD 5, 2}
        List<string> log = t.ApplyStatus([1, 0, 1, 2, 0, 5, 0, 0, 0, 2]);
        Check(log.Count == 1 && log[0] == "ServerBody#2 [GlobalManager] changed to Blue", log.FirstOrDefault() ?? "no line");
        Packet a = t.StatusAnswer([3, 0, 1, 2, 0, 1, 99, 0, 2, 0, 1, 1, 0, 0, 0, 2]);
        Same(a.Payload, [3, 0, 1, 2, 0, 5, 0, 0, 0, 1, 99, 0, 0, 0, 0, 0, 2, 0, 1, 1, 0, 0, 0, 0, 0, 0, 0, 2], "status answer");
        Check(a.Opcode == Opcode.ServerStatus && a.Massive, "status opcode");
    }

    public static void MassiveAndSecurity()
    {
        Packet p = Packet.CreateMassive(0xA003);
        p.Payload = [.. Enumerable.Range(0, 10000).Select(i => (byte)i)];
        List<Packet> parts = Massive.Split(p);
        Check(parts.Count == 4, "4 packets");
        Same(parts[0].Payload, [1, 3, 0, 0x03, 0xA0], "header");
        Check(parts[1].Payload.Length == 4090 && parts[3].Payload.Length == 1 + 10000 - 2 * 4089, "part sizes");
        MassiveAssembler asm = new();
        Packet? done = null;
        foreach (Packet part in parts)
            done = asm.Push(part) ?? done;
        Check(done != null && done.Opcode == 0xA003 && done.Payload.AsSpan().SequenceEqual(p.Payload), "reassembled");
        Check(new MassiveAssembler().Push(new Packet(0x600D) { Payload = [0, 1, 2] }) == null, "part without header dropped");

        // None: option 1 and plain packets
        SessionSecurity none = SessionSecurity.Create(CertSecurityMode.None);
        Same(none.HandshakePayload(), [1], "None payload");
        Same(none.Encode(new Packet(0x2001) { Payload = [1, 2, 3] }, true), [3, 0, 0x01, 0x20, 0, 0, 1, 2, 3], "plain wire");

        // Basic: module-signed packets pass, a replay fails, replies decrypt on the module side.
        HandshakeParam hp = new() { Options = SecurityOptions.BlowFish | SecurityOptions.CountCrc, CountSeed = 77, CrcSeed = 12, BlowFishKey = [9, 8, 7, 6, 5, 4, 3, 2] };
        SessionSecurity server = SessionSecurity.Create(hp);
        Same(server.HandshakePayload(), [6, 9, 8, 7, 6, 5, 4, 3, 2, 77, 0, 0, 0, 12, 0, 0, 0], "Basic payload");
        SecurityState module = new();
        module.ApplyHandshakeFlags(hp);
        for (int i = 0; i < 20; ++i)
        {
            Packet q = new(0x6003) { Payload = [.. Enumerable.Range(0, i).Select(x => (byte)x)], Encrypted = i % 2 == 0 };
            byte[] wire = SessionSecurity.SignAsModule(module, q, q.Encrypted);
            Check(wire.Length == 2 + server.RemainingWireLength(BinaryPrimitives.ReadUInt16LittleEndian(wire)), "wire length");
            Packet back = server.Decode(wire);
            Check(back.Opcode == 0x6003 && back.Payload.AsSpan().SequenceEqual(q.Payload), "decoded " + i);
            byte[] reply = server.Encode(q, true);
            if (q.Encrypted)
            {
                module.BlowFish.Decrypt(reply.AsSpan(2));
            }
            Check(reply[4] == 0 && reply[5] == 0 && reply.AsSpan(6, q.Payload.Length).SequenceEqual(q.Payload), "reply " + i);
        }
        byte[] once = SessionSecurity.SignAsModule(module, new Packet(0x2001), false);
        server.Decode(once);
        bool replay = false;
        try
        {
            server.Decode(once);
        }
        catch (SecurityException)
        {
            replay = true;
        }
        Check(replay, "replayed packet rejected");
    }

    private sealed class FixedSilk : ISilkSource
    {
        public Task<(SilkData Data, SilkError Error, string Message)> GetSilkAsync(int jid) => Task.FromResult(jid switch
        {
            42 => (new SilkData(1234, 56, 7), SilkError.None, ""),
            6 => (default(SilkData), SilkError.Query, "boom"),
            _ => (default(SilkData), SilkError.UserNotFound, ""),
        });
    }

    public static void BillingAndSilkKey()
    {
        Check(BillingServer.Md5Hex("abc") == "900150983cd24fb0d6963f7d28e17f72", "md5");
        Check(BillingServer.SilkAnswer(5, new SilkData(100, 20, 3), "KEY") == "1:100,20,3," + BillingServer.Md5Hex("5.100.20.3.KEY"), "silk answer");
        Check(BillingServer.PercentDecode("a%20b+c") == "a b c" && BillingServer.PercentDecode("100%") == "100%", "percent decoding");

        BillingServer b = new([], [IPAddress.Loopback], "KEY", new FixedSilk());
        string Body(string target) => b.RespondAsync(IPAddress.Loopback, target).GetAwaiter().GetResult().Body;
        Check(Body("/billing_serverstate.asp") == "1" && Body("/Billing_ServerState.asp") == "1", "server state");
        Check(Body("/billing_silkdatacall.asp?JID=42").StartsWith("1:1234,56,7,", StringComparison.Ordinal), "silk data");
        Check(Body("/billing_silkdatacall.asp") == "-2" && Body("/billing_silkdatacall.asp?JID=x") == "-2", "no JID");
        Check(Body("/billing_silkdatacall.asp?JID=6") == "-3" && Body("/billing_silkdatacall.asp?JID=7") == "-4", "errors");
        Check(b.RespondAsync(IPAddress.Loopback, "/other.asp").GetAwaiter().GetResult().Status == 500, "unknown page");
        BillingResponse denied = b.RespondAsync(IPAddress.Parse("10.1.2.3"), "/billing_serverstate.asp").GetAwaiter().GetResult();
        Check(denied.Status == 403 && denied.Body == "<HTML><BODY>Access denied</BODY></HTML>", "white list");
        Check(new BillingServer([], [IPAddress.Loopback], null, new FixedSilk()).RespondAsync(IPAddress.Loopback, "/billing_silkdatacall.asp?JID=42")
            .GetAwaiter().GetResult().Body == "-5", "no key");

        // A minimal PE32 image: one section at RVA 0x1000, file offset 0x200, base 0x400000.
        byte[] section = new byte[0x40];
        section[0x10] = 0x68;
        BinaryPrimitives.WriteUInt32LittleEndian(section.AsSpan(0x11), 0x401020);
        "TESTKEY"u8.CopyTo(section.AsSpan(0x20));
        byte[] img = new byte[0x200 + section.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(img.AsSpan(0x3C), 0x80);
        "PE\0\0"u8.CopyTo(img.AsSpan(0x80));
        BinaryPrimitives.WriteUInt16LittleEndian(img.AsSpan(0x86), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(img.AsSpan(0x94), 0xE0);
        BinaryPrimitives.WriteUInt32LittleEndian(img.AsSpan(0xB4), 0x400000);
        int s = 0x80 + 24 + 0xE0;
        BinaryPrimitives.WriteUInt32LittleEndian(img.AsSpan(s + 8), (uint)section.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(img.AsSpan(s + 12), 0x1000);
        BinaryPrimitives.WriteUInt32LittleEndian(img.AsSpan(s + 16), (uint)section.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(img.AsSpan(s + 20), 0x200);
        section.CopyTo(img, 0x200);
        Check(SilkHashKey.VAToOffset(img, 0x401010) == 0x210, "VA to offset");
        Check(SilkHashKey.FromImage(img, 0x401010) == "TESTKEY", "key read");
        bool bad = false;
        try
        {
            SilkHashKey.FromImage(img, 0x401000);
        }
        catch (InvalidDataException)
        {
            bad = true;
        }
        Check(bad, "no push rejected");
    }

    // -------------------------------------------------------------------------------------------
    // Loopback: the module side of a session against the running host.

    private sealed class ModuleClient : IDisposable
    {
        private readonly TcpClient _tcp = new();
        private readonly NetworkStream _stream;
        private readonly SecurityState _security = new();
        private readonly MassiveAssembler _assembler = new();

        public SecurityOptions Options { get; }

        public ModuleClient(IPEndPoint ep)
        {
            _tcp.Connect(ep);
            _tcp.ReceiveTimeout = 5000;
            _stream = _tcp.GetStream();
            Packet hello = ReadRaw() ?? throw new Exception("no handshake");
            Check(hello.Opcode == Opcode.Handshake, "0x5000 first");
            PacketReader r = hello.Reader();
            HandshakeParam p = new() { Options = (SecurityOptions)r.U8() };
            if ((p.Options & SecurityOptions.BlowFish) != 0)
                p.BlowFishKey = r.Bytes(8).ToArray();
            if ((p.Options & SecurityOptions.CountCrc) != 0)
            {
                p.CountSeed = r.U32();
                p.CrcSeed = r.U32();
            }
            Options = p.Options;
            _security.ApplyHandshakeFlags(p);
            Send(new Packet(Opcode.HandshakeAccept));
        }

        private bool Secure => (Options & SecurityOptions.NoSecurity) == 0;

        public Packet? ReadRaw()
        {
            byte[] size = new byte[2];
            try
            {
                _stream.ReadExactly(size);
            }
            catch (Exception e) when (e is EndOfStreamException or IOException)
            {
                return null;
            }
            ushort field = BinaryPrimitives.ReadUInt16LittleEndian(size);
            int n = field & 0x7FFF;
            bool enc = (field & 0x8000) != 0;
            byte[] wire = new byte[2 + (enc ? BlowFish.AlignUp8(n + 4) : n + 4)];
            size.CopyTo(wire, 0);
            _stream.ReadExactly(wire.AsSpan(2));
            if (enc)
                _security.BlowFish.Decrypt(wire.AsSpan(2));
            Check(wire[4] == 0 && wire[5] == 0, "server sends no count/CRC");
            return new Packet(BinaryPrimitives.ReadUInt16LittleEndian(wire.AsSpan(2))) { Payload = wire.AsSpan(6, n).ToArray(), Encrypted = enc };
        }

        public Packet Read()
        {
            while (true)
            {
                Packet p = ReadRaw() ?? throw new Exception("connection closed");
                if (p.Opcode != Opcode.Massive)
                    return p;
                if (_assembler.Push(p) is { } m)
                    return m;
            }
        }

        public void Send(Packet p)
        {
            foreach (Packet part in p.Massive ? Massive.Split(p) : [p])
            {
                bool enc = part.Encrypted && Secure && (Options & SecurityOptions.BlowFish) != 0;
                _stream.Write(Secure ? SessionSecurity.SignAsModule(_security, part, enc) : SessionSecurity.Create(CertSecurityMode.None).Encode(part, true));
            }
        }

        public void WriteRaw(byte[] bytes) => _stream.Write(bytes);

        public void Identify(string name)
        {
            Send(new Packet(Opcode.ModuleIdentification) { Payload = new PacketWriter().String(name).U8(1).ToArray() });
            Packet a = Read();
            PacketReader r = a.Reader();
            Check(a.Opcode == Opcode.ModuleIdentification && r.String() == "Certification" && r.U8() == 1, "identification answer");
        }

        public Packet Certify(string module, string address, bool encrypted = false)
        {
            Send(new Packet(Opcode.CertificationReq) { Payload = new PacketWriter().String(module).String(address).ToArray(), Encrypted = encrypted });
            Packet a = Read();
            Check(a.Opcode == Opcode.CertificationAck && a.Massive, "0xA003 massive");
            return a;
        }

        public void Dispose() => _tcp.Dispose();
    }

    // The bodies list of an 0xA003 answer (null when rejected).
    private static List<byte[]>? Bodies(Packet a)
    {
        PacketReader r = a.Reader();
        if (r.U8() != 1)
            return null;
        int[] sizes = [Module.Size, Content.Size, Division.Size, Farm.Size, FarmContent.Size, Shard.Size, ServerMachine.Size, ServerBody.Size, ServerCord.Size];
        List<byte[]>? bodies = null;
        for (int i = 0; i < sizes.Length; ++i)
        {
            Check(r.U8() == 0, "list start");
            List<byte[]> rows = [];
            byte flag;
            while ((flag = r.U8()) != 2)
            {
                Check(flag == 1, "row flag");
                rows.Add(r.Bytes(sizes[i]).ToArray());
            }
            if (i == 7)
                bodies = rows;
        }
        Check(r.U8() == 0 && r.Remaining == 0, "no certification data, nothing after");
        return bodies;
    }

    private static CertificationHost StartHost(CertSecurityMode mode, out Topology topo)
    {
        CertificationConfig cfg = new()
        {
            Path = Path.Combine(Path.GetTempPath(), "cert-test.xml"),
            CertificationConnectionString = "unused",
            SecurityMode = mode,
            ListenIP = "127.0.0.1",
            ListenPort = 0,
            Billing = new BillingConfig { IP = "127.0.0.1", Port = 0, WhitelistHosts = ["localhost"], SilkHashKey = "TESTKEY" },
        };
        CertificationHost host = new(cfg);
        topo = Sample();
        host.StartAsync(topo, new FixedSilk()).GetAwaiter().GetResult();
        return host;
    }

    public static void Loopback()
    {
        Log.ConsoleEnabled = false;
        // no status queries in the middle of the expected answers
        CertificationHost.StatusPollInterval = TimeSpan.FromHours(1);
        foreach (CertSecurityMode mode in new[] { CertSecurityMode.None, CertSecurityMode.Basic })
        {
            CertificationHost host = StartHost(mode, out Topology topo);
            try
            {
                IPEndPoint ep = host.ListenEndPoint!;
                using ModuleClient c = new(ep);
                Check(c.Options == (mode == CertSecurityMode.None ? SecurityOptions.NoSecurity : SecurityOptions.BlowFish | SecurityOptions.CountCrc), "options");
                c.Identify("GlobalManager");
                List<byte[]> bodies = Bodies(c.Certify("GlobalManager", "127.0.0.1", encrypted: mode == CertSecurityMode.Basic))!;
                Check(bodies.Count == 6 && BinaryPrimitives.ReadUInt16LittleEndian(bodies[0]) == 2, "requesting body first");
                Check(BinaryPrimitives.ReadUInt16LittleEndian(bodies[^1]) == 1 && BinaryPrimitives.ReadUInt32LittleEndian(bodies[^1].AsSpan(16)) == 5,
                    "certification body last, Blue");
                Check(host.Sessions().Any(s => s.Module == "GlobalManager" && s.BodyId == 2), "session info");

                // rejected certifications: wrong address, unknown module ends the session
                Check(Bodies(c.Certify("GlobalManager", "10.9.9.9")) == null, "wrong address rejected");

                // status update and query
                c.Send(new Packet(Opcode.ServerStatus) { Massive = true, Payload = new PacketWriter().U8(3).U8(0).U8(1).U16(2).U32(5).U8(2).U8(0).U8(1).U32(1).U32(2).U8(2).ToArray() });
                c.Send(new Packet(Opcode.ServerStatusReq) { Massive = true, Payload = new PacketWriter().U8(3).U8(0).U8(1).U16(2).U8(1).U16(77).U8(2).U8(0).U8(1).U32(1).U8(2).ToArray() });
                Packet st = c.Read();
                Check(st.Opcode == Opcode.ServerStatus, "0x2005 answer");
                Same(st.Payload, new PacketWriter().U8(3).U8(0).U8(1).U16(2).U32(5).U8(1).U16(77).U32(0).U8(2).U8(0).U8(1).U32(1).U32(2).U8(2).ToArray(), "status answer");

                // relayed shard updates
                c.Send(new Packet(Opcode.RelayReq) { Payload = new PacketWriter().U32(7).U16(1).U16(0x6310).U16(64).U8(1).U16(500).ToArray() });
                Packet r = c.Read();
                Check(r.Opcode == Opcode.RelayAck, "0xA008");
                Same(r.Payload, new PacketWriter().U8(1).U32(7).U16(0xA310).U8(1).U16(64).U8(1).U16(500).ToArray(), "max user answer");
                c.Send(new Packet(Opcode.RelayReq) { Payload = new PacketWriter().U32(8).U16(1).U16(0x6310).U16(64).U8(0).String("NewName").ToArray() });
                Same(c.Read().Payload, new PacketWriter().U8(1).U32(8).U16(0xA310).U8(1).U16(64).U8(0).String("NewName").ToArray(), "rename answer");
                lock (host.TopologyLock)
                    Check(topo.Shards[0].MaxUser == 500 && topo.Shards[0].Name == "NewName", "shard changed");
                c.Send(new Packet(Opcode.RelayReq) { Payload = new PacketWriter().U32(9).U16(1).U16(0x6310).U16(99).U8(1).U16(10).ToArray() });
                Check(c.Read().Payload[7] == 2, "unknown shard fails");
                c.Send(new Packet(Opcode.RelayReq) { Payload = new PacketWriter().U32(10).U16(5).U16(0x6310).ToArray() });
                Same(c.Read().Payload, [2, 10, 0, 0, 0, 0x10, 0x63], "other target");

                // a client that disconnects mid-packet and a garbage client do not disturb others
                using (ModuleClient half = new(ep))
                    half.WriteRaw([20, 0, 3]);
                using (TcpClient g = new())
                {
                    g.Connect(ep);
                    g.GetStream().Write(Enumerable.Repeat((byte)0xFF, 64).ToArray());
                }
                using ModuleClient d = new(ep);
                d.Identify("MachineManager");
                Check(Bodies(d.Certify("GlobalManager", "127.0.0.1")) != null, "new session works");

                // an unknown module name ends the session
                using ModuleClient u = new(ep);
                u.Send(new Packet(Opcode.ModuleIdentification) { Payload = new PacketWriter().String("NoSuchModule").U8(1).ToArray() });
                Check(u.ReadRaw() == null, "unknown module closed");

                // billing pages over HTTP
                IPEndPoint bep = host.BillingEndPoint!;
                (int code, string body) = HttpGet(bep, "/billing_serverstate.asp");
                Check(code == 200 && body == "1", "HTTP server state");
                (code, body) = HttpGet(bep, "/billing_silkdatacall.asp?JID=42");
                string[] v = body.Split(':')[1].Split(',');
                Check(code == 200 && v[0] == "1234" && v[3] == BillingServer.Md5Hex("42.1234.56.7.TESTKEY"), "HTTP silk data: " + body);
                Check(HttpGet(bep, "/nothing").Status == 500, "HTTP unknown page");
            }
            finally
            {
                host.StopAsync().GetAwaiter().GetResult();
            }
            Check(host.State == HostState.Stopped && host.ListenEndPoint == null, "stopped");
        }
    }

    private static (int Status, string Body) HttpGet(IPEndPoint ep, string target)
    {
        using TcpClient c = new();
        c.Connect(ep);
        c.ReceiveTimeout = 5000;
        NetworkStream s = c.GetStream();
        s.Write(Encoding.ASCII.GetBytes($"GET {target} HTTP/1.1\r\nHost: {ep}\r\n\r\n"));
        using MemoryStream ms = new();
        s.CopyTo(ms);
        string text = Encoding.UTF8.GetString(ms.ToArray());
        return (int.Parse(text[9..12]), text[(text.IndexOf("\r\n\r\n", StringComparison.Ordinal) + 4)..]);
    }
}

internal static class CertificationPollTests
{
    private static void Check(bool condition, string what)
    {
        if (!condition)
            throw new Exception("check failed: " + what);
    }

    // The host asks the GlobalManager for every state (0x6005) and applies the 0x2005 answer; the
    // certification body and its cords keep their own states; the cord to the GlobalManager is
    // established while it is connected.
    public static void StatusPoll()
    {
        Log.ConsoleEnabled = false;
        CertificationHost.StatusPollInterval = TimeSpan.FromMilliseconds(100);
        CertificationConfig cfg = new()
        {
            Path = Path.Combine(Path.GetTempPath(), "cert-test.xml"), CertificationConnectionString = "unused",
            ListenIP = "127.0.0.1", ListenPort = 0,
        };
        CertificationHost host = new(cfg);
        Topology topo = CertificationTestsAccess.Sample();
        host.StartAsync(topo).GetAwaiter().GetResult();
        try
        {
            using TcpClient tcp = new();
            tcp.Connect(host.ListenEndPoint!);
            tcp.ReceiveTimeout = 5000;
            NetworkStream s = tcp.GetStream();
            SessionSecurity plain = SessionSecurity.Create(CertSecurityMode.None);
            MassiveAssembler asm = new();
            Packet Read()
            {
                while (true)
                {
                    byte[] size = new byte[2];
                    s.ReadExactly(size);
                    byte[] wire = new byte[2 + plain.RemainingWireLength(BinaryPrimitives.ReadUInt16LittleEndian(size))];
                    size.CopyTo(wire, 0);
                    s.ReadExactly(wire.AsSpan(2));
                    Packet p = plain.Decode(wire);
                    if (p.Opcode != Opcode.Massive)
                        return p;
                    if (asm.Push(p) is { } m)
                        return m;
                }
            }
            void Send(Packet p)
            {
                foreach (Packet part in p.Massive ? Massive.Split(p) : [p])
                    s.Write(plain.Encode(part, true));
            }
            Check(Read().Opcode == Opcode.Handshake, "handshake");
            Send(new Packet(Opcode.HandshakeAccept));
            Send(new Packet(Opcode.ModuleIdentification) { Payload = new PacketWriter().String("GlobalManager").U8(1).ToArray() });
            Read();
            Send(new Packet(Opcode.CertificationReq) { Payload = new PacketWriter().String("GlobalManager").String("127.0.0.1").ToArray() });
            Check(Read().Opcode == Opcode.CertificationAck, "certified");
            lock (host.TopologyLock)
                Check(topo.Cords.First(c => c.Id == 1).State == BodyState.CordEstablished, "own cord established");

            Packet q = Read();
            Check(q.Opcode == Opcode.ServerStatusReq && q.Massive, "status query");
            byte[] want;
            lock (host.TopologyLock)
                want = topo.StatusQuery();
            Check(q.Payload.AsSpan().SequenceEqual(want), "query lists every body and cord");

            // answer: body 4 Blue, body 3 Gray, the certification body 0 (ignored), cord 3 established
            Send(new Packet(Opcode.ServerStatus)
            {
                Massive = true,
                Payload = new PacketWriter().U8(3).U8(0).U8(1).U16(4).U32(5).U8(1).U16(3).U32(4).U8(1).U16(1).U32(0).U8(2)
                    .U8(0).U8(1).U32(3).U32(2).U8(1).U32(1).U32(0).U8(2).ToArray(),
            });
            DateTime until = DateTime.Now.AddSeconds(3);
            bool ok = false;
            while (!ok && DateTime.Now < until)
            {
                Thread.Sleep(50);
                lock (host.TopologyLock)
                {
                    ok = topo.Body(4)!.State == BodyState.Blue && topo.Body(3)!.State == BodyState.Gray
                         && topo.Cords.First(c => c.Id == 3).State == BodyState.CordEstablished;
                }
            }
            Check(ok, "states applied");
            lock (host.TopologyLock)
            {
                Check(topo.Body(1)!.State == BodyState.Blue, "certification body kept");
                Check(topo.Cords.First(c => c.Id == 1).State == BodyState.CordEstablished, "own cord kept");
            }
            Check(BodyState.IsRunning(BodyState.Gray) && BodyState.IsRunning(BodyState.Blue) && !BodyState.IsRunning(BodyState.None), "running rule");

            // A GlobalManager certified before (the server was restarted) only introduces itself: it is
            // still matched to its body and asked for the states.
            tcp.Close();
            DateTime gone = DateTime.Now.AddSeconds(3);
            while (host.Sessions().Count > 0 && DateTime.Now < gone)
                Thread.Sleep(20);
            using TcpClient again = new();
            again.Connect(host.ListenEndPoint!);
            again.ReceiveTimeout = 5000;
            s = again.GetStream();
            asm = new MassiveAssembler();
            Check(Read().Opcode == Opcode.Handshake, "handshake again");
            Send(new Packet(Opcode.HandshakeAccept));
            Send(new Packet(Opcode.ModuleIdentification) { Payload = new PacketWriter().String("GlobalManager").U8(0).ToArray() });
            Check(Read().Opcode == Opcode.ModuleIdentification, "introduced");
            Packet q2 = Read();
            Check(q2.Opcode == Opcode.ServerStatusReq, "reconnected GlobalManager is polled");
            Check(host.Sessions().Single().BodyId == 2, "body found without certification");
            lock (host.TopologyLock)
                Check(topo.Cords.First(c => c.Id == 1).State == BodyState.CordEstablished, "own cord established again");
        }
        finally
        {
            host.StopAsync().GetAwaiter().GetResult();
            CertificationHost.StatusPollInterval = TimeSpan.FromSeconds(2);
        }
    }
}

internal static class CertificationTestsAccess
{
    public static Topology Sample() => (Topology)typeof(CertificationTests)
        .GetMethod("Sample", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.Invoke(null, null)!;
}
