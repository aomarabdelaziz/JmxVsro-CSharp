using JmxVsro.BSLib.Util;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Schedules;
using JmxVsro.GameServer.Servers;
using JmxVsro.GameServer.Timing;
using JmxVsro.GameServer.Util;
using JmxVsro.GameServer.World;

namespace JmxVsro.GameServer;

/// <summary>
/// The game (CGame, Game.cpp; CMainProcess + 0x400D0): the owner of the world, its objects and
/// the game timers. It is built by the services and runs on the main process thread only:
/// <see cref="Initialize"/> once at start-up (on the overlap task, before the loop runs the game),
/// <see cref="Update"/> from every pass of the main loop.
/// </summary>
/// <remarks>
/// The original's Initialize builds every subsystem in one function. The port keeps that order;
/// the steps of the subsystems of later phases (PLAN.md) are marked where they go.
/// </remarks>
public sealed partial class Game
{
    /// <summary>m_fFrameTime: the length of a game frame (1/30 s).</summary>
    public const float DefaultFrameTime = 0.033333335f;

    private readonly GameServices _services;
    private readonly Func<uint> _tickCount;
    private float _updateElapsed;     // g_fGameUpdateElapsed
    private float _slowElapsed;       // g_fGameSlowElapsed
    private int _queryCount;          // g_lQueryCount
    private uint _secondElapsed;      // g_dwGameSecondElapsed
    private uint _lastSecondTick;     // OnTimer_1s s_dwLastTick
    private uint _queryCountSum;      // g_dwQueryCountSum
    private uint _queryCountSeconds;  // g_dwQueryCountSeconds
    private readonly uint[] _queryCountHistory = new uint[10];
    private int _queryCountSlot;

    /// <summary>CGame::ctor (frame time 1/30 s, 30 FPS).</summary>
    public Game(GameServices services) : this(services, static () => (uint)Environment.TickCount64)
    {
    }

    /// <summary>A game on the given tick source (tests).</summary>
    internal Game(GameServices services, Func<uint> tickCount)
    {
        _services = services;
        _tickCount = tickCount;
        Time = new GameTime(tickCount);
        _lastSecondTick = tickCount();
        Worlds.TickSource = tickCount;
        Map = new GameMap(services.RefData, Worlds, () => SelfServerIndex);
        Schedules = new GameScheduleExecutor(this);
        Map.EventZoneHandler = OnEventZoneObject;
        Worlds.Game = this;
        ShardManagerSender = msg => services.HasMain && services.Main.SendToShardManager(msg);
    }

    private readonly List<ushort> _onlineGameServers = [];

    /// <summary>GetTickCount on the game's tick source.</summary>
    public uint TickCount => _tickCount();

    /// <summary>
    /// CMainProcess::SendToShardManager for the game's handlers: the main process's session to
    /// the shard manager (false without a main process or a session). Tests replace it.
    /// </summary>
    public Func<Msg, bool> ShardManagerSender { get; set; }

    /// <summary>+0010 m_Time: the clock of the world.</summary>
    public GameTime Time { get; }
    /// <summary>The source of the local time (GetLocalTime; tests set a fixed one).</summary>
    public Func<DateTime> LocalNow { get; set; } = static () => DateTime.Now;
    /// <summary>m_LocalTime: the local time of the last 10 minute timer (the day change).</summary>
    public DateTime LocalTime { get; private set; }
    /// <summary>+0118 m_NameFilter: the abuse filter of the names (AbuseFilter.txt).</summary>
    public StringCheck NameFilter { get; } = new();
    /// <summary>+2200 m_Timer: the game timers.</summary>
    public ScheduledCallbacker Timers { get; } = new();
    /// <summary>The game schedule jobs (g_GameScheduleExecutor).</summary>
    public GameScheduleExecutor Schedules { get; }
    /// <summary>The game worlds (CGameWorldMgr, g_pGameWorldMgr).</summary>
    public GameWorldManager Worlds { get; } = new();
    /// <summary>+004C m_Map: the navigation mesh, the world maps and their regions.</summary>
    public GameMap Map { get; }
    /// <summary>m_vecGameServer: the other game servers of the shard that run.</summary>
    public IReadOnlyList<ushort> OnlineGameServers => _onlineGameServers;
    /// <summary>The period of the weather timer (0 without regions).</summary>
    public uint WeatherPeriod { get; private set; }
    /// <summary>The positions of the game servers of the farm (g_mapShardGameServerIndex).</summary>
    public GameServerIndex ServerIndex { get; } = new();
    /// <summary>g_wGameServerIndex: the position of this server.</summary>
    public byte SelfServerIndex { get; internal set; }
    /// <summary>m_fFrameTime: the length of a frame in seconds.</summary>
    public float FrameTime { get; private set; } = DefaultFrameTime;
    /// <summary>m_nFPS.</summary>
    public int Fps { get; private set; } = 30;
    /// <summary>m_fFrameElapsed: the time of the frame in progress.</summary>
    public float FrameElapsed { get; private set; }
    /// <summary>The object update of a frame (g_dwUpdateAverage, "Game Update").</summary>
    public TickStat UpdateStat { get; } = new();
    /// <summary>The message pump of a frame (g_dwMsgAverage, "Msg Dispatch").</summary>
    public TickStat MsgStat { get; } = new();
    /// <summary>The slow pass (g_SlowPassStat).</summary>
    public TickStat SlowPassStat { get; } = new();
    /// <summary>g_dwQueryCountShown ("DBQuery Count"): slot 0 of the ring of the 10 s query counts.</summary>
    public uint QueryCountShown { get; private set; }
    /// <summary>The frames run since the start (not in the original; the GUI shows it).</summary>
    public long FrameCount { get; private set; }

    /// <summary>g_lQueryCount++: a DB query was run (any thread).</summary>
    public void CountQuery() => Interlocked.Increment(ref _queryCount);

    /// <summary>
    /// The game locales of the LOCALE key (InitializeGame): the language of the name filter. The
    /// order differs from <see cref="ServerCommon.Shard.ShardLocale"/> (English 4, Vietnam 5 here).
    /// </summary>
    public static int? ParseLocale(string? locale)
    {
        if (locale == null)
            return 0;
        if (Is(locale, "LOCALE_CHINA"))
            return 1;
        if (Is(locale, "LOCALE_KOREA"))
            return 0;
        if (Is(locale, "LOCALE_TAIWAN"))
            return 2;
        if (Is(locale, "LOCALE_JAPAN"))
            return 3;
        if (Is(locale, "LOCALE_ENGLISH"))
            return 4;
        if (Is(locale, "LOCALE_VIETNAM"))
            return 5;
        return null;

        static bool Is(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// InitializeGame (CGame::Initialize): the clock, the locale and the abuse filter, the game
    /// server positions, the rates, the frame time, then the subsystems and the timers. False
    /// (with the log line or message box of the original) at the first failure.
    /// </summary>
    public bool Initialize()
    {
        Time.Start();
        LocalTime = DateTime.Now;

        string? locale = ServerGlobals.FindExtraValue("LOCALE");
        int? nLocale = ParseLocale(locale);
        if (nLocale == null)
        {
            Diagnostics.MessageBox($"Unknown Locale Info!!! [{locale}]");
            return false;
        }
        NameFilter.Language = nLocale.Value;
        string filter = Directory.GetCurrentDirectory() + "\\AbuseFilter.txt";
        if (!NameFilter.LoadFromFile(filter))
        {
            Diagnostics.MessageBox("Can't find AbuseFilter.txt !!!");
            return false;
        }

        ServerIndex.CollectFromArchitecture();
        SelfServerIndex = ServerIndex.GetIndex(ServerArch.SelfBody?.Id ?? 0);
        // GameInit_ParamDefs: the parameter definitions are a static table (ParamDefs).
        _services.Config.Load(ServerGlobals.FindExtraValue);
        // Not in the original (the key is in its binary): the key of the silk answers' MD5.
        _services.Billing.SilkDataHashKey = ServerGlobals.FindExtraValue("SilkDataHashKey") ?? string.Empty;
        // The object count dump flag of the frame window and the 10 MB player data buffer of
        // the original have nothing to set here.
        FrameTime = DefaultFrameTime;
        Fps = 30;
        SpecialSpawns.Initialize(_services.RefData, _services.Config.WinterEvent2009);

        // Phase 2: the object factory (m_GObjFactory.Create, "Failed To Create Obj Factory").
        if (!Siege.Initialize())
        {
            Diagnostics.Log(LogFlags.Warning, "Initialize Siege Fortress Manager Failed");
            return false;
        }
        Diagnostics.Log(LogFlags.Notify, "Siege Fortress Manager is successfully initialized");
        if (!Worlds.Initialize(_services.RefData, ServerIndex, ServerArch.SelfBody?.Id ?? 0))
        {
            Diagnostics.Log(LogFlags.Fatal, "Initialize GameWorld Failed!!");
            return false;
        }
        Siege.BindWorlds();                     // the fortresses of the siege worlds (CGameWorldMgr::Initialize)
        Diagnostics.Log(LogFlags.Notify, "GameWorld Instance Manager initialized");
        if (!LoadInitialResources(Path.Combine(ServerGlobals.ModuleDir, "Data")))
        {
            Diagnostics.Log(LogFlags.Fatal, "Failed To Load Initial Resource");
            return false;
        }
        Diagnostics.Log(LogFlags.Notify, "Initial Resources are successfully loaded");
        // OverlappedMsgManager_Create: the original's initializer is a folded "return TRUE"; nothing to create.
        RegisterWeatherTimer();

        Timers.Add(1000, OnTimer1s);
        Timers.Add(300, OnTimerAI);
        Timers.Add(600000, OnTimer10Min);
        Timers.Add(300, OnTimerGameWorld);
        Timers.Add(10000, OnTimerGuildWar);
        Diagnostics.Log(LogFlags.Notify, "Scheduled Jobs are successfully registered");

        _ = Skills;                             // SkillSystem_Initialize
        Diagnostics.Log(LogFlags.Notify, "Skill System is successfully initialized");
        _services.GMLevels.Init();
        Diagnostics.Log(LogFlags.Notify, "Security Manager is successfully initialized");
        _ = Parties;                            // GetSingleton_CPartyManager
        Diagnostics.Log(LogFlags.Notify, "Party Manager is successfully created");
        _ = Stalls;                             // GetSingleton_CFMarketManager
        Diagnostics.Log(LogFlags.Notify, "FMarket Manager is successfully created");
        Guilds.Load();                          // GetSingleton_CGuildManager()->Load()
        Diagnostics.Log(LogFlags.Notify, "Guild Manager is successfully created");
        TrainingCamps.Load();
        Diagnostics.Log(LogFlags.Notify, "Training Camp Manager is successfully created");
        InitializeSilkmall();
        // InitializeMonitors (the four MonitorGraph counters) has no C# monitor graph to feed; its log
        // line is kept. The quest manager follows it.
        Diagnostics.Log(LogFlags.Notify, "Server Monitors are successfully initialized");
        InitializeQuests();
        Siege.OnGameWorldsCreated();
        Diagnostics.Log(LogFlags.Notify, "Siege Fortress Manager initialized After CreateGameWorld");
        // The town guard (Game.cpp:3525), then the schedule jobs (Game.cpp:3546).
        CreateTownGuard();
        if (!Schedules.Initialize(Config.EnableScheduleJobLogFatal))
            return false;

        // The other game servers of the shard that run already.
        if (ServerArch.SelfBody is { } self && ServerArch.Bodies is { } bodies)
        {
            foreach (ServerBody body in bodies)
            {
                if (body.Shard == self.Shard && body.State == 5 && body != self)
                {
                    OnGameServerUp(body.Id);
                    Map.SetGameServerOnline(body.Id, true);
                }
            }
        }

        // The flag world manager while the shard's flag event is on; the battle arena manager's
        // Initialize is a folded "return TRUE".
        if (_services.HasMain && _services.Main.ShardInfo.FlagEvent == 1 && !Worlds.FlagWorlds.Initialize(_services.RefData))
        {
            Diagnostics.Log(LogFlags.FatalToFile, "Check!! Failed to initialize flag world manager");
            return false;
        }

        Diagnostics.Log(LogFlags.Notify, "InitializeGame() Succeeded!");
        // GameInit_60C6C0: the trade scale limits, then the server event middleman.
        TradeScale.Load(_services.RefData);
        return InitializeServerEvents();
    }

    /// <summary>
    /// sub_413670 (CGame::LoadInitialResources): the map of the data folder, the structures and
    /// the AI, with the log lines of the original.
    /// </summary>
    internal bool LoadInitialResources(string dataRoot)
    {
        if (!Map.Initialize(dataRoot))
        {
            Diagnostics.Log(LogFlags.Fatal, "Failed to initialize Map");
            return false;
        }
        Diagnostics.Log(LogFlags.Notify, "Successfully Map Initialized !!!");
        if (!InitializeStructures())
        {
            Diagnostics.Log(LogFlags.Fatal, "Failed to initialize Buildings");
            return false;
        }
        Diagnostics.Log(LogFlags.Notify, "All Structures are Initialized !!!");
        if (!InitializeAI())
        {
            Diagnostics.Log(0x2000000, "Failed to initialize Game AI");
            return false;
        }
        Diagnostics.Log(LogFlags.Notify, "Successfully A.I. System Initialized !!!");
        return true;
    }

    /// <summary>
    /// The weather (time) timer of InitializeGame: 600000 ms shared by the active regions of world
    /// 1, between 1 and 120 s; without regions "there is no region loaded!!!!".
    /// </summary>
    internal void RegisterWeatherTimer()
    {
        int nRegions = Map.CountActiveRegions();
        if (nRegions <= 0)
        {
            Diagnostics.Log(LogFlags.Fatal, "there is no region loaded!!!!");
            return;
        }
        uint dwInterval = (uint)(600000 / nRegions);
        if (dwInterval < 1000)
            dwInterval = 1000;
        else if (dwInterval >= 120000)
            dwInterval = 120000;
        WeatherPeriod = dwInterval;
        Timers.Add(dwInterval, OnTimerWeather);
    }

    /// <summary>sub_414250: the next region of world 1 gets the game time (CMap::OnTimeChanged).</summary>
    private void OnTimerWeather() => Map.OnTimeChanged(Time);

    /// <summary>
    /// sub_413840 (CGame::Update): the elapsed seconds clamped to 0..1 are added to the frame; a
    /// frame runs once the frame time is reached (the objects, the timers), the slow pass once
    /// the frame time reaches the average cost of a frame or every 3 s.
    /// </summary>
    public void Update(float fElapsed)
    {
        if (fElapsed == 0.0f)
            return;
        if (fElapsed < 0.0f)
            fElapsed = 0.0f;
        else if (!(1.0f > fElapsed))
            fElapsed = 1.0f;

        _updateElapsed += fElapsed;
        _slowElapsed += fElapsed;
        float fFrame = fElapsed + FrameElapsed;
        FrameElapsed = fFrame;
        if (!(FrameTime > fFrame))
        {
            FrameElapsed = fFrame - FrameTime;
            ++FrameCount;
            UpdateObjects();
            Caravans.UpdateAll(this, _updateElapsed);
            // The display window draws from the GUI page here.
            Timers.Tick(unchecked((uint)(int)(_updateElapsed * 1000.0)));
            Schedules.TickAllJobs();
            _updateElapsed = 0.0f;
        }

        if ((int)(FrameTime * 1000.0) >= (int)(UpdateStat.Average + SlowPassStat.Average) || _slowElapsed >= 3.0f)
        {
            SlowPassStat.Begin(_tickCount());
            UpdateSlow();
            SlowPassStat.End(_tickCount());
            _slowElapsed = 0.0f;
        }
    }

    /// <summary>
    /// sub_413B30: the network messages of the players, the update of the players, the skill
    /// objects, the event daemons and the structures, timed into <see cref="MsgStat"/> and
    /// <see cref="UpdateStat"/>: the packets of every player (<see cref="PumpCommands"/>), then the
    /// update of every player (its movers and schedules); the players that left are taken out after
    /// each pass; then the NPCs and monsters (<see cref="UpdateNpcs"/>), the skill objects
    /// (<see cref="UpdateSkillObjects"/>) and the event daemons
    /// (UpdateLinkedObjects&lt;CGEventDaemon&gt;: <see cref="ServerEvents.EventDaemonManager.Update"/>
    /// with the elapsed milliseconds truncated).
    /// </summary>
    /// <remarks>
    /// The original's last loop updates the structures (UpdateLinkedObjects&lt;CGObjStruct&gt;:
    /// CGObj::Update decays one in life state 2, life state 3 removes it). A structure's life state
    /// is only ever set by its spawn (1) here, so that loop has nothing to do and is left out.
    /// </remarks>
    private void UpdateObjects()
    {
        MsgStat.Begin(_tickCount());
        foreach (PlayerCharacter player in _playersByJID.Values)
            PumpCommands(player);
        RemoveDisconnectedPlayers();
        MsgStat.End(_tickCount());
        UpdateStat.Begin(_tickCount());
        uint dwNow = _tickCount();
        foreach (PlayerCharacter player in _playersByJID.Values)
        {
            player.Update(_updateElapsed, dwNow, this);
            RunPendingTeleport(player);
            if (player.TakeLogoutDue())
                FinishLogout(player);
        }
        RemoveDisconnectedPlayers();
        UpdateNpcs(_updateElapsed);
        UpdateSkillObjects();
        EventDaemons.Update(this, unchecked((uint)(long)(_updateElapsed * 1000.0)));
        UpdateStat.End(_tickCount());
    }

    /// <summary>sub_4140B0: the clock, the items on the ground (<see cref="UpdateItems"/>), the quest timers (CQuestManager::Update).</summary>
    private void UpdateSlow()
    {
        float fElapsed = _slowElapsed;
        Time.Restart();
        Time.Advance();
        UpdateItems(fElapsed);
        _quests?.Update();
    }

    /// <summary>
    /// sub_414140: the stale lobby entries, the query count of every second (into the
    /// ring every 10 s), the overlapped jobs.
    /// </summary>
    private void OnTimer1s()
    {
        uint dwNow = _tickCount();
        uint dwElapsed = unchecked(dwNow - _lastSecondTick);
        _services.Lobby?.RemoveStalePlayers((float)(dwElapsed / 1000.0));
        _secondElapsed += dwElapsed;
        if (_secondElapsed >= 1000)
        {
            _queryCountSum += unchecked((uint)Interlocked.Exchange(ref _queryCount, 0));
            if (++_queryCountSeconds >= 10)
                StoreQueryCounts();
            _secondElapsed -= 1000;
        }
        _lastSecondTick = dwNow;
        Transactions.Update();
    }

    /// <summary>sub_41D370: the count of the 10 s goes into the ring; the shown value is slot 0 of the ring.</summary>
    private void StoreQueryCounts()
    {
        _queryCountHistory[_queryCountSlot] = _queryCountSum;
        _queryCountSum = 0;
        _queryCountSeconds = 0;
        _queryCountSlot = (_queryCountSlot + 1) % 10;
        QueryCountShown = _queryCountHistory[0];
    }

    /// <summary>0x414100: the AI pass (CGameAI::Update), once it is initialised.</summary>
    private void OnTimerAI()
    {
        if (_aiInitialized)
            AI.Update();
    }

    /// <summary>
    /// sub_413FB0: the quotation stocks of every town NPC with quotations
    /// (<see cref="Objects.Npc.NpcNpcObject.UpdateQuotationStock"/>) and, on a new day, every player's day change (<see cref="PlayerCharacter.OnDayChanged"/>).
    /// </summary>
    private void OnTimer10Min()
    {
        foreach (Objects.Npc.NpcNpcObject npc in _townNpcs)
        {
            if (npc.HasQuotations)
                npc.UpdateQuotationStock(this);
        }
        DateTime previous = LocalTime;
        LocalTime = DateTime.Now;
        if (previous.Day != LocalTime.Day)
        {
            foreach (PlayerCharacter player in _playersByJID.Values.ToArray())
                player.OnDayChanged(this);
        }
    }

    /// <summary>0x414120: the game worlds.</summary>
    private void OnTimerGameWorld() => Worlds.Update(this);

    /// <summary>
    /// MainTimer_BroadcastGuildWarState (CGame::OnTimer_GuildWar, 0x41af40): the association
    /// reputations are asked of the shard manager (CAssociationReputationMgr::BroadcastState).
    /// </summary>
    private void OnTimerGuildWar() => Worlds.Reputations.RequestState(this);

    /// <summary>sub_418060 (CGame::OnGameServerUp): another game server of the shard runs (one already listed asserts).</summary>
    public void OnGameServerUp(ushort wBodyID)
    {
        if (_onlineGameServers.Contains(wBodyID))
        {
            Diagnostics.AssertFail("CGame::OnGameServerUp: listed " + wBodyID);
            return;
        }
        _onlineGameServers.Add(wBodyID);
    }

    /// <summary>sub_418090 (CGame::OnGameServerDown): the first entry of the body is removed.</summary>
    public void OnGameServerDown(ushort wBodyID) => _onlineGameServers.Remove(wBodyID);

    /// <summary>
    /// CGame::Shutdown (sub_4129F0): the players are saved and every object removed
    /// (<see cref="ShutdownObjects"/>), then the map releases its regions and the training camps
    /// are cleared.
    /// </summary>
    /// <remarks>
    /// The original also clears its item map and the parameter definitions (g_mapParamDef); the
    /// port keeps neither as a global.
    /// </remarks>
    public void Shutdown()
    {
        ShutdownObjects();
        Map.Clear();
        _trainingCamps?.Clear();
    }

    /// <summary>
    /// sub_417A80: the shard manager is gone; every player is saved (BackupData (-1, 0)) and
    /// disconnected (reason 4); then the sieges hear of it (OnServerClosed) and the public instances
    /// are cleared (CPublicInstanceWorldMgr::Clear).
    /// </summary>
    public void OnShardManagerClosed()
    {
        foreach (PlayerCharacter player in _playersByJID.Values.ToArray())
        {
            _services.Saver?.Backup(player, PlayerCharacter.SaveParts.All);
            DisconnectPlayer(player, 4);
        }
        Siege.OnServerClosed();
        Worlds.PublicInstances.Clear();
    }

    /// <summary>
    /// sub_417B30: an agent server is gone; every player is saved (BackupData (-1, 0): all of them,
    /// as in the original, not only those of the agent server), its players are disconnected
    /// (reason 4), then the lobby drops the entries of the agent server.
    /// </summary>
    public void OnAgentServerClosed(ushort wAgentServerID)
    {
        List<PlayerCharacter> lost = [];
        foreach (PlayerCharacter player in _playersByJID.Values.ToArray())
        {
            _services.Saver?.Backup(player, PlayerCharacter.SaveParts.All);
            if (player.UserInfo?.AgentServerID == wAgentServerID)
                lost.Add(player);
        }
        Siege.OnServerClosed();
        Diagnostics.Log(LogFlags.Warning, "Disconnected to AgentServer, all user connections are closed!!");
        foreach (PlayerCharacter player in lost)
            DisconnectPlayer(player, 4);
        _services.Lobby?.OnAgentServerClosed(wAgentServerID);
    }
}
