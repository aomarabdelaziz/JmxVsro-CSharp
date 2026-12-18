using OpenVSRO.BSNet;
using OpenVSRO.BSNet.Files;

namespace OpenVSRO.ServerFramework;

// Framework file transfer between server modules (CFileTransMgr). The receiving side queues the
// files it wants and asks the serving session for them one after the other with 0x6004 {DWORD
// file ID, DWORD offset}; the serving side answers through the engine's file transfer
// (SendFileTo) and confirms the end of a file with 0xA004 {BYTE 1}.
public static class FileTransMgr
{
    public const ushort OpcodeReq = 0x6004;
    public const ushort OpcodeAck = 0xA004;
    public const uint FlagSend = 0x01;
    public const uint FlagRecv = 0x10;

    // A file to receive (FILE_TRANS_ENTRY).
    public sealed class Entry
    {
        public uint FileId;
        public string Path = string.Empty;  // local path
        public uint Size;
        public uint Offset;                 // always 0
        public ModuleVersionFile? Source;
    }

    private static NetEngine? s_engine;

    public static uint Flags { get; private set; }
    public static uint ServerSession { get; private set; }  // session the files are requested from
    public static readonly LinkedList<Entry> RecvQueue = new();
    public static readonly List<Entry> PendingList = [];

    // Directory below the module directory that received files go to (also the base of the
    // served files).
    public static string TransferDir { get; private set; } = string.Empty;

    // FileXfer_InitEngineAndName: takes the engine, enables sending and receiving.
    public static bool Initialize(string dir)
    {
        s_engine = NetEngine.Current;
        Flags = FlagSend | FlagRecv;
        TransferDir = dir;
        return true;
    }

    public static void Reset()
    {
        RecvQueue.Clear();
        Flags = 0;
        ServerSession = 0;
    }

    // FileXfer_ClearPendingFiles: empties the receive queue and the pending list.
    public static void ClearPendingFiles()
    {
        RecvQueue.Clear();
        ServerSession = 0;
        PendingList.Clear();
    }

    // FileXfer_ResetQueueAndState_Global
    public static void ResetAll()
    {
        ClearPendingFiles();
        Reset();
    }

    // A transfer of the file on the session finished. Read mode (a file was served): confirms
    // with 0xA004 if the session still exists, returns 0. Write mode (a file was received):
    // drops the queue front, returns the number of files left. Otherwise -1. The engine's file
    // handle is closed in every case.
    public static int OnFileDone(TransferFile? file, uint dwFileHandle, uint dwSessionId)
    {
        if (file == null || s_engine == null)
            return -1;
        int nResult = -1;
        switch (file.Mode)
        {
            case 0:
                if ((Flags & FlagSend) != 0)
                {
                    nResult = 0;
                    if (s_engine.GetSessionSocketState(dwSessionId) != -1)
                    {
                        Msg msg = new(OpcodeAck);
                        msg.WriteByte(1);
                        s_engine.SendMsg(dwSessionId, msg);
                    }
                }
                break;
            case 1:
                if ((Flags & FlagRecv) != 0 && dwSessionId == ServerSession && CheckQueueFront(file))
                {
                    RecvQueue.RemoveFirst();
                    nResult = RecvQueue.Count;
                }
                break;
        }
        s_engine.CloseSessionTransferFile(0, dwFileHandle);
        return nResult;
    }

    // A transfer failed: empties the receive queue and disconnects the session.
    public static int OnFileFailed(uint dwSessionId)
    {
        RecvQueue.Clear();
        return s_engine?.DisconnectSession(dwSessionId, CloseReason.IntentionalKill) ?? 0;
    }

    // Replaces the pending list with the files, stored under
    // <module dir>\<transfer dir>\<subdir>\<file path>\<file name> (empty parts left out), and
    // starts receiving them from the session.
    public static bool BuildRecvQueueAndStart(uint dwSessionId, string subDir, List<ModuleVersionFile>? files)
    {
        if (files == null || files.Count == 0 || dwSessionId == 0 || (Flags & FlagRecv) == 0)
            return false;

        List<Entry> pending = [];
        foreach (ModuleVersionFile source in files)
        {
            string path = ServerGlobals.ModuleDir;
            path = AppendPathPart(path, TransferDir);
            path = AppendPathPart(path, subDir);
            path = AppendPathPart(path, source.FilePath);
            path = AppendPathPart(path, source.Name);
            if (path.Length >= 260)
                return false;
            pending.Add(new Entry { FileId = source.Id, Size = source.FileSize, Source = source, Path = path });
        }

        RecvQueue.Clear();
        PendingList.Clear();
        PendingList.AddRange(pending);
        return StartRecv(dwSessionId) != -1;
    }

    private static string AppendPathPart(string path, string? part)
    {
        if (string.IsNullOrEmpty(part))
            return path;
        return path.Length != 0 ? path + "\\" + part : part;
    }

    // Copies the pending list to the receive queue and requests the first file from the session.
    public static int StartRecv(uint dwSessionId)
    {
        ServerSession = 0;
        RecvQueue.Clear();
        if ((Flags & FlagRecv) == 0 || dwSessionId == 0 || PendingList.Count == 0)
            return -1;
        ServerSession = dwSessionId;
        foreach (Entry entry in PendingList)
            RecvQueue.AddLast(entry);
        return SendFrontQueuedFile();
    }

    // Requests the queue front if the queue is not empty, else returns 0.
    public static int SendNextQueuedFile() => RecvQueue.Count != 0 ? SendFrontQueuedFile() : 0;

    // Prepares the session to receive the queue front and sends the 0x6004 request. Returns the
    // queue length, 0 when empty, -1 when the engine refused the transfer.
    public static int SendFrontQueuedFile()
    {
        int nCount = RecvQueue.Count;
        if (nCount == 0 || s_engine == null)
            return 0;

        Entry entry = RecvQueue.First!.Value;
        if (!s_engine.BeginSessionFileTransfer(ServerSession, entry.Path, entry.Size, entry.Offset))
            return -1;
        Msg msg = new(OpcodeReq);
        msg.WriteUInt32(entry.FileId);
        msg.WriteUInt32(entry.Offset);
        int nResult = s_engine.SendMsg(ServerSession, msg);
        return SockError.IsError(nResult) ? -1 : nCount;
    }

    // Rejects a receive completion without a queued file.
    public static bool CheckQueueFront(TransferFile file) => file.Mode != 1 || RecvQueue.Count != 0;

    // ServerProcess_SendFileTo: sends the file of <module dir>\<transfer dir>\<subdir>\<path>
    // (empty parts left out) to the session, starting at dwOffset.
    public static bool SendFileTo(string subDir, string name, uint dwSessionId, string path, uint dwOffset)
    {
        string file = ServerGlobals.ModuleDir;
        file = AppendPathPart(file, TransferDir);
        file = AppendPathPart(file, subDir);
        file = AppendPathPart(file, path);
        file = file.Length != 0 ? file + "\\" + name : name;

        if ((Flags & FlagSend) != 0 && s_engine != null && s_engine.SendFile(dwSessionId, file, dwOffset))
            return true;
        Log.Printf(0x2000000, $"error : SendFileTo : {file}");
        return false;
    }
}
