namespace OpenVSRO.BSNet.Files;

// The engine's open files (CFileSystem): files are registered under handles; mapped files open
// for reading stay cached (by lower-case path) after their last user, up to the cache limit,
// so that many sessions downloading the same file share one mapping.
public sealed class FileSystem
{
    public static FileSystem Instance { get; } = new();

    private readonly object _sync = new();
    private readonly Dictionary<uint, TransferFile> _openFiles = [];
    private readonly Dictionary<string, uint> _cachedNames = new(StringComparer.Ordinal);
    private readonly IdPool _idPool = new();
    private ulong _cacheLimit = 10000000;
    private ulong _cacheUsed;
    private int _openCount;
    private int _readOpenCount;

    public int OpenFileCount
    {
        get { lock (_sync) return _openFiles.Count; }
    }

    public ulong CacheLimit
    {
        get { lock (_sync) return _cacheLimit; }
    }

    public ulong CacheUsed
    {
        get { lock (_sync) return _cacheUsed; }
    }

    public bool Initialize(ulong dwCacheLimit)
    {
        lock (_sync)
        {
            _cacheLimit = dwCacheLimit;
            _idPool.GrowBy = 5000;
            _idPool.Grow();
            return true;
        }
    }

    // Closes every file (the cached ones too) and forgets the cache (CNetEngine::CloseAllFiles).
    public void Cleanup()
    {
        lock (_sync)
        {
            foreach (TransferFile file in _openFiles.Values)
                file.Close();
            _openFiles.Clear();
            _cachedNames.Clear();
            _cacheUsed = 0;
            _openCount = 0;
            _readOpenCount = 0;
        }
    }

    // Opens strPath for the context: write mode with dwSize bytes when dwSize != 0, otherwise
    // read mode. Returns 0 and the handle, or a FileError code.
    public int OpenFile(out uint dwHandle, FileKind kind, string strPath, uint dwSize, uint dwContext,
                        uint dwOffset = 0)
    {
        lock (_sync)
        {
            TransferFile? file = FindOrCreateFileObject(out dwHandle, Ansi.ToLowerAscii(strPath), kind);
            if (file == null)
            {
                NetEngineLog.Write(0x2000000, $"CFileSystem::_CreateFile() failed [FileName: {strPath}]");
                return FileError.CreateObject;
            }
            if (file.Kind != kind)
            {
                NetEngineLog.Write(0x1000000,
                    $"CFileSystem::OpenFile() tried to open a cached file with a different file type" +
                    $"[FileType: {(int)file.Kind}, {(int)kind}][FileName: {file.Key}]");
                return FileError.TypeMismatch;
            }

            int nResult = file.Open(strPath, dwSize, dwContext, dwSize != 0 && kind == FileKind.Legacy ? dwOffset : 0);
            if (nResult == 0)
            {
                if (file.Mode == 0)
                    ++_readOpenCount;
                dwHandle = file.Handle;
                if (dwHandle != 0 || (dwHandle = RegisterOpenFile(file)) != 0)
                {
                    ++_openCount;
                    return 0;
                }
                nResult = FileError.NoHandle;
            }
            else
            {
                NetEngineLog.Write(0x2000000,
                    $"CFileSystem::OpenFile() - file open failed [FileName: {strPath}][ErrorCode: {nResult}]");
            }

            // A file object that was created for this call goes away again.
            if (file.Handle == 0)
                file.Close();
            return nResult;
        }
    }

    public void RetainCompletion(TransferFile file)
    {
        lock (_sync)
        {
            file.RetainCompletion();
            ++_openCount;
        }
    }

    // Drops the context's use of the file; the file is closed with its last user unless it is
    // a cached (mapped, read mode) file. Returns the remaining users.
    public int CloseFile(uint dwHandle, uint dwContext)
    {
        lock (_sync)
        {
            if (!_openFiles.TryGetValue(dwHandle, out TransferFile? file))
                return 0;
            int nUsers = file.ReleaseHandle(dwContext);
            --_openCount;
            if (nUsers == 0 && (_cacheLimit == 0 || file.Mode == 1 || file.Kind != FileKind.Mapped))
            {
                _openFiles.Remove(dwHandle);
                ReleaseFileEntry(file);
            }
            return nUsers;
        }
    }

    public TransferFile? GetFile(uint dwHandle)
    {
        lock (_sync)
        {
            if (_openFiles.TryGetValue(dwHandle, out TransferFile? file))
                return file;
            NetEngineLog.Write(0x1000000, $"CFileSystem::GetFile() - cannot get the given file [FileHandle: {dwHandle}]");
            return null;
        }
    }

    private uint RegisterOpenFile(TransferFile file)
    {
        uint dwHandle = _idPool.Alloc();
        if (dwHandle == 0)
            return 0;
        file.Handle = dwHandle;
        _openFiles.Add(dwHandle, file);

        if (file.Kind == FileKind.Mapped && file.Mode == 0 && _cacheLimit != 0)
        {
            ulong dwUsed = file.Size + _cacheUsed;
            while (dwUsed >= _cacheLimit)
            {
                ulong dwFreed = PurgeUnusedFileEntry();
                if (dwFreed == 0)
                    break;
                dwUsed -= Math.Min(dwFreed, dwUsed);
            }
            _cacheUsed = dwUsed;
            _cachedNames[file.Key] = dwHandle;
        }
        return dwHandle;
    }

    // Closes the first cached file nobody uses; returns its size, 0 when there is none.
    private ulong PurgeUnusedFileEntry()
    {
        foreach ((uint dwHandle, TransferFile file) in _openFiles)
        {
            if (file.UserCount == 0 && file.Kind == FileKind.Mapped && file.Mode == 0)
            {
                ulong dwSize = file.Size;
                _openFiles.Remove(dwHandle);
                ReleaseFileEntry(file);
                return dwSize;
            }
        }
        return 0;
    }

    private void ReleaseFileEntry(TransferFile file)
    {
        if (_cachedNames.TryGetValue(file.Key, out uint dwCached) && dwCached == file.Handle)
            _cachedNames.Remove(file.Key);
        if (file.Handle != 0)
            _idPool.Free(file.Handle);
        file.Close();
    }

    private TransferFile? FindOrCreateFileObject(out uint dwHandle, string strKey, FileKind kind)
    {
        dwHandle = 0;
        if (_cachedNames.TryGetValue(strKey, out uint dwCached) && _openFiles.TryGetValue(dwCached, out TransferFile? cached))
        {
            dwHandle = dwCached;
            return cached;
        }
        return kind switch
        {
            FileKind.Memory => new MemoryTransferFile(),
            FileKind.Legacy => new LegacyTransferFile(),
            FileKind.Mapped => new MappedTransferFile(),
            _ => null,
        };
    }
}
