using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Skills;

/// <summary>
/// One hit on one target (Skill::sSingleHitResult): the kind (0 hit, 2 blocked, 4 knocked down, 5
/// knocked back, 7 the shield, 8 none; 0x80 the target died), the flags (1 / 2 normal / critical,
/// 4, 8, 0x10, 0x20), the damage, the states and the new place of a knocked target.
/// </summary>
public sealed class SkillSingleHit
{
    /// <summary>+05 the kind.</summary>
    public byte Kind;
    /// <summary>+06 the flags.</summary>
    public byte Flags;
    /// <summary>+08 the abnormal states of the hit.</summary>
    public uint States;
    /// <summary>+0C the region of a knocked target.</summary>
    public ushort RegionID;
    /// <summary>+0E the position of a knocked target.</summary>
    public int X, Y, Z;
    /// <summary>+1A what the shield has left.</summary>
    public ushort ShieldLeft;
    /// <summary>+1C.</summary>
    public ushort Shield1C;
    /// <summary>+20 the damage (24 bits on the wire).</summary>
    public uint Damage;
    /// <summary>+24 the magical part.</summary>
    public uint MagDamage;
    /// <summary>+28 the physical part.</summary>
    public uint PhyDamage;

    /// <summary>
    /// sub_5855F0: the kind; the flags with the damage (flags | damage &lt;&lt; 8); kind 7 the shield
    /// values; kinds 0 / 4 / 5 the states; kinds 4 / 5 the place (kind 4 once, as the original).
    /// </summary>
    public void Write(Msg msg)
    {
        msg.WriteByte(Kind);
        int nBaseKind = Kind & 0x7F;
        uint dwValue = Flags | (Damage << 8);
        if (nBaseKind == 7)
        {
            msg.WriteUInt32(dwValue).WriteUInt16(ShieldLeft).WriteUInt16(Shield1C);
            return;
        }
        if (nBaseKind is 0 or 5 or 4)
        {
            msg.WriteUInt32(dwValue).WriteUInt32(States);
            if (nBaseKind == 4)
            {
                WritePlace(msg);
                return;
            }
        }
        if (nBaseKind == 5)
            WritePlace(msg);
    }

    private void WritePlace(Msg msg) => msg.WriteUInt16(RegionID).WriteInt32(X).WriteInt32(Y).WriteInt32(Z);
}

/// <summary>The hits on one target (Skill::sTargetHitResult): the target and its hits.</summary>
public sealed class SkillTargetHit
{
    /// <summary>The game ID of the target.</summary>
    public uint TargetID;
    /// <summary>The hits ('mc' of them).</summary>
    public List<SkillSingleHit> Hits { get; } = [];

    /// <summary>sub_5856D0: the target, then every hit.</summary>
    public void Write(Msg msg)
    {
        msg.WriteUInt32(TargetID);
        foreach (SkillSingleHit hit in Hits)
            hit.Write(msg);
    }
}

/// <summary>
/// The result of an attack (Skill::sHitResult): the hits per target and the hits of each target.
/// sSkillActorData::HitTargets fills it (slice c step 3).
/// </summary>
public sealed class SkillHitResult
{
    /// <summary>+05 the hits per target ('mc' kind 2: its +4).</summary>
    public byte HitCount;
    /// <summary>The targets.</summary>
    public List<SkillTargetHit> Targets { get; } = [];

    /// <summary>sub_585730: the hit count, the target count and every target.</summary>
    public void Write(Msg msg)
    {
        msg.WriteByte(HitCount).WriteByte(unchecked((byte)Targets.Count));
        foreach (SkillTargetHit target in Targets)
            target.Write(msg);
    }
}
