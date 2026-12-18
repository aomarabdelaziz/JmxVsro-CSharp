using System.Runtime.InteropServices;
using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.AgentServer;

// The XTrap anti-cheat server module (XTrap4Server.dll, 32-bit). AgentServer loads it at run
// time; the two map files map1.cs3 and map2.cs3 are handed to XTrap_S_Start and to every
// session (XTrap_S_SessionInit). The main process sends each logged-in client a challenge
// (XTrap_CS_Step1, packet 0x2113) every three minutes and passes the client's answer to
// XTrap_CS_Step3.
//
// Not in the original: without the DLL (deactivated XTrap) the session start, the challenges and
// the answers are skipped. The original called the missing procedures and crashed on the first
// login.
public static unsafe class XTrap
{
    public const uint Timeout = 600;            // first argument of XTrap_S_Start / SessionInit
    public const uint MapCount = 2;
    public const int MapSize = 0x32C8;          // bytes read from each map file
    public const int SessionSize = 320;         // session buffer of a user
    public const int PacketSize = 1024;         // challenge / answer data
    public const uint ActiveCode = 0x0FFFFFC3;  // XTrap_S_SetActiveCode after the start
    public const long StepInterval = 180000;    // ms between two challenges of a user
    public const long BroadcastPeriod = 1000;   // ms between two passes over the users
    public const ushort MsgXTrap = 0x2113;

    public const uint LoadFailed = 0x10000000;      // | GetLastError() of LoadLibraryA
    public const uint LoadMissingProc = 0x20000000;

    private static nint s_module;
    private static delegate* unmanaged[Cdecl]<uint, uint, void*, void*, uint> s_start;
    private static delegate* unmanaged[Cdecl]<uint, uint, void*, void*, uint> s_sessionInit;
    private static delegate* unmanaged[Cdecl]<uint, uint> s_setActiveCode;
    private static delegate* unmanaged[Cdecl]<void*, void*, uint> s_step1;
    private static delegate* unmanaged[Cdecl]<void*, void*, uint> s_step3;

    // The contents of map1.cs3 and map2.cs3, one unmanaged block (XTrap keeps its address).
    private static byte* s_maps;

    public static long LastBroadcastTick;

    // The session procedures can be called.
    public static bool IsLoaded => s_sessionInit != null && s_step1 != null && s_step3 != null;

    private static readonly string[] s_procs =
    [
        "XTrap_S_Start", "XTrap_S_SessionInit", "XTrap_CS_Step1", "XTrap_CS_Step3", "XTrap_S_SessionReset",
        "XTrap_S_SetModuleOn", "XTrap_S_SetModuleOff", "XTrap_S_SetOption", "XTrap_CS_Loading",
        "XTrap_S_SendGamePacket", "XTrap_S_RecvGamePacket", "XTrap_S_SetActiveCode",
    ];

    // A file of the working directory, else of the module's directory.
    private static string FindFile(string name)
    {
        if (File.Exists(name))
            return name;
        string path = Path.Combine(ServerGlobals.ModuleDir, name);
        return File.Exists(path) ? path : name;
    }

    // XTrap_LoadDll: 0 when every procedure the server needs was found, LoadFailed | error when
    // the DLL cannot be loaded, LoadMissingProc otherwise. The procedure pointers are only kept
    // when all are there.
    public static uint LoadDll()
    {
        nint module = 0;
        foreach (string path in new[] { "XTrap4Server.Dll", Path.Combine(ServerGlobals.ModuleDir, "XTrap4Server.Dll") })
        {
            if (NativeLibrary.TryLoad(path, out module))
                break;
        }
        if (module == 0)
            return LoadFailed | (uint)Marshal.GetLastPInvokeError();
        s_module = module;
        Dictionary<string, nint> procs = [];
        foreach (string name in s_procs)
        {
            if (!NativeLibrary.TryGetExport(module, name, out nint proc))
                return LoadMissingProc;
            procs[name] = proc;
        }
        s_start = (delegate* unmanaged[Cdecl]<uint, uint, void*, void*, uint>)procs["XTrap_S_Start"];
        s_sessionInit = (delegate* unmanaged[Cdecl]<uint, uint, void*, void*, uint>)procs["XTrap_S_SessionInit"];
        s_setActiveCode = (delegate* unmanaged[Cdecl]<uint, uint>)procs["XTrap_S_SetActiveCode"];
        s_step1 = (delegate* unmanaged[Cdecl]<void*, void*, uint>)procs["XTrap_CS_Step1"];
        s_step3 = (delegate* unmanaged[Cdecl]<void*, void*, uint>)procs["XTrap_CS_Step3"];
        return 0;
    }

    // Reads the map files, loads the DLL, starts XTrap and sets the active code. 1 when a step
    // before XTrap_S_SetActiveCode failed, otherwise its result (0: XTrap runs).
    public static uint Initialize()
    {
        if (Environment.Is64BitProcess)
        {
            Log.Printf(0x2000000, "[For Xtrap] XTrap4Server.dll is a 32-bit DLL: run the x86 AgentServer.exe");
            return 1;
        }
        if (s_maps == null)
            s_maps = (byte*)NativeMemory.AllocZeroed((nuint)(MapCount * MapSize));
        for (int i = 0; i < MapCount; ++i)
        {
            string path = FindFile($"map{i + 1}.cs3");
            byte[] data;
            try
            {
                data = File.ReadAllBytes(path);
            }
            catch (IOException)
            {
                Log.Printf(0x2000000, $"[For Xtrap] Failed to open XTrap map{i + 1} file!!");
                return 1;
            }
            catch (UnauthorizedAccessException)
            {
                Log.Printf(0x2000000, $"[For Xtrap] Failed to open XTrap map{i + 1} file!!");
                return 1;
            }
            data.AsSpan(0, Math.Min(data.Length, MapSize)).CopyTo(new Span<byte>(s_maps + i * MapSize, MapSize));
        }
        if (LoadDll() != 0)
        {
            Log.Printf(0x2000000, "[For Xtrap] Failed to XTrap Load DLL!!");
            return 1;
        }
        if (s_start(Timeout, MapCount, s_maps, null) != 0)
            return 1;
        return s_setActiveCode(ActiveCode);
    }

    // XTrap_S_SessionInit on the user's session buffer; 0 on success (1 without XTrap).
    public static uint SessionInit(User user) =>
        IsLoaded ? s_sessionInit(Timeout, MapCount, s_maps, user.XTrapSession) : 1;

    // XTrap_CS_Step3 with the client's answer data.
    public static void Step3(User user, ReadOnlySpan<byte> answer)
    {
        if (!IsLoaded)
            return;
        byte[] data = new byte[PacketSize];
        answer[..Math.Min(answer.Length, PacketSize)].CopyTo(data);
        fixed (byte* p = data)
            s_step3(user.XTrapSession, p);
    }

    // Once per BroadcastPeriod (the main process calls this before each message).
    public static void TickBroadcast(long qwNow)
    {
        if (qwNow - LastBroadcastTick <= BroadcastPeriod)
            return;
        LastBroadcastTick = qwNow;
        BroadcastStep1(qwNow);
    }

    // XTrap_BroadcastStep1: sends a challenge (0x2113 {1, 1, step 1 data}) to every user whose
    // step is due. A non-zero XTrap_CS_Step1 result (detection) is logged and the user's
    // session closed after the pass (RECONSTRUCTED in the C++ rewrite, see its README); the
    // patched AgentServer.exe ignores the result (AGENT_XTRAP_DETECTION_OFF).
    public static void BroadcastStep1(long qwNow)
    {
        if (!IsLoaded)
            return;
        byte[] challenge = new byte[1 + PacketSize];
        List<User> detected = [];
        foreach (User user in UserManager.Instance.Users)
        {
            if (!user.IsXTrapStepDue(qwNow))
                continue;
            challenge[0] = 1;
            uint dwResult;
            fixed (byte* p = challenge)
                dwResult = s_step1(user.XTrapSession, p + 1);
            Msg msg = new(MsgXTrap, true);
            msg.WriteByte(1);
            msg.WriteBytes(challenge);
            NetEngine.Current?.SendMsg(user.SessionId, msg);
#if AGENT_XTRAP_DETECTION_OFF
            _ = dwResult;
#else
            if (dwResult == 0)
                continue;
            Log.Printf(0x2000000, $"[For Xtrap] Hack Detect!! {user.Id}");
            Log.Printf(0x2000001, $"[For Xtrap] Hack Detect!! {user.Id}");
            detected.Add(user);
#endif
        }
        foreach (User user in detected)
            NetEngine.Current?.DisconnectSession(user.SessionId, CloseReason.IntentionalKill);
    }
}
