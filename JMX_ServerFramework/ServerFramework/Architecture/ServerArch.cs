using OpenVSRO.BSNet;

namespace OpenVSRO.ServerFramework;

/// <summary>Receiver of body state changes (the trigger of the main process): (body, previous state).</summary>
public delegate void ServerBodyStateObserver(ServerBody body, int nOldState);

/// <summary>
/// The server architecture of this process: <see cref="Current"/> (null until the certification
/// answer arrived) and the operations on it: lookups, state broadcasts (0x2005) and the cords
/// (sessions to the peer servers). Used from the main process thread like the original (no
/// locks); other threads (the module window) read <see cref="Current"/> once and use that.
/// </summary>
public static partial class ServerArch
{
    private static volatile ServerArchitecture? s_current;

    /// <summary>The architecture this server was certified with; null before (and after <see cref="FreeAll"/>).</summary>
    public static ServerArchitecture? Current => s_current;

    /// <summary>Gets every state change of a body (set by the main process).</summary>
    public static ServerBodyStateObserver? StateObserver { get; set; }

    private static NetEngine Engine => NetEngine.Current!;

    // -------------------------------------------------------------------------------------------
    // The architecture's lists (null before certification)

    public static ServerBody? SelfBody => s_current?.Self;
    public static IReadOnlyList<CertModule>? Modules => s_current?.Modules;
    public static IReadOnlyList<CertContent>? Contents => s_current?.Contents;
    public static IReadOnlyList<CertDivision>? Divisions => s_current?.Divisions;
    public static IReadOnlyList<CertFarm>? Farms => s_current?.Farms;
    public static IReadOnlyList<CertFarmContent>? FarmContents => s_current?.FarmContents;
    public static IReadOnlyList<CertShard>? Shards => s_current?.Shards;
    public static IReadOnlyList<CertMachine>? Machines => s_current?.Machines;
    public static IReadOnlyList<ServerBody>? Bodies => s_current?.Bodies;
    public static IReadOnlyList<ServerCord>? Cords => s_current?.Cords;

    /// <summary>Bodies that get this server's state changes (after certification).</summary>
    public static SortedSet<ushort> NotifyBodies => Certified.NotifyBodies;

    /// <summary>Sessions that get the state changes directly (after certification).</summary>
    public static SortedSet<uint> NotifySessions => Certified.NotifySessions;

    private static ServerArchitecture Certified =>
        s_current ?? throw new InvalidOperationException("the server is not certified yet");

    // -------------------------------------------------------------------------------------------
    // Lookups (null before certification)

    public static ServerBody? FindBody(ushort wBodyId) => s_current?.FindBody(wBodyId);
    public static ServerCord? FindCordById(uint dwCordId) => s_current?.FindCord(dwCordId);
    public static ServerCord? FindCordBySession(uint dwSessionId) => s_current?.FindCordBySession(dwSessionId);
    public static CertShard? FindShard(ushort wShardId) => s_current?.FindShard(wShardId);
    public static CertMachine? FindMachine(uint dwMachineId) => s_current?.FindMachine(dwMachineId);
    public static CertModule? FindModuleById(byte byModuleId) => s_current?.FindModule(byModuleId);
    public static CertModule? FindModuleByName(string name) => s_current?.FindModule(name);

    /// <summary>The cord to send through to reach the body (ServerBody_Find).</summary>
    public static ServerCord? FindRoute(ushort wBodyId) => s_current?.FindRoute(wBodyId);

    /// <summary>True for the certification server's module name.</summary>
    public static bool IsCertificationModule(string module) => module == "Certification";

    /// <summary>Every cord that ends at the body (either side).</summary>
    public static IReadOnlyList<ServerCord> CollectCordsForBody(ushort wBodyId) =>
        s_current?.CordsOf(wBodyId) ?? [];

    /// <summary>Number of cords of the body and how many of them are connected.</summary>
    public static void CountCordsForBody(ushort wBodyId, out uint nCords, out uint nConnected)
    {
        IReadOnlyList<ServerCord> cords = CollectCordsForBody(wBodyId);
        nCords = (uint)cords.Count;
        nConnected = (uint)cords.Count(c => c.SessionId != 0);
    }

    /// <summary>FreeCertArchData: forgets the architecture and the module version data.</summary>
    public static void FreeAll()
    {
        s_current = null;
        ModuleVersion.FreeAllData();
    }

    // -------------------------------------------------------------------------------------------
    // State broadcasts (0x2005)

    /// <summary>
    /// Sets a body's state; broadcasts it when it changed or the body is this server (except to
    /// <paramref name="dwExcludeSession"/>). False for an unknown body.
    /// </summary>
    public static bool SetBodyStateAndBroadcast(int nState, ushort wBodyId, uint dwExcludeSession)
    {
        ServerBody? body = FindBody(wBodyId);
        if (body == null)
            return false;

        int nOldState = body.State;
        body.State = nState;
        StateObserver?.Invoke(body, nOldState);
        if (nOldState != nState || SelfBody!.Id == wBodyId)
            BroadcastToNotifySets(FrameworkMessages.BodyState(body.Id, body.State), dwExcludeSession);
        return true;
    }

    /// <summary>Sets a cord's status; broadcasts it when it changed. False for an unknown cord.</summary>
    public static bool UpdateCordStatusAndNotify(uint dwCordId, uint dwStatus, uint dwExcludeSession)
    {
        ServerCord? cord = FindCordById(dwCordId);
        if (cord == null)
            return false;

        bool bChanged = cord.Status != dwStatus;
        cord.Status = dwStatus;
        if (bChanged)
            BroadcastToNotifySets(FrameworkMessages.CordStatus(cord.Id, cord.Status), dwExcludeSession);
        return true;
    }

    /// <summary>Sends the message to the notify bodies (on their connected routes) and sessions, except one.</summary>
    public static void BroadcastToNotifySets(MassiveMsg msg, uint dwExcludeSession)
    {
        ServerArchitecture arch = Certified;
        foreach (ushort wBodyId in arch.NotifyBodies)
        {
            uint dwSessionId = arch.FindRoute(wBodyId)?.SessionId ?? 0;
            if (dwSessionId != 0 && dwSessionId != dwExcludeSession)
                msg.SendTo(dwSessionId, true);
        }
        foreach (uint dwSessionId in arch.NotifySessions)
        {
            if (dwSessionId != dwExcludeSession)
                msg.SendTo(dwSessionId, true);
        }
        msg.ReleaseMsgs();
    }

    /// <summary>Sends the message on the route to the body; false without a connected route or when the send failed.</summary>
    public static bool SendToBody(ushort wBodyId, Msg msg)
    {
        uint dwSessionId = FindRoute(wBodyId)?.SessionId ?? 0;
        return dwSessionId != 0 && !SockError.IsError(Engine.SendMsg(dwSessionId, msg));
    }
}
