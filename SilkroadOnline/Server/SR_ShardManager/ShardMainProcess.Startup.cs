using OpenVSRO.BSLib.DB;
using OpenVSRO.ServerCommon.Reference;
using OpenVSRO.ServerCommon.Shard;
using OpenVSRO.ShardManager.Protocol;
using OpenVSRO.ShardManager.Util;

namespace OpenVSRO.ShardManager;

// The configuration of the shard and the start of the game world (OnLocalDataInitialized).
public sealed partial class ShardMainProcess
{
    /// <summary>The task of the multi-farm billing checker (started here).</summary>
    public const uint TaskMultifarmBilling = 0x01000010;

    /// <summary>The value of a key of the module's block of Server.cfg (ServerConfig_GetValue 0x41ba10).</summary>
    public Func<string, string?> ConfigValue { get; init; } = ServerGlobals.FindExtraValue;

    // A 0/1 option ("1" or more is on).
    private byte ReadFlagOption(string key) => ConfigValue(key) is { } value && ServerConfig.Atol(value) >= 1 ? (byte)1 : (byte)0;

    /// <summary>
    /// CMainProcess::LoadLocaleConfig (0x40cb40): the shard information from Server.cfg (locale,
    /// crest FTP, billing URL, meter rate hours, OS time change, flag event, battle arena, server
    /// event system, schedule job log) with its log lines; with a locale the game servers get
    /// 0x3C06.
    /// </summary>
    public void LoadLocaleConfig()
    {
        ShardInfo info = ShardInfo;
        info.Teenage = 0;
        info.Locale = (int)ShardLocale.None;
        info.B05 = 0;

        string? value = ConfigValue("VIOLANCE_RESTRICT");
        if (value != null && ShardText.EqualsNoCase(value, "TEENAGE"))
        {
            info.Teenage = 1;
            Log.Printf(LogFlags.Fatal, "It is applied VIOLANCE_RESTRICT TEENAGE");
        }

        value = ConfigValue("LOCALE");
        if (value != null)
        {
            (ShardLocale locale, string? name) = value.ToUpperInvariant() switch
            {
                "LOCALE_KOREA" => (ShardLocale.Korea, "KOREA"),
                "LOCALE_CHINA" => (ShardLocale.China, "China"),
                "LOCALE_TAIWAN" => (ShardLocale.Taiwan, "Taiwan"),
                "LOCALE_JAPAN" => (ShardLocale.Japan, "Japan"),
                "LOCALE_VIETNAM" => (ShardLocale.Vietnam, "Vietnam"),
                "LOCALE_ENGLISH" => (ShardLocale.English, "English"),
                _ => (ShardLocale.None, null),
            };
            if (name != null)
            {
                info.Locale = (int)locale;
                Log.Printf(LogFlags.Fatal, $"Locale: {name}");
            }
            else
            {
                Log.Printf(LogFlags.Fatal, $"Locale: Unknown: {value}");
            }
        }
        else
        {
            Log.Printf(LogFlags.Fatal, "There is no locale info !!! is it ok?");
        }

        value = ConfigValue("CREST_FTP_URL");
        if (value != null)
        {
            info.CrestFtpUrl = value;
            Log.Printf(LogFlags.Warning, "CrestFtpUrl: guild/alliance crest ftp url was set");
        }
        else
        {
            Log.Printf(LogFlags.Fatal, "There is no guild crest ftp url info !!! is it ok?");
        }

        value = ConfigValue("BILLING_SERVER_URL");
        if (value != null)
        {
            info.BillingServerUrl = value;
            Log.Printf(LogFlags.Warning, "Billing Server was set");
        }
        else
        {
            Log.Printf(LogFlags.Fatal, "There is no billing server url info !!! is it ok?");
        }

        if (ConfigValue("HourForMeterRateLevelFirst") is { } first)
            info.MeterRateFirstHour = (byte)ServerConfig.Atol(first);
        if (ConfigValue("HourForMeterRateLevelSecond") is { } second)
            info.MeterRateSecondHour = (byte)ServerConfig.Atol(second);
        byte byFirst = info.MeterRateFirstHour;
        byte bySecond = info.MeterRateSecondHour;
        MeterRateConfig meterRate = _services.MeterRate;
        if (byFirst != 0 && bySecond != 0 && byFirst < 24 && bySecond < 24 && byFirst < bySecond)
        {
            meterRate.FirstHour = byFirst;
            meterRate.SecondHour = bySecond;
            Log.Printf(LogFlags.Warning, $"Meter Rate Sytem's FirstHour: {info.MeterRateFirstHour} SecondHour: {info.MeterRateSecondHour}");
        }
        else
        {
            info.MeterRateFirstHour = 3;
            info.MeterRateSecondHour = 5;
            meterRate.FirstHour = 3;
            meterRate.SecondHour = 5;
            Log.Printf(LogFlags.Warning, "Meter Rate Sytem's FirstHour: default(3) SecondHour: default(5)");
        }

        value = ConfigValue("OsTimeChangeState");
        if (value != null)
        {
            info.OsTimeChangeState = (uint)ServerConfig.Atol(value);
            Log.Printf(LogFlags.Warning, "Scheduler : Os Time Change ( By SMC - SR_Scheduler ) is possible !! ");
        }
        else
        {
            Log.Printf(LogFlags.Warning, "Scheduler : Os Time Change ( By SMC - SR_Scheduler ) is Impossible !!");
        }

        value = ConfigValue("FlagEvent");
        if (value != null)
        {
            info.FlagEvent = ServerConfig.Atol(value) >= 1 ? 1 : 0;
            Log.Printf(LogFlags.Warning, $"Flag event: {(info.FlagEvent != 0 ? "on" : "off")}");
        }
        else
        {
            info.FlagEvent = 0;
            Log.Printf(LogFlags.Warning, "Flag event: off");
        }

        info.BattleArenaFlags = 0;
        info.BattleArenaRandom = ReadFlagOption("BattleArenaRandom");
        if (info.BattleArenaRandom != 0)
            info.BattleArenaFlags |= 1;
        info.BattleArenaParty = ReadFlagOption("BattleArenaParty");
        if (info.BattleArenaParty != 0)
            info.BattleArenaFlags |= 2;
        info.BattleArenaGuild = ReadFlagOption("BattleArenaGuild");
        if (info.BattleArenaGuild != 0)
            info.BattleArenaFlags |= 4;
        info.BattleArenaJob = ReadFlagOption("BattleArenaJob");
        if (info.BattleArenaJob != 0)
            info.BattleArenaFlags |= 8;
        info.ArenaMatchOccupy = ReadFlagOption("ArenaMatchOccupy");
        info.ArenaMatchPoint = ReadFlagOption("ArenaMatchPoint");
        info.ArenaMatchFlag = ReadFlagOption("ArenaMatchFlag");

        value = ConfigValue("SERVER_EVENT_SYSTEM");
        if (value != null && ShardText.EqualsNoCase(value, "ON"))
        {
            info.ServerEventSystem = 1;
            Log.Printf(LogFlags.Warning, "Enable ServerEventSystem");
        }
        else
        {
            info.ServerEventSystem = 0;
            Log.Printf(LogFlags.Warning, "Disable ServerEventSystem");
        }

        if (ConfigValue("EnableScheduleJobLogFatal") is { } verbose)
            _services.ScheduleExecutor.VerboseLog = ServerConfig.Atol(verbose) >= 1;

        if (info.Locale != (int)ShardLocale.None)
        {
            Msg msg = new(ShardOpcodes.ShardInfo);
            info.Write(msg);
            BroadcastToAllGameServers(msg);
        }
    }

    /// <summary>The abuse filter language of a locale (InitGameWorld); -1 for an unknown locale.</summary>
    public static int FilterLanguageOf(int nLocale) => (ShardLocale)nLocale switch
    {
        ShardLocale.Korea => 0,
        ShardLocale.China => 1,
        ShardLocale.Taiwan => 2,
        ShardLocale.Japan => 3,
        ShardLocale.Vietnam => 5,
        ShardLocale.English => 4,
        _ => -1,
    };

    /// <summary>
    /// CMainProcess::InitGameWorld (0x40c4f0): configuration, the billing checker, the game
    /// server list, the climates, the timers, the abuse filter, the siege fortress and server
    /// event managers, the schedule jobs and the rent item check; the first failure ends it
    /// (its result is not checked by the caller).
    /// </summary>
    public void InitGameWorld()
    {
        LoadLocaleConfig();
        _services.BillingWeb.BaseUrl = ShardInfo.BillingServerUrl;
        if (NetEngine.Current is not { } engine || !engine.StartProactorWorkers(TaskMultifarmBilling, 1))
            return;
        CollectGameServerIDs();
        Climates.Tick = TickNow();
        foreach (RefClimate climate in _services.RefData.Climates.Values.OrderBy(c => (uint)c.ID))
            Climates.AddClimate(climate);

        Timers.Add(5000, TickUserTimeouts);
        Timers.Add(10000, TickClimate);
        Timers.Add(10000, TickVoteManager);
        Timers.Add(1000, TickGuildWarTimeouts);
        Timers.Add(60000, BroadcastGuildWarState);
        Timers.Add(1000, TickOverlappedJobMgr);
        Timers.Add(10000, TickGameWorldMgr);
        Timers.Add(60000, TickPartyMatchExpiry);
        Timers.Add(10000, FlushAssociationReputation);
        PlayTimeTick = TickNow();
        Timers.Add(60000, OnTickUserPlayTime);
        if (ShardInfo.ServerEventSystem == 1)
        {
            Timers.Add(300000, TickServerEventMgr);
            Timers.Add(10000, SyncServerEventRewardProgress);
        }

        int nLanguage = FilterLanguageOf(ShardInfo.Locale);
        if (nLanguage < 0)
        {
            Diagnostics.MessageBox($"Can't find associated locale setting from config!!![{ShardInfo.Locale}]");
            nLanguage = 4;
        }
        StringCheck.Language = nLanguage;
        string filterPath = Directory.GetCurrentDirectory() + "\\AbuseFilter.txt";
        if (!StringCheck.LoadFromFile(filterPath))
        {
            Diagnostics.MessageBox("Can't find AbuseFilter.txt !!!");
            return;
        }

        if (!_services.SiegeFortresses.Initialize())
        {
            Log.Printf(LogFlags.Fatal, "Failed To Initialize Siege Fortress Manager!");
            return;
        }
        if (ShardInfo.ServerEventSystem == 1 && !_services.ServerEvents.LoadFromDB())
        {
            Log.Printf(LogFlags.FatalToFile, "Failed to initialize server event manager!");
            return;
        }
        if (!_services.ScheduleExecutor.CreateJobList())
        {
            Log.Printf(LogFlags.FatalToFile, "Failed to initialize shard schedule job list");
            return;
        }
        if (_services.ScheduleExecutor.JobCount == 0)
            _services.ScheduleExecutor.RegisterDefaultJobs();

        int nRet = Database.ExecDirectWithReturnValue(_services.Db.Session, 6, "{?=CALL _ExistsServiceOffRentItem}", true, false, out long nResult);
        if ((nRet & ~1) != 0 && nRet != 100)
        {
            Diagnostics.AssertFail("CMainProcess::InitGameWorld: _ExistsServiceOffRentItem");
            Log.Printf(LogFlags.Fatal, "CALL _ExistsServiceOffRentItem Failed!!");
            return;
        }
        if ((int)nResult < 0)
            Diagnostics.MessageBox("Exists 'RentItem' on service turn off!! Item Service is wrong!!");
    }

    /// <summary>CMainProcess_CollectGameServerIDs (0x40c030): the game server positions from the body list.</summary>
    public void CollectGameServerIDs()
    {
        List<(ushort, string)> bodies = [];
        foreach (ServerBody body in ServerArch.Bodies ?? [])
            bodies.Add((body.Id, body.Module?.Name ?? string.Empty));
        GameServers.Collect(bodies);
    }
}
