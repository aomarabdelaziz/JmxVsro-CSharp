using System.Buffers;
using OpenVSRO.BSNet.Files;

namespace OpenVSRO.BSNet;

// File streaming: a file goes out as 0x1001 blocks of up to 4090 bytes, one queued after the
// other was copied into the send buffer; received blocks go into the session's file.
public sealed partial class SockStream
{
    /// <summary>SendFile: starts streaming the session's open file.</summary>
    internal int SendFile(TransferFile? file, bool bSeek)
    {
        lock (Sync)
        {
            if (file != null && file.IsOpen)
            {
                if (bSeek)
                    file.Seek(Session?.Id ?? 0);
                return SendNextFileBlock(0);
            }
            NetEngineLog.Fatal("CSockStream::SendFile() - not a valid file!");
            return SockError.InvalidFile;
        }
    }

    /// <summary>
    /// Counts the block that was sent (<paramref name="nWireBytes"/> on the wire), finishes the
    /// transfer at the end of the file or queues the next block.
    /// </summary>
    private int SendNextFileBlock(int nWireBytes)
    {
        Session? session = Session;
        if (session == null)
        {
            NetEngineLog.Fatal("CSockStream::_OnFileSent() - the bound session is NULL!");
            return SockError.Null;
        }
        TransferFile? file = session.File;
        if (file == null)
        {
            NetEngineLog.Fatal("CSockStream::_OnFileSent() - the session's WorkingFile is NULL");
            return SockError.NoFile;
        }

        uint dwData = nWireBytes != 0 ? (uint)(nWireBytes - Msg.HeaderSize) : 0;
        if (session.AddSent(dwData))
        {
            session.FinishTransfer(true);
            return 0;
        }

        // Pooled: a file streams thousands of blocks, and each is copied into the send buffer at once.
        byte[] data = ArrayPool<byte>.Shared.Rent(Msg.HeaderSize + TransferFile.ReadBlockSize);
        int nRead = file.Read(session.Id, data.AsSpan(Msg.HeaderSize));
        if (nRead <= 0 || nRead > Msg.SizeMask)
        {
            ArrayPool<byte>.Shared.Return(data);
            return SockError.InvalidFile;
        }
        data[0] = (byte)nRead;
        data[1] = (byte)(nRead >> 8);
        data[2] = OpFileData & 0xFF;
        data[3] = OpFileData >> 8;
        data[4] = 0;
        data[5] = 0;
        _sendQueue.Enqueue(new SendItem(data, nRead + Msg.HeaderSize, FileBlock: true));
        if (_sendPending || _sendUsed != 0)
            return 0;
        return FillSendBuffer(0);
    }

    /// <summary>HandleFileTransferData: a received block goes into the session's file.</summary>
    private int HandleFileTransferData(Msg msg)
    {
        Session? session = Session;
        if (session == null)
            return SockError.Null;
        TransferFile? file = session.File;
        if (file == null || !file.IsOpen)
            return SockError.NoFile;

        int nWritten = file.Write(session.Id, msg.Data.AsSpan(msg.ReadPos, msg.PayloadSize));
        if (nWritten != msg.PayloadSize)
            session.FinishTransfer(false);
        else if (session.AddReceived((uint)nWritten))
            session.FinishTransfer(true);
        msg.SkipRemaining();
        return 0;
    }
}
