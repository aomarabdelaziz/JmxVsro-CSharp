using OpenVSRO.BSNet.Files;
using OpenVSRO.BSNet.Security;

namespace OpenVSRO.BSNet;

// Events a session posts to its task's queue: a Msg with the event as opcode, the session ID in
// Msg.SessionId and the payload DWORD session ID, DWORD parameter.
public static class SessionEvent
{
    public const ushort Connected = 0x1001;     // parameter: socket role (0 accepted, 1 connected)
    public const ushort Closed = 0x1002;        // parameter: the socket's close state or the reason
    public const ushort Handshaked = 0x1003;    // parameter: 6
    public const ushort FileProgress = 0x1004;  // parameter: bytes received so far
    public const ushort FileDone = 0x1005;      // parameter: the file handle; Msg.Attachment: the TransferFile
    public const ushort FileFailed = 0x1006;    // parameter: 0
}

// A connection of the engine (CSession): binds a stream socket to an ID and to the task that
// receives its messages and events.
public sealed class Session
{
    private readonly NetEngine _engine;
    private readonly object _sync = new();

    internal Session(NetEngine engine)
    {
        _engine = engine;
    }

    public uint Id { get; private set; }
    public uint TaskId { get; private set; }

    // No packet security, never reaped, kept by CleanupDisconnectedSessions
    // (ExcludeSessionFromCleanup).
    public bool Trusted { get; internal set; }

    internal SockStream? Socket { get; private set; }
    internal TransferFile? File { get; private set; }
    internal uint Transferred { get; private set; }   // bytes of the file sent / received

    private void ResetIoFields()
    {
        File = null;
        Id = 0;
        Socket = null;
        TaskId = 0;
        Transferred = 0;
        Trusted = false;
    }

    // Bind: attaches the socket, posts CONNECTED and starts receiving. A failed bind leaves the
    // socket to the caller.
    internal bool Bind(SockStream sock, uint dwId, uint dwTaskId)
    {
        lock (_sync)
        {
            lock (sock.Sync)
            {
                Socket = sock;
                Id = dwId;
                sock.SetSession(this);
                if (TaskManager.Find(NetEngineTask.IO) == null || !AttachTask(dwTaskId))
                {
                    sock.SetSession(null);
                    sock.SetTask(null);
                    ResetIoFields();
                    return false;
                }
                PostEvent(SessionEvent.Connected, dwId, (uint)sock.Role);
            }
        }
        sock.StartReceiving();
        return true;
    }

    // Sets the socket's message task and remembers its ID; false for unknown IDs.
    internal bool AttachTask(uint dwTaskId)
    {
        ProcessTask? task = FindTask(dwTaskId);
        if (task == null)
            return false;
        Socket!.SetTask(task);
        TaskId = dwTaskId;
        return true;
    }

    // The task registered under dwTaskID, null for IDs without the NetEngineTask.Mask bits.
    internal static ProcessTask? FindTask(uint dwTaskId)
    {
        if ((dwTaskId & NetEngineTask.Mask) == 0)
            return null;
        return TaskManager.Find(dwTaskId);
    }

    // Unless the engine is shutting down: CLOSED event, keep-alive bookkeeping, socket closed,
    // transfer file closed, fields cleared.
    internal void CloseInternal(uint dwReason)
    {
        if (NetEngine.IsShuttingDown)
            return;

        SockStream? sock = Socket;
        if (TaskId != 0 && FindTask(TaskId) != null)
            PostEvent(SessionEvent.Closed, Id, sock != null ? sock.CloseState : dwReason);
        if (Id != 0 && sock != null && sock.Role == SockRole.Connected)
            _engine.ClearKeepAliveSession(Id);
        if (sock != null)
        {
            sock.Close();
            Socket = null;
        }
        CloseTransferFile();
        ResetIoFields();
    }

    // Engine shutdown: the socket stops dispatching.
    internal void DisconnectSocketIfAny()
    {
        Socket?.SetTask(null);
    }

    // Posts the event message to the session's task (if it has one).
    internal bool PostEvent(ushort wEvent, uint dwId, uint dwParam, object? attachment = null)
    {
        ProcessTask? task = FindTask(TaskId);
        if (task == null)
            return false;
        Msg msg = new(wEvent) { SessionId = dwId, Attachment = attachment };
        msg.WriteUInt32(dwId);
        msg.WriteUInt32(dwParam);
        msg.ReadPos = Msg.HeaderSize;
        return task.Queue.Push(msg);
    }

    internal void PostHandshakeEvent() => PostEvent(SessionEvent.Handshaked, Id, 6);

    // False when there is no usable socket, the socket is closing (close state 6) or nothing
    // was received for more than dwTimeout ms (uint.MaxValue: no limit).
    internal bool IsAlive(uint dwTimeout)
    {
        lock (_sync)
        {
            SockStream? sock = Socket;
            if (sock == null || !sock.IsOpen)
                return false;
            if (sock.CloseState == CloseReason.DisconnectDone)
                return false;
            if (dwTimeout != uint.MaxValue && sock.GetIdleTicks() > dwTimeout)
                return false;
            return true;
        }
    }

    internal bool StartHandshake(HandshakeParam param)
    {
        lock (_sync)
        {
            return Socket != null && Socket.SendHandshakeRequest(param);
        }
    }

    internal int SendMsg(Msg msg)
    {
        SockStream? sock = Socket;
        if (sock != null && sock.IsOpen)
            return sock.SendMsg(msg);
        return SockError.Closed;
    }

    // -------------------------------------------------------------------------------------------
    // File transfer (FileTransfer.cpp)

    // Opens the file for this session (write mode with dwSize bytes when dwSize != 0, creating
    // missing directories) and starts the transfer count at dwOffset.
    internal bool OpenTransferFile(uint dwSize, FileKind kind, string strPath, uint dwOffset)
    {
        if (kind > FileKind.Mapped || kind < FileKind.Memory)
            return false;
        if (File != null)
            CloseTransferFile();

        FileSystem fs = FileSystem.Instance;
        if (dwSize != 0 && dwOffset != 0)
        {
            // A new memory buffer has no previous data. Disk resumes require an existing prefix.
            if (dwOffset >= dwSize || kind == FileKind.Memory)
                return false;
            FileInfo info = new(strPath);
            if (!info.Exists || info.Length < dwOffset || info.Length > dwSize)
                return false;
        }
        int nResult = fs.OpenFile(out uint dwHandle, kind, strPath, dwSize, Id, dwOffset);
        if (nResult == FileError.CreateFile)
        {
            if (dwSize == 0 || dwOffset != 0 || !CreateDirectoryTreeForPath(strPath))
                return false;
            nResult = fs.OpenFile(out dwHandle, kind, strPath, dwSize, Id);
        }
        if (nResult != 0)
            return false;

        File = fs.GetFile(dwHandle);
        if (File == null)
            return false;
        Transferred = 0;
        if (dwOffset != 0)
        {
            if (dwOffset >= File.Size || !File.Seek(Id, dwOffset))
            {
                CloseTransferFile();
                return false;
            }
            Transferred = dwOffset;
        }
        return true;
    }

    // Creates every directory of the path's directory part. Always true.
    internal static bool CreateDirectoryTreeForPath(string strPath)
    {
        try
        {
            string? dir = Path.GetDirectoryName(strPath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);
        }
        catch (Exception)
        {
        }
        return true;
    }

    internal int CloseTransferFile()
    {
        int nResult = -1;
        TransferFile? file = File;
        if (file != null)
        {
            nResult = FileSystem.Instance.CloseFile(file.Handle, Id);
            File = null;
            Transferred = 0;
        }
        return nResult;
    }

    // Receive side: prepares the file of the announced size.
    internal bool BeginFileTransfer(FileKind kind, string strPath, uint dwSize, uint dwOffset)
    {
        if (File != null || Socket == null || dwSize == 0)
            return false;
        if (!OpenTransferFile(dwSize, kind, strPath, dwOffset) || Socket == null)
        {
            FinishTransfer(false);
            return false;
        }
        return true;
    }

    internal bool SendFile(uint dwOffset, FileKind kind, string strPath)
    {
        if (File != null)
        {
            NetEngineLog.Write(0x2000000,
                "CSession::SendFile() - m_pFile is not NULL! Is the file of an earlier send still there?");
            return false;
        }
        if (!OpenTransferFile(0, kind, strPath, dwOffset))
        {
            NetEngineLog.Write(0x2000000, "CSession::SendFile() - _PrepareFileTransfer() failed!");
            FinishTransfer(false);
            return false;
        }
        SockStream? sock = Socket;
        if (sock == null)
        {
            NetEngineLog.Write(0x2000000, "CSession::SendFile() - Socket Pointer is NULL!");
            FinishTransfer(false);
            return false;
        }
        if (sock.SendFile(File, dwOffset != 0) != 0)
        {
            NetEngineLog.Write(0x2000000, "CSession::SendFile() - m_pSocket->SendFile() failed");
            FinishTransfer(false);
            return false;
        }
        return true;
    }

    internal uint GetTransferPercent()
    {
        uint dwSize = File!.Size;
        if (Transferred == 0)
            return 0;
        if (Transferred >= dwSize)
            return 100;
        return (uint)((ulong)Transferred * 100 / dwSize);
    }

    // Posts FILE_PROGRESS when the percentage changed; true once the whole file arrived.
    internal bool AddReceived(uint dwBytes)
    {
        uint dwPercent = GetTransferPercent();
        Transferred += dwBytes;
        uint dwTransferred = Transferred;
        if (dwPercent != GetTransferPercent())
            PostEvent(SessionEvent.FileProgress, Id, dwTransferred);
        return Transferred >= File!.Size;
    }

    internal bool AddSent(uint dwBytes)
    {
        Transferred += dwBytes;
        return Transferred >= File!.Size;
    }

    // Ends the transfer: success keeps the file registered (context 0) until the FILE_DONE
    // handler closes it; failure closes it and posts FILE_FAILED.
    internal void FinishTransfer(bool bSuccess)
    {
        if (bSuccess)
        {
            // Several senders may finish the same cached file before any callback runs.
            TransferFile file = File!;
            uint dwHandle = file.Handle;
            FileSystem fs = FileSystem.Instance;
            fs.RetainCompletion(file);
            CloseTransferFile();
            if (!PostEvent(SessionEvent.FileDone, Id, dwHandle, file))
                fs.CloseFile(dwHandle, 0);
        }
        else
        {
            CloseTransferFile();
            PostEvent(SessionEvent.FileFailed, Id, 0);
        }
    }
}
