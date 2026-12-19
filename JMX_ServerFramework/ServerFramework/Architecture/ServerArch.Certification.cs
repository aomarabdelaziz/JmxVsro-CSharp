using OpenVSRO.BSNet;

namespace OpenVSRO.ServerFramework;

// Certification (CertArch.cpp): reading the architecture of the certification answer, and the
// certifier's side, which answers a child body's request with the part of the architecture it needs.
public static partial class ServerArch
{
    /// <summary>
    /// Reads the 0xA003 architecture (nine record lists, optional certification data) and makes
    /// it <see cref="Current"/>. False when it is malformed or unusable.
    /// </summary>
    public static bool ParseCertification(MassiveMsg msg)
    {
        int nRemaining = msg.UnreadSize;
        CertificationLists lists = new([], [], [], [], [], [], [], [], []);
        // Not in the original (which only failed): the list that could not be read is logged.
        string? failed =
            !CertList.Read(msg, ref nRemaining, lists.Modules) || lists.Modules.Count == 0 ? "modules"
            : !CertList.Read(msg, ref nRemaining, lists.Contents) ? "contents"
            : !CertList.Read(msg, ref nRemaining, lists.Divisions) ? "divisions"
            : !CertList.Read(msg, ref nRemaining, lists.Farms) ? "farms"
            : !CertList.Read(msg, ref nRemaining, lists.FarmContents) ? "farm contents"
            : !CertList.Read(msg, ref nRemaining, lists.Shards) ? "shards"
            : !CertList.Read(msg, ref nRemaining, lists.Machines) ? "machines"
            : !CertList.Read(msg, ref nRemaining, lists.Bodies) || lists.Bodies.Count == 0 ? "bodies"
            : !CertList.Read(msg, ref nRemaining, lists.Cords) ? "cords"
            : nRemaining < 1 ? "certification data flag"
            : null;
        if (failed != null)
        {
            Log.Warning($"certification answer refused : the {failed} list cannot be read ({nRemaining} bytes left)");
            return false;
        }

        byte bHasCertData = msg.ReadByte();
        if (bHasCertData != 0 && !CertData.ReadRecordLists(msg))
        {
            Log.Warning("certification answer refused : the certification data (address groups, settings) cannot be read");
            return false;
        }

        ServerArchitecture? arch = ServerArchitecture.Build(lists);
        if (arch == null)
            return false;
        s_current = arch;
        return true;
    }

    /// <summary>
    /// Certifier side of 0x6003 {module name, public address}: writes {1, the part of the
    /// architecture the requesting body needs} to the reply, or {2} for an unknown body.
    /// </summary>
    public static bool OnCertificationRequest(Msg msg, MassiveMsg reply)
    {
        string module = msg.ReadString();
        string address = msg.ReadString();
        Log.Notify($"Certification request from : {module}({address})");

        ServerArchitecture? arch = s_current;
        ServerBody? body = arch != null && address.Length != 0 ? FindChild(arch, module, address) : null;
        if (arch == null || body == null || arch.Self.Machine == null)
        {
            reply.WriteByte(2);
            Log.Warning($"cannot certify server body : [{module}][{address}]");
            return false;
        }
        reply.WriteByte(1);

        BodyCollector bodies = CollectBodiesFor(arch, body);
        CertList.Write(reply, arch.Modules);
        CertList.Write(reply, arch.Contents);
        CertList.Write(reply, arch.Divisions.Where(d => d.Id == body.DivisionId));
        CertList.Write(reply, arch.Farms.Where(f => f.DivisionId == body.DivisionId));
        CertList.Write(reply, arch.FarmContents.Where(fc => fc.Farm != null && fc.Farm.DivisionId == body.DivisionId));
        CertList.Write(reply, arch.Shards.Where(s => s.Farm != null && s.Farm.DivisionId == body.DivisionId));

        // This server's machine is always sent.
        List<CertMachine> machines = [.. arch.Machines.Where(m => m.DivisionId == body.DivisionId)];
        if (!machines.Contains(arch.Self.Machine))
            machines.Add(arch.Self.Machine);
        CertList.Write(reply, machines);

        CertList.Write(reply, bodies.Bodies);
        // The original wrote the cord set in pointer order; the order carries no meaning.
        CertList.Write(reply, bodies.Cords);

        if (arch.Self.DivisionId > 0)
        {
            reply.WriteByte(1);
            CertData.SerializeRecordLists(reply);
        }
        else
        {
            reply.WriteByte(0);
        }
        return true;
    }

    /// <summary>Body certified by this server with the given module name and public address.</summary>
    private static ServerBody? FindChild(ServerArchitecture arch, string module, string address) =>
        arch.Bodies.FirstOrDefault(body =>
            body != arch.Self && body.ParentId == arch.Self.Id && body.Machine != null
            && Ansi.EqualsNoCase(body.Module!.Name, module) && Ansi.EqualsNoCase(body.Machine.PublicIP, address));

    /// <summary>
    /// The bodies (and their cords) a requesting body gets: itself, this server, its tree; a
    /// GatewayServer also every farm's FarmManager tree and the DownloadServers; an AgentServer or
    /// a shard's manager the division's GlobalManager (right after itself) and its peers; a shard
    /// body every body of its shard and their peers.
    /// </summary>
    private static BodyCollector CollectBodiesFor(ServerArchitecture arch, ServerBody body)
    {
        BodyCollector c = new(arch);
        c.Add(body);
        c.Add(arch.Self);
        c.AddTree(body);

        if (body.Module == arch.FindModule("GatewayServer"))
        {
            c.AddFarmManagerTrees();
            CertModule? downloadServer = arch.FindModule("DownloadServer");
            foreach (ServerBody other in arch.Bodies)
            {
                if (other.Module == downloadServer)
                    c.Add(other);
            }
        }
        else if (body.Module == arch.FindModule("AgentServer") || (body.Shard != null && body.Shard.ManagerId == body.Id))
        {
            ServerBody? gm = arch.Self.Division != null ? arch.FindBody(arch.Self.Division.GlobalManagerId) : null;
            if (gm != null)
            {
                c.Insert(1, gm);
                c.AddPeers(gm);
            }
        }

        if (body.Shard != null)
        {
            foreach (ServerBody other in arch.Bodies)
            {
                if (other.Shard == body.Shard && c.Add(other))
                    c.AddPeers(other);
            }
        }
        return c;
    }

    /// <summary>An ordered set of bodies and cords (each one once, in the order found).</summary>
    private sealed class BodyCollector(ServerArchitecture arch)
    {
        private readonly HashSet<ServerBody> _bodySet = [];
        private readonly HashSet<ServerCord> _cordSet = [];
        private readonly HashSet<ServerBody> _expanded = [];

        public List<ServerBody> Bodies { get; } = [];
        public List<ServerCord> Cords { get; } = [];

        public bool Add(ServerBody body)
        {
            if (!_bodySet.Add(body))
                return false;
            Bodies.Add(body);
            return true;
        }

        public void Insert(int nIndex, ServerBody body)
        {
            if (_bodySet.Add(body))
                Bodies.Insert(nIndex, body);
        }

        /// <summary>The peers of the body and their cords.</summary>
        public void AddPeers(ServerBody body)
        {
            foreach (ServerCord cord in arch.CordsOf(body.Id))
            {
                ServerBody? peer = arch.PeerOf(cord, body);
                if (peer == null)
                    continue;
                Add(peer);
                if (_cordSet.Add(cord))
                    Cords.Add(cord);
            }
        }

        /// <summary>The body's peers and every body it certifies, recursively.</summary>
        public void AddTree(ServerBody body)
        {
            if (!_expanded.Add(body))
                return;
            AddPeers(body);
            foreach (ServerBody child in arch.Bodies)
            {
                if (child.ParentId != body.Id)
                    continue;
                Add(child);
                AddTree(child);
            }
        }

        /// <summary>The first FarmManager body of every farm content and its tree.</summary>
        public void AddFarmManagerTrees()
        {
            CertModule? farmManager = arch.FindModule("FarmManager");
            foreach (CertFarmContent farmContent in arch.FarmContents)
            {
                ServerBody? body = arch.Bodies.FirstOrDefault(b => b.Module == farmManager && b.FarmId == farmContent.FarmId);
                if (body == null)
                    continue;
                Add(body);
                // A new expansion set per farm, as CollectBodiesRecursive made one per call.
                _expanded.Clear();
                AddTree(body);
            }
        }
    }
}
