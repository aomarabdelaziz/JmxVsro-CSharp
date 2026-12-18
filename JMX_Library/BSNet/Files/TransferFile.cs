using System.IO.MemoryMappedFiles;
using Microsoft.Win32.SafeHandles;

namespace OpenVSRO.BSNet.Files;

// Error codes returned by the Open functions.
public static class FileError
{
    public const int AlreadyOpenedByUser = -1;  // the context already has the file open
    public const int EmptyFile = -3;            // read mode and the file has no data
    public const int UnknownUser = -6;          // Seek: no such context
    public const int WriteShared = -10;         // a file open for writing is not shared
    public const int ModeMismatch = -11;        // already open in the other mode
    public const int CreateFile = -13;          // the file could not be created / opened
    public const int TypeMismatch = -14;        // cached file has a different implementation
    public const int NoHandle = -18;            // no file handle could be assigned
    public const int CreateObject = -19;        // unknown file type
}

// Implementations (CFileSystem::OpenFile's nType).
public enum FileKind
{
    Memory = 0,     // CFileMem: the data stays in memory
    Legacy = 1,     // CFileLegacy: positioned reads / writes on the file
    Mapped = 2,     // CFileMM: memory-mapped file; read-mode files stay cached
}

// File shared by several users (contexts) (IFile). Each context that opened the file has its
// own read or write position; the file is in one mode for everybody: read (0) or write (1). A
// file is opened for writing when Open gets a non-zero size and is then truncated or grown to it.
public abstract class TransferFile
{
    // The largest block Read hands out (fits one network message).
    public const int ReadBlockSize = 4090;

    private sealed class Position
    {
        public uint Offset;
        public uint References = 1;
    }

    private readonly Dictionary<uint, Position> _positions = [];
    protected readonly object Sync = new();

    public int Mode { get; protected set; } = -1;   // -1 closed, 0 read, 1 write
    public uint Handle { get; internal set; }       // FileSystem handle, 0 if not registered
    public uint Size { get; protected set; }
    public string Path { get; protected set; } = string.Empty;  // as opened
    public string Key { get; protected set; } = string.Empty;   // lower case, the cache key
    public abstract FileKind Kind { get; }
    public abstract bool IsOpen { get; }

    protected abstract int ReadAt(uint dwPos, Span<byte> buffer);
    protected abstract int WriteAt(uint dwPos, ReadOnlySpan<byte> buffer);
    // Releases the OS resources.
    protected abstract void CloseCore();
    // Opens the OS resources for the mode set by the base Open (dwOffset: resume of a write).
    protected abstract int OpenCore(uint dwSize, uint dwOffset);

    // Base part of Open: sets mode and path on first open, checks a further open against them;
    // then opens the file and registers the context.
    public int Open(string strPath, uint dwSize, uint dwContext, uint dwOffset = 0)
    {
        lock (Sync)
        {
            int nMode = dwSize != 0 ? 1 : 0;
            if (!IsOpen)
            {
                Mode = nMode;
                Path = strPath;
                Key = Ansi.ToLowerAscii(strPath);
                int nResult = OpenCore(dwSize, dwOffset);
                if (nResult != 0)
                {
                    Reset();
                    return nResult;
                }
            }
            else
            {
                if (Mode == 1 && dwContext != 0)
                    return FileError.WriteShared;
                if (Mode != nMode)
                    return FileError.ModeMismatch;
                if (_positions.ContainsKey(dwContext))
                    return FileError.AlreadyOpenedByUser;
            }
            return AddUser(dwContext);
        }
    }

    public void Close()
    {
        lock (Sync)
        {
            CloseCore();
            Reset();
        }
    }

    // Frees the positions and returns the object to the closed state.
    private void Reset()
    {
        _positions.Clear();
        Path = string.Empty;
        Key = string.Empty;
        Handle = 0;
        Size = 0;
        Mode = -1;
    }

    public int UserCount
    {
        get { lock (Sync) return _positions.Count; }
    }

    // Registers the context with position 0; AlreadyOpenedByUser if present.
    public int AddUser(uint dwContext)
    {
        lock (Sync)
        {
            if (_positions.ContainsKey(dwContext))
                return FileError.AlreadyOpenedByUser;
            _positions.Add(dwContext, new Position());
            return 0;
        }
    }

    // Each queued completion holds one reference to context zero.
    public void RetainCompletion()
    {
        lock (Sync)
        {
            if (_positions.TryGetValue(0, out Position? pos))
                ++pos.References;
            else
                AddUser(0);
        }
    }

    // Drops the context; returns how many contexts still have the file open.
    public int ReleaseHandle(uint dwContext)
    {
        lock (Sync)
        {
            if (_positions.TryGetValue(dwContext, out Position? pos) && --pos.References == 0)
                _positions.Remove(dwContext);
            return _positions.Count;
        }
    }

    public uint GetPosition(uint dwContext)
    {
        lock (Sync)
            return _positions.TryGetValue(dwContext, out Position? pos) ? pos.Offset : 0;
    }

    // Reads the next block (at most ReadBlockSize bytes) for the context and advances its
    // position.
    public int Read(uint dwContext, Span<byte> buffer)
    {
        lock (Sync)
        {
            if (!_positions.TryGetValue(dwContext, out Position? pos))
            {
                NetEngineLog.Write(0x2000000, "IFile::Read() - User Context lookup failed!");
                return 0;
            }
            uint dwRemain = Size > pos.Offset ? Size - pos.Offset : 0;
            if (dwRemain == 0)
            {
                NetEngineLog.Write(0x2000000,
                    $"IFile::Read() - RemainBytes == 0 (Position: {pos.Offset}, Size: {Size})");
                return 0;
            }
            int nRead = (int)Math.Min(dwRemain, (uint)Math.Min(ReadBlockSize, buffer.Length));
            nRead = ReadAt(pos.Offset, buffer[..nRead]);
            pos.Offset += (uint)nRead;
            return nRead;
        }
    }

    // Writes the data (clamped to the file size) and advances the context's position.
    public int Write(uint dwContext, ReadOnlySpan<byte> data)
    {
        lock (Sync)
        {
            if (data.Length <= 0)
                return 0;
            if (!_positions.TryGetValue(dwContext, out Position? pos))
            {
                NetEngineLog.Write(0x2000000, "IFile::Write() - User Context lookup failed!");
                return 0;
            }
            uint dwRemain = Size > pos.Offset ? Size - pos.Offset : 0;
            if (dwRemain == 0)
            {
                NetEngineLog.Write(0x2000000, $"IFile::Read() - RemainBytes == 0 (requested bytes: {data.Length})");
                return 0;
            }
            int nSize = (int)Math.Min((uint)data.Length, dwRemain);
            int nWritten = WriteAt(pos.Offset, data[..nSize]);
            pos.Offset += (uint)nWritten;
            return nWritten;
        }
    }

    // Only checks that the context has the file open: 0 or UnknownUser.
    public int Seek(uint dwContext)
    {
        lock (Sync)
        {
            if (_positions.ContainsKey(dwContext))
                return 0;
            NetEngineLog.Write(0x2000000, "IFile::Seek() - User Context lookup failed!");
            return FileError.UnknownUser;
        }
    }

    public bool Seek(uint dwContext, uint dwOffset)
    {
        lock (Sync)
        {
            if (!_positions.TryGetValue(dwContext, out Position? pos) || dwOffset > Size)
                return false;
            pos.Offset = dwOffset;
            return true;
        }
    }
}

// CFileMem: the data stays in a memory buffer (receiving only).
public sealed class MemoryTransferFile : TransferFile
{
    private byte[]? _data;

    public override FileKind Kind => FileKind.Memory;
    public override bool IsOpen => _data != null;
    public byte[]? Memory => _data;

    protected override int OpenCore(uint dwSize, uint dwOffset)
    {
        if (Mode != 1)
            return FileError.CreateFile;    // nothing to read from
        _data = new byte[dwSize];
        Size = dwSize;
        return 0;
    }

    protected override int ReadAt(uint dwPos, Span<byte> buffer)
    {
        _data.AsSpan((int)dwPos, buffer.Length).CopyTo(buffer);
        return buffer.Length;
    }

    protected override int WriteAt(uint dwPos, ReadOnlySpan<byte> buffer)
    {
        buffer.CopyTo(_data.AsSpan((int)dwPos));
        return buffer.Length;
    }

    protected override void CloseCore() => _data = null;
}

// CFileLegacy: positioned reads and writes on the file handle.
public sealed class LegacyTransferFile : TransferFile
{
    private SafeFileHandle? _handle;

    public override FileKind Kind => FileKind.Legacy;
    public override bool IsOpen => _handle != null;

    protected override int OpenCore(uint dwSize, uint dwOffset)
    {
        try
        {
            if (Mode == 1)
            {
                // A resume (dwOffset) needs the existing prefix.
                _handle = File.OpenHandle(Path, dwOffset != 0 ? FileMode.Open : FileMode.Create,
                                          FileAccess.Write, FileShare.Read);
                if (dwOffset != 0 && RandomAccess.GetLength(_handle) < dwOffset)
                {
                    CloseCore();
                    return FileError.CreateFile;
                }
                RandomAccess.SetLength(_handle, dwSize);
                Size = dwSize;
            }
            else
            {
                _handle = File.OpenHandle(Path, FileMode.Open, FileAccess.Read, FileShare.Read,
                                          FileOptions.SequentialScan);
                long nLength = RandomAccess.GetLength(_handle);
                if (nLength > uint.MaxValue)
                {
                    CloseCore();
                    return FileError.CreateFile;
                }
                if (nLength == 0)
                {
                    CloseCore();
                    return FileError.EmptyFile;
                }
                Size = (uint)nLength;
            }
            return 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
                                       or NotSupportedException)
        {
            CloseCore();
            return FileError.CreateFile;
        }
    }

    protected override int ReadAt(uint dwPos, Span<byte> buffer)
    {
        try
        {
            return RandomAccess.Read(_handle!, buffer, dwPos);
        }
        catch (IOException)
        {
            return 0;
        }
    }

    protected override int WriteAt(uint dwPos, ReadOnlySpan<byte> buffer)
    {
        try
        {
            RandomAccess.Write(_handle!, buffer, dwPos);
            return buffer.Length;
        }
        catch (IOException)
        {
            return 0;
        }
    }

    protected override void CloseCore()
    {
        if (_handle != null)
        {
            if (Mode == 1)
            {
                try
                {
                    RandomAccess.FlushToDisk(_handle);
                }
                catch (IOException)
                {
                }
            }
            _handle.Dispose();
            _handle = null;
        }
    }
}

// CFileMM: a memory-mapped file. Read-mode files stay in the FileSystem cache.
public sealed class MappedTransferFile : TransferFile
{
    private MemoryMappedFile? _map;
    private MemoryMappedViewAccessor? _view;

    public override FileKind Kind => FileKind.Mapped;
    public override bool IsOpen => _view != null;

    protected override int OpenCore(uint dwSize, uint dwOffset)
    {
        try
        {
            if (Mode == 1)
            {
                // OPEN_ALWAYS and a mapping of the announced size.
                using (FileStream fs = new(Path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read))
                    fs.SetLength(dwSize);
                _map = MemoryMappedFile.CreateFromFile(Path, FileMode.Open, null, dwSize,
                                                       MemoryMappedFileAccess.ReadWrite);
                _view = _map.CreateViewAccessor(0, dwSize, MemoryMappedFileAccess.ReadWrite);
                Size = dwSize;
            }
            else
            {
                long nLength = new FileInfo(Path).Length;
                if (nLength > uint.MaxValue)
                    return FileError.CreateFile;
                if (nLength == 0)
                    return FileError.EmptyFile;
                _map = MemoryMappedFile.CreateFromFile(Path, FileMode.Open, null, 0,
                                                       MemoryMappedFileAccess.Read);
                _view = _map.CreateViewAccessor(0, nLength, MemoryMappedFileAccess.Read);
                Size = (uint)nLength;
            }
            return 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
                                       or NotSupportedException)
        {
            CloseCore();
            return FileError.CreateFile;
        }
    }

    // Copies straight between the mapped view and the caller's buffer (no temporary array: files
    // are served block by block, so a copy per block was the server's biggest source of garbage).
    protected override int ReadAt(uint dwPos, Span<byte> buffer)
    {
        MemoryMappedViewAccessor view = _view!;
        long nAvailable = view.Capacity - dwPos;
        int nRead = (int)Math.Clamp(nAvailable, 0, buffer.Length);
        view.SafeMemoryMappedViewHandle.ReadSpan((ulong)(view.PointerOffset + dwPos), buffer[..nRead]);
        return nRead;
    }

    protected override int WriteAt(uint dwPos, ReadOnlySpan<byte> buffer)
    {
        MemoryMappedViewAccessor view = _view!;
        view.SafeMemoryMappedViewHandle.WriteSpan((ulong)(view.PointerOffset + dwPos), buffer);
        return buffer.Length;
    }

    protected override void CloseCore()
    {
        if (_view != null && Mode == 1)
            _view.Flush();
        _view?.Dispose();
        _view = null;
        _map?.Dispose();
        _map = null;
    }
}
