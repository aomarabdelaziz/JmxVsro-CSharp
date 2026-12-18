using System.Net;

namespace OpenVSRO.BSNet;

/// <summary>
/// The connections the engine keeps up (the KEEPALIVE_ENTRY list): an entry without a session is
/// reconnected by the maintainer.
/// </summary>
internal sealed class KeepAliveList
{
    /// <summary>Failed reconnects in a row that are not logged.</summary>
    public const int QuietFailures = 15;

    public sealed class Entry
    {
        public required IPEndPoint To;
        public IPEndPoint? Bind;
        public uint TaskId;
        public uint SessionId;     // 0: not connected
        public int FailCount;      // failed reconnects in a row
    }

    private readonly List<Entry> _entries = [];

    public void Add(IPEndPoint to, IPEndPoint? bind, uint dwTaskId, uint dwSessionId) =>
        Return(new Entry { To = to, Bind = bind, TaskId = dwTaskId, SessionId = dwSessionId });

    /// <summary>Puts an entry (back) at the end of the list.</summary>
    public void Return(Entry entry)
    {
        lock (_entries)
            _entries.Add(entry);
    }

    public bool Remove(uint dwSessionId)
    {
        lock (_entries)
        {
            int nIndex = _entries.FindIndex(e => e.SessionId == dwSessionId);
            if (nIndex < 0)
                return false;
            _entries.RemoveAt(nIndex);
            return true;
        }
    }

    /// <summary>The session of the entry is gone: the maintainer reconnects it.</summary>
    public void ClearSession(uint dwSessionId)
    {
        lock (_entries)
        {
            Entry? entry = _entries.Find(e => e.SessionId == dwSessionId);
            if (entry != null)
                entry.SessionId = 0;
        }
    }

    /// <summary>
    /// Takes the entries without a session out of the list (in order); the caller connects them
    /// without holding the lock and returns each one.
    /// </summary>
    public List<Entry> TakeDisconnected()
    {
        List<Entry> pending = [];
        lock (_entries)
        {
            _entries.RemoveAll(e =>
            {
                if (e.SessionId != 0)
                    return false;
                pending.Add(e);
                return true;
            });
        }
        return pending;
    }
}
