using OpenVSRO.BSNet;

namespace OpenVSRO.ServerFramework;

// Cords: the sessions to the peer servers, bound to the cord records of the architecture.
public static partial class ServerArch
{
    /// <summary>
    /// A session to a peer server introduced itself as <paramref name="moduleName"/>: binds it to
    /// the matching cord and returns the cord, null when none matches. <paramref name="bRefused"/>
    /// is set when the session was closed because the cord already has one (2007 framework).
    /// </summary>
    public static ServerCord? OnCordEstablished(uint dwSessionId, string moduleName, out bool bRefused)
    {
        bRefused = false;
        ServerArchitecture? arch = s_current;
        if (arch == null || !Engine.GetSessionPeerAddress(dwSessionId, out string ip, out ushort wPort))
            return null;

        // Role 1: this server opened the connection.
        bool bOutgoing = Engine.GetSessionSocketState(dwSessionId) == 1;
        ServerCord? cord = FindCordOfSession(arch, moduleName, ip, wPort, bOutgoing);
        if (cord == null)
            return null;

        if (ServerGlobals.Framework2007 && cord.SessionId != 0 && cord.SessionId != dwSessionId)
        {
            // FarmManager 0x4134f0 (FM-001): the new session goes and the cord keeps the old.
            Log.Warning($"server cord already established : created session overlapped : {dwSessionId}, {ip}({wPort})");
            bRefused = true;
            Engine.DisconnectSession(dwSessionId, CloseReason.IntentionalKill);
            return null;
        }
        if (cord.SessionId != 0 && cord.SessionId != dwSessionId)
        {
            Log.Warning($"server cord already established : discarding session: {cord.SessionId}");
            Engine.DisconnectSession(cord.SessionId, CloseReason.IntentionalKill);
            arch.UnbindSession(cord.SessionId);
            cord.SessionId = 0;
        }
        if (cord.SessionId != dwSessionId)
        {
            arch.BindSession(cord, dwSessionId);
            // Also to the fatal log in the 2011 framework (AgentServer 0x4122e0).
            Log.Printf(ServerGlobals.Framework2011 ? LogFlags.FatalToFile : LogFlags.Notify, $"server cord established : {dwSessionId} ({ip}:{wPort})");
            Engine.ExcludeSessionFromCleanup(dwSessionId);
        }
        return cord;
    }

    public static ServerCord? OnCordEstablished(uint dwSessionId, string moduleName) =>
        OnCordEstablished(dwSessionId, moduleName, out _);

    /// <summary>
    /// The cord of a session: an outgoing session matches a cord from this server to a body of
    /// the module on that port, an incoming one (once this server is certifying) a cord from a
    /// body of the module; the peer's machine address (private or public, as the cord says) must
    /// be the session's.
    /// </summary>
    private static ServerCord? FindCordOfSession(ServerArchitecture arch, string moduleName, string ip, ushort wPort, bool bOutgoing)
    {
        ServerBody self = arch.Self;
        foreach (ServerCord cord in arch.Cords)
        {
            ServerBody? peer;
            if (cord.FromId == self.Id && bOutgoing)
            {
                peer = arch.FindBody(cord.ToId);
                if (peer == null || !Ansi.EqualsNoCase(peer.Module!.Name, moduleName) || peer.Port != wPort)
                    continue;
            }
            else if (cord.ToId == self.Id && self.State >= ServerState.Certifying && !bOutgoing)
            {
                peer = arch.FindBody(cord.FromId);
                if (peer == null || !Ansi.EqualsNoCase(peer.Module!.Name, moduleName))
                    continue;
            }
            else
            {
                continue;
            }

            string? peerAddress = cord.Private == 1 ? peer.Machine?.PrivateIP : cord.Private == 0 ? peer.Machine?.PublicIP : null;
            if (peerAddress != null && Ansi.EqualsNoCase(peerAddress, ip))
                return cord;
        }
        return null;
    }

    /// <summary>
    /// The cord's session is gone: status 0, the peer body (2007: every body routed through the
    /// cord) down with its cords. Returns the cord, null for a session without one.
    /// </summary>
    public static ServerCord? OnCordClosed(uint dwSessionId)
    {
        ServerArchitecture? arch = s_current;
        ServerCord? cord = arch?.FindCordBySession(dwSessionId);
        if (arch == null || cord == null)
            return null;

        cord.SessionId = 0;
        UpdateCordStatusAndNotify(cord.Id, 0, 0);
        if (ServerGlobals.Framework2007)
        {
            // FarmManager 0x4138b0: every body routed through the cord is down.
            foreach (ServerBody body in arch.Bodies)
            {
                if (body != arch.Self && arch.FindRoute(body.Id) == cord)
                    SetBodyDown(arch, body.Id);
            }
            arch.UnbindSession(dwSessionId);
            Log.Notify($"server cord closed : {dwSessionId}");
            return cord;
        }

        SetBodyDown(arch, cord.FromId == arch.Self.Id ? cord.ToId : cord.FromId);
        arch.UnbindSession(dwSessionId);
        // Also to the fatal log in the 2011 framework (AgentServer 0x4126c0).
        Log.Printf(ServerGlobals.Framework2011 ? LogFlags.FatalToFile : LogFlags.Notify, $"server cord closed : {dwSessionId}");
        return cord;
    }

    /// <summary>State 0 for the body and status 0 for its cords.</summary>
    private static void SetBodyDown(ServerArchitecture arch, ushort wBodyId)
    {
        SetBodyStateAndBroadcast(ServerState.Down, wBodyId, 0);
        foreach (ServerCord cord in arch.CordsOf(wBodyId))
            UpdateCordStatusAndNotify(cord.Id, 0, 0);
    }

    /// <summary>Keep-alive targets for the cords this server opens (private or public addresses as the cord says).</summary>
    public static void ConnectOutgoingCords()
    {
        ServerArchitecture arch = Certified;
        ServerBody self = arch.Self;
        foreach (ServerCord cord in arch.CordsOf(self.Id))
        {
            if (cord.FromId != self.Id || cord.SessionId != 0)
                continue;
            ServerBody? peer = arch.FindBody(cord.ToId);
            if (peer == null)
            {
                Log.Fatal($"invalid server cord : cannot find server body : {cord.ToId}");
                continue;
            }
            if (cord.Private == 1)
                Engine.AddKeepAliveTarget(peer.Machine!.PrivateIP, peer.Port, self.Machine!.PrivateIP, 0, 0);
            else
                Engine.AddKeepAliveTarget(peer.Machine!.PublicIP, peer.Port, null, 0, 0);
        }
    }
}
