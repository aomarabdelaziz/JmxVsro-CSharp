using OpenVSRO.BSNet;

namespace OpenVSRO.ServerFramework;

// Receiver of body state changes (the trigger of the main process): (body, previous state).
public delegate void ServerBodyStateObserver(ServerBody body, int nOldState);

// Server architecture known to every server module (ServerBody.cpp, CertArch.cpp): the records
// of the certification architecture (sent by the certification server in 0xA003) and the cords
// (connections) between the server bodies. Used from the main process thread like the original
// (no locks).
public static class ServerArch
{
    public const ushort StatusOpcode = 0x2005;

    public static ServerBody? SelfBody;                     // first body of the list
    public static List<CertModule>? Modules;
    public static List<CertContent>? Contents;
    public static List<CertDivision>? Divisions;
    public static List<CertFarm>? Farms;
    public static List<CertFarmContent>? FarmContents;
    public static List<CertShard>? Shards;
    public static List<CertMachine>? Machines;
    public static List<ServerBody>? Bodies;
    public static List<ServerCord>? Cords;
    public static ServerBodyStateObserver? StateObserver;

    public static readonly SortedDictionary<ushort, CertShard> ShardMap = [];
    public static readonly SortedDictionary<byte, CertModule> ModuleById = [];
    public static readonly SortedDictionary<ushort, ServerBody> BodyMap = [];
    public static readonly SortedDictionary<uint, ServerCord> CordMap = [];
    public static readonly SortedDictionary<uint, CertMachine> MachineMap = [];
    public static readonly SortedDictionary<string, CertModule> ModuleByName = new(StringComparer.Ordinal);
    public static readonly Dictionary<ushort, ServerCord> Route = [];      // body -> cord to send through
    public static readonly SortedDictionary<uint, ServerCord> SessionCord = [];
    public static readonly SortedSet<ushort> NotifyBodies = [];
    public static readonly SortedSet<uint> NotifySessions = [];

    private static NetEngine Engine => NetEngine.Current!;

    // -------------------------------------------------------------------------------------------
    // Lookups

    public static ServerBody? FindBody(ushort wBodyId) => BodyMap.GetValueOrDefault(wBodyId);
    public static ServerCord? FindCordById(uint dwCordId) => CordMap.GetValueOrDefault(dwCordId);
    public static ServerCord? FindCordBySession(uint dwSessionId) => SessionCord.GetValueOrDefault(dwSessionId);
    public static CertShard? FindShard(ushort wShardId) => ShardMap.GetValueOrDefault(wShardId);
    public static CertMachine? FindMachine(uint dwMachineId) => MachineMap.GetValueOrDefault(dwMachineId);
    public static CertModule? FindModuleById(byte byModuleId) => ModuleById.GetValueOrDefault(byModuleId);

    // Route lookup (ServerBody_Find): the cord to send through to reach the body.
    public static ServerCord? FindRoute(ushort wBodyId) => Route.GetValueOrDefault(wBodyId);

    public static CertModule? FindModuleByName(string name) => ModuleByName.GetValueOrDefault(Ansi.ToLowerAscii(name));

    // 0 when this module is the certification server.
    public static bool IsCertificationModule(string module) => module == "Certification";

    // Every cord that ends at the body (either side).
    public static List<ServerCord> CollectCordsForBody(ushort wBodyId)
    {
        List<ServerCord> list = [];
        if (Cords == null)
            return list;
        foreach (ServerCord cord in Cords)
        {
            if (cord.ToId == wBodyId || cord.FromId == wBodyId)
                list.Add(cord);
        }
        return list;
    }

    // Number of cords of the body and how many of them are connected.
    public static void CountCordsForBody(ushort wBodyId, out uint nCords, out uint nConnected)
    {
        nCords = 0;
        nConnected = 0;
        foreach (ServerCord cord in CollectCordsForBody(wBodyId))
        {
            ++nCords;
            if (cord.SessionId != 0)
                ++nConnected;
        }
    }

    // -------------------------------------------------------------------------------------------
    // Routes

    // Depth-first search from the body to wTargetId; returns the ID of the cord leaving it.
    private static uint FindRouteRecursive(ServerBody from, ushort wTargetId, uint dwSkipCordId,
                                           Dictionary<ushort, int> depth, ref bool bFound)
    {
        int nDepth = depth.GetValueOrDefault(from.Id);
        foreach (ServerCord cord in CollectCordsForBody(from.Id))
        {
            if (cord.Id == dwSkipCordId)
                continue;
            ServerBody? peer = cord.FindPeerBody(from);
            if (peer == null)
                continue;
            if (peer.Id == wTargetId)
            {
                depth[peer.Id] = nDepth + 1;
                bFound = true;
                return cord.Id;
            }
            if (depth.GetValueOrDefault(peer.Id) == -1)
            {
                depth[peer.Id] = nDepth + 1;
                FindRouteRecursive(peer, wTargetId, cord.Id, depth, ref bFound);
                if (bFound)
                    return cord.Id;
            }
        }
        return 0;
    }

    // ServerBody_BuildRouteTable: direct cords first, the first hop of a path otherwise.
    public static bool BuildRouteTable()
    {
        Dictionary<ushort, int> depth = [];
        foreach (ServerBody body in Bodies!)
            depth.TryAdd(body.Id, -1);

        foreach (ServerBody target in Bodies)
        {
            if (target == SelfBody)
                continue;

            bool bDirect = false;
            foreach (ServerCord cord in CollectCordsForBody(SelfBody!.Id))
            {
                if (cord.FindPeerBody(SelfBody) == target)
                {
                    Route.TryAdd(target.Id, cord);
                    bDirect = true;
                    break;
                }
            }
            if (bDirect)
                continue;

            foreach (ushort wId in depth.Keys.ToArray())
                depth[wId] = -1;
            depth[SelfBody.Id] = 1;
            bool bFound = false;
            uint dwCordId = FindRouteRecursive(SelfBody, target.Id, 0, depth, ref bFound);
            if (dwCordId != 0)
            {
                ServerCord? cord = FindCordById(dwCordId);
                if (cord != null)
                    Route.TryAdd(target.Id, cord);
            }
        }
        return true;
    }

    // -------------------------------------------------------------------------------------------
    // State broadcasts (0x2005)

    // Sets a body's state; broadcasts 0x2005 {1, 0, 1, WORD body, DWORD state, 2} when it
    // changed or the body is this server.
    public static bool SetBodyStateAndBroadcast(int nState, ushort wBodyId, uint dwExcludeSession)
    {
        ServerBody? body = FindBody(wBodyId);
        if (body == null)
            return false;

        int nOldState = body.State;
        bool bChanged = nOldState != nState;
        body.State = nState;
        StateObserver?.Invoke(body, nOldState);

        if (bChanged || SelfBody!.Id == wBodyId)
        {
            MassiveMsg msg = new(MassiveMode.Write) { Opcode = StatusOpcode };
            msg.WriteByte(1).WriteByte(0).WriteByte(1);
            msg.WriteUInt16(body.Id).WriteInt32(body.State);
            msg.WriteByte(2);
            BroadcastToNotifySets(msg, dwExcludeSession);
        }
        return true;
    }

    // Sets a cord's status; broadcasts 0x2005 {2, 0, 1, DWORD cord, DWORD status, 2} when it
    // changed.
    public static bool UpdateCordStatusAndNotify(uint dwCordId, uint dwStatus, uint dwExcludeSession)
    {
        ServerCord? cord = FindCordById(dwCordId);
        if (cord == null)
            return false;

        bool bChanged = cord.Status != dwStatus;
        cord.Status = dwStatus;
        if (bChanged)
        {
            MassiveMsg msg = new(MassiveMode.Write) { Opcode = StatusOpcode };
            msg.WriteByte(2).WriteByte(0).WriteByte(1);
            msg.WriteUInt32(cord.Id).WriteUInt32(cord.Status);
            msg.WriteByte(2);
            BroadcastToNotifySets(msg, dwExcludeSession);
        }
        return true;
    }

    // Sends the message to the notify bodies and sessions except dwExcludeSession.
    public static void BroadcastToNotifySets(MassiveMsg msg, uint dwExcludeSession)
    {
        foreach (ushort wBodyId in NotifyBodies)
        {
            ServerCord? route = FindRoute(wBodyId);
            if (route == null)
                continue;
            // A route without a session (peer not connected) is skipped.
            if (route.SessionId != 0 && route.SessionId != dwExcludeSession)
                msg.SendTo(route.SessionId, true);
        }
        foreach (uint dwSessionId in NotifySessions)
        {
            if (dwSessionId != dwExcludeSession)
                msg.SendTo(dwSessionId, true);
        }
        msg.ReleaseMsgs();
    }

    // Sends the message on the route to the body; false without a connected route or when the
    // send failed.
    public static bool SendToBody(ushort wBodyId, Msg msg)
    {
        ServerCord? route = FindRoute(wBodyId);
        if (route == null || route.SessionId == 0)
            return false;
        return !SockError.IsError(Engine.SendMsg(route.SessionId, msg));
    }

    // -------------------------------------------------------------------------------------------
    // Cords

    // A session to a peer server is up: binds it to the matching cord. Returns the cord or null.
    public static ServerCord? OnCordEstablished(uint dwSessionId, string moduleName, out bool bRefused)
    {
        bRefused = false;
        if (SelfBody == null)
            return null;
        if (!Engine.GetSessionPeerAddress(dwSessionId, out string ip, out ushort wPort))
            return null;

        // 1: this server opened the connection.
        bool bOutgoing = Engine.GetSessionSocketState(dwSessionId) == 1;

        foreach (ServerCord cord in Cords!)
        {
            ServerBody? peer;
            if (cord.FromId == SelfBody.Id && bOutgoing)
            {
                peer = FindBody(cord.ToId);
                if (peer == null || !Ansi.EqualsNoCase(peer.Module!.Name, moduleName) || peer.Port != wPort)
                    continue;
            }
            else if (cord.ToId == SelfBody.Id && SelfBody.State >= 3 && !bOutgoing)
            {
                peer = FindBody(cord.FromId);
                if (peer == null || !Ansi.EqualsNoCase(peer.Module!.Name, moduleName))
                    continue;
            }
            else
            {
                continue;
            }

            bool bAddressMatch = (cord.Private == 1 && Ansi.EqualsNoCase(peer.Machine?.PrivateIP, ip))
                                 || (cord.Private == 0 && Ansi.EqualsNoCase(peer.Machine?.PublicIP, ip));
            if (!bAddressMatch)
                continue;

            if (ServerGlobals.Framework2007 && cord.SessionId != 0 && cord.SessionId != dwSessionId)
            {
                // FarmManager 0x4134f0 (FM-001): the new session goes and the cord keeps the old.
                Log.Printf(0x1000000, $"server cord already established : created session overlapped : {dwSessionId}, {ip}({wPort})");
                bRefused = true;
                Engine.DisconnectSession(dwSessionId, CloseReason.IntentionalKill);
                return null;
            }
            if (cord.SessionId != 0 && cord.SessionId != dwSessionId)
            {
                Log.Printf(0x1000000, $"server cord already established : discarding session: {cord.SessionId}");
                Engine.DisconnectSession(cord.SessionId, CloseReason.IntentionalKill);
                SessionCord.Remove(cord.SessionId);
                cord.SessionId = 0;
            }
            if (cord.SessionId != dwSessionId)
            {
                cord.SessionId = dwSessionId;
                SessionCord.TryAdd(dwSessionId, cord);
                // Also to the fatal log in the 2011 framework (AgentServer 0x4122e0).
                Log.Printf(ServerGlobals.Framework2011 ? 0x2000001u : 0u, $"server cord established : {dwSessionId} ({ip}:{wPort})");
                Engine.ExcludeSessionFromCleanup(dwSessionId);
            }
            return cord;
        }
        return null;
    }

    public static ServerCord? OnCordEstablished(uint dwSessionId, string moduleName) =>
        OnCordEstablished(dwSessionId, moduleName, out _);

    // The cord's session is gone: status 0, the peer body state 0 and its cords' status 0.
    public static ServerCord? OnCordClosed(uint dwSessionId)
    {
        if (!SessionCord.TryGetValue(dwSessionId, out ServerCord? cord))
            return null;

        cord.SessionId = 0;
        UpdateCordStatusAndNotify(cord.Id, 0, 0);
        if (ServerGlobals.Framework2007)
        {
            // FarmManager 0x4138b0: every body routed through the cord is down.
            foreach (ServerBody body in Bodies ?? [])
            {
                if (body == SelfBody || FindRoute(body.Id) != cord)
                    continue;
                SetBodyStateAndBroadcast(0, body.Id, 0);
                foreach (ServerCord bodyCord in CollectCordsForBody(body.Id))
                    UpdateCordStatusAndNotify(bodyCord.Id, 0, 0);
            }
            SessionCord.Remove(dwSessionId);
            Log.Printf(0, $"server cord closed : {dwSessionId}");
            return cord;
        }
        if (SelfBody != null)
        {
            ushort wPeerId = cord.FromId;
            if (wPeerId == SelfBody.Id)
                wPeerId = cord.ToId;
            SetBodyStateAndBroadcast(0, wPeerId, 0);
            foreach (ServerCord peerCord in CollectCordsForBody(wPeerId))
                UpdateCordStatusAndNotify(peerCord.Id, 0, 0);
            SessionCord.Remove(dwSessionId);
            // Also to the fatal log in the 2011 framework (AgentServer 0x4126c0).
            Log.Printf(ServerGlobals.Framework2011 ? 0x2000001u : 0u, $"server cord closed : {dwSessionId}");
        }
        return cord;
    }

    // Starts keep-alive connects for the cords this server opens.
    public static void ConnectOutgoingCords()
    {
        foreach (ServerCord cord in CollectCordsForBody(SelfBody!.Id))
        {
            if (cord.FromId != SelfBody.Id || cord.SessionId != 0)
                continue;
            ServerBody? peer = FindBody(cord.ToId);
            if (peer == null)
            {
                Log.Printf(0x2000000, $"invalid server cord : cannot find server body : {cord.ToId}");
                continue;
            }
            if (cord.Private == 1)
                Engine.AddKeepAliveTarget(peer.Machine!.PrivateIP, peer.Port, SelfBody.Machine!.PrivateIP, 0, 0);
            else
                Engine.AddKeepAliveTarget(peer.Machine!.PublicIP, peer.Port, null, 0, 0);
        }
    }

    // -------------------------------------------------------------------------------------------
    // Certification architecture (CertArch.cpp)

    // Parses the 0xA003 architecture (nine record lists, optional certification data).
    public static bool ParseCertification(MassiveMsg msg)
    {
        int nRemaining = msg.UnreadSize;
        List<CertModule> modules = [];
        List<CertContent> contents = [];
        List<CertDivision> divisions = [];
        List<CertFarm> farms = [];
        List<CertFarmContent> farmContents = [];
        List<CertShard> shards = [];
        List<CertMachine> machines = [];
        List<ServerBody> bodies = [];
        List<ServerCord> cords = [];
        if (!CertList.Read(msg, ref nRemaining, modules) || modules.Count == 0
            || !CertList.Read(msg, ref nRemaining, contents) || !CertList.Read(msg, ref nRemaining, divisions)
            || !CertList.Read(msg, ref nRemaining, farms) || !CertList.Read(msg, ref nRemaining, farmContents)
            || !CertList.Read(msg, ref nRemaining, shards) || !CertList.Read(msg, ref nRemaining, machines)
            || !CertList.Read(msg, ref nRemaining, bodies) || bodies.Count == 0
            || !CertList.Read(msg, ref nRemaining, cords) || nRemaining < 1)
        {
            return false;
        }

        byte bHasCertData = msg.ReadByte();
        if (bHasCertData != 0 && !CertData.ReadRecordLists(msg))
            return false;

        BuildModuleMap(modules);
        return BuildServerNotifyTargets(contents, divisions, farms, farmContents, shards, machines, bodies, cords);
    }

    // Stores the module list and indexes it by ID and lower-case name.
    public static bool BuildModuleMap(List<CertModule> modules)
    {
        Modules = modules;
        foreach (CertModule module in modules)
        {
            ModuleById.TryAdd(module.Id, module);
            ModuleByName.TryAdd(Ansi.ToLowerAscii(module.Name), module);
        }
        return true;
    }

    // Takes the parsed lists, links the records, builds the maps, the route table and the set
    // of bodies to notify. False when the architecture is unusable.
    public static bool BuildServerNotifyTargets(List<CertContent> contents, List<CertDivision> divisions,
                                                List<CertFarm> farms, List<CertFarmContent> farmContents,
                                                List<CertShard> shards, List<CertMachine> machines,
                                                List<ServerBody> bodies, List<ServerCord> cords)
    {
        Contents = contents;
        Shards = shards;
        Divisions = divisions;
        Farms = farms;
        FarmContents = farmContents;
        Machines = machines;

        foreach (CertFarmContent record in farmContents)
            record.Farm = farms.Find(f => f.Id == record.FarmId);
        foreach (CertShard record in shards)
            record.Farm = farms.Find(f => f.Id == record.FarmId);

        Bodies = bodies;
        Cords = cords;
        SelfBody = bodies[0];

        foreach (CertMachine machine in machines)
            MachineMap.TryAdd(machine.Id, machine);

        CertModule? globalManager = FindModuleByName("GlobalManager");
        CertModule? machineManager = FindModuleByName("MachineManager");
        foreach (ServerBody body in bodies)
        {
            body.Module = FindModuleById(body.ModuleId);
            if (body.Module == null)
                return false;
            body.Machine = FindMachine(body.MachineId);
            body.Division = divisions.Find(d => d.Id == body.DivisionId);
            body.Farm = farms.Find(f => f.Id == body.FarmId);
            body.Shard = shards.Find(s => s.Id == body.ShardId);

            if (body.DivisionId != 0 && body.FarmId == 0 && body.ShardId == 0 && body.Module == globalManager)
            {
                if (body.Division == null)
                    return false;
                body.Division.GlobalManagerId = body.Id;
            }
            if (body.Module == machineManager)
            {
                if (body.Machine == null)
                    return false;
                body.Machine.MachineManagerId = body.Id;
            }
            BodyMap.TryAdd(body.Id, body);
        }

        foreach (ServerCord cord in cords)
        {
            cord.SessionId = 0;
            CordMap.TryAdd(cord.Id, cord);
        }

        BuildRouteTable();

        foreach (CertShard shard in shards)
            ShardMap.TryAdd(shard.Id, shard);

        foreach (ServerCord cord in CollectCordsForBody(SelfBody.Id))
        {
            ServerBody? peer = cord.FindPeerBody(SelfBody);
            if (peer == null)
                continue;

            // Module IDs 2..5 are the common managers.
            byte byModuleId = peer.Module!.Id;
            if (byModuleId is 2 or 3 or 4 or 5 && peer.Shard != null)
            {
                Log.Printf(0x2000000,
                    "kek!!! why did you assign shard to common manager server? -_-+ plz check out server license table !!!");
                return false;
            }

            if (SelfBody.Shard != null && peer.Shard != null)
                continue;
            if (NotifyBodies.Contains(peer.Id))
                continue;
            Log.Printf(0, $"Add ServerNotify : ({peer.Id}) - {peer.Module.Name}");
            NotifyBodies.Add(peer.Id);
        }

        if (NotifyBodies.Count == 0)
        {
            Log.Printf(0x2000000,
                "There is no server notify target!!! (check whether Farm has assigned shard or not...)");
        }
        return true;
    }

    // Adds the peers of the body (and their cords) that are not in the sets yet.
    public static void CollectPeerBodies(ServerBody body, List<ServerBody> list, HashSet<ServerBody> bodySet,
                                         HashSet<ServerCord> cordSet, List<ServerCord> cordList)
    {
        foreach (ServerCord cord in CollectCordsForBody(body.Id))
        {
            ServerBody? peer = cord.FindPeerBody(body);
            if (peer == null)
                continue;
            if (bodySet.Add(peer))
                list.Add(peer);
            if (cordSet.Add(cord))
                cordList.Add(cord);
        }
    }

    // The body, its peers and every body it certifies, recursively.
    public static void CollectBodiesRecursive(ServerBody body, List<ServerBody> list, HashSet<ServerBody> bodySet,
                                              HashSet<ServerCord> cordSet, List<ServerCord> cordList)
    {
        HashSet<ServerBody> expanded = [];
        CollectBodyTree(body, list, bodySet, cordSet, cordList, expanded);
    }

    private static void CollectBodyTree(ServerBody body, List<ServerBody> list, HashSet<ServerBody> bodySet,
                                        HashSet<ServerCord> cordSet, List<ServerCord> cordList,
                                        HashSet<ServerBody> expanded)
    {
        if (!expanded.Add(body))
            return;
        CollectPeerBodies(body, list, bodySet, cordSet, cordList);
        foreach (ServerBody child in Bodies!)
        {
            if (child.ParentId != body.Id)
                continue;
            if (bodySet.Add(child))
                list.Add(child);
            CollectBodyTree(child, list, bodySet, cordSet, cordList, expanded);
        }
    }

    // The first FarmManager body of every farm content and its tree.
    public static void CollectFarmManagerPeers(List<ServerBody> list, HashSet<ServerBody> bodySet,
                                               HashSet<ServerCord> cordSet, List<ServerCord> cordList)
    {
        CertModule? farmManager = FindModuleByName("FarmManager");
        foreach (CertFarmContent farmContent in FarmContents!)
        {
            ServerBody? body = Bodies!.Find(b => b.Module == farmManager && b.FarmId == farmContent.FarmId);
            if (body == null)
                continue;
            if (bodySet.Add(body))
                list.Add(body);
            CollectBodiesRecursive(body, list, bodySet, cordSet, cordList);
        }
    }

    // Body certified by this server with the given module name and public address.
    public static ServerBody? FindChildByModuleAndAddr(string module, string address)
    {
        foreach (ServerBody body in Bodies!)
        {
            if (body == SelfBody || body.ParentId != SelfBody!.Id)
                continue;
            if (body.Machine != null && Ansi.EqualsNoCase(body.Module!.Name, module)
                && Ansi.EqualsNoCase(body.Machine.PublicIP, address))
            {
                return body;
            }
        }
        return null;
    }

    // 0x6003 request (module name, public address): writes the part of the architecture the
    // requesting body needs to the reply (certification server side).
    public static bool OnCertificationRequest(Msg msg, MassiveMsg reply)
    {
        string module = msg.ReadString();
        string address = msg.ReadString();
        Log.Printf(0, $"Certification request from : {module}({address})");

        ServerBody? body = SelfBody != null && address.Length != 0 ? FindChildByModuleAndAddr(module, address) : null;
        if (body == null || SelfBody?.Machine == null)
        {
            reply.WriteByte(2);
            Log.Printf(0x1000000, $"cannot certify server body : [{module}][{address}]");
            return false;
        }
        reply.WriteByte(1);

        HashSet<ServerBody> bodySet = [body, SelfBody];
        HashSet<ServerCord> cordSet = [];
        List<ServerBody> bodyList = [body, SelfBody];
        List<ServerCord> cordList = [];
        CollectBodiesRecursive(body, bodyList, bodySet, cordSet, cordList);

        if (body.Module == FindModuleByName("GatewayServer"))
        {
            CollectFarmManagerPeers(bodyList, bodySet, cordSet, cordList);
            CertModule? downloadServer = FindModuleByName("DownloadServer");
            foreach (ServerBody other in Bodies!)
            {
                if (other.Module == downloadServer && bodySet.Add(other))
                    bodyList.Add(other);
            }
        }
        else if (body.Module == FindModuleByName("AgentServer") || (body.Shard != null && body.Shard.ManagerId == body.Id))
        {
            // The division's GlobalManager goes right after the requesting body.
            ServerBody? gm = SelfBody.Division != null ? FindBody(SelfBody.Division.GlobalManagerId) : null;
            if (gm != null)
            {
                if (bodySet.Add(gm))
                    bodyList.Insert(1, gm);
                CollectPeerBodies(gm, bodyList, bodySet, cordSet, cordList);
            }
        }

        if (body.Shard != null)
        {
            foreach (ServerBody other in Bodies!)
            {
                if (other.Shard != body.Shard || !bodySet.Add(other))
                    continue;
                bodyList.Add(other);
                CollectPeerBodies(other, bodyList, bodySet, cordSet, cordList);
            }
        }

        CertList.Write(reply, Modules!);
        CertList.Write(reply, Contents!);
        CertList.Write(reply, Divisions!.Where(d => d.Id == body.DivisionId));
        CertList.Write(reply, Farms!.Where(f => f.DivisionId == body.DivisionId));
        CertList.Write(reply, FarmContents!.Where(fc => fc.Farm != null && fc.Farm.DivisionId == body.DivisionId));
        CertList.Write(reply, Shards!.Where(s => s.Farm != null && s.Farm.DivisionId == body.DivisionId));

        // This server's machine is always sent.
        List<CertMachine> machines = Machines!.Where(m => m.DivisionId == body.DivisionId).ToList();
        if (!machines.Contains(SelfBody.Machine))
            machines.Add(SelfBody.Machine);
        CertList.Write(reply, machines);

        CertList.Write(reply, bodyList);
        // The original wrote the cord set in pointer order; the order carries no meaning.
        CertList.Write(reply, cordList);

        if (SelfBody.DivisionId > 0)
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

    // FreeCertArchData: the architecture, all maps and the module version data.
    public static void FreeAll()
    {
        Contents = null;
        Divisions = null;
        Farms = null;
        FarmContents = null;
        Shards = null;
        Machines = null;
        Bodies = null;
        Cords = null;
        Modules = null;
        SelfBody = null;
        Route.Clear();
        BodyMap.Clear();
        CordMap.Clear();
        ModuleById.Clear();
        ModuleByName.Clear();
        MachineMap.Clear();
        SessionCord.Clear();
        ShardMap.Clear();
        NotifyBodies.Clear();
        NotifySessions.Clear();
        ModuleVersion.FreeAllData();
    }
}
