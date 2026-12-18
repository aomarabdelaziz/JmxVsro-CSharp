using OpenVSRO.BSNet;
using OpenVSRO.BSNet.Security;

namespace OpenVSRO.ServerFramework;

// The engine's session events: {DWORD session, DWORD parameter}.
public partial class ServerProcessMain
{
    private static readonly string[] s_netEngineErrors =
    [
        "GOOD", "TIMEOUT", "UNKNOWN", "SESSION_LOST", "BUFFER_FULL", "TOO_MANY_OUTSTANDING",
        "NODATA_TO_SEND", "NO_MSGTARGET", "INVALID_SOCKET", "INVALID_SESSION",
        "FAILED_TO_TRANSFILE", "INVALID_SEQUENCE", "INVALID_CHECKSUM", "INVALID_MSGSIZE",
        "FAILED_TO_ACCEPT", "INVALID_TARGET_FILE", "NET_ACCESSED_BEFORE_HANDSHAKE",
        "INVALID_MSG_HEADER", "COMPLETION_TARGET_MISMATCH", "TARGET_TASK_LOST",
        "FAILED_TO_CREATE_SESSION", "NERR_PEER_DOESNT_RESPONSE",
    ];

    /// <summary>"HandShaking 직후에 Session이 끊김 하다!" (CP949 in the original).</summary>
    private const string HandshakeLostFormat = "HandShaking 직후에 Session이 끊김 하다![SessionID: {0}]";

    /// <summary>The name of the engine error in HIWORD(reason).</summary>
    public static string NetEngineErrorName(uint dwReason)
    {
        uint dwError = (dwReason >> 16) & 0x7FFF;
        return dwError < s_netEngineErrors.Length ? s_netEngineErrors[dwError] : "OUT_OF_RANGE";
    }

    private void OnSessionCreatedEvent(Msg msg)
    {
        uint dwSessionId = msg.ReadUInt32();
        uint dwRole = msg.ReadUInt32();
        OnSessionCreated(dwSessionId, dwRole);
    }

    private void OnSessionClosedEvent(Msg msg)
    {
        uint dwSessionId = msg.ReadUInt32();
        uint dwReason = msg.ReadUInt32();
        OnSessionLost(dwSessionId, dwReason);
    }

    /// <summary>
    /// CONNECTED: an accepted session (<paramref name="dwRole"/> 0) starts the handshake (options
    /// 6, random seeds and key), unless <see cref="CanAcceptSession"/> refuses it or the server is
    /// not certified (closed then).
    /// </summary>
    protected virtual void OnSessionCreated(uint dwSessionId, uint dwRole)
    {
        if (dwRole != (uint)SockRole.Accepted)
            return;

        if (!CanAcceptSession(dwSessionId))
        {
            Engine.DisconnectSession(dwSessionId, CloseReason.IntentionalKill);
            return;
        }

        if (ServerArch.SelfBody == null)
        {
            Log.Warning("g_pServerBodyOfMyself IS NULL. Session Closed!");
            Engine.DisconnectSession(dwSessionId, CloseReason.IntentionalKill);
            return;
        }

        Engine.StartHandshake(dwSessionId, NewHandshakeParam());
        if (ServerGlobals.ReportConnectionLog)
            Log.Notify($"session created [{dwSessionId}] and set session encoding context");
    }

    /// <summary>Blowfish and count/CRC with random seeds and key (bytes 1..255).</summary>
    private static HandshakeParam NewHandshakeParam()
    {
        HandshakeParam param = new()
        {
            Options = SecurityOptions.BlowFish | SecurityOptions.CountCrc,
            CountSeed = (uint)(ServerGlobals.Rand() % 255 + 1),
            CrcSeed = (uint)(ServerGlobals.Rand() % 255 + 1),
        };
        for (int i = 0; i < param.BlowFishKey.Length; ++i)
            param.BlowFishKey[i] = (byte)(ServerGlobals.Rand() % 255 + 1);
        return param;
    }

    /// <summary>
    /// CLOSED: drops an unfinished massive message; for a cord the relays routed through it fail
    /// and the cord closes (<see cref="OnCordClosed"/>), otherwise <see cref="OnSessionClosed"/>.
    /// </summary>
    protected virtual void OnSessionLost(uint dwSessionId, uint dwReason)
    {
        if (ServerGlobals.ReportConnectionLog)
            LogSessionLost(dwSessionId, dwReason);

        DropPendingMassive(dwSessionId, null);

        ServerCord? cord = ServerArch.FindCordBySession(dwSessionId);
        if (cord == null)
        {
            OnSessionClosed(dwSessionId);
            return;
        }

        FailRelaysThrough(cord);
        OnCordClosed(cord, cord.FindPeerOfSelf());
        ServerArch.OnCordClosed(dwSessionId);
    }

    /// <summary>
    /// "Session Lost [id]: reason" (a warning, an intentional kill a notice; the 2011 framework
    /// writes every line to the fatal log too, AgentServer 0x42c690). Other reasons are not logged.
    /// </summary>
    private static void LogSessionLost(uint dwSessionId, uint dwReason)
    {
        string? reason = (ushort)dwReason switch
        {
            0 => $"NETENGINE_ERROR-{NetEngineErrorName(dwReason)}",
            1 => "INTENTIONAL_KILL",
            2 => "STALE_SESSION",
            3 => "CLOSED_BY_PEER",
            4 => "ENGINE_SHUTDOWN",
            _ => null,
        };
        if (reason == null)
            return;
        uint dwFlags = ServerGlobals.Framework2011 ? LogFlags.FatalToFile
            : (ushort)dwReason == CloseReason.IntentionalKill ? LogFlags.Notify : LogFlags.Warning;
        Log.Printf(dwFlags, $"Session Lost [{dwSessionId}]: {reason}");
    }

    /// <summary>HANDSHAKED: a connected session introduces this server (0x2001 {module, not certified}).</summary>
    private void OnSessionHandshakedEvent(Msg msg)
    {
        uint dwSessionId = msg.ReadUInt32();
        msg.ReadUInt32();
        if (ServerGlobals.ReportConnectionLog)
            Log.Notify($"session handshaked [{dwSessionId}]");

        int nRole = Engine.GetSessionSocketState(dwSessionId);
        if (nRole == -1)
        {
            if (ServerGlobals.ReportConnectionLog)
                Log.Warning(string.Format(HandshakeLostFormat, dwSessionId));
        }
        else if (nRole == (int)SockRole.Connected)
        {
            Engine.SendMsg(dwSessionId, FrameworkMessages.Introduction(bNotCertified: ServerArch.SelfBody == null));
        }
    }
}
