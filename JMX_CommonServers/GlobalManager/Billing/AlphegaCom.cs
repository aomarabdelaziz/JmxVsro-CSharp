using System.Runtime.InteropServices;

namespace OpenVSRO.GlobalManager.Billing;

// The billing manager talks to the billing server through two COM-style libraries loaded at
// run time: AlphegaNet.dll (TCP sessions, framing) and AlphegaTimer.dll (timers). Both are
// initialised with the manager's completion port and post their events to it; the key of a
// completion says what happened (see BaseBillingMgr.DoWork). Only the calls the manager makes
// are known.
//
// The libraries are 32-bit Windows DLLs: they load only into an x86 process (build with
// -r win-x86 / PlatformTarget x86) that finds them next to the executable.
internal static unsafe partial class AlphegaCom
{
    public static readonly Guid CLSID_AlphegaNet = new("A3C74A37-5825-433C-BBCB-C0E6F4BDF71A");
    public static readonly Guid IID_IAlphegaNet = new("972C1115-C82F-4D52-A6A2-61E6C63192E0");
    public static readonly Guid CLSID_AlphegaTimer = new("3740C883-79EE-4F51-92AD-A3E8E8830409");
    public static readonly Guid IID_IAlphegaTimer = new("FB50AC1D-B245-48B7-9BA9-390182290E61");
    private static readonly Guid s_IID_IClassFactory = new("00000001-0000-0000-C000-000000000046");

    // BillingMgr_LoadComDll: loads the library (never freed) and creates the object through
    // DllGetClassObject and the class factory (which is not released).
    public static bool LoadComDll(string dll, Guid clsid, Guid iid, out nint obj)
    {
        obj = 0;
        if (!NativeLibrary.TryLoad(dll, typeof(AlphegaCom).Assembly, null, out nint module))
            return false;
        if (!NativeLibrary.TryGetExport(module, "DllGetClassObject", out nint pfn))
            return false;
        nint factory = 0;
        Guid factoryIid = s_IID_IClassFactory;
        int hr = ((delegate* unmanaged[Stdcall]<Guid*, Guid*, nint*, int>)pfn)(&clsid, &factoryIid, &factory);
        if (hr < 0 || factory == 0)
            return false;
        // IClassFactory::CreateInstance (slot 3)
        nint created = 0;
        hr = ((delegate* unmanaged[Stdcall]<nint, nint, Guid*, nint*, int>)Slot(factory, 3))(factory, 0, &iid, &created);
        obj = created;
        return hr >= 0 && created != 0;
    }

    // The function of a vtable slot.
    public static nint Slot(nint obj, int nSlot) => (*(nint**)obj)[nSlot];

    public static uint Release(nint obj) =>
        ((delegate* unmanaged[Stdcall]<nint, uint>)Slot(obj, 2))(obj);

    // ---------------------------------------------------------------------------------------
    // Completion port

    [LibraryImport("kernel32.dll", SetLastError = true)]
    public static partial nint CreateIoCompletionPort(nint fileHandle, nint existingPort, nuint key, uint nThreads);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool PostQueuedCompletionStatus(nint port, uint bytes, nuint key, nint overlapped);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetQueuedCompletionStatus(nint port, out uint bytes, out nuint key, out nint overlapped, uint timeout);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool CloseHandle(nint handle);
}

// IAlphegaNet (slots after IUnknown).
internal sealed unsafe class AlphegaNet(nint obj)
{
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct Init
    {
        public nint IOCP;
        public byte By4;        // 2
        public byte By5;        // 1
        public byte By6;        // 0
        public byte By7;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct Unit
    {
        public ushort W0;       // 50
        public ushort W2;       // 0x1000
        public ushort W4;       // 0x8000
        public ushort PoolSize;
        public ushort W8;       // 0x4000
        public ushort WA;       // 0x4000
        public ushort WC;       // pool size / 2
        public ushort WE;       // pool size / 2
        public byte By10;
        public byte By11;
        public ushort Pad12;
        public uint Dw14;
        public uint Dw18;
    }

    public nint Object => obj;

    public bool Initialize(Init* init) => ((delegate* unmanaged[Stdcall]<nint, Init*, int>)AlphegaCom.Slot(obj, 3))(obj, init) != 0;
    public uint CreateUnit(Unit* unit) => ((delegate* unmanaged[Stdcall]<nint, Unit*, uint>)AlphegaCom.Slot(obj, 4))(obj, unit);
    public void Shutdown(uint dwTimeout) => ((delegate* unmanaged[Stdcall]<nint, uint, void>)AlphegaCom.Slot(obj, 5))(obj, dwTimeout);
    public bool Start() => ((delegate* unmanaged[Stdcall]<nint, int>)AlphegaCom.Slot(obj, 6))(obj) != 0;
    public void Cleanup() => ((delegate* unmanaged[Stdcall]<nint, void>)AlphegaCom.Slot(obj, 7))(obj);

    public uint Connect(uint dwUnit, string address, uint dwPort)
    {
        byte[] text = OpenVSRO.BSNet.Ansi.Encoding.GetBytes(address + "\0");
        fixed (byte* p = text)
            return ((delegate* unmanaged[Stdcall]<nint, uint, byte*, uint, uint>)AlphegaCom.Slot(obj, 8))(obj, dwUnit, p, dwPort);
    }

    public bool Send(uint dwUnit, uint dwSession, byte* data, uint dwSize) =>
        ((delegate* unmanaged[Stdcall]<nint, uint, uint, byte*, uint, int>)AlphegaCom.Slot(obj, 11))(obj, dwUnit, dwSession, data, dwSize) != 0;

    public bool Receive(uint dwUnit, uint dwSession, byte* data, ushort* size) =>
        ((delegate* unmanaged[Stdcall]<nint, uint, uint, byte*, ushort*, int>)AlphegaCom.Slot(obj, 12))(obj, dwUnit, dwSession, data, size) != 0;

    public void Disconnect(uint dwUnit, uint dwSession) =>
        ((delegate* unmanaged[Stdcall]<nint, uint, uint, void>)AlphegaCom.Slot(obj, 13))(obj, dwUnit, dwSession);

    public void Release() => AlphegaCom.Release(obj);
}

// IAlphegaTimer (slots after IUnknown).
internal sealed unsafe class AlphegaTimer(nint obj)
{
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct Init
    {
        public nint IOCP;
        public byte By4;        // 1
        public byte By5;        // 3
        public ushort Pad6;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct Desc
    {
        public uint Dw0;
        public uint Dw4;
        public uint Interval;   // ms
    }

    public bool Initialize(Init* init) => ((delegate* unmanaged[Stdcall]<nint, Init*, int>)AlphegaCom.Slot(obj, 3))(obj, init) != 0;
    public uint CreateTimer(Desc* desc) => ((delegate* unmanaged[Stdcall]<nint, Desc*, uint>)AlphegaCom.Slot(obj, 4))(obj, desc);
    public void Shutdown(uint dwTimeout) => ((delegate* unmanaged[Stdcall]<nint, uint, void>)AlphegaCom.Slot(obj, 5))(obj, dwTimeout);
    public bool Start(uint dwParam) => ((delegate* unmanaged[Stdcall]<nint, uint, int>)AlphegaCom.Slot(obj, 6))(obj, dwParam) != 0;
    public bool ActivateTimer(uint dwIndex) => ((delegate* unmanaged[Stdcall]<nint, uint, int>)AlphegaCom.Slot(obj, 8))(obj, dwIndex) != 0;
    public bool DeactivateTimer(uint dwIndex) => ((delegate* unmanaged[Stdcall]<nint, uint, int>)AlphegaCom.Slot(obj, 9))(obj, dwIndex) != 0;
    public void Release() => AlphegaCom.Release(obj);
}
