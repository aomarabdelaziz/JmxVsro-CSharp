namespace JmxVsro.GameServer.Objects.Abnormal;

/// <summary>
/// One abnormal state (Skill::sAbnormalStatus, 0x60 bytes, GObjPC_MsgHandler.h) and, for the slot
/// of a character's manager, the fields of sGCharAbnormalStatus (+0x60 .. +0x6C: active, cured,
/// refreshed, the start and last tick, the lost caster).
/// </summary>
/// <remarks>
/// A hit makes the description (SkillEngine.States.cs: ApplyAbnormalStates) and the manager copies
/// it into its slot (<see cref="CopyFrom"/>, the original's memcpy of the 0x60 bytes). The
/// generic fields keep the names of their offsets: their meaning depends on the status.
/// </remarks>
public sealed class AbnormalStatus
{
    /// <summary>+05 the status index (0 .. 31).</summary>
    public byte Index;
    /// <summary>+06 1: the mask is one of 0x3F; 2: one of 0x17FEFC0; else 0 (SetIndex).</summary>
    public byte Kind;
    /// <summary>+08 g_adwAbnormalStatusMask[Index].</summary>
    public uint Mask;
    /// <summary>+0C the duration (ms).</summary>
    public uint Duration;
    /// <summary>+10 the ms between two ticks ('puls', else 2000; status 11 reads it).</summary>
    public uint Interval;
    /// <summary>+14 the chance of the state.</summary>
    public uint Dw14;
    /// <summary>+18 the level (the level states).</summary>
    public byte Level;
    /// <summary>+1A the amount of a resist state; compared before the level when it is set.</summary>
    public ushort Level2;
    /// <summary>+1C the damage of status 24 ('tb').</summary>
    public uint Dw1C;
    /// <summary>+20 the burn factor (1.0).</summary>
    public float F20;
    /// <summary>+24 the burn value of the level (g_adwBurnValueByLevel).</summary>
    public ushort W24;
    /// <summary>+28 the value of 'es' (status 3: the percent the parameter 9 loses).</summary>
    public uint Dw28;
    /// <summary>+2C the value of 'cshp' / 'csmp' (statuses 21 / 22: the recovery rate lost).</summary>
    public uint Dw2C;
    /// <summary>+30 the HP / MP a tick of statuses 21 / 22 consumes.</summary>
    public ushort W30;
    /// <summary>+34 a value of the level states (17 / 18 / 21 / 22).</summary>
    public uint Dw34;
    /// <summary>+38 a value of the level states (4 the poison damage, 11, 19, 20, 21, 22).</summary>
    public uint Dw38;
    /// <summary>+3C the value of status 10 (parameter 183).</summary>
    public uint Dw3C;
    /// <summary>+40 the defence percent status 11 takes.</summary>
    public uint Dw40;
    /// <summary>+44 the value of status 15 (parameter 169).</summary>
    public uint Dw44;
    /// <summary>+48 the percent status 13 takes from parameter 11.</summary>
    public uint Dw48;
    /// <summary>+4C the game ID of the character that caused the state.</summary>
    public uint CasterID;
    /// <summary>+50 the game ID of the character that has it.</summary>
    public uint Dw50;
    /// <summary>+54 the TypeID of the caster.</summary>
    public ushort W54;
    /// <summary>+58 the JID of a player caster (0 otherwise).</summary>
    public uint Dw58;
    /// <summary>+5C the PvP value of a player caster on a player (CGObjPC::GetAbnormalPvPValue).</summary>
    public uint PvPValue;

    /// <summary>sGCharAbnormalStatus +60 byActive.</summary>
    public bool Active;
    /// <summary>+61 byCured: ended by a cure (true) instead of by time.</summary>
    public bool Cured;
    /// <summary>+62 byRefreshed: replaced by a stronger one while active.</summary>
    public bool Refreshed;
    /// <summary>+64 dwStartTick.</summary>
    public uint StartTick;
    /// <summary>+68 dwLastTick: the last tick of a ticking state.</summary>
    public uint LastTick;
    /// <summary>+6C byCasterLost: the caster died or left (no kill credit).</summary>
    public bool CasterLost;

    /// <summary>
    /// g_adwAbnormalStatusMask (0xC63EC8, sTargetHitResult.cpp): the mask bit of each status;
    /// statuses 2 and 3 have each other's bit.
    /// </summary>
    public static ReadOnlySpan<uint> Masks =>
    [
        0x00000001, 0x00000002, 0x00000008, 0x00000004,
        0x00000010, 0x00000020, 0x00000040, 0x00000080,
        0x00000100, 0x00000200, 0x00000400, 0x00000800,
        0x00001000, 0x00002000, 0x00004000, 0x00008000,
        0x00010000, 0x00020000, 0x00040000, 0x00080000,
        0x00100000, 0x00200000, 0x00400000, 0x00800000,
        0x01000000, 0x02000000, 0x04000000, 0x08000000,
        0x10000000, 0x20000000, 0x40000000, 0x80000000,
    ];

    /// <summary>Skill::sAbnormalStatus::SetIndex (0x5AA450): the index, its mask and the kind of the mask.</summary>
    public void SetIndex(byte byIndex)
    {
        Index = byIndex;
        uint dwMask = Masks[byIndex];
        Mask = dwMask;
        Kind = 0;
        if ((dwMask & 0x3F) != 0)
            Kind = 1;
        else if ((dwMask & 0x17FEFC0) != 0)
            Kind = 2;
    }

    /// <summary>
    /// The memcpy of CGCharAbnormalStatusMgr::AddStatus (sub_4A4270): every field of the 0x60-byte
    /// description (not the slot's own fields).
    /// </summary>
    public void CopyFrom(AbnormalStatus other)
    {
        Index = other.Index;
        Kind = other.Kind;
        Mask = other.Mask;
        Duration = other.Duration;
        Interval = other.Interval;
        Dw14 = other.Dw14;
        Level = other.Level;
        Level2 = other.Level2;
        Dw1C = other.Dw1C;
        F20 = other.F20;
        W24 = other.W24;
        Dw28 = other.Dw28;
        Dw2C = other.Dw2C;
        W30 = other.W30;
        Dw34 = other.Dw34;
        Dw38 = other.Dw38;
        Dw3C = other.Dw3C;
        Dw40 = other.Dw40;
        Dw44 = other.Dw44;
        Dw48 = other.Dw48;
        CasterID = other.CasterID;
        Dw50 = other.Dw50;
        W54 = other.W54;
        Dw58 = other.Dw58;
        PvPValue = other.PvPValue;
    }
}
