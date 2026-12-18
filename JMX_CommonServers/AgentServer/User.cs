using System.Globalization;
using System.Runtime.InteropServices;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.AgentServer;

// A client logged in to this AgentServer (sUser). A client session becomes a user when its
// 0x6103 login carries a valid token; its packets then go to the game server of the shard
// (TargetBodyId) with the user's JID appended.
public sealed unsafe class User : IDisposable
{
    public uint SessionId;              // client session
    public uint JID;                    // account (from the token)
    public byte SecPrimary;             // security groups of the token
    public byte SecContent;
    public ushort HomeBodyId;           // the shard's manager body (game server)
    public ushort TargetBodyId;         // body the client's packets go to (0xA208 moves it)
    public uint IP;                     // client address (network order)
    public byte LoginResult;            // second byte of a successful 0xA201
    public string Id = string.Empty;    // account name
    public uint MacLow;                 // the 6 bytes of 0x6103 (network adapter address)
    public ushort MacHigh;
    public uint RecvCount;              // traffic filter: packets since RecvTick
    public long RecvTick;
    public long XTrapTick;              // last challenge (or the session start)

    // The XTrap session buffer (unmanaged: XTrap may keep its address between calls).
    public byte* XTrapSession { get; private set; }

    public User()
    {
        XTrapSession = (byte*)NativeMemory.AllocZeroed(XTrap.SessionSize);
    }

    // Restarts the traffic filter count.
    public void ResetTrafficCounter(long qwNow)
    {
        RecvCount = 0;
        RecvTick = qwNow;
    }

    // True (and XTrapTick restarted) when the last challenge is more than StepInterval ago.
    public bool IsXTrapStepDue(long qwNow)
    {
        if (qwNow - XTrapTick > XTrap.StepInterval)
        {
            XTrapTick = qwNow;
            return true;
        }
        return false;
    }

    // The 6 MAC bytes as sent (DWORD low, WORD high).
    public void WriteMac(Span<byte> dst)
    {
        BitConverter.TryWriteBytes(dst, MacLow);
        BitConverter.TryWriteBytes(dst[4..], MacHigh);
    }

    public void Dispose()
    {
        if (XTrapSession != null)
        {
            NativeMemory.Free(XTrapSession);
            XTrapSession = null;
        }
        GC.SuppressFinalize(this);
    }

    ~User() => Dispose();
}

// The users by session ID and the traffic filter settings (CUserManager). Used by the main
// process only.
public sealed class UserManager
{
    public static readonly UserManager Instance = new();

    private readonly SortedDictionary<uint, User> _users = [];

    public bool TrafficFilter { get; set; }
    public uint TrafficMaxPackets { get; set; } = 100;
    public uint TrafficPeriod { get; set; } = 60000;   // ms
    public Func<long> Clock { get; set; } = () => Environment.TickCount64;

    public int Count => _users.Count;
    public IEnumerable<User> Users => _users.Values;

    // Adds the user under its session ID; false (and logged) when the session has one already.
    public bool Register(User user)
    {
        if (_users.ContainsKey(user.SessionId))
        {
            Log.Printf(0x1000000, $"user register duplicated : {user.SessionId}, {user.JID}");
            return false;
        }
        _users.Add(user.SessionId, user);
        return true;
    }

    // Removes and releases the user of the session; false if there is none.
    public bool Unregister(uint dwSessionId)
    {
        if (!_users.Remove(dwSessionId, out User? user))
            return false;
        user.Dispose();
        return true;
    }

    public User? Find(uint dwSessionId) => _users.GetValueOrDefault(dwSessionId);

    // The first user (by session ID) with the JID, null if none.
    public User? FindByJID(uint dwJID) => _users.Values.FirstOrDefault(u => u.JID == dwJID);

    // Removes the users whose home or target body is the body; returns them (released).
    public List<User> RemoveForBody(ushort wBodyId)
    {
        List<User> removed = _users.Values.Where(u => u.HomeBodyId == wBodyId || u.TargetBodyId == wBodyId).ToList();
        foreach (User user in removed)
        {
            _users.Remove(user.SessionId);
            user.Dispose();
        }
        return removed;
    }

    public void RemoveAll()
    {
        foreach (User user in _users.Values)
            user.Dispose();
        _users.Clear();
    }

    // Server.cfg "traffic_filter_activity" (case-insensitive "service_on" turns the filter on),
    // "traffic_filter_packet_count" and "traffic_filter_check_perid".
    public void LoadTrafficFilterConfig()
    {
        TrafficMaxPackets = 100;
        TrafficPeriod = 60000;
        string? value = ServerGlobals.FindExtraValue("traffic_filter_activity");
        if (value != null && CultureInfo.CurrentCulture.CompareInfo.Compare(value, "service_on",
                CompareOptions.IgnoreCase | CompareOptions.IgnoreKanaType) == 0)
        {
            Log.Printf(0x2000000, "****************************");
            Log.Printf(0x2000000, "Traffic Filter Turned On !!!");
            TrafficFilter = true;
            value = ServerGlobals.FindExtraValue("traffic_filter_packet_count");
            if (value != null)
                TrafficMaxPackets = (uint)ServerConfig.Atol(value);
            value = ServerGlobals.FindExtraValue("traffic_filter_check_perid");
            if (value != null)
                TrafficPeriod = (uint)ServerConfig.Atol(value);
            Log.Printf(0x2000000, $"Traffic Filter Configuration [{TrafficMaxPackets} Packets / {TrafficPeriod} ms]");
            Log.Printf(0x2000000, "*****************************");
            return;
        }
        Log.Printf(0x1000000, "*****************************");
        Log.Printf(0x1000000, "Traffic Filter Turned Off !!!");
        Log.Printf(0x1000000, "*****************************");
        TrafficFilter = false;
    }

    // Counts a packet of the user. False (logged) when the user sent TrafficMaxPackets packets
    // in less than TrafficPeriod ms; then the caller drops the session. The count is compared
    // for equality only: the check runs when the TrafficMaxPackets-th packet arrives, and the
    // count starts again when that took at least the period.
    public bool CheckTraffic(User? user)
    {
        if (!TrafficFilter || user == null)
            return true;
        if (++user.RecvCount != TrafficMaxPackets)
            return true;
        long qwNow = Clock();
        if (TrafficPeriod <= qwNow - user.RecvTick)
        {
            user.ResetTrafficCounter(qwNow);
            return true;
        }
        uint dwIP = user.IP;
        Log.Printf(0x2000001, $"[TrafficFilter] {user.Id} (RecvCnt : {user.RecvCount}, Tic : {qwNow - user.RecvTick}, " +
                              $"IP : {(byte)dwIP}.{(byte)(dwIP >> 8)}.{(byte)(dwIP >> 16)}.{(byte)(dwIP >> 24)})");
        return false;
    }
}
