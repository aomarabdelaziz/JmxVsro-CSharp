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

/// <summary>
/// The hits on one target (Skill::sTargetHitResult): the target, the rates the hits rolled
/// against, the sums of the hits and what happens to the target when the result is applied (the
/// move of a knock, the motion, the death).
/// </summary>
public sealed class SkillTargetHit
{
    /// <summary>+05 the damage kind (GetDamageKind: 0 the formulae, 1 the 'msch' transformation, 2 a fixed damage monster, 3 a siege target, 4 a weapon of type 0x8000).</summary>
    public byte DamageKind;
    /// <summary>+08 the game ID of the target.</summary>
    public uint TargetID;
    /// <summary>+0C the attack (critical) rate.</summary>
    public byte AttackRate;
    /// <summary>+0D 'ko' [1].</summary>
    public byte Knockdown;
    /// <summary>+0E the block rate.</summary>
    public byte BlockRate;
    /// <summary>+0F 'ck' [0]: the rate of an instant kill.</summary>
    public byte Critical;
    /// <summary>+10 the hits of the target's shield (the result of the shield, not the target).</summary>
    public bool ShieldHit;
    /// <summary>+14 the blocked hits.</summary>
    public byte Blocked;
    /// <summary>+15 the hits that landed.</summary>
    public byte HitsLanded;
    /// <summary>+18 the damage of all hits.</summary>
    public uint Damage;
    /// <summary>+1C the threat.</summary>
    public uint Threat;
    /// <summary>+20 the abnormal states of the second skill.</summary>
    public uint States;
    /// <summary>+24 the target moves to <see cref="RegionID"/> / <see cref="Position"/>.</summary>
    public bool Moves;
    /// <summary>+28 the region of the new place.</summary>
    public ushort RegionID;
    /// <summary>+2C the new place.</summary>
    public System.Numerics.Vector3 Position;
    /// <summary>+38 the target's cast is updated (UpdateCast).</summary>
    public bool UpdateCast;
    /// <summary>+3C the target's motion changes (<see cref="MoveKind"/>, <see cref="NextMotion"/>, <see cref="MoveTime"/>).</summary>
    public bool SetsMotion;
    /// <summary>+40 the target dies: the damage taken is all its HP.</summary>
    public bool Dies;
    /// <summary>+44 the motion: 8 knocked down, 16 knocked back.</summary>
    public byte MoveKind;
    /// <summary>+45 the motion after the move time.</summary>
    public byte NextMotion;
    /// <summary>+48 the seconds of the motion.</summary>
    public float MoveTime;
    /// <summary>+54 a player's attack that does not use body mode 1 killed a living target (the Hwan roll).</summary>
    public bool KilledLiving;
    /// <summary>+70 pDamageReturn: the 'dmgr' / 'bldr' damage going back to the attacker (ApplyDefenderBuffs), null for none.</summary>
    public SkillDamageReturn? DamageReturn;
    /// <summary>+74 pLinkShare: the 'lkdr' shares going to the caster of the target's link, null for none.</summary>
    public SkillDamageReturn? LinkShare;
    /// <summary>+78 pPartySplit: the 'lkdd' split over the target's party members, null for none.</summary>
    public SkillDamageReturn? PartySplit;
    /// <summary>The hits ('mc' of them).</summary>
    public List<SkillSingleHit> Hits { get; } = [];
    /// <summary>listStatus: the abnormal states the hits give (NewStatus, sub_597950), added by ApplyStatus.</summary>
    public List<Objects.Abnormal.AbnormalStatus> Statuses { get; } = [];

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
/// <see cref="SkillEngine"/>'s HitTargets fills it.
/// </summary>
public sealed class SkillHitResult
{
    /// <summary>+05 the hits per target ('mc' kind 2: its +4).</summary>
    public byte HitCount;
    /// <summary>+06 the hits that were not blocked (the berserk roll of the caster).</summary>
    public byte Hit;
    /// <summary>The targets.</summary>
    public List<SkillTargetHit> Targets { get; } = [];

    /// <summary>sHitResult::NewTarget (sub_597A00): a new target at the end.</summary>
    public SkillTargetHit NewTarget()
    {
        SkillTargetHit target = new();
        Targets.Add(target);
        return target;
    }

    /// <summary>sub_585730: the hit count, the target count and every target.</summary>
    public void Write(Msg msg)
    {
        msg.WriteByte(HitCount).WriteByte(unchecked((byte)Targets.Count));
        foreach (SkillTargetHit target in Targets)
            target.Write(msg);
    }
}
