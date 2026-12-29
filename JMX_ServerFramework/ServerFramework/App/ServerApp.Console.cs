using JmxVsro.BSNet;

namespace JmxVsro.ServerFramework;

// The console commands of the server window's menu.
public abstract partial class ServerApp
{
    /// <summary>The console command of <see cref="CustomDump"/>.</summary>
    public const string DumpCommandName = "dump";

    /// <summary>
    /// Not in the original: the console stands for the server window (CServerFrameWindow), whose
    /// menu ran the dump (OnDump, IDM_FRAME_DUMP) and the frame command (OnFrameCommand). A
    /// background thread reads the lines of the console's input until it ends; nothing is read when
    /// the input is redirected.
    /// </summary>
    private static void StartConsoleCommands(ServerApp app)
    {
        if (Console.IsInputRedirected)
            return;
        Thread thread = new(() =>
        {
            try
            {
                while (Console.ReadLine() is { } line)
                    app.ExecuteConsoleCommand(line);
            }
            catch (IOException)
            {
                // the console went away
            }
            catch (ObjectDisposedException)
            {
            }
        })
        {
            IsBackground = true,
            Name = "ConsoleCommands",
        };
        thread.Start();
    }

    /// <summary>
    /// A console command: "dump" is the server window's custom dump (its header, then
    /// <see cref="CustomDump"/>), <see cref="FrameCommandName"/> the frame command, "status" and
    /// "servers" what the window's views show, "quit" (or "exit", "stop") ends the server; an empty
    /// line does nothing and any other text lists the commands.
    /// </summary>
    public void ExecuteConsoleCommand(string line)
    {
        string command = line.Trim();
        if (command.Length == 0)
            return;
        if (string.Equals(command, DumpCommandName, StringComparison.OrdinalIgnoreCase))
        {
            // CServerFrameWindow::OnDump, SERVER_DUMP_CUSTOM: the header also goes to the fatal log.
            Log.Printf(LogFlags.FatalToFile, "============== Custom Dump ================");
            CustomDump();
            return;
        }
        if (FrameCommandName is { } frame && string.Equals(command, frame, StringComparison.OrdinalIgnoreCase))
        {
            OnFrameCommand();
            return;
        }
        switch (command.ToLowerInvariant())
        {
            case "status":
                LogStatus();
                return;
            case "servers":
                LogServers();
                return;
            case "quit" or "exit" or "stop":
                PostQuit();
                return;
        }
        Log.Notify(FrameCommandName is { } name
            ? $"Console commands: status, servers, {DumpCommandName} (the object and record counts), {name}, quit"
            : $"Console commands: status, servers, {DumpCommandName}, quit");
    }

    /// <summary>"status" (the C++ OpenVSRO console, OnStatus): the module, its process and its state.</summary>
    private static void LogStatus()
    {
        TimeSpan up = DateTime.Now - System.Diagnostics.Process.GetCurrentProcess().StartTime;
        Log.Notify($"{ServerGlobals.ServiceName}, process {Environment.ProcessId}, up {(int)up.TotalHours}:{up.Minutes:D2}:{up.Seconds:D2}");
        Log.Notify(ServerArch.SelfBody is { } self
            ? $"body {self.Id}, port {self.Port}, state {self.State} ({StateName(self.State)})"
            : "not certified yet");
    }

    /// <summary>"servers" (OnServers): the servers of the architecture and the links of this one.</summary>
    private static void LogServers()
    {
        if (ServerArch.SelfBody is not { } self)
        {
            Log.Notify("not certified yet");
            return;
        }
        Log.Notify("servers:");
        foreach (ServerBody body in ServerArch.Bodies ?? [])
        {
            Log.Notify($"  {body.Id,5}  {body.Module?.Name ?? "?",-20} {body.Machine?.PublicIP ?? "?",-16} port {body.Port,-5}  "
                       + StateName(body.State) + (body == self ? "  (this one)" : string.Empty));
        }
        Log.Notify("links:");
        foreach (ServerCord cord in ServerArch.CollectCordsForBody(self.Id))
            Log.Notify($"  {cord.FromId,5} -> {cord.ToId,-5}  {(cord.SessionId != 0 ? "connected" : "not connected")}");
    }

    private static string StateName(int nState) => nState switch
    {
        0 => "offline",
        1 => "started",
        StateInitializing => "initializing",
        StateCertifying => "certifying",
        4 => "ready, not in service",
        5 => "in service",
        7 => "stopping",
        StateStopped => "stopped",
        _ => "?",
    };
}
