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
    /// <see cref="CustomDump"/>), <see cref="FrameCommandName"/> the frame command; an empty line
    /// does nothing and any other text lists the commands.
    /// </summary>
    public void ExecuteConsoleCommand(string line)
    {
        string command = line.Trim();
        if (command.Length == 0)
            return;
        if (string.Equals(command, DumpCommandName, StringComparison.OrdinalIgnoreCase))
        {
            // CServerFrameWindow::OnDump, SERVER_DUMP_CUSTOM: the 2011 framework also writes the
            // header to the fatal log.
            Log.Printf(ServerGlobals.Framework2011 ? LogFlags.FatalToFile : LogFlags.Notify, "============== Custom Dump ================");
            CustomDump();
            return;
        }
        if (FrameCommandName is { } frame && string.Equals(command, frame, StringComparison.OrdinalIgnoreCase))
        {
            OnFrameCommand();
            return;
        }
        Log.Notify(FrameCommandName is { } name
            ? $"Console commands: {DumpCommandName} (the object and record counts), {name}"
            : $"Console commands: {DumpCommandName}");
    }
}
