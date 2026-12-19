using OpenVSRO.ServerCommon.Reference;

namespace OpenVSRO.ShardManager.Worlds;

/// <summary>The weathers of a climate (CLIMATE_*).</summary>
public static class Weather
{
    public const byte None = 0;
    public const byte Clear = 1;
    public const byte Rain = 2;
    public const byte Snow = 3;
}

/// <summary>
/// The weather of the regions of one _RefClimate row (CClimate, Climate.cpp; 0x38 bytes). It
/// walks from its current weather and amount toward a target that is rolled again once per
/// change cycle. The tick (g_ClimateTick) and the random numbers come from the manager.
/// </summary>
public sealed class Climate
{
    private readonly ClimateManager _manager;
    private RefClimate _ref = null!;

    /// <summary>CClimate::ctor (0x656a50): resets the shared tick.</summary>
    public Climate(ClimateManager manager)
    {
        _manager = manager;
        manager.Tick = 0;
    }

    /// <summary>+4 the row.</summary>
    public RefClimate Ref => _ref;
    /// <summary>The row's Division, clamped to 1..60 (the original writes it back into the row).</summary>
    public byte Division { get; private set; }
    /// <summary>The row's Duration, clamped to 30000..1800000 ms (the original writes it back into the row).</summary>
    public int Duration { get; private set; }
    /// <summary>+8 12600000 / Division.</summary>
    public uint ChangeCycle { get; private set; }
    /// <summary>+C the tick of the next roll.</summary>
    public uint NextChange { get; private set; }
    /// <summary>+10 the tick of the last step.</summary>
    public uint LastStep { get; private set; }
    /// <summary>+14 3000.</summary>
    public uint StepInterval { get; private set; }
    /// <summary>+18 the current weather.</summary>
    public byte WeatherKind { get; set; }
    /// <summary>+19 the current amount.</summary>
    public byte Amount { get; set; }
    /// <summary>+1A the target weather.</summary>
    public byte TargetWeather { get; set; }
    /// <summary>+1B the target amount.</summary>
    public byte TargetAmount { get; set; }
    /// <summary>+1C the tick the rolled weather started.</summary>
    public uint WeatherStart { get; private set; }
    /// <summary>+20 0: the weather stays.</summary>
    public uint WeatherDuration { get; private set; }
    /// <summary>+24 the amount per step.</summary>
    public byte StepAmount { get; private set; }
    /// <summary>+25 the step function (the weather stepped to; 0 none).</summary>
    public byte StepFunc { get; private set; } = Weather.Clear;

    /// <summary>CClimate::Init (0x656ad0): binds the row and clamps its Division and Duration.</summary>
    public void Init(RefClimate refClimate)
    {
        _ref = refClimate;
        if (refClimate.Division > 60)
            Diagnostics.AssertFail("CClimate::Init: Division");
        Division = refClimate.Division < 1 ? (byte)1 : refClimate.Division >= 60 ? (byte)60 : refClimate.Division;
        ChangeCycle = 12600000u / Division;
        uint dwTick = _manager.Tick;
        NextChange = dwTick + ChangeCycle;
        TargetWeather = refClimate.InitialWeather;
        WeatherKind = refClimate.InitialWeather;

        if ((uint)refClimate.Duration <= 30000)
            Diagnostics.AssertFail("CClimate::Init: Duration");
        uint dwDuration = (uint)refClimate.Duration;
        Duration = dwDuration < 30000 ? 30000 : dwDuration >= 1800000 ? 1800000 : (int)dwDuration;

        WeatherStart = dwTick;
        LastStep = dwTick;
        StepInterval = 3000;
        if (refClimate.InitialAmount != 0)
        {
            Amount = refClimate.InitialAmount;
            TargetAmount = refClimate.InitialAmount;
        }
        else
        {
            byte byAmount = (byte)(_manager.Rand() % 151 + 50);
            Amount = byAmount;
            TargetAmount = byAmount;
        }
    }

    // The amount per step: a tenth of the way to the target (through zero when the weather
    // changes), at least 1 and at most 51.
    private void SetStepToTarget()
    {
        int nDistance = WeatherKind == TargetWeather ? Math.Abs(Amount - TargetAmount) : Amount + TargetAmount;
        nDistance = nDistance < 10 ? 10 : nDistance >= 510 ? 510 : nDistance;
        StepAmount = (byte)(nDistance / 10);
    }

    /// <summary>
    /// CClimate::Update (0x656ba0): rolls a new target when the change cycle is over, falls back
    /// to the row's initial weather when the rolled weather has lasted its duration, then steps.
    /// True when the weather or amount changed.
    /// </summary>
    public bool Update()
    {
        if (_ref.ChangeWeather == 0)
            return false;
        uint dwNow = _manager.Tick;
        if (dwNow > NextChange)
        {
            RollWeather();
            dwNow = _manager.Tick;
        }
        if (WeatherKind == TargetWeather && Amount == TargetAmount)
        {
            if (WeatherStart > dwNow)
            {
                WeatherStart = 0;
                WeatherDuration = 0;
            }
            if (WeatherDuration == 0 || dwNow - WeatherStart <= WeatherDuration)
                return false;
            // The rolled weather is over: back to the row's initial weather.
            TargetWeather = _ref.InitialWeather;
            StepFunc = _ref.InitialWeather;
            TargetAmount = _ref.InitialAmount;
            WeatherDuration = 0;
            SetStepToTarget();
        }
        return StepFunc switch
        {
            Weather.Clear => StepTo(Weather.Clear),
            Weather.Rain => StepTo(Weather.Rain),
            Weather.Snow => StepTo(Weather.Snow),
            _ => false,
        };
    }

    /// <summary>CClimate::RollWeather (0x656c80): a new target weather and amount and its duration.</summary>
    public bool RollWeather()
    {
        uint dwNow = _manager.Tick;
        NextChange = dwNow + ChangeCycle;
        if (dwNow - WeatherStart < WeatherDuration)
            return false;
        WeatherStart = dwNow;

        byte byProbSnow = _ref.ProbSnow;
        int nProbSnowOrRain = _ref.ProbSnow + _ref.ProbRain;
        if (nProbSnowOrRain > 100)
            Diagnostics.AssertFail("CClimate::RollWeather: probabilities");
        TargetWeather = WeatherKind;
        TargetAmount = Amount;
        WeatherDuration = 0;

        byte byAmount;
        int nRoll = _manager.Rand() % 100 + 1;
        if (nRoll <= byProbSnow)
        {
            TargetWeather = Weather.Snow;
            StepFunc = Weather.Snow;
            int nAmount = _ref.Snowfall + _manager.Rand() % (_ref.SnowfallVariance + 1);
            byAmount = (byte)(nAmount > 255 ? 255 : nAmount);
        }
        else if (nRoll <= nProbSnowOrRain)
        {
            TargetWeather = Weather.Rain;
            StepFunc = Weather.Rain;
            int nAmount = _ref.Rainfall + _manager.Rand() % (_ref.RainfallVariance + 1);
            byAmount = (byte)(nAmount > 255 ? 255 : nAmount);
        }
        else
        {
            TargetWeather = Weather.Clear;
            StepFunc = Weather.Clear;
            byAmount = unchecked((byte)(_manager.Rand() % 51 - 106));     // 150..200
        }
        TargetAmount = byAmount;
        WeatherDuration = (uint)Duration + (uint)_manager.Rand() % ((uint)_ref.DurationVariance + 1);
        SetStepToTarget();
        return true;
    }

    /// <summary>CClimate::StepToClear / StepToRain / StepToSnow (0x656df0 / 0x656f30 / 0x656e90).</summary>
    private bool StepTo(byte byWeather)
    {
        if (WeatherKind == TargetWeather && Amount == TargetAmount)
            return false;
        uint dwNow = _manager.Tick;
        if (dwNow - LastStep < StepInterval)
            return false;
        LastStep = dwNow;

        byte byAmount = Amount;
        if (WeatherKind != byWeather)
        {
            // The other weather fades out first.
            Amount = byAmount < StepAmount ? (byte)0 : (byte)(byAmount - StepAmount);
            if (Amount == 0)
                WeatherKind = byWeather;
            return true;
        }
        byte byTarget = TargetAmount;
        if (byTarget >= byAmount)
        {
            if (byAmount + StepAmount < byTarget)
            {
                Amount = (byte)(byAmount + StepAmount);
                return true;
            }
        }
        else if (byAmount - StepAmount > byTarget)
        {
            Amount = (byte)(byAmount - StepAmount);
            return true;
        }
        Amount = byTarget;
        return true;
    }

    /// <summary>CClimate::WriteToMsg (0x656fe0): the row ID, the weather and the amount.</summary>
    public void WriteToMsg(Msg msg)
    {
        msg.WriteUInt32((uint)_ref.ID);
        msg.WriteByte(WeatherKind);
        msg.WriteByte(Amount);
    }
}

/// <summary>
/// The climates of the shard (CClimateManager, Climate.cpp; CMainProcess + 0x422F8): updated
/// every 10 s and the changed ones broadcast as 0x3809.
/// </summary>
public sealed class ClimateManager
{
    private readonly SortedDictionary<uint, Climate> _climates = [];
    private readonly Func<int> _rand;

    /// <summary>CClimateManager::ctor (0x657020): the tick reset. <paramref name="rand"/>: abs(rand()).</summary>
    public ClimateManager(Func<int>? rand = null)
    {
        _rand = rand ?? ServerGlobals.Rand;
        Tick = 0;
    }

    /// <summary>g_ClimateTick (0x858864): GetTickCount of the last <see cref="UpdateAll"/>.</summary>
    public uint Tick { get; set; }

    /// <summary>The climates by row ID.</summary>
    public IReadOnlyDictionary<uint, Climate> Climates => _climates;

    internal int Rand() => Math.Abs(_rand());

    /// <summary>CClimateManager::AddClimate (0x657160): a climate for the row; a second row of the ID asserts.</summary>
    public void AddClimate(RefClimate refClimate)
    {
        Climate climate = new(this);
        climate.Init(refClimate);
        if (!_climates.TryAdd((uint)refClimate.ID, climate))
            Diagnostics.AssertFail("CClimateManager::AddClimate: duplicate");
    }

    /// <summary>CClimateManager::Clear (0x657220).</summary>
    public void Clear() => _climates.Clear();

    /// <summary>
    /// CClimateManager::UpdateAll (0x6572d0): sets the tick, updates every climate and appends
    /// the changed ones (all of them with <paramref name="bForce"/>); returns their count.
    /// </summary>
    public int UpdateAll(List<Climate> changed, bool bForce, uint dwNow)
    {
        if (changed.Count != 0)
            Diagnostics.AssertFail("CClimateManager::UpdateAll: list not empty");
        Tick = dwNow;
        foreach (Climate climate in _climates.Values)
        {
            if (climate.Update() || bForce)
                changed.Add(climate);
        }
        return changed.Count;
    }
}
