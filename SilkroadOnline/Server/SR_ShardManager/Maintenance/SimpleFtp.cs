using System.Runtime.InteropServices;

namespace OpenVSRO.ShardManager.Maintenance;

/// <summary>
/// The FTP client of the crest uploader (CSimpleFTP, ServerFramework\SimpleFTP.cpp; SR_ShardManager
/// 0x6be610..0x6be8e0) over WinInet, as the original. Server, user and password come from the
/// ftp:// URL given to <see cref="Connect"/>; the remote folder ("./SRO_CREST") and the upload size
/// (a 256-byte crest) are fixed. Failures are logged through NetEngineLog with 0x2000000.
/// </summary>
internal sealed unsafe partial class SimpleFtp : IDisposable
{
    /// <summary>UPLOAD_SIZE.</summary>
    public const int UploadSize = 0x100;
    /// <summary>The remote folder of the crests.</summary>
    public const string CrestDir = "./SRO_CREST";

    private const uint InternetOpenTypePreconfig = 0;
    private const int InternetSchemeFtp = 1;
    private const uint InternetServiceFtp = 1;
    private const uint InternetFlagPassive = 0x08000000;
    private const uint GenericWrite = 0x40000000;
    private const uint InternetFlagReload = 0x80000000;
    private const uint InternetFlagNoCacheWrite = 0x04000000;
    private const uint FtpTransferTypeBinary = 0x2;
    private const uint ErrorInternetExtendedError = 12003;

    private nint _internet;
    private nint _connect;

    [StructLayout(LayoutKind.Sequential)]
    private struct UrlComponentsA
    {
        public uint StructSize;
        public byte* Scheme;
        public uint SchemeLength;
        public int SchemeType;
        public byte* HostName;
        public uint HostNameLength;
        public ushort Port;
        public byte* UserName;
        public uint UserNameLength;
        public byte* Password;
        public uint PasswordLength;
        public byte* UrlPath;
        public uint UrlPathLength;
        public byte* ExtraInfo;
        public uint ExtraInfoLength;
    }

    [LibraryImport("wininet.dll", SetLastError = true)]
    private static partial nint InternetOpenA(byte* agent, uint accessType, byte* proxy, byte* proxyBypass, uint flags);

    [LibraryImport("wininet.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool InternetCrackUrlA(byte* url, uint urlLength, uint flags, UrlComponentsA* components);

    [LibraryImport("wininet.dll", SetLastError = true)]
    private static partial nint InternetConnectA(nint internet, byte* serverName, ushort port, byte* userName, byte* password,
                                                 uint service, uint flags, nint context);

    [LibraryImport("wininet.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool InternetCloseHandle(nint handle);

    [LibraryImport("wininet.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool FtpSetCurrentDirectoryA(nint connect, byte* directory);

    [LibraryImport("wininet.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool FtpDeleteFileA(nint connect, byte* fileName);

    [LibraryImport("wininet.dll", SetLastError = true)]
    private static partial nint FtpOpenFileA(nint connect, byte* fileName, uint access, uint flags, nint context);

    [LibraryImport("wininet.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool InternetWriteFile(nint file, byte* buffer, uint bytesToWrite, uint* bytesWritten);

    [LibraryImport("wininet.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool InternetGetLastResponseInfoA(uint* error, byte* buffer, uint* bufferLength);

    private static byte[] Sz(string text) => Ansi.Encoding.GetBytes(text + "\0");

    private static string FromSz(byte* p, int nMax) => Ansi.GetFixedString(new ReadOnlySpan<byte>(p, nMax));

    private static uint LastError => (uint)Marshal.GetLastPInvokeError();

    /// <summary>
    /// CSimpleFTP::Connect (0x6be610): InternetOpen ("SimpleFTPUploader"), InternetCrackUrl and a
    /// passive FTP connection to the host of the URL with its user and password.
    /// </summary>
    public bool Connect(string url)
    {
        if (!OperatingSystem.IsWindows())
            return false;
        fixed (byte* agent = Sz("SimpleFTPUploader"))
            _internet = InternetOpenA(agent, InternetOpenTypePreconfig, null, null, 0);
        if (_internet == 0)
        {
            NetEngineLog.Write(0x2000000, $"InternetOpen Failed ({LastError})\n");
            return false;
        }
        byte* scheme = stackalloc byte[256];
        byte* host = stackalloc byte[256];
        byte* user = stackalloc byte[256];
        byte* password = stackalloc byte[256];
        byte* path = stackalloc byte[256];
        byte* extra = stackalloc byte[256];
        UrlComponentsA components = new()
        {
            StructSize = (uint)sizeof(UrlComponentsA),
            Scheme = scheme,
            SchemeLength = 256,
            SchemeType = InternetSchemeFtp,
            HostName = host,
            HostNameLength = 256,
            Port = 0,
            UserName = user,
            UserNameLength = 256,
            Password = password,
            PasswordLength = 256,
            UrlPath = path,
            UrlPathLength = 256,
            ExtraInfo = extra,
            ExtraInfoLength = 256,
        };
        byte[] urlBytes = Sz(url);
        bool bCracked;
        fixed (byte* pUrl = urlBytes)
            bCracked = InternetCrackUrlA(pUrl, (uint)(urlBytes.Length - 1), 0, &components);
        if (!bCracked)
        {
            NetEngineLog.Write(0x2000000, $"InternetCrackUrl Failed ({LastError})\n");
            return false;
        }
        _connect = InternetConnectA(_internet, components.HostName, components.Port, components.UserName, components.Password,
                                    InternetServiceFtp, InternetFlagPassive, 0);
        if (_connect == 0)
        {
            // The host only: the URL holds the password.
            NetEngineLog.Write(0x2000000, $"InternetConnect[{FromSz(host, 256)}] Failed ({LastError})\n");
            return false;
        }
        return true;
    }

    /// <summary>CSimpleFTP::Close (0x6be7c0): both handles closed.</summary>
    public void Close()
    {
        if (_connect != 0)
        {
            InternetCloseHandle(_connect);
            _connect = 0;
        }
        if (_internet != 0)
        {
            InternetCloseHandle(_internet);
            _internet = 0;
        }
    }

    /// <summary>The destructor of CSimpleFTP (0x40aaa0): <see cref="Close"/>.</summary>
    public void Dispose() => Close();

    /// <summary>CSimpleFTP::ChangeToCrestDir (0x6be7f0): FtpSetCurrentDirectory "./SRO_CREST"; a failure is logged with the server's response.</summary>
    public bool ChangeToCrestDir()
    {
        if (_connect == 0)
            return false;
        bool bOk;
        fixed (byte* dir = Sz(CrestDir))
            bOk = FtpSetCurrentDirectoryA(_connect, dir);
        if (!bOk)
        {
            uint dwError = LastError;
            byte* response = stackalloc byte[256];
            new Span<byte>(response, 256).Clear();
            uint dwLength = 256;
            InternetGetLastResponseInfoA(&dwError, response, &dwLength);
            NetEngineLog.Write(0x2000000, $"FtpSetCurrentDirectory[Dir: {CrestDir}] Failed ({dwError}, {FromSz(response, 256)})\n");
            return false;
        }
        return true;
    }

    /// <summary>CSimpleFTP::DeleteRemoteFile (0x6be8a0): FtpDeleteFile; a failure is logged.</summary>
    public bool DeleteRemoteFile(string fileName)
    {
        if (_connect == 0)
            return false;
        bool bOk;
        fixed (byte* file = Sz(fileName))
            bOk = FtpDeleteFileA(_connect, file);
        if (!bOk)
        {
            NetEngineLog.Write(0x2000000, $"FtpDeleteFile[File: {fileName}] Failed ({LastError})\n");
            return false;
        }
        return true;
    }

    /// <summary>CSimpleFTP::UploadBuffer (0x6be8e0): writes the 256 bytes to the file (binary, no cache); failures are logged.</summary>
    public bool UploadBuffer(string fileName, byte[] data)
    {
        if (_connect == 0)
            return false;
        nint hFile;
        fixed (byte* file = Sz(fileName))
            hFile = FtpOpenFileA(_connect, file, GenericWrite, InternetFlagReload | InternetFlagNoCacheWrite | FtpTransferTypeBinary, 0);
        if (hFile == 0)
        {
            NetEngineLog.Write(0x2000000, $"FtpOpenFile[file: {fileName}] Failed ({LastError})\n");
            return false;
        }
        try
        {
            uint dwLeft = UploadSize;
            int nOffset = 0;
            byte* response = stackalloc byte[256];
            new Span<byte>(response, 256).Clear();
            uint dwLength = 256;
            fixed (byte* p = data)
            {
                for (;;)
                {
                    uint dwWritten = 0;
                    if (!InternetWriteFile(hFile, p + nOffset, dwLeft, &dwWritten))
                    {
                        uint dwError = LastError;
                        if (dwError == ErrorInternetExtendedError)
                            InternetGetLastResponseInfoA(&dwError, response, &dwLength);
                        NetEngineLog.Write(0x2000000, $"InternetWriteFile[file: {fileName}] Failed ({dwError}, {FromSz(response, 256)})\n");
                        return false;
                    }
                    nOffset += (int)dwWritten;
                    dwLeft -= dwWritten;
                    if (dwLeft == 0)
                        break;
                }
            }
            return true;
        }
        finally
        {
            InternetCloseHandle(hFile);
        }
    }
}
