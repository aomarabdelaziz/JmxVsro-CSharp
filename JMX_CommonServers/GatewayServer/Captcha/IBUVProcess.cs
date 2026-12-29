using System.Runtime.InteropServices;
using System.Text;
using JmxVsro.BSNet;
using JmxVsro.ServerFramework;

namespace JmxVsro.GatewayServer;

// IBUV ("image based user validation"): the captcha of the login. Accounts the GlobalManager
// marks for it (0xA200 result 1, or a wrong captcha) get an image from the IBUV process (task
// TaskIBUV): 0x6321 {context} to its queue, 0xA321 back to the main process, the image goes to
// the client (0x2322) and the code waits in IBUVTemporalCertParamMgr until the client answers
// (0x6323). The images are drawn by ImageTrans.dll, of the bitness of the process.
public static class IBUVMsg
{
    public const ushort ImageReq = 0x6321;      // {DWORD context}
    public const ushort ImageAck = 0xA321;      // {DWORD context, BYTE result, (1:) image}
    public const ushort ImageToUser = 0x2322;   // {BYTE, WORD size, image}

    public const int ImageSize = 0x800;
    public const int ImageWidth = 200;
    public const int ImageHeight = 64;

    // Internal wide strings: WORD length in characters, UTF-16 characters.
    public static void WriteWideString(Msg msg, string text)
    {
        msg.WriteUInt16((ushort)text.Length);
        if (text.Length != 0)
            msg.WriteBytes(MemoryMarshal.AsBytes(text.AsSpan()));
    }

    public static string ReadWideString(Msg msg)
    {
        int nLen = msg.ReadUInt16();
        if (nLen == 0)
            return string.Empty;
        nLen = Math.Min(nLen, msg.UnreadSize / 2);
        byte[] bytes = new byte[nLen * 2];
        msg.ReadBytes(bytes);
        return Encoding.Unicode.GetString(bytes);
    }
}

// One prepared image (IBUVData).
public sealed class IBUVData
{
    public byte B4;                             // always 0
    public string Code = string.Empty;          // text drawn into the image
    public string Answer = string.Empty;        // sent to the main process
    public ushort ImageSize;
    public readonly byte[] Image = new byte[IBUVMsg.ImageSize];

    // IBUVImage_ResetAndGenerateCode: clears the image and draws a new code of the process's
    // string size from its character set.
    public void ResetAndGenerateCode(string charSet, int nStringSize)
    {
        B4 = 0;
        ImageSize = 0;
        Array.Clear(Image);
        StringBuilder code = new(nStringSize);
        for (int i = 0; i < nStringSize && charSet.Length != 0; ++i)
            code.Append(charSet[Random.Shared.Next(charSet.Length)]);
        Code = code.ToString();
        Answer = Code;
    }

    // IBUVData_WriteToMsg: BYTE B4, the code, WORD size, the image.
    public void WriteToMsg(Msg msg)
    {
        msg.WriteByte(B4);
        IBUVMsg.WriteWideString(msg, Answer);
        msg.WriteUInt16(ImageSize);
        msg.WriteBytes(Image.AsSpan(0, ImageSize));
    }
}

// The image process (task TaskIBUV, one thread). Keeps QueueReserveCount images ready and
// answers 0x6321 from that queue.
public sealed unsafe class IBUVProcess : ServerProcessBase
{
    public const uint TaskIBUV = 0x01000009;
    public const int MaxStringSize = 6;

    public static IBUVProcess? Instance { get; private set; }

    private volatile bool _enabled;
    private long _lastTick;
    private nint _imageTrans;
    private delegate* unmanaged[Cdecl]<byte*, int, int, int, char*, int, int, int, int, int, int, int, int> _toMemW;
    private ProcessTask? _ownerTask;
    private readonly Queue<IBUVData> _images = new();
    public uint QueueReserveCount { get; private set; } = 20000;
    public float QueuePrepareRatio { get; private set; } = 0.05f;
    public int CodePage { get; private set; } = 949;
    public int StringSize { get; private set; } = 6;
    public string CharSet { get; private set; } = string.Empty;

    protected override string RuntimeClassName => "CIBUVProcess";

    public IBUVProcess()
    {
        Instance = this;
    }

    public int QueuedImages
    {
        get { lock (_images) return _images.Count; }
    }

    // The code page of the character set and of the client's answers (1258).
    public Encoding CodePageEncoding
    {
        get
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            return Encoding.GetEncoding(CodePage);
        }
    }

    protected override void InitMsgHandlers()
    {
        base.InitMsgHandlers();
        RegisterHandler(IBUVMsg.ImageReq, OnMsg_6321);
    }

    protected override void OnUnhandledMsg(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        ushort wOpcode = msg?.Opcode ?? massive?.Opcode ?? 0;
        msg?.SkipRemaining();
        Log.Printf(0x1000000, $"CIBUVProcess::Unhandled Msg: 0x{wOpcode:x}");
    }

    // fnImageTransToMemW(unsigned char*, long, long, long, wchar_t*, long x 7): the decorated name
    // marks the pointers of a 64-bit DLL with an E.
    private static string ToMemWName => Environment.Is64BitProcess
        ? "?fnImageTransToMemW@@YAHPEAEJJJPEA_WJJJJJJJ@Z"
        : "?fnImageTransToMemW@@YAHPAEJJJPA_WJJJJJJJ@Z";

    // ImageTrans.dll from the module's directory, the working directory or the search path.
    private static nint LoadImageTrans()
    {
        foreach (string path in new[] { Path.Combine(ServerGlobals.ModuleDir, "ImageTrans.dll"), "ImageTrans.dll" })
        {
            if (NativeLibrary.TryLoad(path, out nint handle))
                return handle;
        }
        return 0;
    }

    // Initialize: loads ImageTrans.dll, takes the character set (converted with the code page)
    // and prepares the reserve of images. False (logged) on errors.
    public bool Initialize(string? charSet, ProcessTask? ownerTask, uint dwQueueReserveCount,
                           float fQueuePrepareRatio, int nStringSize)
    {
        if ((uint)nStringSize > MaxStringSize || (int)dwQueueReserveCount < 0)
        {
            Log.Printf(0x2000001, $"IBUV: Invalid image string size or reserve : {nStringSize}, {dwQueueReserveCount}");
            return false;
        }
        StringSize = nStringSize;
        CodePage = 1258;
        _imageTrans = LoadImageTrans();
        if (_imageTrans == 0)
            return Fail($"IBUV: Failed To Load ImageTrans.dll (put the {(Environment.Is64BitProcess ? "64" : "32")}-bit one in {ServerGlobals.ModuleDir} or the working directory; IBUVEnabled \"0\" in Server.cfg: no image code)");
        if (!NativeLibrary.TryGetExport(_imageTrans, "?fnImageTransSetCodePage@@YAHK@Z", out nint pfnSetCodePage))
            return Fail("IBUV: Failed To Get ImageTransSetCodePage() Pointer from ImageTrans.dll");
        ((delegate* unmanaged[Cdecl]<uint, int>)pfnSetCodePage)((uint)CodePage);
        if (!NativeLibrary.TryGetExport(_imageTrans, ToMemWName, out nint pfnToMemW))
            return Fail("IBUV: Failed To Get ImageTransToMemW() Pointer from ImageTrans.dll");
        _toMemW = (delegate* unmanaged[Cdecl]<byte*, int, int, int, char*, int, int, int, int, int, int, int, int>)pfnToMemW;
        QueuePrepareRatio = fQueuePrepareRatio;
        QueueReserveCount = dwQueueReserveCount;
        _ownerTask = ownerTask;
        if (ownerTask == null)
            return Fail("IBUV: MainProcTask Pointer is null");
        if (string.IsNullOrEmpty(charSet))
            return Fail("IBUV: Invalid IBUV CharSet!!!");
        string converted = ConvertCharSet(charSet, CodePageEncoding);
        if (converted.Length <= 0 || converted.Length >= 0xFF)
            return Fail("IBUV: Invalid IBUV CharSet Size, TOO LONG!!!");
        Log.Printf(0x2000001, $"IBUV: CharSet({charSet})");
        CharSet = converted;
        // Background refill stays off until the initial batch is complete.
        while (QueuedImages < QueueReserveCount && QueueImage())
        {
        }
        Log.Printf(0x2000001, $"IBUV: Preserved image created : {QueuedImages}");
        _enabled = true;
        return true;
    }

    private static bool Fail(string text)
    {
        Log.Printf(0x2000001, text);
        return false;
    }

    // The Server.cfg value (text of the system code page) as the original read it: its bytes
    // converted with the IBUV code page.
    public static string ConvertCharSet(string charSet, Encoding codePage) =>
        codePage.GetString(Ansi.Encoding.GetBytes(charSet));

    public override void SignalStop()
    {
        _enabled = false;
        base.SignalStop();
    }

    // MessageLoop: the messages of the queue, otherwise new images every 100 ms.
    public override void Run(ProcessTask task, int nIndex)
    {
        if (task.IsStopping)
            return;
        _lastTick = Environment.TickCount64;
        while (!task.IsStopping)
        {
            int nCount = task.Queue.Count;
            if (nCount > 0)
            {
                for (int i = 0; i < nCount; ++i)
                {
                    if (!task.Queue.Pop(out Msg? msg, 0))
                        goto closed;
                    if (msg == null)
                        continue;
                    try
                    {
                        Dispatch(msg, 0, 0, null);
                        CheckMsgFullyConsumed(msg);
                    }
                    catch (Exception e)
                    {
                        Log.Printf(0x1000000, $"msg handler failed {RuntimeClassName} : {msg.FormatDebugString()} : {e.Message}");
                    }
                }
            }
            else
            {
                TickCreateImages();
                Thread.Sleep(1);
            }
        }
    closed:
        Log.Printf(0x2000000, "CIBUVProcess Thread Closed!");
    }

    // IBUV_GenerateAndQueueImage: one new image at the end of the queue (only while enabled).
    private bool GenerateAndQueueImage() => _enabled && QueueImage();

    private bool QueueImage()
    {
        IBUVData data = new();
        data.ResetAndGenerateCode(CharSet, StringSize);
        if (!CreateImage(data))
            return false;
        lock (_images)
            _images.Enqueue(data);
        return true;
    }

    // IBUV_CreateImage: draws the code with random distortion.
    private bool CreateImage(IBUVData data)
    {
        if (_toMemW == null)
            return false;
        int n7 = Random.Shared.Next(21) - 10;
        int n8 = Random.Shared.Next(21) + 100;
        int n9 = Random.Shared.Next(41) + 20;
        int n10 = Random.Shared.Next(601) - 300;
        int n11 = Random.Shared.Next(2) + 2;
        int nSize;
        fixed (byte* pImage = data.Image)
        fixed (char* pCode = data.Code + "\0")
        {
            nSize = _toMemW(pImage, IBUVMsg.ImageSize, IBUVMsg.ImageWidth, IBUVMsg.ImageHeight, pCode,
                            0, 0, n7, n8, n9, 100 * n10, n11);
        }
        if (nSize != 0 && (uint)nSize <= IBUVMsg.ImageSize)
        {
            data.ImageSize = (ushort)nSize;
            return true;
        }
        Log.Printf(0x2000001, "IBUV: Failed To Create Image!!!");
        return false;
    }

    // CIBUVProcess_TickCreateImages: every 100 ms, ratio * (reserve - queued) images (at least
    // one) while fewer than the reserve are queued.
    private void TickCreateImages()
    {
        if (!_enabled)
            return;
        long qwNow = Environment.TickCount64;
        if (qwNow - _lastTick < 100)
            return;
        uint dwQueued = (uint)QueuedImages;
        _lastTick = qwNow;
        if (QueueReserveCount <= dwQueued)
            return;
        uint dwCount = PrepareCount(QueuePrepareRatio, QueueReserveCount, dwQueued);
        do
        {
            GenerateAndQueueImage();
        } while (--dwCount != 0);
    }

    public static uint PrepareCount(float fRatio, uint dwReserve, uint dwQueued)
    {
        uint dwCount = (uint)(long)(fRatio * (double)(dwReserve - dwQueued));
        return dwCount < 1 ? 1 : dwCount;
    }

    // 0x6321 {DWORD context}: 0xA321 {context, 1, image} to the main process from the queue
    // (a new image when it is empty), {context, 2} when none can be made.
    private void OnMsg_6321(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        uint dwParam = msg!.ReadUInt32();
        IBUVData? data = null;
        lock (_images)
            _images.TryDequeue(out data);
        if (data == null)
        {
            if (!GenerateAndQueueImage())
            {
                Log.Printf(0x2000001, "IBUV: Failed to get Image!!!!");
                Msg fail = new(IBUVMsg.ImageAck);
                fail.WriteUInt32(dwParam);
                fail.WriteByte(2);
                _ownerTask?.Queue.Push(fail);
                return;
            }
            Log.Printf(0x2000001, "IBUV: Not enough preserved images. generated..");
            lock (_images)
                _images.TryDequeue(out data);
        }
        Msg ack = new(IBUVMsg.ImageAck);
        ack.WriteUInt32(dwParam);
        ack.WriteByte(1);
        data!.WriteToMsg(ack);
        _ownerTask?.Queue.Push(ack);
    }

    // Unloads ImageTrans.dll and drops the prepared images (the destructor of the original).
    public void Close()
    {
        _enabled = false;
        lock (_images)
            _images.Clear();
        _toMemW = null;
        if (_imageTrans != 0)
        {
            NativeLibrary.Free(_imageTrans);
            _imageTrans = 0;
        }
    }
}

// Failed captchas per client address. Without a tolerance nothing is counted. Used by the main
// process only.
public sealed class IBUVIPBlockMgr
{
    public static readonly IBUVIPBlockMgr Instance = new();

    private sealed class Failure
    {
        public uint Count;
        public long Last;
    }

    private readonly Dictionary<uint, Failure> _failures = [];

    public uint FailureIPTolerance { get; set; }
    // IBUVFailureIPExpirySeconds: a count older than this starts again. Zero keeps the
    // original lifetime (until the address passes a captcha).
    public uint FailureExpirySeconds { get; set; }
    public Func<long> Clock { get; set; } = () => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    private bool Expired(Failure failure, long qwNow) =>
        FailureExpirySeconds != 0 && failure.Last > 0 && qwNow - failure.Last >= FailureExpirySeconds;

    // CaptchaMap_IncrementOrInsert
    public void AddFailure(uint dwIP)
    {
        if (FailureIPTolerance == 0)
            return;
        long qwNow = Clock();
        if (!_failures.TryGetValue(dwIP, out Failure? failure))
            _failures.Add(dwIP, failure = new Failure());
        if (Expired(failure, qwNow))
            failure.Count = 0;
        if (failure.Count != uint.MaxValue)
            ++failure.Count;
        if (qwNow > 0)
            failure.Last = qwNow;
    }

    // Addresses with failures (for the window).
    public int FailureCount => _failures.Count;

    public void ClearFailures(uint dwIP) => _failures.Remove(dwIP);

    // More failures than tolerated.
    public bool IsBlocked(uint dwIP)
    {
        if (FailureIPTolerance == 0)
            return false;
        if (!_failures.TryGetValue(dwIP, out Failure? failure))
            return false;
        if (Expired(failure, Clock()))
        {
            _failures.Remove(dwIP);
            return false;
        }
        return FailureIPTolerance < failure.Count;
    }

    public void Clear() => _failures.Clear();
}

// The logins waiting for their captcha answer, by session. Used by the main process only.
public sealed class IBUVTemporalCertParamMgr
{
    public static readonly IBUVTemporalCertParamMgr Instance = new();

    private readonly Dictionary<uint, CertifyParam> _params = [];

    public int Count => _params.Count;

    // False (logged) when the session has one.
    public bool Register(uint dwSessionId, CertifyParam param)
    {
        if (_params.TryAdd(dwSessionId, param))
            return true;
        CertifyParam old = _params[dwSessionId];
        Log.Printf(0x2000001, $"Duplicated IBUV CertParam Registration Request!, User Info (Session: {old.SessionId}, Account: {old.Id})");
        return false;
    }

    public CertifyParam? FindBySession(uint dwSessionId) => _params.GetValueOrDefault(dwSessionId);

    public void Remove(uint dwSessionId) => _params.Remove(dwSessionId);

    public void Clear() => _params.Clear();
}
