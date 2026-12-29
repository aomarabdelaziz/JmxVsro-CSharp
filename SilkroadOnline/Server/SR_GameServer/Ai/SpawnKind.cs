using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Ai;

/// <summary>
/// The spawn kind of a monster (the rarity byte a nest gives it): the low nibble the class
/// (1 champion, 3 unique, 4 giant, ...), the high nibble the type (1 a party monster).
/// </summary>
public static class SpawnKind
{
    /// <summary>
    /// AI::NestSpawnKind_GetFactor (sub_560600): the HP factor of the kind: the high nibble 1
    /// multiplies by 10; the class 1 by 2, 4 by 20, 5 by 100, 6 by 4, 7 by 30, others by 1. A high
    /// nibble above 1 asserts (and counts 1).
    /// </summary>
    public static double GetFactor(byte byKind)
    {
        double dFactor = 1.0;
        int nHigh = byKind >> 4;
        if (nHigh != 0)
        {
            if (nHigh == 1)
                dFactor = 10.0;
            else
                Diagnostics.AssertFail("AI::NestSpawnKind_GetFactor: kind " + byKind);
        }
        return (byKind & 0x0F) switch
        {
            1 => dFactor + dFactor,
            4 => dFactor * 20.0,
            5 => dFactor * 100.0,
            6 => dFactor * 4.0,
            7 => dFactor * 30.0,
            _ => dFactor,
        };
    }

    /// <summary>
    /// The narrowing of CGameWorld::SpawnObject (vf06) by the level of the reference: up to level
    /// 10 a giant (4) becomes a champion (1); below level 40 the cases fall through as the
    /// binary's jump table does (the masks keep the class nibble).
    /// </summary>
    public static byte Narrow(byte byKind, byte byLevel)
    {
        if (byLevel <= 10 && (byKind & 0x0F) == 4)
            byKind = (byte)((byKind & 0xF1) | 1);
        switch (byLevel / 10)
        {
            case 0:
                byKind &= 0x0F;
                goto case 1;
            case 1:
                if ((byKind & 0x0F) != 0)
                    byKind &= 0x0F;
                goto case 2;
            case 2:
                if ((byKind & 0x0F) != 0 && (byKind & 0x0F) != 1)
                    byKind &= 0x0F;
                goto case 3;
            case 3:
                if ((byKind & 0x0F) != 0 && (byKind & 0x0F) != 1 && (byKind & 0x0F) != 4 && (byKind & 0x0F) != 6)
                    byKind &= 0x0F;
                break;
        }
        return byKind;
    }
}
