using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Objects;

/// <summary>
/// The relation of two players and the player's attack rule (GObjPC.cpp, GObjPC_2.cpp): the
/// relation groups, the common group of two players, whether one may attack the other in it, and
/// CGObjPC::CheckAttackableDefault.
/// </summary>
/// <remarks>
/// The COS (Phase 6), the trader against hunter rule (CheckTraderAgainstHunter: noted, it needs the
/// game's trade scale) and the siege worlds are not ported yet: a player has no COS, and no
/// siege runs, so their branches are not taken. The flag world and arena relations go to their
/// managers.
/// The self-defence map +0x2030 is <see cref="PKPartners"/> (PlayerCharacter.Damage.cs); its 1 s
/// countdown comes with slice c step 4.
/// </remarks>
public sealed partial class PlayerCharacter
{
    /// <summary>
    /// The shard is a teenage shard (CMainProcess::m_ShardInfo.bTeenage == 1; set when the player
    /// enters the world).
    /// </summary>
    public bool TeenageShard { get; internal set; }

    /// <summary>The entries of the self-defence map +0x2030 (m_map2030, see <see cref="PKPartners"/>).</summary>
    public int SelfDefenceCount => _pkPartners.Count;

    /// <summary>CGObjPC::IsMap2030Total1 (sub_4F14D0): the countdowns of the self-defence map add up to 1.</summary>
    public bool IsSelfDefenceTotal1()
    {
        int nTotal = 0;
        foreach (int nCount in _pkPartners.Values)
            nTotal += nCount;
        return nTotal == 1;
    }

    /// <summary>CGObjPC::IsInFreeBattleTeam (GItemEquip.cpp): a team 1 .. 5.</summary>
    public bool IsInFreeBattleTeam => FreeBattleTeam is > 0 and <= 5;

    /// <summary>
    /// CGObjPC::GetRelationMask (sub_4E2260): the relation groups: 0x10 always, 8 in a guild with
    /// byte +0x44, 4 outside job state 4, 2 in a free battle team; 1 in a siege world of a guild in
    /// a siege, 0x20 in a flag world match 10 s after the flag world's start, 0x40 in an arena whose
    /// slot time is over. <paramref name="dwLast"/> is the last group set.
    /// </summary>
    /// <remarks>
    /// The managers are those of the player's map (none without a map); the siege group needs the
    /// game of the map's world manager (<see cref="World.Siege.SiegeFortressManager.IsInSiege"/>).
    /// </remarks>
    public byte GetRelationMask(out uint dwLast)
    {
        byte byMask = 0x10;
        dwLast = 0x10;
        if (Guild != null && GuildHostileCount > 0)
        {
            byMask = 0x18;
            dwLast = 8;
        }
        if (GetJobState() != 4)
        {
            byMask |= 4;
            dwLast = 4;
        }
        if (IsInFreeBattleTeam)
        {
            byMask |= 2;
            dwLast = 2;
        }
        if (Map?.Worlds is { } worlds)
        {
            if (worlds.FindWorld(WorldID) is World.Siege.SiegeGameWorld && Guild is { } guild
                && worlds.Game?.Siege.IsInSiege(guild.GetID()) == true)
            {
                byMask |= 1;
                dwLast = 1;
            }
            uint dwWorldLayer = WorldID | (uint)LayerID << 16;
            if (unchecked(worlds.FlagWorlds.TickBase + 10000) <= worlds.FlagWorlds.TickCount && worlds.FlagWorlds.HasWorld(dwWorldLayer))
            {
                byMask |= 0x20;
                dwLast = 0x20;
            }
            if (worlds.BattleArenas.IsArenaSlotTimeOver(dwWorldLayer))
            {
                byMask |= 0x40;
                dwLast = 0x40;
            }
        }
        return byMask;
    }

    /// <summary>
    /// CGObjPC::GetCommonRelation (sub_4E2730): the first group both masks share in the order 1,
    /// 0x20, 0x40, 2, 4, 8 (8 also needs a guild war with <paramref name="other"/>'s guild or the
    /// same guild), else 0x10.
    /// </summary>
    public int GetCommonRelation(byte byMaskA, byte byMaskB, PlayerCharacter other)
    {
        if ((byMaskA & 1) != 0 && (byMaskB & 1) != 0)
            return 1;
        if ((byMaskA & 0x20) != 0 && (byMaskB & 0x20) != 0)
            return 0x20;
        if ((byMaskA & 0x40) != 0 && (byMaskB & 0x40) != 0)
            return 0x40;
        if ((byMaskA & 2) != 0 && (byMaskB & 2) != 0)
            return 2;
        if ((byMaskA & 4) != 0 && (byMaskB & 4) != 0)
            return 4;
        if ((byMaskA & 8) != 0 && (byMaskB & 8) != 0 && Guild is { } guild)
        {
            if (guild.FindHostileEntry(other.GuildID) != null || GuildID == other.GuildID)
                return 8;
        }
        return 0x10;
    }

    /// <summary>
    /// CGObjPC::CanAttackInRelation (sub_4E23E0): the player may attack <paramref name="other"/> in
    /// the group: 2 the free battle rule, 4 job enemies, 0x10 (PK) both from level 20 (with
    /// <paramref name="nFlag"/> 1: one has self-defence entries or the PK state 2; else the other's
    /// PK state is 2); another group allows it.
    /// </summary>
    public bool CanAttackInRelation(int nRelation, PlayerCharacter other, int nFlag)
    {
        switch (nRelation)
        {
            case 2:
                return CanDamageByAbnormal(other, false);
            case 4:
                return IsJobEnemyOf(other);
            case 8:
                return IsHostileGuild(other, this);
            case 0x10:
                if (Level < 20 || other.Level < 20)
                    return false;
                if (nFlag != 1)
                    return other.PKState == 2;
                if (SelfDefenceCount != 0 || PKState == 2 || other.SelfDefenceCount != 0)
                    return true;
                return other.PKState == 2;
            case 0x20:
                return Map?.Worlds.FlagWorlds.AreEnemies(other, this) ?? false;
            case 0x40:
                return Map?.Worlds.BattleArenas.AreEnemies(other, this) ?? false;
            default:
                return true;
        }
    }

    /// <summary>
    /// CGObjPC::IsHostileTo (sub_4E2200, the skill area searches): the last relation groups of the
    /// two players differ, or <paramref name="other"/> may attack this player in their common group
    /// (flag 1).
    /// </summary>
    public bool IsHostileTo(PlayerCharacter other)
    {
        byte byMaskA = other.GetRelationMask(out uint dwLastA);
        byte byMaskB = GetRelationMask(out uint dwLastB);
        int nRelation = other.GetCommonRelation(byMaskA, byMaskB, this);
        if (dwLastA != dwLastB)
            return true;
        return other.CanAttackInRelation(nRelation, this, 1);
    }

    /// <summary>
    /// CGObjPC::CanDamageByAbnormal (0x4EB320): both in a free battle team, of different teams or
    /// one of team 5 (not one party unless <paramref name="bIgnoreParty"/>).
    /// </summary>
    public bool CanDamageByAbnormal(CharacterObject? other, bool bIgnoreParty)
    {
        if (other is not PlayerCharacter otherPC)
            return false;
        if (!bIgnoreParty && Party != null && PartyID == otherPC.PartyID)
            return false;
        byte byTeam = FreeBattleTeam, byOtherTeam = otherPC.FreeBattleTeam;
        if (byTeam == 0 || byOtherTeam == 0)
            return false;
        return byTeam != byOtherTeam || byTeam == 5 || byOtherTeam == 5;
    }

    /// <summary>
    /// CGObjPC::IsJobEnemyOf (sub_4EB620): a hunter (3) against a thief (2), a thief against a
    /// hunter or trader (1), a trader against a thief; false against a character that is not a player.
    /// </summary>
    public bool IsJobEnemyOf(CharacterObject other)
    {
        if (other is not PlayerCharacter)
            return false;
        byte byJob = GetJobState(), byOtherJob = other.GetJobState();
        return byJob switch
        {
            3 => byOtherJob == 2,
            2 => byOtherJob is 3 or 1,
            1 => byOtherJob == 2,
            _ => false,
        };
    }

    /// <summary>
    /// CGObjPC::CallController8 (sub_4EB590): the world context controller's slot 8, the lawful
    /// target rule of the world (<see cref="IsLawfulTargetDefault"/> in the normal worlds).
    /// </summary>
    internal bool IsLawfulTarget(CharacterObject target) => Controller.IsLawfulTarget(this, target);

    /// <summary>
    /// CGObjPC::vf403 (0x52B6D0, the plain world's controller slot 8): both from level 20 and not the
    /// own COS; a monster, an attacker of the target, a murderer (PK state 2) or a job enemy.
    /// </summary>
    internal bool IsLawfulTargetDefault(CharacterObject target)
    {
        if (Level < 20 || target.Level < 20 || target == this)
            return false;
        if (target.IsMonster)
            return true;
        if (target is PlayerCharacter pc && (pc.SelfDefenceCount != 0 || pc.PKState == 2))
            return true;
        return IsJobEnemyOf(target);
    }

    /// <summary>
    /// CheckTraderAgainstHunter (sub_52B760, GObjPC_2.cpp:341): a hunter (job state 2) may not
    /// attack a trader (1) of safe trade status 1 and trade scale level 1 at most who carries trade
    /// goods (0x3024), nor such a trader a hunter (0x3006).
    /// </summary>
    /// <remarks>
    /// The trade scale level needs the game's trade scale: the game of the player's map
    /// (<see cref="GameObject.Map"/>'s world manager); a player outside a map passes the scale test.
    /// </remarks>
    private static bool CheckTraderAgainstHunter(PlayerCharacter target, PlayerCharacter pc, out ushort wError)
    {
        wError = 0;
        Game? game = pc.Map?.Worlds?.Game;
        if (pc.GetJobState() == 2 && target.GetJobState() == 1)
        {
            if (target.CosMgr.CartHasTradeItem && target.GetSafeTradeStatus() == 1
                && (game == null || target.GetTradeScaleLevel(game) <= 1))
                return Refuse(out wError, 0x3024);
        }
        else if (pc.GetJobState() == 1 && target.GetJobState() == 2 && pc.CosMgr.CartHasTradeItem
                 && pc.GetSafeTradeStatus() == 1 && (game == null || pc.GetTradeScaleLevel(game) <= 1))
        {
            return Refuse(out wError, 0x3006);
        }
        return true;
    }


    /// <summary>
    /// CGObjPC::CheckAttackableDefault (vf394, GObjPC_2.cpp): a player target (a COS stands for its
    /// owner) passes the character rule, then: not itself (0x3006), both in regions (0x3009) of a
    /// battle field (0x3018), not a party member (0x3022), not with one self-defence entry (0x3009);
    /// the free battle rule allows; the trader / hunter rule; a hostile guild (at war) allows; the teenage shard refuses (0x3025);
    /// job enemies allow; with flag 2 a non-murderer may not hit a PK-state-1 player; the controller
    /// rule (vf403) and a self-defence entry allow; with flag 1 refused; then level 20 of both
    /// (0x3016 / 0x3017), the penalty points (200000, 0x3015) and the daily PK (15, 0x3014). Plain NPCs
    /// refuse (0x3006); other characters that are not monsters refuse unless they are siege
    /// structures or objects; monsters by the job state (traders and the PK state 3 spare the hunter
    /// monsters, hunters the thief monsters, state 4 both).
    /// </summary>
    public override bool CheckAttackableDefault(CharacterObject? target, int nFlags, out ushort wError)
    {
        if (target == null)
        {
            wError = 0x3006;
            return false;
        }
        if (!base.CheckAttackableDefault(target, nFlags, out wError))
            return false;
        if (target is PlayerCharacter pc)
        {
            if (target == this)
                return Refuse(out wError, 0x3006);
            if (Region?.Ref is not { } myRegion || pc.Region?.Ref is not { } theirRegion)
                return Refuse(out wError, 0x3009);
            if (myRegion.IsBattleField == 0 || theirRegion.IsBattleField == 0)
                return Refuse(out wError, 0x3018);
            if (Party != null && PartyID == pc.PartyID)
                return Refuse(out wError, 0x3022);
            if (pc.IsSelfDefenceTotal1())
                return Refuse(out wError, 0x3009);
            if (CanDamageByAbnormal(pc, false))
                return true;
            if (!CheckTraderAgainstHunter(pc, this, out wError))
                return false;
            if (IsHostileGuild(pc, this))
                return true;
            if (TeenageShard)
                return Refuse(out wError, 0x3025);
            if (IsJobEnemyOf(pc))
                return true;
            if ((nFlags & 2) != 0 && PKState == 0 && pc.PKState == 1)
                return false;
            if (IsLawfulTarget(pc))
            {
                if (_jobModeCountdown != 0 && IsJobEnemyOf(pc))
                    return Refuse(out wError, 0x3019);
                return true;
            }
            if ((nFlags & 1) != 0)
                return false;
            if (Level < 20)
                return Refuse(out wError, 0x3016);
            if (pc.Level < 20)
                return Refuse(out wError, 0x3017);
            if (Record.PKPenaltyPoint >= 200000)
                return Refuse(out wError, 0x3015);
            if (unchecked((sbyte)Record.DailyPK) >= 15)
                return Refuse(out wError, 0x3014);
            return true;
        }
        if (target.IsNpcNpc)
            return Refuse(out wError, 0x3006);
        if (!target.IsMonster)
            return Refuse(out wError, 0x3006);
        bool bThief = RefTypeID.Is(target.TypeID, 1, 1, 2, 1, 2);
        bool bHunter = RefTypeID.Is(target.TypeID, 1, 1, 2, 1, 3);
        switch (GetJobState())
        {
            case 1:
            case 3:
                return !bHunter || Refuse(out wError, 0x3006);
            case 2:
                return !bThief || Refuse(out wError, 0x3006);
            case 4:
                return !(bThief || bHunter) || Refuse(out wError, 0x3006);
            default:
                return true;
        }
    }

    private static bool Refuse(out ushort wError, ushort wValue)
    {
        wError = wValue;
        return false;
    }
}
