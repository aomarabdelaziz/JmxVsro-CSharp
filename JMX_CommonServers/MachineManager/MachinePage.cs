using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using OpenVSRO.ServerFramework;
using OpenVSRO.ServerGui;
using OpenVSRO.SroUi.Wpf;
using OpenVSRO.SroUi.Wpf.Controls;

namespace OpenVSRO.MachineManager;

// The MachineManager page of the window (--gui): the machine, its load (measured by the window,
// next to the counters last reported to the GlobalManager), and the modules of this machine with
// their processes; a selected module can be started or stopped with the MachineManager's own code.
internal sealed partial class MachinePage : IModulePage
{
    private static readonly Color s_cpu = Palette.Parse("#e8a04f");
    private static readonly Color s_mem = Palette.Parse("#8fb4ff");

    private readonly Grid _view = Ui.Grid("380,*", "Auto,*");
    private readonly StackPanel _machine = new();
    private readonly StackPanel _reported = new();
    private readonly LiveChart _chart = new() { Height = 110, MinCeiling = 100 };
    private readonly TextBlock _cpuText = Ui.T("—", "sysvalue");
    private readonly TextBlock _memText = Ui.T("—", "sysvalue");
    private readonly TableView _modules = new([("Body", 60), ("Module", 160), ("Port", 70), ("State", 150), ("Process", 110), ("Executable", 0)],
        emptyText: "No module: the machine is known after the certification");
    private readonly Button _start;
    private readonly Button _stop;
    private readonly TextBlock _selected = Ui.T("Select a module", "small", "muted");
    private readonly Dictionary<string?[], (int State, string Name, bool Running)> _rows = [];
    private bool _built;
    private bool _busy;
    private string? _lastKey;
    private ulong _lastIdle;
    private ulong _lastTotal;

    public MachinePage()
    {
        _chart.AddSeries(s_cpu);
        _chart.AddSeries(s_mem);
        _start = Ui.Btn("Start", "seg", () => _ = StartSelected()).Tip("Start <module dir>\\<module>.exe like a 0x6301 request (only when it does not run)");
        _stop = Ui.Btn("Stop", "seg", () => _ = StopSelected()).Tip("Close the module's window, terminate it after ShutdownProcessTimeout (0x6302)");
    }

    public string Title => "Machine";
    public string Tip => "Machine load and the modules of this machine";

    public FrameworkElement View
    {
        get
        {
            if (_built)
                return _view;
            _built = true;
            StackPanel left = new() { Children = { _machine, Ui.Strip("Reported to the GlobalManager"), _reported } };
            SroBorder machine = Ui.Card("Machine", new ScrollViewer { Content = left }, out _);
            machine.Margin = new Thickness(16, 16, 8, 16);
            Grid.SetRowSpan(machine, 2);
            _view.Children.Add(machine);

            StackPanel legend = Ui.Row(8, Legend("CPU", s_cpu, _cpuText), Legend("Memory", s_mem, _memText));
            SroBorder load = Ui.Card("Load (this window, one sample a second)", Ui.Column(8, legend, _chart), out _);
            load.Margin = new Thickness(8, 16, 16, 8);
            Grid.SetColumn(load, 1);
            _view.Children.Add(load);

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
            _view.Children.Add(modules);
            _modules.CellBrush = (row, col) => col == 3 && _rows.TryGetValue(row, out var r) ? BodyStates.Brush(r.State)
                : col == 4 && _rows.TryGetValue(row, out var p) && p.Running ? Palette.Brush("#7fcf6a") : null;
            _modules.List.SelectionChanged += (_, _) => UpdateButtons();
            UpdateButtons();
            return _view;
        }
    }

    private static Border Legend(string name, Color color, TextBlock value)
    {
        value.MinWidth = 0;
        StackPanel row = Ui.Row(8, Ui.Swatch(color), Ui.T(Ui.Upper(name), "syslabel"), value);
        return Ui.SysItem(row);
    }

    public void Refresh()
    {
        _ = View;
        SampleLoad();
        ServerBody? self = ServerArch.SelfBody;
        CertMachine? machine = self?.Machine;
        string timeout = ServerGlobals.FindExtraValue("ShutdownProcessTimeout") is { } t ? $"{ServerConfig.Atol(t)} ms" : "15000 ms (default)";
        _machine.Children.Clear();
        _machine.Children.Add(Ui.Kv(
        [
            ("Machine", Ui.T(machine != null ? $"{machine.Name} (#{machine.Id})" : "—")),
            ("Public IP", Ui.T(machine?.PublicIP is { Length: > 0 } pub ? pub : ServerGlobals.PublicIPText)),
            ("Private IP", Ui.T(machine?.PrivateIP is { Length: > 0 } priv ? priv : "—")),
            ("Modules in", Ui.T(ServerGlobals.ModuleDir).With(t =>
            {
                t.TextTrimming = TextTrimming.CharacterEllipsis;
                t.TextWrapping = TextWrapping.NoWrap;
                t.ToolTip = ServerGlobals.ModuleDir;
            })),
            ("Shutdown", Ui.T(timeout)),
            ("Processors", Ui.T(Environment.ProcessorCount.ToString(CultureInfo.InvariantCulture))),
        ], 100));

        // The values the last 0x6304 collected (the window does not collect: that would change the
        // samples the GlobalManager gets).
        int cpu = 0, cpuMin = 0, cpuMax = 0, cpuMean = 0, mem = 0, memMin = 0, memMax = 0, memMean = 0;
        PerfCounter.GetValues(PerfCounter.Processor, ref cpu, ref cpuMin, ref cpuMax, ref cpuMean);
        PerfCounter.GetValues(PerfCounter.Memory, ref mem, ref memMin, ref memMax, ref memMean);
        _reported.Children.Clear();
        _reported.Children.Add(Ui.Kv(
        [
            ("Processor", Ui.T($"{cpu} % (min {cpuMin}, max {cpuMax}, mean {cpuMean})")),
            ("Committed", Ui.T($"{Ui.Bytes(mem)} (mean {Ui.Bytes(memMean)})")),
        ], 100));

        // modules of this machine
        ServerBody[] bodies = [.. (ServerArch.Bodies ?? []).Where(b => machine != null && b.MachineId == machine.Id).OrderBy(b => b.Id)];
        List<(ServerBody Body, string Name, int Pid, bool Exe)> mods = [];
        foreach (ServerBody b in bodies)
        {
            string name = b.Module?.Name ?? "?";
            string? path = MachineManagerMainProcess.BuildModuleExePath(name);
            mods.Add((b, name, ProcessId(name), path != null && File.Exists(path)));
        }
        string key = string.Join(";", mods.Select(m => $"{m.Body.Id}:{m.Body.State}:{m.Pid}:{m.Exe}"));
        if (key == _lastKey)
            return;
        _lastKey = key;
        int? selectedBody = _modules.List.SelectedItem is string?[] sel && int.TryParse(sel[0], out int sb) ? sb : null;
        _rows.Clear();
        List<string?[]> rows = [];
        foreach ((ServerBody b, string name, int pid, bool exe) in mods)
        {
            bool isSelf = b.Id == self?.Id;
            string?[] row =
            [
                b.Id.ToString(CultureInfo.InvariantCulture), name, b.Port.ToString(CultureInfo.InvariantCulture), BodyStates.Long(b.State),
                isSelf ? "this module" : pid != 0 ? $"PID {pid}" : "not running",
                exe ? $"{name}.exe" : $"{name}.exe not found in the module folder",
            ];
            _rows[row] = (b.State, name, pid != 0 || isSelf);
            rows.Add(row);
        }
        _modules.SetRows(rows);
        if (selectedBody is { } id)
            _modules.List.SelectedItem = rows.FirstOrDefault(r => r[0] == id.ToString(CultureInfo.InvariantCulture));
        UpdateButtons();
    }

    // A running process of the module, by exe name (read-only; the semaphore check of the
    // MachineManager would create the semaphore for a moment).
    private static int ProcessId(string name)
    {
        try
        {
            foreach (Process p in Process.GetProcessesByName(name))
            {
                using (p)
                {
                    if (p.Id != Environment.ProcessId)
                        return p.Id;
                }
            }
        }
        catch (InvalidOperationException)
        {
        }
        return 0;
    }

    private (string Name, bool Running, bool Self)? Selected()
    {
        if (_modules.List.SelectedItem is not string?[] row || !_rows.TryGetValue(row, out var r))
            return null;
        return (r.Name, r.Running, row[4] == "this module");
    }

    private void UpdateButtons()
    {
        var s = Selected();
        _start.IsEnabled = !_busy && s is { Running: false, Self: false } && ServerArch.SelfBody != null;
        _stop.IsEnabled = !_busy && s is { Running: true, Self: false } && ServerArch.SelfBody != null;
        _selected.Text = s is { } x ? x.Name : "Select a module";
    }

    private async Task StartSelected()
    {
        if (Selected() is not { Running: false, Self: false } s)
            return;
        string? path = MachineManagerMainProcess.BuildModuleExePath(s.Name);
        if (path == null || !File.Exists(path))
        {
            ModuleGui.Toast($"{s.Name}.exe is not in {ServerGlobals.ModuleDir}", error: true);
            return;
        }
        _busy = true;
        UpdateButtons();
        bool ok = await Task.Run(() => MachineManagerMainProcess.StartModuleProcess(path));
        Log.Printf(ok ? 0u : 0x2000000u, ok ? $"started from the window : {s.Name}" : $"invalid path : {path}");
        ModuleGui.Toast(ok ? $"{s.Name} started" : $"{s.Name}: start failed", error: !ok);
        _busy = false;
        _lastKey = null;
        Refresh();
    }

    private async Task StopSelected()
    {
        if (Selected() is not { Running: true, Self: false } s)
            return;
        if (!await ModuleGui.Confirm("Stop module", $"Stop {s.Name}? Its window is asked to close; it is terminated after the shutdown timeout.", "Stop", danger: true))
            return;
        _busy = true;
        UpdateButtons();
        ModuleGui.Toast($"Stopping {s.Name}…");
        bool ok = await Task.Run(() => MachineManagerMainProcess.CloseOrTerminateProcess(s.Name));
        Log.Printf(ok ? 0u : 0x2000000u, ok ? $"stopped from the window : {s.Name}" : $"cannot stop : {s.Name}");
        ModuleGui.Toast(ok ? $"{s.Name} stopped" : $"{s.Name}: stop failed", error: !ok);
        _busy = false;
        _lastKey = null;
        Refresh();
    }

    // ---------- load (GetSystemTimes / GlobalMemoryStatusEx) ----------

    private void SampleLoad()
    {
        double cpu = 0;
        if (GetSystemTimes(out ulong idle, out ulong kernel, out ulong user))
        {
            ulong total = kernel + user;
            if (_lastTotal != 0 && total > _lastTotal)
                cpu = 100.0 * (1 - (double)(idle - _lastIdle) / (total - _lastTotal));
            _lastIdle = idle;
            _lastTotal = total;
        }
        MemoryStatusEx m = new() { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
        double memPercent = GlobalMemoryStatusEx(ref m) ? m.MemoryLoad : 0;
        _chart.Push(Math.Clamp(cpu, 0, 100), memPercent);
        _cpuText.Text = $"{cpu:0} %";
        _memText.Text = m.TotalPhys > 0 ? $"{memPercent:0} % · {Ui.Bytes((long)(m.TotalPhys - m.AvailPhys))} of {Ui.Bytes((long)m.TotalPhys)}" : "—";
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatusEx
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhys;
        public ulong AvailPhys;
        public ulong TotalPageFile;
        public ulong AvailPageFile;
        public ulong TotalVirtual;
        public ulong AvailVirtual;
        public ulong AvailExtendedVirtual;
    }

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetSystemTimes(out ulong idle, out ulong kernel, out ulong user);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GlobalMemoryStatusEx(ref MemoryStatusEx status);
}
