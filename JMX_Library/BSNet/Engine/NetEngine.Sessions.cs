using OpenVSRO.BSNet.Files;
using OpenVSRO.BSNet.Security;

namespace OpenVSRO.BSNet;

// Operations on a session by ID.
public sealed partial class NetEngine
{
    public bool GetSessionPeerAddress(uint dwSessionId, out string ip, out ushort wPort)
    {
        ip = string.Empty;
        wPort = 0;
        SockStream? sock = _sessions.Find(dwSessionId)?.Socket;
        if (sock == null)
            return false;
        ip = sock.PeerAddress.Address.ToString();
        wPort = (ushort)sock.PeerAddress.Port;
        return true;
    }

    /// <summary>Sends the server's handshake request; a failure disconnects the session.</summary>
    public bool StartHandshake(uint dwSessionId, HandshakeParam param)
    {
        Session? session = _sessions.Find(dwSessionId);
        if (session == null)
            return false;
        if (session.StartHandshake(param))
            return true;

        SockStream? sock = session.Socket;
        if (sock == null)
            return false;
        if (sock.DisconnectReuse(CloseReason.DisconnectDone) != 0)
            return true;
        return DisconnectSession(sock.GetOwnerSessionId(), sock.CloseState) != 0;
    }

    /// <summary>
    /// Sends the message (its read position moves to the end); an error result disconnects the
    /// session (reason 1).
    /// </summary>
    public int SendMsg(uint dwSessionId, Msg msg)
    {
        msg.SkipRemaining();
        Session? session = _sessions.Find(dwSessionId);
        if (session == null)
            return SockError.Null;
        int nResult = session.SendMsg(msg);
        if (SockError.IsError(nResult))
            DisconnectSession(dwSessionId, CloseReason.IntentionalKill);
        return nResult;
    }

    /// <summary>
    /// Prepares the session to receive a file of <paramref name="dwSize"/> bytes into
    /// <paramref name="strPath"/> (kind null: the configured receive kind).
    /// </summary>
    public bool BeginSessionFileTransfer(uint dwSessionId, string strPath, uint dwSize, uint dwOffset,
                                         FileKind? kind = null)
    {
        Session? session = _sessions.Find(dwSessionId);
        return session != null && session.BeginFileTransfer(kind ?? Config.RecvFileKind, strPath, dwSize, dwOffset);
    }

    /// <summary>Streams the file to the session (kind null: the configured send kind).</summary>
    public bool SendFile(uint dwSessionId, string strPath, uint dwOffset, FileKind? kind = null)
    {
        Session? session = _sessions.Find(dwSessionId);
        if (session == null)
        {
            NetEngineLog.Fatal("Tried to send a file but the session was not found!");
            return false;
        }
        return session.SendFile(dwOffset, kind ?? Config.SendFileKind, strPath);
    }

    public int DisconnectSession(uint dwSessionId, uint dwReason) => _sessions.Close(dwSessionId, dwReason);

    /// <summary>Closes the session's transfer file, or (session 0 / gone) the file system entry.</summary>
    public int CloseSessionTransferFile(uint dwSessionId, uint dwFileHandle)
    {
        Session? session = dwSessionId != 0 ? _sessions.Find(dwSessionId) : null;
        return session != null ? session.CloseTransferFile() : FileSystem.Instance.CloseFile(dwFileHandle, dwSessionId);
    }

    /// <summary>Marks the session trusted: no packet security, never reaped.</summary>
    public void ExcludeSessionFromCleanup(uint dwSessionId)
    {
        Session? session = _sessions.Find(dwSessionId);
        if (session != null)
            session.Trusted = true;
    }

    /// <summary>The socket role of the session (0 accepted, 1 connected), -1 if there is none.</summary>
    public int GetSessionSocketState(uint dwSessionId)
    {
        SockStream? sock = _sessions.Find(dwSessionId)?.Socket;
        return sock == null ? -1 : (int)sock.Role;
    }

    public void CleanupDisconnectedSessions() => _sessions.ReapClosedSessions();

    internal void ReapExpiredSessions(uint dwTimeout) => _sessions.ReapExpiredSessions(dwTimeout);
}
