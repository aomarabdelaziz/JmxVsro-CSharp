namespace OpenVSRO.BSNet;

// The engine's sessions by ID (CSessionTable). IDs come from a FIFO pool, so a closed session's
// ID is reused only after the rest of the pool.
public sealed class SessionTable
{
    private readonly NetEngine _engine;
    internal readonly object Sync = new();
    private readonly Dictionary<uint, Session> _sessions = [];
    private readonly IdPool _idPool = new();

    internal SessionTable(NetEngine engine)
    {
        _engine = engine;
    }

    public int Count
    {
        get { lock (Sync) return _sessions.Count; }
    }

    internal bool Initialize(uint dwMaxSessions)
    {
        lock (Sync)
        {
            _idPool.GrowBy = dwMaxSessions;
            _idPool.Grow();
            return true;
        }
    }

    // Without posting events: every session closes with reason 4 (engine shutdown).
    internal void CloseAll()
    {
        Session[] sessions;
        lock (Sync)
        {
            sessions = [.. _sessions.Values];
            _sessions.Clear();
        }
        foreach (Session session in sessions)
            session.CloseInternal(CloseReason.EngineShutdown);
    }

    internal Session? Find(uint dwId)
    {
        lock (Sync)
            return _sessions.GetValueOrDefault(dwId);
    }

    internal uint CreateNewSession(SockStream sock, uint dwTaskId)
    {
        lock (Sync)
        {
            uint dwId = _idPool.Alloc();
            if (dwId == 0)
            {
                NetEngineLog.Warning("CreateNewSession() - session ID allocation failed!");
                return 0;
            }
            Session session = new(_engine);
            _sessions[dwId] = session;
            if (!session.Bind(sock, dwId, dwTaskId))
            {
                _sessions.Remove(dwId);
                _idPool.Free(dwId);
                return 0;
            }
            return dwId;
        }
    }

    // Close: an accepted socket is disconnected first; the session is closed when that
    // completes (reason 6).
    internal int Close(uint dwId, uint dwReason)
    {
        if (dwId == 0)
            return 1;
        lock (Sync)
        {
            if (!_sessions.TryGetValue(dwId, out Session? session))
                return 1;

            SockStream? sock = session.Socket;
            if (sock != null && sock.Role == SockRole.Accepted && dwReason != CloseReason.DisconnectDone)
            {
                byte bResult = sock.DisconnectReuse(dwReason);
                if (bResult == 1 || bResult == 2)
                    return 1;
            }

            _sessions.Remove(dwId);
            session.CloseInternal(dwReason);
            _idPool.Free(dwId);
            return 1;
        }
    }

    // Closes the sessions idle for more than dwTimeout ms (trusted sessions only when their
    // socket is gone). Returns the remaining number of sessions.
    internal int ReapExpiredSessions(uint dwTimeout)
    {
        lock (Sync)
        {
            // Removing the current entry while enumerating a Dictionary is allowed.
            foreach ((uint dwId, Session session) in _sessions)
            {
                bool bAlive = session.Trusted ? session.IsAlive(uint.MaxValue) : session.IsAlive(dwTimeout);
                if (bAlive)
                    continue;

                SockStream? sock = session.Socket;
                if (sock != null && sock.Role == SockRole.Accepted && sock.DisconnectReuse(CloseReason.StaleSession) == 1)
                    continue;

                _sessions.Remove(dwId);
                session.CloseInternal(CloseReason.StaleSession);
                _idPool.Free(dwId);
            }
            return _sessions.Count;
        }
    }

    // Closes every accepted, untrusted session at once (reason 1).
    internal void ReapClosedSessions()
    {
        lock (Sync)
        {
            // Removing the current entry while enumerating a Dictionary is allowed.
            foreach ((uint dwId, Session session) in _sessions)
            {
                SockStream? sock = session.Socket;
                if (sock == null || sock.Role != SockRole.Accepted || session.Trusted)
                    continue;
                session.CloseInternal(CloseReason.IntentionalKill);
                _sessions.Remove(dwId);
                _idPool.Free(dwId);
            }
        }
    }

    internal void DisconnectAll()
    {
        lock (Sync)
        {
            foreach (Session session in _sessions.Values)
                session.DisconnectSocketIfAny();
        }
    }
}
