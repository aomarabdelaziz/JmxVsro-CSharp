using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

using OpenVSRO.SroUi.Wpf;
using OpenVSRO.SroUi.Wpf.Controls;

namespace OpenVSRO.Certification.Portal.Shell;

// A page of the portal (a tab of the nav bar).
internal interface IPortalModule
{
    string Title { get; }
    string Tip { get; }
    FrameworkElement View { get; }
    void Activated();
    void Deactivated();
    // Keys while the module is shown; true when handled.
    bool OnKey(KeyEventArgs e);
}

// What the modules share: the server host, the configuration, the launcher, dialogs and toasts.
internal sealed class PortalContext
{
    public PortalContext(MainWindow window, PortalSettings settings, CertificationConfig config, bool configExists)
    {
        Window = window;
        Settings = settings;
        Config = config;
        ConfigExists = configExists;
        Launcher = new ModuleLauncher(settings);
        Host = new CertificationHost(config);
        Host.StateChanged += () => Post(() => ServerChanged?.Invoke());
        Host.TopologyChanged += () => Post(() => TopologyChanged?.Invoke());
        Host.SessionsChanged += () => Post(() => SessionsChanged?.Invoke());
        Launcher.Changed += () => Post(() => LauncherChanged?.Invoke());
    }

    public MainWindow Window { get; }
    public PortalSettings Settings { get; }
    public ModuleLauncher Launcher { get; }
    public CertificationHost Host { get; }
    public CertificationConfig Config { get; private set; }
    // False until the configuration was saved once (the portal started without a file).
    public bool ConfigExists { get; private set; }
    // --demo: the server runs on the sample topology, without a database.
    public bool Demo { get; init; }
    public Dialogs Dialogs => Window.DialogLayer;
    public Toasts Toasts => Window.ToastLayer;

    // Raised on the UI thread.
    public event Action? ServerChanged;
    public event Action? TopologyChanged;
    public event Action? SessionsChanged;
    public event Action? LauncherChanged;
    public event Action? ConfigChanged;

    private static void Post(Action a) => Ui.Post(a);

    public void Toast(string text, bool error = false) => Toasts.Show(text, error);

    public void SelectModule(string title) => Window.SelectModule(title);

    public async Task StartServerAsync()
    {
        if (!ConfigExists)
        {
            Toast("Save the configuration first", error: true);
            SelectModule("Configuration");
            return;
        }
        try
        {
            await Host.StartAsync(Demo ? DemoTopology.Create() : null);
            Toast($"Certification server started on {Host.ListenEndPoint}");
        }
        catch (HostStartException e)
        {
            Toast("Server not started: " + e.Message, error: true);
        }
    }

    public async Task StopServerAsync()
    {
        await Host.StopAsync();
        Toast("Certification server stopped");
    }

    public async Task RestartServerAsync()
    {
        await Host.StopAsync();
        await StartServerAsync();
    }

    public async Task ReloadTopologyAsync()
    {
        if (!Host.IsRunning)
        {
            Toast("The server is not running", error: true);
            return;
        }
        if (await Host.ReloadTopologyAsync())
            Toast("Certification tables reloaded");
        else
            Toast("Reload failed: see the log", error: true);
    }

    // ---------- SMC ----------

    // Chooses the SMC executable and its arguments; false when cancelled.
    public async Task<bool> ChooseSmcAsync()
    {
        LaunchEntry? current = Settings.Smc;
        Microsoft.Win32.OpenFileDialog dlg = new() { Title = "SMC.exe (ServiceManager console)", Filter = "Programs|*.exe" };
        if (current != null && Path.GetDirectoryName(current.ExePath) is { } dir && Directory.Exists(dir))
            dlg.InitialDirectory = dir;
        if (dlg.ShowDialog(Window) != true)
            return false;
        string path = dlg.FileName;
        TextBox args = Ui.Input("none");
        args.Text = current?.Arguments ?? "1";
        StackPanel form = Ui.Column(6, Ui.P(path, "small"), Ui.T("COMMAND LINE ARGUMENTS", "fieldlabel"), args,
            Ui.P("The vSRO SMC.exe starts only with the argument 1 (SMCUpdater passes it); the C# SMC does not need it. "
                     + "It starts in its own folder, where its ServiceManager.cfg is.", "hint"));
        if (await Dialogs.Run("SMC location", form, ["Save", "Cancel"], 0, 1, focus: args, width: 540) != 0)
            return false;
        Settings.Smc = new LaunchEntry { ExePath = path, Arguments = args.Text?.Trim() ?? "" };
        Settings.Save();
        Toast("SMC: " + path);
        return true;
    }

    // Starts the SMC; asks for its location the first time.
    public async Task StartSmcAsync()
    {
        if (Settings.Smc is not { ExePath.Length: > 0 } && !await ChooseSmcAsync())
            return;
        LaunchEntry smc = Settings.Smc!;
        if (!File.Exists(smc.ExePath))
        {
            Toast($"{smc.ExePath} not found: choose it again (Setting ▸ SMC location)", error: true);
            return;
        }
        if (ModuleLauncher.FindForeign(smc.ExePath) is { } running
            && !await Dialogs.Confirm("Start SMC", $"{Path.GetFileName(smc.ExePath)} already runs (PID {running.Id}). Start another one?", "Start"))
            return;
        try
        {
            System.Diagnostics.Process? p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(smc.ExePath, smc.Arguments)
            {
                WorkingDirectory = Path.GetDirectoryName(smc.ExePath) ?? "",
                UseShellExecute = true,
            });
            Log.Info("Launcher", $"SMC started: {smc.ExePath} (PID {p?.Id})");
            Toast("SMC started");
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Toast("SMC: " + e.Message, error: true);
        }
    }

    // A saved configuration: used at the next start; a running server is restarted when asked.
    public async Task ApplyConfigAsync(CertificationConfig config, bool restart)
    {
        Config = config;
        ConfigExists = true;
        Settings.LastConfig = config.Path;
        Settings.Save();
        bool wasRunning = Host.IsRunning;
        if (wasRunning && restart)
            await Host.StopAsync();
        if (!Host.IsRunning)
            Host.Reconfigure(config);
        ConfigChanged?.Invoke();
        if (wasRunning && restart)
            await StartServerAsync();
        else if (wasRunning)
            Toast("Saved. Restart the server to use the new settings.");
    }
}
