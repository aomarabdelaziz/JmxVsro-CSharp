namespace OpenVSRO.BSNet;

// Error codes returned by the socket functions; bit 0x8000 makes the engine close the session.
// A session closed for one of them reports (code << 16) as its close reason.
public static class SockError
{
    public const int Failed = 0x8002;               // socket invalid / Winsock error
    public const int NoData = 0x8003;               // receive of 0 bytes (peer closed)
    public const int TooMany = 0x8005;              // no buffers
    public const int NoTask = 0x8007;               // receive without a message task
    public const int Closed = 0x8008;               // operation on a closed socket
    public const int Null = 0x8009;                 // no socket / no session
    public const int InvalidFile = 0x800A;
    public const int BadCount = 0x800B;
    public const int BadCrc = 0x800C;
    public const int BadSize = 0x800D;
    public const int Accept = 0x800E;
    public const int NoFile = 0x800F;
    public const int Handshake = 0x8010;            // also: send before the handshake completed
    public const int NotSupported = 0x8011;         // encrypted packet on a session without Blowfish
    public const int NoHandler = 0x8013;
    public const int PeerNotResponding = 0x8015;    // send queue over the configured limit

    public static bool IsError(int nResult) => (nResult & 0x8000) != 0;
}

// Session close reasons (the low WORD of the SESSION_EVENT_CLOSED parameter).
public static class CloseReason
{
    public const uint NetEngineError = 0;   // HIWORD: the engine error (SockError & 0x7FFF)
    public const uint IntentionalKill = 1;
    public const uint StaleSession = 2;
    public const uint ClosedByPeer = 3;
    public const uint EngineShutdown = 4;
    public const uint DisconnectDone = 6;   // a disconnect completed; also "no more sends"
}

// Role of a stream socket: 0 accepted from the listener, 1 connected by this process.
public enum SockRole
{
    None = -1,
    Accepted = 0,
    Connected = 1,
}
