using JmxVsro.ServerCommon.Util;

namespace JmxVsro.GameServer;

/// <summary>
/// The settings of the SR_GameServer block of Server.cfg (GameConfig_LoadRates 0x427050 and the
/// globals it sets: g_fExpRatio, g_fDropItemRatio, ...). One instance belongs to the services
/// instead of the globals; it is read once at start-up and then only read.
/// </summary>
public sealed class GameConfig
{
    /// <summary>g_fExpRatio: the exp of a player alone (ExpRatio, 1.0 .. 2.5).</summary>
    public float ExpRatio { get; private set; } = 1.0f;
    /// <summary>g_fExpRatio2: the exp in a party (ExpRatioParty, 1.0 .. 2.5).</summary>
    public float ExpRatioParty { get; private set; } = 1.0f;
    /// <summary>
    /// Both exp ratios at once (CGmaeSJ_EUBusinessEventUpdate sets g_fExpRatio / g_fExpRatio2 to 1.2
    /// while the European business event runs and to 1.0 at its end).
    /// </summary>
    internal void SetExpRatios(float fRatio)
    {
        ExpRatio = fRatio;
        ExpRatioParty = fRatio;
    }

    /// <summary>g_fDropItemRatio (DropItemRatio, 1.0 .. 3.0).</summary>
    public float DropItemRatio { get; private set; } = 1.0f;
    /// <summary>g_fDropGoldAmountCoef (DropGoldAmountCoef, 1.0 .. 2.5).</summary>
    public float DropGoldAmountCoef { get; private set; } = 1.0f;
    /// <summary>g_fHwanGainFactor (HwanGainFactor in percent, 1.0 .. 10.0; 100.0 when the key is missing).</summary>
    public float HwanGainFactor { get; private set; } = 100.0f;
    /// <summary>g_fMonsterAggroLinkDecreaseRatio (MONSTER_AGGRO_LINK_DECREASE_RATIO in percent; 0.5).</summary>
    public float MonsterAggroLinkDecreaseRatio { get; private set; } = 0.5f;
    /// <summary>g_bFormulaDebugMessage (ShowFormulaDetail 1).</summary>
    public bool FormulaDebugMessage { get; private set; }
    /// <summary>g_bDisplayWindowUpdate (ShowGameServerDisplay 1).</summary>
    public bool DisplayWindowUpdate { get; private set; }
    /// <summary>g_wGiantMonsterSpawnRatio (GiantMonster_SpawnRatio / 100; 14 when 0).</summary>
    public ushort GiantMonsterSpawnRatio { get; private set; } = 14;
    /// <summary>g_fPCSpeedRatio (PCSpeedRatio in percent, 1.0 .. 3.0).</summary>
    public float PCSpeedRatio { get; private set; } = 1.0f;
    /// <summary>g_bGObjCountEnabled: always 1 after loading.</summary>
    public bool GObjCountEnabled { get; private set; } = true;
    /// <summary>g_bWinterEvent2009 (WINTER_EVENT_2009 EVENT_ON).</summary>
    public bool WinterEvent2009 { get; private set; }
    /// <summary>g_fServerEventExpBonus: 0 after loading (the server event system sets it).</summary>
    public float ServerEventExpBonus { get; set; }
    /// <summary>g_fServerEventSPBonus: 0 after loading (the server event system sets it).</summary>
    public float ServerEventSPBonus { get; set; }
    /// <summary>g_bEnableScheduleJobLogFatal (EnableScheduleJobLogFatal 1 or more).</summary>
    public bool EnableScheduleJobLogFatal { get; private set; }
    /// <summary>SET_FEE_RATE: the text the open market manager parses (null without the key).</summary>
    public string? SetFeeRates { get; private set; }
    /// <summary>SELL_FEE_RATE: the text the open market manager parses (null without the key).</summary>
    public string? SellFeeRates { get; private set; }

    /// <summary>
    /// GameConfig_LoadRates (0x427050): the defaults, then every key of the block that is set,
    /// with the log lines of the original. <paramref name="find"/> is the value of a key of the
    /// SR_GameServer block (GameConfig_GetValue), null when the key is missing.
    /// </summary>
    public void Load(Func<string, string?> find)
    {
        ExpRatio = 1.0f;
        ExpRatioParty = 1.0f;
        DropItemRatio = 1.0f;
        DropGoldAmountCoef = 1.0f;
        HwanGainFactor = 100.0f;
        GObjCountEnabled = true;
        DisplayWindowUpdate = false;
        GiantMonsterSpawnRatio = 14;
        PCSpeedRatio = 1.0f;
        WinterEvent2009 = false;
        MonsterAggroLinkDecreaseRatio = 0.5f;

        MonsterAggroLinkDecreaseRatio = ReadPercent(find, "MONSTER_AGGRO_LINK_DECREASE_RATIO", MonsterAggroLinkDecreaseRatio);
        ExpRatio = LoadLoggedRate(find, "ExpRatio", ExpRatio, 2.5f, "Individual Exp Gain Ratio");
        ExpRatioParty = LoadLoggedRate(find, "ExpRatioParty", ExpRatioParty, 2.5f, "Party Exp Gain Ratio");
        DropItemRatio = LoadLoggedRate(find, "DropItemRatio", DropItemRatio, 3.0f, "Item Drop Ratio");
        DropGoldAmountCoef = LoadLoggedRate(find, "DropGoldAmountCoef", DropGoldAmountCoef, 2.5f, "Gold Drop Amount Factor");
        HwanGainFactor = LoadClampedRate(find, "HwanGainFactor", HwanGainFactor, 10.0f);

        if (find("ShowFormulaDetail") is { } formula)
            FormulaDebugMessage = ServerConfig.Atol(formula) == 1;
        if (find("ShowGameServerDisplay") is { } display)
            DisplayWindowUpdate = ServerConfig.Atol(display) == 1;
        PCSpeedRatio = LoadClampedRate(find, "PCSpeedRatio", PCSpeedRatio, 3.0f);
        if (find("GiantMonster_SpawnRatio") is { } giant)
            GiantMonsterSpawnRatio = unchecked((ushort)(int)(ServerConfig.Atol(giant) / 100.0));
        if (GiantMonsterSpawnRatio == 0)
            GiantMonsterSpawnRatio = 14;

        if (find("WINTER_EVENT_2009") is { } winter)
        {
            if (string.Equals(winter, "EVENT_ON", StringComparison.OrdinalIgnoreCase))
            {
                WinterEvent2009 = true;
                ServerCommonDiagnostics.LogPrintf(LogFlags.Fatal, "WINTER EVENT 2009 START");
            }
            else
            {
                ServerCommonDiagnostics.LogPrintf(LogFlags.Fatal, "WINTER EVENT 2009 STOP");
            }
        }
        else
        {
            ServerCommonDiagnostics.LogPrintf(LogFlags.Fatal, "There is no WINTER_EVENT_2009 info !!! is it ok?");
        }

        ServerEventSPBonus = 0.0f;
        ServerEventExpBonus = 0.0f;
        if (find("EnableScheduleJobLogFatal") is { } scheduleLog)
            EnableScheduleJobLogFatal = ServerConfig.Atol(scheduleLog) >= 1;
        SetFeeRates = find("SET_FEE_RATE");
        SellFeeRates = find("SELL_FEE_RATE");
    }

    // ReadPercent: the value of the key in percent (the int divided as a double); unchanged without the key.
    private static float ReadPercent(Func<string, string?> find, string key, float fValue) =>
        find(key) is { } text ? (float)(ServerConfig.Atol(text) / 100.0) : fValue;

    // LoadLoggedRate: below 1.0 it is 1.0 ("system default"), from the limit on the limit;
    // exactly 1.0 is logged as the default too.
    private static float LoadLoggedRate(Func<string, string?> find, string key, float fValue, float fLimit, string name)
    {
        fValue = ReadPercent(find, key, fValue);
        if (fValue < 1.0f)
        {
            ServerCommonDiagnostics.LogPrintf(LogFlags.Warning, name + ": system default");
            return 1.0f;
        }
        if (fValue >= fLimit)
        {
            fValue = fLimit;
        }
        else if (fValue == 1.0f)
        {
            ServerCommonDiagnostics.LogPrintf(LogFlags.Warning, name + ": system default");
            return fValue;
        }
        ServerCommonDiagnostics.LogPrintf(LogFlags.Warning, $"{name}: {(int)(fValue * 100.0)}");
        return fValue;
    }

    // LoadClampedRate: only clamped to 1.0 .. limit.
    private static float LoadClampedRate(Func<string, string?> find, string key, float fValue, float fLimit)
    {
        fValue = ReadPercent(find, key, fValue);
        if (fValue < 1.0f)
            return 1.0f;
        return fValue >= fLimit ? fLimit : fValue;
    }
}
