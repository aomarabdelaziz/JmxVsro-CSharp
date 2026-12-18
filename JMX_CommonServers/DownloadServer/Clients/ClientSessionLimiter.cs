namespace OpenVSRO.DownloadServer.Clients;

/// <summary>
/// Counts the accepted sessions and refuses new ones above the user limit.
/// </summary>
/// <remarks>
/// Admit and Release are called on the main process thread only. <see cref="Count"/> may be read
/// from any thread (the module window).
/// <para>
/// Servers that connect to the DownloadServer (the GlobalManager) are accepted sessions too: they
/// count until their cord is established and <see cref="Release"/> is called for them. The
/// original counted them the same way.
/// </para>
/// </remarks>
public sealed class ClientSessionLimiter(uint? limit)
{
    private readonly HashSet<uint> _sessions = [];
    private int _count;

    /// <summary>The most sessions at a time, or null for no limit.</summary>
    public uint? Limit { get; } = limit;

    /// <summary>Sessions counted now.</summary>
    public int Count => Volatile.Read(ref _count);

    /// <summary>
    /// Counts the session; false when the limit is reached (the caller closes the session).
    /// A session that is already counted is admitted again.
    /// </summary>
    public bool TryAdmit(uint sessionId)
    {
        if (_sessions.Contains(sessionId))
            return true;
        if (Limit is uint max && _sessions.Count >= max)
            return false;

        _sessions.Add(sessionId);
        Volatile.Write(ref _count, _sessions.Count);
        return true;
    }

    /// <summary>Stops counting the session (closed, or it turned out to be a server).</summary>
    public void Release(uint sessionId)
    {
        if (_sessions.Remove(sessionId))
            Volatile.Write(ref _count, _sessions.Count);
    }
}
