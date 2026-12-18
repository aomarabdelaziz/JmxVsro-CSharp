using OpenVSRO.SroUi.Wpf;
using OpenVSRO.SroUi.Wpf.Controls;

namespace OpenVSRO.Certification.Portal.Shell;

// CertificationPortal.exe --demo: a sample architecture (one division, one farm, one shard on one
// machine) to look at the portal without a database. The server listens on 127.0.0.1 on a free port.
internal static class DemoTopology
{
    public static CertificationConfig Config() => new()
    {
        Path = Path.Combine(Path.GetTempPath(), "CertificationPortal-demo.xml"),
        CertificationConnectionString = "Data Source=(demo);Initial Catalog=SRO_CERTIFICATION",
        ListenIP = "127.0.0.1",
        ListenPort = 0,
    };

    public static Topology Create()
    {
        string[] names = ["Certification", "GlobalManager", "MachineManager", "DownloadServer", "GatewayServer", "FarmManager",
                          "SR_ShardManager", "AgentServer", "SR_GameServer"];
        Topology t = new()
        {
            CertModuleName = "Certification",
            Contents = { new Content(1, "SR") },
            Divisions = { new Division { Id = 1, Name = "SRO_Demo", DBConfig = "DRIVER={SQL Server};DATABASE=SRO_VT_ACCOUNT" } },
            Farms = { new Farm(1, 1, "SRO_Demo_Farm", "") },
            FarmContents = { new FarmContent(1, 1) },
            Shards = { new Shard { Id = 64, FarmId = 1, ContentId = 1, Name = "SRO_Demo", MaxUser = 1000, ShardManagerId = 7 } },
            Machines = { new ServerMachine { Id = 1, DivisionId = 1, Name = "Machine 1", PublicIP = "127.0.0.1", PrivateIP = "127.0.0.1" } },
        };
        for (int i = 0; i < names.Length; ++i)
            t.Modules.Add(new Module((byte)(i + 1), names[i]));
        // id, module, certifier, division, farm, shard, port, state
        (ushort, byte, ushort, byte, byte, ushort, ushort, uint)[] bodies =
        [
            (1, 1, 0, 0, 0, 0, 32000, 0), (2, 2, 1, 1, 0, 0, 15880, BodyState.Blue), (3, 3, 2, 1, 0, 0, 0, BodyState.Blue),
            (4, 4, 2, 1, 0, 0, 15881, BodyState.Blue), (5, 5, 2, 1, 0, 0, 15779, BodyState.Gray), (6, 6, 2, 1, 1, 0, 15882, BodyState.Blue),
            (7, 7, 6, 1, 1, 64, 15883, BodyState.Blue), (8, 8, 6, 1, 1, 64, 15884, BodyState.Wait), (9, 9, 7, 1, 1, 64, 0, BodyState.Red),
        ];
        foreach ((ushort id, byte module, ushort cert, byte div, byte farm, ushort shard, ushort port, uint state) in bodies)
        {
            t.Bodies.Add(new ServerBody
            {
                Id = id, ModuleId = module, CertifierId = cert, DivisionId = div, FarmId = farm, ShardId = shard, MachineId = 1,
                BindPort = port, State = state,
            });
        }
        uint cordId = 1;
        foreach (ServerBody b in t.Bodies.Where(b => b.CertifierId != 0))
        {
            t.Cords.Add(new ServerCord
            {
                Id = cordId++, ChildId = b.Id, ParentId = b.CertifierId, BindType = 1,
                State = b.State == BodyState.Blue ? BodyState.CordEstablished : BodyState.CordBlind,
            });
        }
        t.FinishLoad();
        return t;
    }
}
