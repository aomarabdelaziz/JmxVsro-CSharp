using OpenVSRO.BSNet;
using OpenVSRO.BSNet.Files;

namespace OpenVSRO.ServerFramework;

// The patch file transfer between modules (see FileTransMgr) and the engine's file events.
public partial class ServerProcessMain
{
    /// <summary>0x6004 {DWORD file ID, DWORD offset}: a client asks for a patch file; 0xA004 {0} when it is unknown or cannot be sent.</summary>
    private void OnFileRequest(Msg msg)
    {
        uint dwFileId = msg.ReadUInt32();
        uint dwOffset = msg.ReadUInt32();
        ModuleVersionFile? file = ModuleVersion.FindFile(dwFileId);
        if (file == null)
            Log.Fatal($"client requested to transfer abnormal file : {dwFileId}");
        else if (FileTransMgr.SendFileTo($"{file.ModuleId}_{file.B9}", file.Name, msg.SessionId, file.FilePath, dwOffset))
            return;
        Engine.SendMsg(msg.SessionId, FrameworkMessages.Byte(FileTransMgr.OpcodeAck, 0));
    }

    /// <summary>0xA004 {BYTE result}: the transfer server's answer to a file request (1: the file is complete).</summary>
    private void OnFileAnswer(Msg msg)
    {
        byte bResult = msg.ReadByte();
        bool bFromServer = msg.SessionId == FileTransMgr.ServerSession;
        if (bResult == 1)
        {
            if (bFromServer && FileTransMgr.SendNextQueuedFile() < 0)
                OnFileFailed(msg.SessionId);
            return;
        }
        Log.Fatal("file transfer failed : transfer server cannot send file");
        if (bFromServer && FileTransMgr.RecvQueue.Count != 0)
            OnFileFailed(msg.SessionId);
    }

    /// <summary>FILE_PROGRESS {DWORD session, DWORD bytes received}.</summary>
    private void OnFileProgressEvent(Msg msg)
    {
        uint dwSessionId = msg.ReadUInt32();
        uint dwBytes = msg.ReadUInt32();
        OnFileProgress(dwSessionId, dwBytes);
    }

    /// <summary>FILE_DONE {DWORD session, DWORD file handle}, the file in the attachment.</summary>
    private void OnFileDoneEvent(Msg msg)
    {
        uint dwSessionId = msg.ReadUInt32();
        uint dwFile = msg.ReadUInt32();
        if (FileTransMgr.OnFileDone(msg.Attachment as TransferFile, dwFile, dwSessionId) >= 0)
            OnFileDone(dwSessionId, 0);
    }

    /// <summary>FILE_FAILED {DWORD session, DWORD 0}.</summary>
    private void OnFileFailedEvent(Msg msg)
    {
        uint dwSessionId = msg.ReadUInt32();
        msg.ReadUInt32();
        FileTransMgr.OnFileFailed(dwSessionId);
        OnFileFailed(dwSessionId);
    }
}
