using OpenVSRO.BSNet;

namespace OpenVSRO.ServerFramework;

// Introductions and certification.
//
//   this server                            certification server (or certifying body)
//   connect, handshake, 0x2001 {module, 1} →
//                                          ← 0x2001 {module, 0}
//   0x6003 {module, public IP}             →
//                                          ← 0xA003 (massive) {1, architecture}
//   certified: listener, cords, local data
public partial class ServerProcessMain
{
    /// <summary>
    /// 0x2001 {string module, BYTE not certified}: a server introduces itself. Before the
    /// certification the peer is the certification server (0x6003 request). Afterwards the
    /// session becomes a cord; accepted sessions answer with their own introduction, and a
    /// certified peer gets this server's state (0x2005) and the query for its states (0x6005).
    /// </summary>
    private void OnServerIntroduction(Msg msg)
    {
        string module = msg.ReadString();
        bool bNotCertified = msg.ReadByte() != 0;
        uint dwSessionId = msg.SessionId;

        ServerBody? self = ServerArch.SelfBody;
        if (self == null)
        {
            Engine.ExcludeSessionFromCleanup(dwSessionId);
            Engine.SendMsg(dwSessionId, FrameworkMessages.CertificationRequest());
            return;
        }

        ServerCord? cord = ServerArch.OnCordEstablished(dwSessionId, module, out bool bRefused);
        if (bRefused)
            return;
        if (Engine.GetSessionSocketState(dwSessionId) == (int)SockRole.Accepted)
        {
            if (bNotCertified)
                Engine.ExcludeSessionFromCleanup(dwSessionId);
            Engine.SendMsg(dwSessionId, FrameworkMessages.Introduction(bNotCertified: false));
        }

        if (cord != null)
        {
            ServerArch.UpdateCordStatusAndNotify(cord.Id, 2, 0);
            OnCordEstablished(cord, cord.FindPeerOfSelf());
        }
        else
        {
            if (ServerArch.FindModuleByName(module) == null)
            {
                Engine.DisconnectSession(dwSessionId, CloseReason.IntentionalKill);
                Log.Warning($"disconnected unknown module : {module}");
                return;
            }
            if (ServerGlobals.ReportConnectionLog)
                Log.Notify($"setup cord [{dwSessionId}]: {module}");
        }

        if (bNotCertified)
            return;

        FrameworkMessages.BodyState(self.Id, self.State).SendTo(dwSessionId, false);
        MassiveMsg query = ServerGlobals.Framework2007 ? StatusQueryOfRoutedBodies(self, cord) : StatusQueryOfPeer(self, cord);
        query.SendTo(dwSessionId, false);
    }

    /// <summary>0x6005 {3, 0, [1, WORD peer], 2, 0, [1, DWORD cord]..., 2}: the peer's state and the statuses of its cords.</summary>
    private static MassiveMsg StatusQueryOfPeer(ServerBody self, ServerCord? cord)
    {
        MassiveMsg query = new(MassiveMode.Write) { Opcode = FrameworkOpcodes.ServerStatusQuery };
        query.WriteByte(3).WriteByte(0);
        ushort wPeer = 0;
        if (cord != null)
        {
            wPeer = cord.FromId == self.Id ? cord.ToId : cord.FromId;
            query.WriteByte(1).WriteUInt16(wPeer);
        }
        query.WriteByte(2).WriteByte(0);
        if (cord != null)
        {
            foreach (ServerCord peerCord in ServerArch.CollectCordsForBody(wPeer))
                query.WriteByte(1).WriteUInt32(peerCord.Id);
        }
        query.WriteByte(2);
        return query;
    }

    /// <summary>
    /// The 2007 framework's query (FarmManager 0x4029c0, FM-002): every other body routed through
    /// the cord, then the cords of those bodies.
    /// </summary>
    private static MassiveMsg StatusQueryOfRoutedBodies(ServerBody self, ServerCord? cord)
    {
        List<ServerBody> routed = cord == null
            ? []
            : [.. (ServerArch.Bodies ?? []).Where(body => body != self && ServerArch.FindRoute(body.Id) == cord)];

        MassiveMsg query = new(MassiveMode.Write) { Opcode = FrameworkOpcodes.ServerStatusQuery };
        query.WriteByte(3).WriteByte(0);
        foreach (ServerBody body in routed)
            query.WriteByte(1).WriteUInt16(body.Id);
        query.WriteByte(2).WriteByte(0);
        foreach (ServerBody body in routed)
        {
            foreach (ServerCord bodyCord in ServerArch.CollectCordsForBody(body.Id))
                query.WriteByte(1).WriteUInt32(bodyCord.Id);
        }
        query.WriteByte(2);
        return query;
    }

    /// <summary>0x6003 {module, public IP}: certification request of a child body (this server certifies).</summary>
    private void OnCertificationRequest(Msg msg)
    {
        MassiveMsg reply = new(MassiveMode.Write) { Opcode = FrameworkOpcodes.CertificationAck };
        ServerArch.OnCertificationRequest(msg, reply);
        reply.SendTo(msg.SessionId, false);
    }

    /// <summary>
    /// 0xA003 (massive) {BYTE result, architecture}: the certification answer. Sets the pending
    /// state, makes the certification session the cord to the parent body, opens the listener,
    /// connects the outgoing cords and initialises the local data (directly on the global
    /// manager, on the overlap task otherwise). A failure ends the server.
    /// </summary>
    private void OnCertificationAnswer(MassiveMsg? massive)
    {
        byte bResult = massive != null && massive.UnreadSize > 0 ? massive.ReadByte() : (byte)0;
        if (bResult != 1 || massive == null || !ServerArch.ParseCertification(massive))
        {
            Log.Warning("Server certification failed or architecture incomplete");
            // Not in the original: what the certification server was asked to find.
            Log.Warning($"certification request was : module [{ServerGlobals.ServiceName}], public ip [{ServerGlobals.PublicIPText}] (set PublicIP in Server.cfg if this is not the address of this server)");
            ServerApp.PostQuit();
            return;
        }
        Log.Notify("successfully server certificated");
        ServerApp app = ServerApp.Current!;
        app.SetServerState(app.PendingState);

        ServerBody self = ServerArch.SelfBody!;
        if (ServerArch.FindBody(self.ParentId) is { } parent)
            BindParentCord(massive.SessionId, parent);

        if (!app.CreateListener())
        {
            ServerApp.PostQuit();
            return;
        }
        ServerArch.ConnectOutgoingCords();

        if (self.Id == self.Division!.GlobalManagerId)
        {
            app.InitializeLocalData();
            return;
        }
        if (!SendOverlapJob(OverlapJobInitializeLocalData.Create(Owner), null))
            ServerApp.PostQuit();
    }

    /// <summary>
    /// The certification session becomes the cord to the parent body (reconnected by the
    /// keep-alive unless the certification server already is a keep-alive target).
    /// </summary>
    private void BindParentCord(uint dwSessionId, ServerBody parent)
    {
        ServerCord? cord = ServerArch.OnCordEstablished(dwSessionId, parent.Module!.Name);
        if (cord == null)
        {
            Engine.DisconnectSession(dwSessionId, CloseReason.IntentionalKill);
            Log.Warning("ServerCord no found. Session Closed!");
            return;
        }
        if (!ServerGlobals.CertificationKeepAlive)
        {
            Engine.AddKeepAliveTarget(ServerGlobals.CertificationIP, (ushort)ServerGlobals.CertificationPort,
                                      null, ServerApp.TaskMain, dwSessionId);
        }
        ServerArch.UpdateCordStatusAndNotify(cord.Id, 2, 0);
        OnCordEstablished(cord, cord.FindPeerOfSelf());
    }
}
