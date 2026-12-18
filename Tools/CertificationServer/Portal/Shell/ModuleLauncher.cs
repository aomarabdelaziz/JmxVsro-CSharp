using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

using OpenVSRO.SroUi.Wpf;
using OpenVSRO.SroUi.Wpf.Controls;

namespace OpenVSRO.Certification.Portal.Shell;

// Starts, stops and hides the server modules of the topology from the portal. Only processes the
// portal started itself are stopped or hidden; a module that already runs is reported as such and
// left alone.
public sealed partial class ModuleLauncher(PortalSettings settings)
{
    private const string LogName = "Launcher";
    private const int SW_HIDE = 0;
    private const int SW_SHOW = 5;

    private sealed class Launched
    {
        public required Process Process;
        public nint HiddenWindow;
    }

    private readonly Dictionary<ushort, Launched> _running = [];

    // A process was started, ended, hidden or shown.
    public event Action? Changed;

    public PortalSettings Settings => settings;

    public Process? ProcessOf(ushort bodyId)
    {
        lock (_running)
            return _running.TryGetValue(bodyId, out Launched? l) && !HasExited(l.Process) ? l.Process : null;
    }

    public bool IsHidden(ushort bodyId)
    {
        lock (_running)
            return _running.TryGetValue(bodyId, out Launched? l) && l.HiddenWindow != 0;
    }

    public int RunningCount
    {
        get
        {
            lock (_running)
                return _running.Values.Count(l => !HasExited(l.Process));
        }
    }

    public bool AnyHidden
    {
        get
        {
            lock (_running)
                return _running.Values.Any(l => l.HiddenWindow != 0);
        }
    }

    private static bool HasExited(Process p)
    {
        try
        {
            return p.HasExited;
        }
        catch (Exception e) when (e is InvalidOperationException or Win32Exception)
        {
            return true;
        }
    }

    // A process of the configured executable that the portal did not start, if one runs.
    public static Process? FindForeign(string exePath)
    {
        if (exePath.Length == 0)
            return null;
        string full = Path.GetFullPath(exePath);
        foreach (Process p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exePath)))
        {
            try
            {
                if (string.Equals(p.MainModule?.FileName, full, StringComparison.OrdinalIgnoreCase))
                    return p;
            }
            catch (Exception e) when (e is Win32Exception or InvalidOperationException)
            {
                // A process of another user or elevation: same name is all we can tell.
                return p;
            }
        }
        return null;
    }

    // Starts the configured executable of a body; returns an error text or null.
    public string? Start(ushort bodyId, string label)
    {
        if (settings.LaunchFor(bodyId) is not { } entry)
            return $"{label}: no executable chosen (Browse)";
        if (ProcessOf(bodyId) != null)
            return $"{label} is already running";
        if (!File.Exists(entry.ExePath))
            return $"{label}: {entry.ExePath} not found";
        if (FindForeign(entry.ExePath) is { } foreign)
            return $"{label}: {Path.GetFileName(entry.ExePath)} already runs (PID {foreign.Id}, not started here)";
        try
        {
            Process p = Process.Start(new ProcessStartInfo(entry.ExePath, entry.Arguments)
            {
                WorkingDirectory = Path.GetDirectoryName(entry.ExePath) ?? "",
                UseShellExecute = true,
            }) ?? throw new Win32Exception("no process");
            p.EnableRaisingEvents = true;
            p.Exited += (_, _) =>
            {
                Log.Info(LogName, $"{label} ended (PID {p.Id})");
                Changed?.Invoke();
            };
            lock (_running)
                _running[bodyId] = new Launched { Process = p };
            Log.Info(LogName, $"{label} started: {entry.ExePath} (PID {p.Id})");
            Changed?.Invoke();
            return null;
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            Log.Error(LogName, $"{label}: start failed: {e.Message}");
            return $"{label}: {e.Message}";
        }
    }

    // Closes a process the portal started: its window is asked to close, after 5 s it is ended.
    public async Task StopAsync(ushort bodyId, string label)
    {
        Launched? l;
        lock (_running)
            _running.TryGetValue(bodyId, out l);
        if (l == null || HasExited(l.Process))
            return;
        if (l.HiddenWindow != 0)
            ShowWindow(l.HiddenWindow, SW_SHOW);
        l.HiddenWindow = 0;
        Process p = l.Process;
        try
        {
            if (!p.CloseMainWindow() || !await WaitExitAsync(p, 5000))
            {
                p.Kill();
                await WaitExitAsync(p, 3000);
            }
            Log.Info(LogName, $"{label} stopped (PID {p.Id})");
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            Log.Error(LogName, $"{label}: stop failed: {e.Message}");
        }
        Changed?.Invoke();
    }

    private static async Task<bool> WaitExitAsync(Process p, int ms)
    {
        using CancellationTokenSource cts = new(ms);
        try
        {
            await p.WaitForExitAsync(cts.Token);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    // Hides or shows the main window of a process the portal started.
    public void ToggleHidden(ushort bodyId)
    {
        lock (_running)
        {
            if (!_running.TryGetValue(bodyId, out Launched? l) || HasExited(l.Process))
                return;
            SetHidden(l, l.HiddenWindow == 0);
        }
        Changed?.Invoke();
    }

    public void SetAllHidden(bool hidden)
    {
        lock (_running)
        {
            foreach (Launched l in _running.Values.Where(l => !HasExited(l.Process)))
                SetHidden(l, hidden);
        }
        Changed?.Invoke();
    }

    private static void SetHidden(Launched l, bool hidden)
    {
        if (hidden && l.HiddenWindow == 0)
        {
            l.Process.Refresh();
            // MainWindowHandle only finds visible windows, so the handle is kept to show it again.
            nint hwnd = l.Process.MainWindowHandle;
            if (hwnd != 0)
            {
                ShowWindow(hwnd, SW_HIDE);
                l.HiddenWindow = hwnd;
            }
        }
        else if (!hidden && l.HiddenWindow != 0)
        {
            ShowWindow(l.HiddenWindow, SW_SHOW);
            l.HiddenWindow = 0;
        }
    }

    // Shows hidden windows again (the portal closes; the modules keep running).
    public void ShowAll() => SetAllHidden(false);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ShowWindow(nint hwnd, int cmd);
}
