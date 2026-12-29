using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Ai;

/// <summary>
/// AI_NEST_SLOT: the spawn state of one nest of a hive in one layer of a game world (the original
/// fills it in sub_54BBF0 and gives it a delay in AI::CNest::BindSlot).
/// </summary>
public sealed class NestSlot
{
    /// <summary>+00: the AI tick of the last spawn or restart.</summary>
    public uint LastTime;
    /// <summary>+04: the delay after it in ms (without the part the rate takes off).</summary>
    public uint Delay;
    /// <summary>+08: the monsters of the nest alive.</summary>
    public uint Count;
    /// <summary>+0C: the hive's spawn rate (the percent of the delay taken off).</summary>
    public float Rate;
    /// <summary>+10: the part of the delay the rate took off.</summary>
    public uint RateDelay;
    /// <summary>+14: the nest's Type is 0 (only such nests spawn in the normal step).</summary>
    public bool NoRespawnType = true;
    /// <summary>+18: the nest's Respawn.</summary>
    public uint Respawn = 1;
    /// <summary>+1C: the nest's MaxTotalCount; one less per spawn of a nest without respawn (read signed).</summary>
    public uint MaxTotalCount;

    /// <summary>
    /// AI::NestSlot_SetDelay (sub_560380): a random delay of min .. max seconds in ms (rand() / 32767
    /// as a float); the slot's rate (percent) of it is kept apart, the rest is the delay (returned).
    /// </summary>
    public uint SetDelay(uint dwMin, uint dwMax)
    {
        uint dwFrom = unchecked(dwMin * 1000);
        uint dwTo = unchecked(dwMax * 1000);
        uint dwDelay;
        if (dwTo > dwFrom)
        {
            float fRandom = (float)(Random.Shared.Next(0x8000) / 32767.0);
            dwDelay = unchecked((uint)(long)(fRandom * (double)(dwTo - dwFrom)) + dwFrom);
        }
        else
        {
            dwDelay = dwFrom;
        }
        uint dwRateDelay = unchecked((uint)(long)(Rate * (double)dwDelay / 100.0));
        RateDelay = dwRateDelay;
        Delay = unchecked(dwDelay - dwRateDelay);
        return Delay;
    }

    /// <summary>AI::NestSlot_IncCount (sub_560DC0): one monster more (asserted at the limit); the count.</summary>
    public uint IncCount()
    {
        if (Count == uint.MaxValue)
            Diagnostics.AssertFail("NestSlot_IncCount");
        else
            ++Count;
        return Count;
    }

    /// <summary>AI::NestSlot_DecCount (sub_560DF0): one monster less (asserted at 0); the count.</summary>
    public uint DecCount()
    {
        if (Count == 0)
            Diagnostics.AssertFail("NestSlot_DecCount");
        else
            --Count;
        return Count;
    }

    /// <summary>AI::NestSlot_OnSpawnFailed (sub_560E10): the slot restarts now with half the delay (1 s at least).</summary>
    public void OnSpawnFailed(uint dwTick)
    {
        Delay >>= 1;
        LastTime = dwTick;
        if (Delay <= 1000)
            Delay = 1000;
    }
}

/// <summary>
/// AI_HIVE_SLOT: the spawn state of one hive in one layer of a game world (the hive's index into
/// <see cref="World.GameWorldLayer.HiveSlots"/>).
/// </summary>
public sealed class HiveSlot
{
    private readonly uint[] _pcHistory = new uint[2];

    /// <summary>sub_54A800: everything 0 but the last step, the AI tick.</summary>
    public HiveSlot(uint dwTick, int nNests)
    {
        LastStep = dwTick;
        Nests = new NestSlot[nNests];
        for (int i = 0; i < nNests; ++i)
            Nests[i] = new NestSlot();
    }

    /// <summary>+00 .. +0C: the player samples of CAIHive::OnSchedule (two averaged into the history).</summary>
    public uint PCSum, PCSamples, PCAverage, PCHistIndex;
    /// <summary>+10: the two last averages.</summary>
    public uint[] PCHistory => _pcHistory;
    /// <summary>+18: one per nest of the hive (the nest's index).</summary>
    public NestSlot[] Nests { get; }
    /// <summary>+28: the AI tick of the last spawn step.</summary>
    public uint LastStep;
    /// <summary>+2C: the average players.</summary>
    public uint PCCount;
    /// <summary>+30: the monsters of the hive alive.</summary>
    public uint Spawned;
    /// <summary>+34 dw34: the monsters of the hive killed in the layer (the trigger condition MONSTER_HIVE_KILL counts them).</summary>
    public uint KillCount;
    /// <summary>+38: the rate the nest slots have.</summary>
    public float SpawnRate;
    /// <summary>+3C: the only nest that spawns (OverwriteMaxTotalCount 1); null: all of them.</summary>
    public Nest? SpawnNest;

    /// <summary>HiveSlot_IncSpawned: one monster more (asserted at the limit).</summary>
    public void IncSpawned()
    {
        if (Spawned == uint.MaxValue)
            Diagnostics.AssertFail("HiveSlot_IncSpawned");
        else
            ++Spawned;
    }
}
