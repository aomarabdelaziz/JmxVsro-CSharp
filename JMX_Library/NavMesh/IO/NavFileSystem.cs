using System.Buffers;

namespace JmxVsro.NavMesh.IO;

/// <summary>
/// The files of the navigation data: the plain-folder file manager the C++ map loader creates from
/// GFXFileManager.dll with the root <c>&lt;path&gt;data\</c> (<c>CMapLoader::Initialize</c>). Names
/// are relative to that root, with back-slashes as in the tables.
/// </summary>
public sealed class NavFileSystem
{
    /// <summary>The root folder (ends with a separator).</summary>
    public string Root { get; }

    /// <param name="root">The <c>data</c> folder of the server.</param>
    public NavFileSystem(string root)
    {
        Root = Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar;
    }

    /// <summary>The full path of a table name.</summary>
    public string GetFullPath(string name) =>
        Path.Combine(Root, Path.DirectorySeparatorChar == '\\' ? name : name.Replace('\\', Path.DirectorySeparatorChar));

    public bool Exists(string name) => File.Exists(GetFullPath(name));

    /// <summary>
    /// Opens a file and reads it whole into a pooled buffer; null when it does not exist or cannot
    /// be read. Dispose the result to give the buffer back.
    /// </summary>
    public NavFile? Open(string name)
    {
        string path = GetFullPath(name);
        try
        {
            using var handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            long size = RandomAccess.GetLength(handle);
            if (size > int.MaxValue)
                return null;
            byte[] buffer = ArrayPool<byte>.Shared.Rent((int)size);
            int total = 0;
            while (total < size)
            {
                int read = RandomAccess.Read(handle, buffer.AsSpan(total, (int)size - total), total);
                if (read <= 0)
                {
                    ArrayPool<byte>.Shared.Return(buffer);
                    return null;
                }
                total += read;
            }
            return new NavFile(buffer, total);
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }
}

/// <summary>A file read whole into a pooled buffer (see <see cref="NavFileSystem.Open"/>).</summary>
public sealed class NavFile : IDisposable
{
    private byte[]? _buffer;

    internal NavFile(byte[] buffer, int length)
    {
        _buffer = buffer;
        Length = length;
    }

    public int Length { get; }

    public ReadOnlySpan<byte> Data => _buffer is null
        ? throw new ObjectDisposedException(nameof(NavFile))
        : _buffer.AsSpan(0, Length);

    internal NavReader CreateReader() => new(Data);

    public void Dispose()
    {
        byte[]? buffer = Interlocked.Exchange(ref _buffer, null);
        if (buffer is not null)
            ArrayPool<byte>.Shared.Return(buffer);
    }
}
