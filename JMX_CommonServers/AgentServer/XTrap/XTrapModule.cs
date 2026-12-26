using System.Runtime.InteropServices;
using JmxVsro.AgentServer.Users;
using JmxVsro.ServerFramework;

namespace JmxVsro.AgentServer.XTrap;

/// <summary>
/// The XTrap anti-cheat server module (XTrap4Server.dll, 32-bit), loaded at run time. The
/// AgentServer is 64-bit, so the DLL is never loaded and XTrap stays off; the code is kept for a
/// 32-bit build.
/// </summary>
/// <remarks>
/// The map files map1.cs3 and map2.cs3 go to XTrap_S_Start and to every user's session
/// (XTrap_S_SessionInit). Every logged-in user gets a challenge (XTrap_CS_Step1, packet 0x2113)
/// every three minutes; the client's answer goes to XTrap_CS_Step3.
/// <para>
/// Not in the original: without the DLL (XTrap deactivated) sessions, challenges and answers are
/// skipped. The original called the missing procedures and crashed on the first login.
/// </para>
/// </remarks>
public sealed unsafe class XTrapModule
{
    public const int SessionSize = 320;         // session buffer of a user
    public const int PacketSize = 1024;         // challenge / answer data
    public const long StepIntervalMs = 180000;  // between two challenges of a user
    public const long PassIntervalMs = 1000;    // between two passes over the users

    private const uint Timeout = 600;           // first argument of XTrap_S_Start / SessionInit
    private const uint MapCount = 2;
    private const int MapSize = 0x32C8;         // bytes read from each map file
    private const uint ActiveCode = 0x0FFFFFC3; // XTrap_S_SetActiveCode after the start

    private static readonly string[] RequiredProcedures =
    [
        "XTrap_S_Start", "XTrap_S_SessionInit", "XTrap_CS_Step1", "XTrap_CS_Step3", "XTrap_S_SessionReset",
        "XTrap_S_SetModuleOn", "XTrap_S_SetModuleOff", "XTrap_S_SetOption", "XTrap_CS_Loading",
        "XTrap_S_SendGamePacket", "XTrap_S_RecvGamePacket", "XTrap_S_SetActiveCode",
    ];

    private delegate* unmanaged[Cdecl]<uint, uint, void*, void*, uint> _start;
    private delegate* unmanaged[Cdecl]<uint, uint, void*, void*, uint> _sessionInit;
    private delegate* unmanaged[Cdecl]<uint, uint> _setActiveCode;
    private delegate* unmanaged[Cdecl]<void*, void*, uint> _step1;
    private delegate* unmanaged[Cdecl]<void*, void*, uint> _step3;
    private byte* _maps;            // map1 and map2, one unmanaged block (XTrap keeps its address)
    private long _lastPass;

    /// <summary>The session procedures can be called.</summary>
    public bool IsLoaded => _sessionInit != null && _step1 != null && _step3 != null;

    /// <summary>
    /// Reads the maps, loads the DLL, starts XTrap and sets the active code. True when XTrap
    /// runs; false (logged) when a step failed: the server runs on without it.
    /// </summary>
    public bool Start()
    {
        if (Environment.Is64BitProcess)
        {
            Log.Fatal("[For Xtrap] XTrap is not used: XTrap4Server.dll is a 32-bit DLL and the AgentServer is 64-bit");
            return false;
        }
        if (_maps == null)
            _maps = (byte*)NativeMemory.AllocZeroed((nuint)(MapCount * MapSize));
        for (int i = 0; i < MapCount; i++)
        {
            try
            {
                byte[] data = File.ReadAllBytes(FindFile($"map{i + 1}.cs3"));
                data.AsSpan(0, Math.Min(data.Length, MapSize)).CopyTo(new Span<byte>(_maps + i * MapSize, MapSize));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Log.Fatal($"[For Xtrap] Failed to open XTrap map{i + 1} file!!");
                return false;
            }
        }
        if (!LoadDll())
        {
            Log.Fatal("[For Xtrap] Failed to XTrap Load DLL!!");
            return false;
        }
        return _start(Timeout, MapCount, _maps, null) == 0 && _setActiveCode(ActiveCode) == 0;
    }

    // The procedures are kept only when every one the server needs is there.
    private bool LoadDll()
    {
        nint module = 0;
        foreach (string path in new[] { "XTrap4Server.Dll", Path.Combine(ServerGlobals.ModuleDir, "XTrap4Server.Dll") })
        {
            if (NativeLibrary.TryLoad(path, out module))
                break;
        }
        if (module == 0)
            return false;
        Dictionary<string, nint> procedures = [];
        foreach (string name in RequiredProcedures)
        {
            if (!NativeLibrary.TryGetExport(module, name, out nint procedure))
                return false;
            procedures[name] = procedure;
        }
        _start = (delegate* unmanaged[Cdecl]<uint, uint, void*, void*, uint>)procedures["XTrap_S_Start"];
        _sessionInit = (delegate* unmanaged[Cdecl]<uint, uint, void*, void*, uint>)procedures["XTrap_S_SessionInit"];
        _setActiveCode = (delegate* unmanaged[Cdecl]<uint, uint>)procedures["XTrap_S_SetActiveCode"];
        _step1 = (delegate* unmanaged[Cdecl]<void*, void*, uint>)procedures["XTrap_CS_Step1"];
        _step3 = (delegate* unmanaged[Cdecl]<void*, void*, uint>)procedures["XTrap_CS_Step3"];
        return true;
    }

    // A file of the working directory, else of the exe's directory.
    private static string FindFile(string name)
    {
        if (File.Exists(name))
            return name;
        string path = Path.Combine(ServerGlobals.ModuleDir, name);
        return File.Exists(path) ? path : name;
    }

    /// <summary>XTrap_S_SessionInit on the user's session buffer; false on failure or without XTrap.</summary>
    public bool StartSession(AgentUser user) => IsLoaded && _sessionInit(Timeout, MapCount, _maps, user.XTrapSession) == 0;

    /// <summary>XTrap_CS_Step3 with the client's answer.</summary>
    public void CheckAnswer(AgentUser user, ReadOnlySpan<byte> answer)
    {
        if (!IsLoaded)
            return;
        Span<byte> data = stackalloc byte[PacketSize];
        data.Clear();
        answer[..Math.Min(answer.Length, PacketSize)].CopyTo(data);
        fixed (byte* p = data)
            _step3(user.XTrapSession, p);
    }

    /// <summary>True once per <see cref="PassIntervalMs"/>: time for a pass over the users.</summary>
    public bool IsPassDue(long now)
    {
        if (now - _lastPass <= PassIntervalMs)
            return false;
        _lastPass = now;
        return IsLoaded;
    }

    /// <summary>
    /// The challenge of the user when its step is due: true with the challenge data (XTrap_CS_Step1)
    /// and its result (non-zero: a detection).
    /// </summary>
    public bool TryChallenge(AgentUser user, long now, Span<byte> challenge, out uint result)
    {
        result = 0;
        if (now - user.XTrapChallengedAt <= StepIntervalMs)
            return false;
        user.XTrapChallengedAt = now;
        fixed (byte* p = challenge)
            result = _step1(user.XTrapSession, p);
        return true;
    }
}
