using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using OpenVSRO.MachineManager.Performance;
using OpenVSRO.MachineManager.Processes;
using OpenVSRO.ServerFramework;
using OpenVSRO.ServerGui;
using OpenVSRO.SroUi.Wpf;
using OpenVSRO.SroUi.Wpf.Controls;

namespace OpenVSRO.MachineManager.Gui;

/// <summary>
/// The "Machine" page of the module window (<c>--gui</c>): the machine, its load (measured by the
/// window, next to the counters last reported to the GlobalManager), and the modules of this
/// machine with their processes. A selected module can be started or stopped; the operation goes
/// through the same queue as the GlobalManager's requests.
/// </summary>
internal sealed class MachinePage : IModulePage
{
    private const string ThisModule = "this module";

    private static readonly Color CpuColor = Palette.Parse("#e8a04f");
    private static readonly Color MemoryColor = Palette.Parse("#8fb4ff");
    private static readonly Brush RunningBrush = Palette.Brush("#7fcf6a");

    /// <summary>A module of this machine as the table shows it.</summary>
    private sealed record ModuleRow(ushort BodyId, string Name, ushort Port, int State, int ProcessId, bool IsSelf, bool ExeFound)
    {
        public bool Running => IsSelf || ProcessId != 0;
    }

    private readonly MachineManagerApp _app;
    private readonly SystemLoadMeter _loadMeter = new();
    private readonly StackPanel _machine = new();
    private readonly StackPanel _reported = new();
    private readonly LiveChart _chart = new() { Height = 110, MinCeiling = 100 };
    private readonly TextBlock _cpuText = Ui.T("—", "sysvalue");
    private readonly TextBlock _memText = Ui.T("—", "sysvalue");
    private readonly TableView _modules = new(
        [("Body", 60), ("Module", 160), ("Port", 70), ("State", 150), ("Process", 110), ("Executable", 0)],
        emptyText: "No module: the machine is known after the certification");
    private readonly Button _start;
    private readonly Button _stop;
    private readonly TextBlock _selected = Ui.T("Select a module", "small", "muted");
    private readonly Dictionary<string?[], ModuleRow> _rowsByCells = [];

    private Grid? _view;
    private bool _busy;
    private string? _shownKey;

    public MachinePage(MachineManagerApp app)
    {
        _app = app;
        _chart.AddSeries(CpuColor);
        _chart.AddSeries(MemoryColor);
        _start = Ui.Btn("Start", "seg", () => _ = StartSelectedAsync())
            .Tip("Start <module dir>\\<module>.exe like a 0x6301 request (only when it does not run)");
        _stop = Ui.Btn("Stop", "seg", () => _ = StopSelectedAsync())
            .Tip("Close the module's window, terminate it after ShutdownProcessTimeout (0x6302)");
    }

    public string Title => "Machine";
    public string Tip => "Machine load and the modules of this machine";
    public FrameworkElement View => _view ??= BuildView();

    public void Refresh()
    {
        _ = View;
        ShowLoad(_loadMeter.Measure());
        CertMachine? machine = ServerArch.SelfBody?.Machine;
        ShowMachine(machine);
        ShowReported(_app.ReportedCounters);
        ShowModules(machine);
    }

    // ---------------------------------------------------------------------------------------
    // Layout

    private Grid BuildView()
    {
        Grid view = Ui.Grid("380,*", "Auto,*");

        StackPanel left = new() { Children = { _machine, Ui.Strip("Reported to the GlobalManager"), _reported } };
        SroBorder machine = Ui.Card("Machine", new ScrollViewer { Content = left }, out _);
        machine.Margin = new Thickness(16, 16, 8, 16);
        Grid.SetRowSpan(machine, 2);
        view.Children.Add(machine);

        StackPanel legend = Ui.Row(8, Legend("CPU", CpuColor, _cpuText), Legend("Memory", MemoryColor, _memText));
        SroBorder load = Ui.Card("Load (this window, one sample a second)", Ui.Column(8, legend, _chart), out _);
        load.Margin = new Thickness(8, 16, 16, 8);
        Grid.SetColumn(load, 1);
        view.Children.Add(load);

        StackPanel actions = Ui.Row(8, _selected, _start, _stop);
        actions.HorizontalAlignment = HorizontalAlignment.Right;
        actions.Margin = new Thickness(0, 0, 0, 8);
        DockPanel modulesBody = new();
        DockPanel.SetDock(actions, Dock.Top);
        modulesBody.Children.Add(actions);
        modulesBody.Children.Add(_modules);
        SroBorder modules = Ui.Card("Modules of this machine", modulesBody, out _);
        modules.Margin = new Thickness(8, 8, 16, 16);
        Grid.SetColumn(modules, 1);
        Grid.SetRow(modules, 1);
        view.Children.Add(modules);

        _modules.CellBrush = CellBrush;
        _modules.List.SelectionChanged += (_, _) => UpdateButtons();
        UpdateButtons();
        return view;
    }

    private static Border Legend(string name, Color color, TextBlock value)
    {
        value.MinWidth = 0;
        return Ui.SysItem(Ui.Row(8, Ui.Swatch(color), Ui.T(Ui.Upper(name), "syslabel"), value));
    }

    private Brush? CellBrush(string?[] cells, int column)
    {
        if (!_rowsByCells.TryGetValue(cells, out ModuleRow? row))
            return null;
        return column switch
        {
            3 => BodyStates.Brush(row.State),
            4 when row.Running => RunningBrush,
            _ => null,
        };
    }

    // ---------------------------------------------------------------------------------------
    // Sections

    private void ShowLoad(SystemLoad load)
    {
        _chart.Push(load.ProcessorPercent, load.MemoryPercent);
        _cpuText.Text = $"{load.ProcessorPercent:0} %";
        _memText.Text = load.TotalMemory > 0
            ? $"{load.MemoryPercent:0} % · {Ui.Bytes((long)load.UsedMemory)} of {Ui.Bytes((long)load.TotalMemory)}"
            : "—";
    }

    private void ShowMachine(CertMachine? machine)
    {
        MachineManagerOptions options = _app.Options;
        string timeout = options.ShutdownTimeoutMs == Timeout.Infinite ? "no limit"
            : options.ShutdownTimeoutConfigured ? $"{options.ShutdownTimeoutMs} ms"
            : $"{options.ShutdownTimeoutMs} ms (default)";
        int pending = _app.MainProcess?.Operations.Pending ?? 0;

        _machine.Children.Clear();
        _machine.Children.Add(Ui.Kv(
        [
            ("Machine", Ui.T(machine is not null ? $"{machine.Name} (#{machine.Id})" : "—")),
            ("Public IP", Ui.T(machine?.PublicIP is { Length: > 0 } publicIp ? publicIp : ServerGlobals.PublicIPText)),
            ("Private IP", Ui.T(machine?.PrivateIP is { Length: > 0 } privateIp ? privateIp : "—")),
            ("Modules in", Ui.T(ServerGlobals.ModuleDir).With(t =>
            {
                t.TextTrimming = TextTrimming.CharacterEllipsis;
                t.TextWrapping = TextWrapping.NoWrap;
                t.ToolTip = ServerGlobals.ModuleDir;
            })),
            ("Shutdown", Ui.T(timeout)),
            ("Operations", Ui.T(pending == 0 ? "idle" : $"{pending} running or queued")),
            ("Processors", Ui.T(Environment.ProcessorCount.ToString(CultureInfo.InvariantCulture))),
        ], 100));
    }

    // The values the last 0x6304 collected. The window does not collect: that would change the
    // samples the GlobalManager gets.
    private void ShowReported(MachineCounters counters)
    {
        CounterStatistics cpu = counters.Processor;
        CounterStatistics memory = counters.CommittedBytes;
        _reported.Children.Clear();
        _reported.Children.Add(Ui.Kv(
        [
            ("Processor", Ui.T($"{cpu.Value} % (min {cpu.Min}, max {cpu.Max}, mean {cpu.Mean})")),
            ("Committed", Ui.T($"{Ui.Bytes(memory.Value)} (mean {Ui.Bytes(memory.Mean)})")),
        ], 100));
    }

    private void ShowModules(CertMachine? machine)
    {
        List<ModuleRow> modules = CollectModules(machine);
        string key = string.Join(';', modules.Select(m => $"{m.BodyId}:{m.State}:{m.ProcessId}:{m.ExeFound}"));
        if (key == _shownKey)
            return;
        _shownKey = key;

        ushort? selectedBody = SelectedRow()?.BodyId;
        _rowsByCells.Clear();
        List<string?[]> table = [];
        foreach (ModuleRow module in modules)
        {
            string?[] cells =
            [
                Number(module.BodyId),
                module.Name,
                Number(module.Port),
                BodyStates.Long(module.State),
                module.IsSelf ? ThisModule : module.ProcessId != 0 ? $"PID {module.ProcessId}" : "not running",
                module.ExeFound ? $"{module.Name}.exe" : $"{module.Name}.exe not found in the module folder",
            ];
            _rowsByCells[cells] = module;
            table.Add(cells);
        }
        _modules.SetRows(table);
        if (selectedBody is ushort id)
            _modules.List.SelectedItem = table.FirstOrDefault(cells => _rowsByCells[cells].BodyId == id);
        UpdateButtons();
    }

    // The bodies of this machine with their processes, from one snapshot of the process list.
    private List<ModuleRow> CollectModules(CertMachine? machine)
    {
        if (machine is null || ServerArch.Bodies is not { } bodies)
            return [];

        ModuleProcessManager? processes = _app.MainProcess?.Processes;
        Dictionary<string, int> processIds = ModuleProcessManager.SnapshotProcessIds();
        ushort? self = ServerArch.SelfBody?.Id;
        List<ModuleRow> rows = [];
        foreach (ServerBody body in bodies.Where(b => b.MachineId == machine.Id).OrderBy(b => b.Id))
        {
            string name = body.Module?.Name ?? "?";
            string? path = processes?.GetExecutablePath(name);
            rows.Add(new ModuleRow(body.Id, name, body.Port, body.State, processIds.GetValueOrDefault(name),
                                   IsSelf: body.Id == self, ExeFound: path is not null && File.Exists(path)));
        }
        return rows;
    }

    // ---------------------------------------------------------------------------------------
    // Start / stop

    private ModuleRow? SelectedRow() =>
        _modules.List.SelectedItem is string?[] cells && _rowsByCells.TryGetValue(cells, out ModuleRow? row) ? row : null;

    private void UpdateButtons()
    {
        ModuleRow? row = SelectedRow();
        bool ready = !_busy && row is { IsSelf: false } && ServerArch.SelfBody is not null && _app.MainProcess is not null;
        _start.IsEnabled = ready && !row!.Running;
        _stop.IsEnabled = ready && row!.Running;
        _selected.Text = row?.Name ?? "Select a module";
    }

    private async Task StartSelectedAsync()
    {
        if (SelectedRow() is not { Running: false, IsSelf: false } row || _app.MainProcess is not { } main)
            return;
        string? path = main.Processes.GetExecutablePath(row.Name);
        if (path is null || !File.Exists(path))
        {
            ModuleGui.Toast($"{row.Name}.exe is not in {ServerGlobals.ModuleDir}", error: true);
            return;
        }

        bool ok = await RunBusyAsync(() => main.StartFromWindowAsync(path));
        if (ok)
            Log.Notify($"started from the window : {row.Name}");
        else
            Log.Fatal($"invalid path : {path}");
        ModuleGui.Toast(ok ? $"{row.Name} started" : $"{row.Name}: start failed", error: !ok);
    }

    private async Task StopSelectedAsync()
    {
        if (SelectedRow() is not { Running: true, IsSelf: false } row || _app.MainProcess is not { } main)
            return;
        if (!await ModuleGui.Confirm("Stop module",
                $"Stop {row.Name}? Its window is asked to close; it is terminated after the shutdown timeout.",
                "Stop", danger: true))
        {
            return;
        }

        ModuleGui.Toast($"Stopping {row.Name}…");
        bool ok = await RunBusyAsync(() => main.StopFromWindowAsync(row.Name));
        if (ok)
            Log.Notify($"stopped from the window : {row.Name}");
        else
            Log.Fatal($"cannot stop : {row.Name}");
        ModuleGui.Toast(ok ? $"{row.Name} stopped" : $"{row.Name}: stop failed", error: !ok);
    }

    // Disables the buttons while the operation runs, then shows the new state.
    private async Task<bool> RunBusyAsync(Func<Task<bool>> operation)
    {
        _busy = true;
        UpdateButtons();
        try
        {
            return await operation();
        }
        finally
        {
            _busy = false;
            _shownKey = null;
            Refresh();
        }
    }

    private static string Number<T>(T value) where T : IFormattable => value.ToString(null, CultureInfo.InvariantCulture);
}
