using System.Diagnostics;

namespace JmxVsro.GameServer;

/// <summary>What the endless loop checker does after a step.</summary>
public enum LoopCheckStep
{
    /// <summary>Sleeps 1 s, then checks again.</summary>
    Sleep,
    /// <summary>Checks again at once (the loop moved on after a trace and the trace state was reset).</summary>
    CheckAgain,
    /// <summary>The loop is stuck for good: dump the process and exit.</summary>
    Shutdown,
}

/// <summary>
/// The watchdog of the main loop (CGameServer::EndlessLoopCheckerThread, GameServer.cpp): every
/// second it compares the main process' loop tick with the clock. After 30 s without a turn it
/// writes the last ten checks to EndlessLoopChecker.log and asserts; from then on every 10 s
/// without a turn is traced, and the fifth trace dumps the process (userdump\userdump.exe) and
/// exits. A loop that turns again resets the traces. Nothing is traced under a debugger.
/// </summary>
/// <remarks>
/// <see cref="Step"/> is the body of one pass, without the thread and the sleep, so the tests
/// drive it with their own clock.
/// </remarks>
public sealed class EndlessLoopChecker
{
    /// <summary>s_pszLoopLog: the log file, in the working folder.</summary>
    public const string LogFileName = "EndlessLoopChecker.log";

    private const int HistoryLength = 10;
    private const uint FirstThreshold = 30000;
    private const uint TraceThreshold = 10000;

    private readonly Func<uint> _loopTick;
    private readonly Func<uint> _tickCount;
    private readonly Func<bool> _debuggerPresent;
    private readonly Action<string> _log;
    private readonly uint[] _loopTicks = new uint[HistoryLength];
    private readonly uint[] _checkTicks = new uint[HistoryLength];
    private int _next;
    private uint _threshold = FirstThreshold;
    private uint _traceCount;
    private uint _stuckTick;
    private uint _lastStuckTick;
    private uint _traceTime;
    private Thread? _thread;
    private volatile bool _run;

    /// <summary>
    /// A checker of the loop tick <paramref name="loopTick"/> (0 until the loop turned once).
    /// The log lines go to <paramref name="log"/> (EndlessLoopChecker.log with a time stamp in the
    /// server).
    /// </summary>
    public EndlessLoopChecker(Func<uint> loopTick, Action<string> log, Func<uint>? tickCount = null, Func<bool>? debuggerPresent = null)
    {
        _loopTick = loopTick;
        _log = log;
        _tickCount = tickCount ?? (static () => (uint)Environment.TickCount64);
        _debuggerPresent = debuggerPresent ?? (static () => Debugger.IsAttached);
    }

    /// <summary>The traces since the loop stopped turning.</summary>
    public uint TraceCount => _traceCount;

    /// <summary>One pass of the thread's loop (the sleep and the shutdown are the caller's).</summary>
    public LoopCheckStep Step()
    {
        uint dwPrevStuckTick = _lastStuckTick;
        uint dwTick = _loopTick();
        // Until the loop has turned once the checker sleeps and checks again (the original jumps
        // back without sleeping and spins).
        if (dwTick == 0)
            return LoopCheckStep.Sleep;
        if (_stuckTick != 0)
        {
            if (dwPrevStuckTick != dwTick)
            {
                _log($"[Reset] endless loop or serious lag detected!!! [count-{(int)_traceCount},lastdumptime-{(int)dwPrevStuckTick},lastprocesstime-{(int)dwTick}");
                _traceCount = 0;
                _threshold = FirstThreshold;
                _stuckTick = 0;
                _lastStuckTick = 0;
                _traceTime = 0;
                return LoopCheckStep.CheckAgain;
            }
            dwTick = _traceTime;
        }
        uint dwNow = _tickCount();
        _loopTicks[_next] = dwTick;
        _checkTicks[_next] = dwNow;
        ++_next;
        uint dwDiff = unchecked(dwNow - dwTick);
        if (_next >= HistoryLength)
            _next = 0;
        // abs() of the CRT: abs(INT_MIN) stays negative.
        int nDiff = unchecked((int)dwDiff);
        int nAbs = nDiff == int.MinValue ? nDiff : Math.Abs(nDiff);
        if (nAbs <= (int)_threshold)
            return LoopCheckStep.Sleep;

        _log("EndlessLoop Check!!");
        _log("  LastUpdateTick  LoopCheckTick");
        for (int i = _next; i < HistoryLength; ++i)
            _log($"    {_loopTicks[i]}    {_checkTicks[i]}");
        for (int i = 0; i < _next; ++i)
            _log($"    {_loopTicks[i]}    {_checkTicks[i]}");
        if (_debuggerPresent())
            return LoopCheckStep.Sleep;
        if (_traceCount > 3)
        {
            _log("[Shutdown] endless loop or serious lag detected");
            return LoopCheckStep.Shutdown;
        }
        if (_traceCount != 0)
        {
            _log($"[Trace Count {(int)_traceCount}] endless loop or serious lag detected [updatetime-{(int)dwDiff},lastprocesstime-{(int)_stuckTick}]");
        }
        else
        {
            _stuckTick = dwTick;
            _threshold = TraceThreshold;
            _log($"[Startup] endless loop or serious lag detected [updatetime-{(int)dwDiff},lastprocesstime-{(int)dwTick}]");
        }
        _lastStuckTick = _stuckTick;
        _traceTime = _tickCount();
        Util.Diagnostics.AssertFail("EndlessLoopChecker: the main loop has not turned");
        ++_traceCount;
        return LoopCheckStep.Sleep;
    }

    /// <summary>GameServer_StartEndlessLoopChecker: the thread at priority below normal.</summary>
    public void Start()
    {
        _run = true;
        _thread = new Thread(Run) { IsBackground = true, Name = "EndlessLoopChecker", Priority = ThreadPriority.BelowNormal };
        _thread.Start();
    }

    /// <summary>OnShutdown: the thread ends after its current pass (g_bGameServerWatchdogRun = 0).</summary>
    public void Stop()
    {
        _run = false;
        _thread = null;
    }

    /// <summary>True while the thread runs (an exit then is not the normal end).</summary>
    public bool IsRunning => _run;

    private void Run()
    {
        while (_run)
        {
            switch (Step())
            {
                case LoopCheckStep.CheckAgain:
                    continue;
                case LoopCheckStep.Shutdown:
                    DumpAndExit();
                    return;
            }
            Thread.Sleep(1000);
        }
    }

    // userdump\userdump.exe SR_GameServer.exe, wait until it ended, exit(0). A missing dump tool
    // only skips the dump.
    private static void DumpAndExit()
    {
        try
        {
            using Process? dump = Process.Start(new ProcessStartInfo(Path.Combine("userdump", "userdump.exe"), "SR_GameServer.exe")
            {
                UseShellExecute = true,
            });
            dump?.WaitForExit();
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or FileNotFoundException)
        {
        }
        Environment.Exit(0);
    }
}
