using OpenVSRO.ServerFramework;

namespace OpenVSRO.AgentServer.Users;

/// <summary>
/// The traffic filter: a user that sends <see cref="MaxPackets"/> packets in less than
/// <see cref="PeriodMs"/> is disconnected (Server.cfg traffic_filter_*).
/// </summary>
public sealed record TrafficFilterSettings(bool Enabled, uint MaxPackets = 100, uint PeriodMs = 60000)
{
    public static readonly TrafficFilterSettings Off = new(false);

    /// <summary>
    /// traffic_filter_activity (case-insensitive "service_on" turns it on),
    /// traffic_filter_packet_count and traffic_filter_check_perid.
    /// </summary>
    public static TrafficFilterSettings Parse(Func<string, string?> find)
    {
        if (find("traffic_filter_activity") is not { } activity
            || !string.Equals(activity, "service_on", StringComparison.CurrentCultureIgnoreCase))
        {
            return Off;
        }
        return new TrafficFilterSettings(true,
            find("traffic_filter_packet_count") is { } count ? (uint)ServerConfig.Atol(count) : 100,
            find("traffic_filter_check_perid") is { } period ? (uint)ServerConfig.Atol(period) : 60000);
    }
}

/// <summary>
/// The users by session, with an index by JID (CUserManager). Used by the main process thread;
/// the module window reads a copy.
/// </summary>
public sealed class AgentUserRegistry(TrafficFilterSettings trafficFilter)
{
    private readonly object _sync = new();
    private readonly Dictionary<uint, AgentUser> _bySession = [];
    private readonly Dictionary<uint, AgentUser> _byJid = [];
    private long _version;

    public TrafficFilterSettings TrafficFilter { get; } = trafficFilter;
    public Func<long> Clock { get; set; } = () => Environment.TickCount64;

    /// <summary>Changes on every login, logout and move (the window rebuilds its list only then).</summary>
    public long Version => Interlocked.Read(ref _version);

    /// <summary>A user moved to another body.</summary>
    public void MarkChanged() => Interlocked.Increment(ref _version);

    public int Count
    {
        get { lock (_sync) return _bySession.Count; }
    }

    /// <summary>Adds the user; false (logged) when its session has one already.</summary>
    public bool Register(AgentUser user)
    {
        lock (_sync)
        {
            if (!_bySession.TryAdd(user.SessionId, user))
            {
                Log.Warning($"user register duplicated : {user.SessionId}, {user.JID}");
                return false;
            }
            // The first user of a JID stays its index entry (the original searched by session order).
            _byJid.TryAdd(user.JID, user);
            MarkChanged();
            return true;
        }
    }

    /// <summary>Removes and releases the user of the session; false when there is none.</summary>
    public bool Unregister(uint sessionId)
    {
        AgentUser? user;
        lock (_sync)
        {
            if (!_bySession.Remove(sessionId, out user))
                return false;
            RemoveFromJidIndex(user);
            MarkChanged();
        }
        user.Dispose();
        return true;
    }

    public AgentUser? Find(uint sessionId)
    {
        lock (_sync)
            return _bySession.GetValueOrDefault(sessionId);
    }

    public AgentUser? FindByJid(uint jid)
    {
        lock (_sync)
            return _byJid.GetValueOrDefault(jid);
    }

    /// <summary>The users whose home or target body is the body (they are not removed).</summary>
    public List<AgentUser> UsersOfBody(ushort bodyId)
    {
        lock (_sync)
            return [.. _bySession.Values.Where(u => u.HomeBodyId == bodyId || u.TargetBodyId == bodyId)];
    }

    /// <summary>A copy of the users (for the XTrap pass and the window).</summary>
    public AgentUser[] GetUsers()
    {
        lock (_sync)
            return [.. _bySession.Values];
    }

    public void Clear()
    {
        AgentUser[] users;
        lock (_sync)
        {
            users = [.. _bySession.Values];
            _bySession.Clear();
            _byJid.Clear();
            MarkChanged();
        }
        foreach (AgentUser user in users)
            user.Dispose();
    }

    /// <summary>
    /// Counts a packet of the user; false (logged) when it sent <see cref="TrafficFilterSettings.MaxPackets"/>
    /// packets in less than the period (the caller drops the session). The check runs when that
    /// packet arrives; the count starts again when it took at least the period.
    /// </summary>
    public bool CheckTraffic(AgentUser user)
    {
        if (!TrafficFilter.Enabled || ++user.PacketCount != TrafficFilter.MaxPackets)
            return true;
        long now = Clock();
        if (TrafficFilter.PeriodMs <= now - user.CountStartedAt)
        {
            user.RestartTrafficCount(now);
            return true;
        }
        uint ip = user.IP;
        Log.Printf(Log.FatalToFileFlags, $"[TrafficFilter] {user.Account} (RecvCnt : {user.PacketCount}, Tic : {now - user.CountStartedAt}, " +
                                         $"IP : {(byte)ip}.{(byte)(ip >> 8)}.{(byte)(ip >> 16)}.{(byte)(ip >> 24)})");
        return false;
    }

    private void RemoveFromJidIndex(AgentUser user)
    {
        if (!_byJid.TryGetValue(user.JID, out AgentUser? indexed) || !ReferenceEquals(indexed, user))
            return;
        _byJid.Remove(user.JID);
        // Another session of the same JID takes its place.
        foreach (AgentUser other in _bySession.Values)
        {
            if (other.JID == user.JID)
            {
                _byJid[user.JID] = other;
                break;
            }
        }
    }
}
