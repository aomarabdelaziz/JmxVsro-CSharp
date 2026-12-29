using System.Net;
using JmxVsro.BSLib.DB;
using JmxVsro.BSNet;
using JmxVsro.ServerFramework;

namespace JmxVsro.GatewayServer;

// One FarmManager with a public address, sent to clients in 0xA106.
public readonly record struct FarmManagerAddr(byte FarmId, uint IP);

// The data of the gateway the processes share (the globals of GatewayServer.cpp).
public static class GatewayData
{
    // Database session pools: the gateway's own and the account database (the gateway's for the
    // divisions without AccountDBConfig).
    public static DBSessionMgr? GatewayDB;
    public static DBSessionMgr? AccountDB;

    // Server.cfg IBUVEnabled "0" (not in the original): no captcha at the login, ImageTrans.dll is not
    // loaded.
    public static bool IBUVEnabled => ServerGlobals.FindExtraValue("IBUVEnabled") is not { } value || ServerConfig.Atol(value) != 0;

    // Server.cfg "LastFullVersion_<module>": the oldest client version that may still be
    // patched; older clients are rejected.
    public static readonly Dictionary<string, uint> LastFullVersion = new(StringComparer.Ordinal);

    // Sessions created / lost since the monitor graph last read them.
    public static int SessionCreated;
    public static int SessionLost;

    // Certification time statistics (sum and count), read and reset by GatewayStatTakeAverage.
    private static readonly object s_statLock = new();
    private static uint s_elapsedSum;
    private static uint s_elapsedCount;

    // The DownloadServer bodies for patching clients, with a round-robin cursor.
    public static readonly List<ServerBody> DownloadServers = [];
    private static int s_nextDownloadServer = -1;

    // Public addresses of the FarmManagers.
    public static readonly List<FarmManagerAddr> FarmManagerAddrs = [];

    // ---------------------------------------------------------------------------------------
    // Statistics

    public static void AddTimingStat(uint dwElapsed)
    {
        lock (s_statLock)
        {
            s_elapsedSum += dwElapsed;
            ++s_elapsedCount;
        }
    }

    // Average certification time since the last call (0 without samples); resets the statistics.
    public static uint TakeAverage()
    {
        lock (s_statLock)
        {
            if (s_elapsedCount == 0)
                return 0;
            uint dwAverage = s_elapsedSum / s_elapsedCount;
            s_elapsedSum = 0;
            s_elapsedCount = 0;
            return dwAverage;
        }
    }

    // ---------------------------------------------------------------------------------------
    // Download servers and FarmManagers

    // Every body of module "DownloadServer".
    public static void BuildDownloadServerList()
    {
        CertModule? module = ServerArch.FindModuleByName("DownloadServer");
        foreach (ServerBody body in ServerArch.Bodies ?? [])
        {
            if (body.Module == module)
                DownloadServers.Add(body);
        }
        s_nextDownloadServer = DownloadServers.Count != 0 ? 0 : -1;
    }

    public static void ClearDownloadServerList()
    {
        DownloadServers.Clear();
        s_nextDownloadServer = -1;
    }

    // The next download server in state 5, null if none. The cursor moves before the test, so
    // the first call returns the second server (as the original).
    public static ServerBody? SelectPatchServer()
    {
        int nCount = DownloadServers.Count;
        for (int i = 0; i < nCount; ++i)
        {
            s_nextDownloadServer = (s_nextDownloadServer + 1) % nCount;
            if (DownloadServers[s_nextDownloadServer].State == 5)
                return DownloadServers[s_nextDownloadServer];
        }
        return null;
    }

    // FarmManager bodies with a public address. Returns the list size.
    public static int CollectFarmManagerAddrs()
    {
        CertModule? module = ServerArch.FindModuleByName("FarmManager");
        foreach (ServerBody body in ServerArch.Bodies ?? [])
        {
            string ip = body.Machine?.PublicIP ?? string.Empty;
            if (body.Module == module && ip.Length != 0)
                FarmManagerAddrs.Add(new FarmManagerAddr(body.FarmId, InetAddr(ip)));
        }
        return FarmManagerAddrs.Count;
    }

    // ---------------------------------------------------------------------------------------
    // Helpers

    // inet_addr: the address in network order (INADDR_NONE when it does not parse).
    public static uint InetAddr(string ip) =>
        IPAddress.TryParse(ip.Trim(), out IPAddress? address) && address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork
            ? BitConverter.ToUInt32(address.GetAddressBytes())
            : 0xFFFFFFFF;

    // "a.b.c.d" of an address in network order.
    public static string IPv4ToString(uint dwIP) =>
        $"{(byte)dwIP}.{(byte)(dwIP >> 8)}.{(byte)(dwIP >> 16)}.{(byte)(dwIP >> 24)}";

    // The peer address of a session as text and in network order, and its port.
    public static bool GetSessionPeerAddress(uint dwSessionId, out string ip, out uint dwIP, out ushort wPort)
    {
        dwIP = 0;
        if (NetEngine.Current == null || !NetEngine.Current.GetSessionPeerAddress(dwSessionId, out ip, out wPort))
        {
            ip = string.Empty;
            wPort = 0;
            return false;
        }
        if (IPAddress.TryParse(ip, out IPAddress? address))
        {
            if (address.IsIPv4MappedToIPv6)
                address = address.MapToIPv4();
            ip = address.ToString();
            if (address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
                dwIP = BitConverter.ToUInt32(address.GetAddressBytes());
        }
        return true;
    }

    public static bool GetSessionPeerAddress(uint dwSessionId, out uint dwIP) =>
        GetSessionPeerAddress(dwSessionId, out _, out dwIP, out _);

    // String_ReplaceQuotesWithSpace: every ' and " becomes a space.
    public static string ReplaceQuotesWithSpace(string text) => text.Replace('\'', ' ').Replace('"', ' ');

    // The account ID and password go into SQL text with their quotes doubled.
    public static string EscapeSqlQuotes(string text) => text.Replace("'", "''");

    // The client version is older than the module's "LastFullVersion_<module>"; false for
    // modules without one.
    public static bool ClientVersionIsBelowRequired(CertModule module, uint dwVersion) =>
        LastFullVersion.TryGetValue(module.Name, out uint dwRequired) && dwVersion < dwRequired;

    // The GlobalManager of this server's division.
    public static ushort GlobalManagerBodyId => ServerArch.SelfBody?.Division?.GlobalManagerId ?? 0;
}
