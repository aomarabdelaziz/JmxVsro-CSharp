using System.Diagnostics;
using System.Runtime.InteropServices;
using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.MachineManager;

// Main process of MachineManager (task TaskMain). The requests come relayed from the
// GlobalManager; the answers go back with SendRelayReply.
public sealed class MachineManagerMainProcess : ServerProcessMain
{
    public const ushort MsgStartProcessReq = 0x6301;    // BYTE module ID
    public const ushort MsgStartProcessAck = 0xA301;    // BYTE 1, or BYTE 2 + BYTE error
    public const ushort MsgStopProcessReq = 0x6302;     // BYTE module ID
    public const ushort MsgStopProcessAck = 0xA302;     // BYTE 1, or BYTE 2 + BYTE error
    public const ushort MsgPerfStatsReq = 0x6304;
    public const ushort MsgPerfStatsAck = 0xA304;       // BYTE 1, 2 * (value, min, max, mean)

    // The error byte after the result 2.
    public const byte ErrorUnknownModule = 1;
    public const byte ErrorProcess = 2;                 // start: the process failed; stop: not running
    public const byte ErrorNotCertified = 3;

    private const int MaxPath = 260;
    private const uint DefaultShutdownTimeout = 15000;

    protected override string RuntimeClassName => "CMachineManagerMainProcess";

    protected override void InitMsgHandlers()
    {
        base.InitMsgHandlers();
        RegisterHandler(MsgStartProcessReq, OnMsg_6301);
        RegisterHandler(MsgStopProcessReq, OnMsg_6302);
        RegisterHandler(MsgPerfStatsReq, OnMsg_6304);
    }

    // -----------------------------------------------------------------------------------------
    // Processes

    [DllImport("user32.dll", EntryPoint = "FindWindowA", CharSet = CharSet.Ansi)]
    private static extern nint FindWindow(string className, string windowName);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint hWnd, out uint processId);

    [DllImport("user32.dll", EntryPoint = "PostMessageA")]
    private static extern bool PostMessage(nint hWnd, uint msg, nint wParam, nint lParam);

    private const uint WmClose = 0x0010;

    // <module dir>\<name>.exe; null (the original asserted) when it does not fit MAX_PATH.
    public static string? BuildModuleExePath(string name)
    {
        string path = ServerGlobals.ModuleDir + "\\" + name + ".exe";
        return Ansi.Encoding.GetByteCount(path) < MaxPath ? path : null;
    }

    // SingleInstance_Exists: the module runs when its single-instance semaphore (named after the
    // module, without "Global\") exists.
    public static bool SingleInstanceExists(string name)
    {
        try
        {
            using Semaphore semaphore = new(0, 1, name, out bool bCreatedNew);
            return !bCreatedNew;
        }
        catch (Exception e) when (e is UnauthorizedAccessException or WaitHandleCannotBeOpenedException)
        {
            // It exists but belongs to another user.
            return true;
        }
        catch (Exception e) when (e is PlatformNotSupportedException or IOException or ArgumentException)
        {
            return false;
        }
    }

    // FindOtherProcessByExeName: another process whose exe name is "<name>.exe" (any case).
    private static Process? FindOtherProcessByExeName(string name)
    {
        int nSelf = Environment.ProcessId;
        foreach (Process process in Process.GetProcessesByName(name))
        {
            if (process.Id != nSelf && process.Id != 0)
                return process;
            process.Dispose();
        }
        return null;
    }

    // ServerProcess_CloseOrTerminate: stops the running module. Its window (class and title
    // name) gets WM_CLOSE; the process is terminated when it has not ended after
    // ShutdownProcessTimeout ms (15000 by default). Without a window the process is found by its
    // exe name and only the timeout applies (MM-003). True only after the process exits.
    public static bool CloseOrTerminateProcess(string name)
    {
        nint hWnd = FindWindow(name, name);
        Process? process;
        if (hWnd != 0)
        {
            if (GetWindowThreadProcessId(hWnd, out uint dwProcessId) == 0)
                return false;
            try
            {
                process = Process.GetProcessById((int)dwProcessId);
            }
            catch (ArgumentException)
            {
                return false;
            }
        }
        else
        {
            process = FindOtherProcessByExeName(name);
            if (process == null)
                return false;
        }

        using (process)
        {
            if (hWnd != 0)
                PostMessage(hWnd, WmClose, 0, 0);
            uint dwTimeout = DefaultShutdownTimeout;
            string? config = ServerGlobals.FindExtraValue("ShutdownProcessTimeout");
            if (config != null)
                dwTimeout = unchecked((uint)ServerConfig.Atol(config));
            int nTimeout = dwTimeout > int.MaxValue ? Timeout.Infinite : (int)dwTimeout;
            try
            {
                bool bExited = process.WaitForExit(nTimeout);
                if (!bExited)
                {
                    process.Kill();
                    Log.Printf(0x1000000, $"terminate server process abnormaly : {name}");
                    bExited = process.WaitForExit(nTimeout);
                }
                return bExited;
            }
            catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                // No access to the process, or it is gone without an exit we could see.
                return process.HasExitedSafe();
            }
        }
    }

    // Starts <module dir>\<name>.exe with the module directory as current directory.
    public static bool StartModuleProcess(string path)
    {
        try
        {
            ProcessStartInfo info = new(path)
            {
                UseShellExecute = false,
                WorkingDirectory = ServerGlobals.ModuleDir,
            };
            // The new process runs on its own: its handle is not needed.
            using Process? process = Process.Start(info);
            return process != null;
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return false;
        }
    }

    // -----------------------------------------------------------------------------------------
    // Handlers

    private static void WriteResult(Msg reply, byte byResult, byte byError)
    {
        reply.WriteByte(byResult);
        reply.WriteByte(byError);
    }

    // {BYTE module ID}: (re)starts the module; a running instance is stopped first.
    private void OnMsg_6301(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        byte byModuleId = msg!.ReadByte();
        Msg reply = new(MsgStartProcessAck);
        if (ServerArch.SelfBody == null)
        {
            WriteResult(reply, 2, ErrorNotCertified);
        }
        else
        {
            CertModule? module = ServerArch.FindModuleById(byModuleId);
            if (module == null)
            {
                WriteResult(reply, 2, ErrorUnknownModule);
            }
            else
            {
                string name = module.Name;
                string? path = BuildModuleExePath(name);
                if (path == null || (SingleInstanceExists(name) && !CloseOrTerminateProcess(name)))
                {
                    Log.Printf(0x2000000, $"cannot prepare module restart : {name}");
                    WriteResult(reply, 2, ErrorProcess);
                    SendRelayReply(msg.SessionId, dwRelayId, reply);
                    return;
                }
                if (StartModuleProcess(path))
                {
                    reply.WriteByte(1);
                }
                else
                {
                    Log.Printf(0x2000000, $"invalid path : {path}");
                    WriteResult(reply, 2, ErrorProcess);
                }
            }
        }
        SendRelayReply(msg.SessionId, dwRelayId, reply);
    }

    // {BYTE module ID}: stops the running module.
    private void OnMsg_6302(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        byte byModuleId = msg!.ReadByte();
        Msg reply = new(MsgStopProcessAck);
        if (ServerArch.SelfBody == null)
        {
            WriteResult(reply, 2, ErrorNotCertified);
        }
        else
        {
            CertModule? module = ServerArch.FindModuleById(byModuleId);
            if (module == null)
                WriteResult(reply, 2, ErrorUnknownModule);
            else if (!SingleInstanceExists(module.Name) || !CloseOrTerminateProcess(module.Name))
                WriteResult(reply, 2, ErrorProcess);
            else
                reply.WriteByte(1);
        }
        SendRelayReply(msg.SessionId, dwRelayId, reply);
    }

    // Collects the counters and answers {1, processor (value, min, max, mean), memory (...)}; a
    // counter PDH did not accept is sent as zeros.
    private void OnMsg_6304(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        PerfCounter.CollectAll();
        Msg reply = new(MsgPerfStatsAck);
        reply.WriteByte(1);
        for (int nIndex = PerfCounter.Processor; nIndex <= PerfCounter.Memory; ++nIndex)
        {
            int nValue = 0;
            int nMin = 0;
            int nMax = 0;
            int nMean = 0;
            PerfCounter.GetValues(nIndex, ref nValue, ref nMin, ref nMax, ref nMean);
            reply.WriteInt32(nValue);
            reply.WriteInt32(nMin);
            reply.WriteInt32(nMax);
            reply.WriteInt32(nMean);
        }
        SendRelayReply(msg!.SessionId, dwRelayId, reply);
    }
}

internal static class ProcessExtensions
{
    public static bool HasExitedSafe(this Process process)
    {
        try
        {
            return process.HasExited;
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }
}
