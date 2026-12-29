using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.World.Controllers;

/// <summary>
/// CSiegeWorldContextController (SiegeWorldContextController.cpp, 0x605420 .. 0x605640; kind 3):
/// the controller of the fortress worlds (INS_FORT_*). The job mode is refused (0x18A2); the
/// select and IsFreeForJobMode forward as in the base. The siege slots of the characters
/// (IsEnemyInSiege 357, CheckAttackableInSiege 395, CGObjPC::vf404, DieInSiege 307,
/// TakeDamageInSiege 318, CGObjPC::vf416) are ported here by the kind of the character.
/// </summary>
/// <remarks>
/// The slots have no game: the fortress manager is set by
/// <see cref="Siege.SiegeFortressManager.BindWorlds"/> (without it no siege runs). Not ported
/// yet: vf402 (slot 4, no caller).
/// </remarks>
public class SiegeWorldContextController : WorldContextController
{
    /// <summary>The fortress manager of the game (the original's singleton); null until the worlds are bound.</summary>
    internal Siege.SiegeFortressManager? Siege { get; set; }

    private bool IsSiegeRunning => Siege?.IsSiegeRunning == true;

    /// <summary>CSiegeWorldContextController::vf01 (0x605420): 3.</summary>
    public override int Kind => 3;

    /// <summary>
    /// CSiegeWorldContextController::vf03 (0x605500): IsEnemyInSiege (slot 357). CGObjChar's is the
    /// default; CGObjMob's spares the siege structures and the objects of type 2; CGObjCOS's
    /// asserts a null target (false), else the default; the siege structures and objects have
    /// their own rules (<see cref="Objects.Siege.SiegeStructObject.IsEnemyInSiege"/>,
    /// <see cref="Objects.Siege.SiegeObject.IsEnemyInSiege"/>).
    /// </summary>
    public override bool IsEnemy(CharacterObject chr, CharacterObject? target, byte byFilter)
    {
        if (chr is Objects.Cos.CosObject && target == null)
        {
            Diagnostics.AssertFail("CGObjCOS::IsEnemyInSiege");
            return false;
        }
        if (Siege != null)
        {
            if (chr is Objects.Siege.SiegeStructObject siegeStruct)
                return siegeStruct.IsEnemyInSiege(Siege, target, byFilter);
            if (chr is Objects.Siege.SiegeObject siegeObject)
                return siegeObject.IsEnemyInSiege(Siege, target, byFilter);
        }
        if (chr.IsMonster && target != null && (target.IsSiegeStruct || target.IsSiegeObjectOfType(2)))
            return false;
        return base.IsEnemy(chr, target, byFilter);
    }

    /// <summary>
    /// CSiegeWorldContextController::vf05 (0x605540): CheckAttackableInSiege (slot 395): the
    /// player's rule (<see cref="CheckAttackableByPlayer"/>), the COS's rule (a player or COS target
    /// in sight, 0x3042, then its owner's rule), the siege structures' and objects' own rules; the
    /// monsters and the other characters keep slot 394.
    /// </summary>
    public override bool CheckAttackable(CharacterObject chr, CharacterObject? target, int nFlags, out ushort wError)
    {
        if (chr is PlayerCharacter pc)
            return CheckAttackableByPlayer(pc, target, nFlags, out wError);
        if (chr is Objects.Cos.CosObject cos)
            return CheckAttackableByCos(cos, target, nFlags, out wError);
        if (Siege != null && chr is Objects.Siege.SiegeStructObject siegeStruct)
            return siegeStruct.CheckAttackableInSiege(Siege, target, out wError);
        if (Siege != null && chr is Objects.Siege.SiegeObject siegeObject)
            return siegeObject.CheckAttackableInSiege(Siege, target, out wError);
        return base.CheckAttackable(chr, target, nFlags, out wError);
    }

    /// <summary>
    /// CGObjPC::CheckAttackableInSiege (vf395, GObjPC_2.cpp): without a siege the player's slot 394
    /// (a siege structure or object target: 0x3041); during a siege only in a fortress world (else
    /// refused without an error); a structure target (<see cref="CheckStructTarget"/>), an object
    /// target (<see cref="CheckObjectTarget"/>); a player target:
    /// the safe body modes (0x3020), the own alliance or guild (0x303C, also two players without a
    /// guild), the own party (0x3022), else attackable; a COS target: no owner (0x3042), the owner
    /// of the own guild or alliance (0x303C), out of sight (0x3042), else attackable. Other targets
    /// return true as the original's fall-through.
    /// </summary>
    /// <remarks>
    /// A null target keeps slot 394 (the original dereferences it).
    /// </remarks>
    private bool CheckAttackableByPlayer(PlayerCharacter pc, CharacterObject? target, int nFlags, out ushort wError)
    {
        if (target == null)
            return base.CheckAttackable(pc, target, nFlags, out wError);
        if (!IsSiegeRunning)
        {
            if (!target.IsSiegeStruct && !target.IsSiegeObject)
                return base.CheckAttackable(pc, target, nFlags, out wError);
            return Refuse(out wError, 0x3041);
        }
        wError = 0;
        if (Siege!.FindFortress(Siege.FortressIDOfWorld(pc.WorldID)) is not { } fortress)
            return false;
        if (target is Objects.Siege.SiegeStructObject siegeStruct && target.IsSiegeStruct)
            return CheckStructTarget(pc, siegeStruct, fortress, out wError);
        if (target is Objects.Siege.SiegeObject siegeObject && target.IsSiegeObject)
            return CheckObjectTarget(pc, siegeObject, out wError);
        if (target is PlayerCharacter other)
        {
            if (pc.BodyMode == 2 || other.BodyMode is 2 or 3 or 4)
                return Refuse(out wError, 0x3020);
            if (pc.AllianceID != 0 && pc.AllianceID == other.AllianceID)
                return Refuse(out wError, 0x303C);
            if (pc.GuildID == other.GuildID)
                return Refuse(out wError, 0x303C);
            if (pc.Party != null && pc.PartyID == other.PartyID)
                return Refuse(out wError, 0x3022);
            return true;
        }
        if (target is Objects.Cos.CosObject cos)
        {
            if (cos.Owner is not { } owner)
                return Refuse(out wError, 0x3042);
            if (owner.GuildID == pc.GuildID)
                return Refuse(out wError, 0x303C);
            if (pc.AllianceID != 0 && pc.AllianceID == owner.AllianceID)
                return Refuse(out wError, 0x303C);
            if (!Siege.CanSee(pc, target))
                return Refuse(out wError, 0x3042);
            return true;
        }
        return true;
    }

    // The siege structure branch of CGObjPC::CheckAttackableInSiege: only the basic attack
    // (0x3006); an owner guild (unknown: asserted, 0x3042): type 5 refuses its guild and alliance
    // (0x303E) and a level 0 structure (0x3044), type 3 one with a state (0x3042), the others the
    // guild and alliance (0x303F); the heart (type 1) only once the gates are down (+0C, 0x3040)
    // and the heart break time is over (CGameWorldMgr::Sub5F89E0, 0x3046).
    private bool CheckStructTarget(PlayerCharacter pc, Objects.Siege.SiegeStructObject target, Siege.SiegeFortress fortress, out ushort wError)
    {
        wError = 0;
        if (pc.BasicAttackSkillID != pc.SkillBlock.LastSkillID)
            return Refuse(out wError, 0x3006);
        if (target.OwnerGuildID != 0)
        {
            if (Siege!.Game.Guilds.FindGuild(target.OwnerGuildID) is not { } guild)
            {
                Diagnostics.AssertFail("CGObjPC::CheckAttackableInSiege: no owner guild");
                return Refuse(out wError, 0x3042);
            }
            if (target.IsSiegeStructOfType(5))
            {
                if (target.OwnerGuildID == pc.GuildID)
                    return Refuse(out wError, 0x303E);
                if (pc.AllianceID != 0 && pc.AllianceID == guild.AllianceIDChecked)
                    return Refuse(out wError, 0x303E);
                if (target.Level == 0)
                    return Refuse(out wError, 0x3044);
            }
            else if (target.IsSiegeStructOfType(3))
            {
                if (target.State != 0)
                    return Refuse(out wError, 0x3042);
            }
            else
            {
                if (target.OwnerGuildID == pc.GuildID)
                    return Refuse(out wError, 0x303F);
                if (pc.AllianceID != 0 && pc.AllianceID == guild.AllianceIDChecked)
                    return Refuse(out wError, 0x303F);
            }
        }
        if (target.IsSiegeStructOfType(1))
        {
            if (fortress.Dw0C != 0)
                return Refuse(out wError, 0x3040);
            if (!Siege!.Game.Worlds.Sub5F89E0(pc.WorldID))
                return Refuse(out wError, 0x3046);
        }
        return true;
    }

    // The siege object branch of CGObjPC::CheckAttackableInSiege: an owner guild (unknown:
    // asserted, 0x3042) refuses its guild and alliance (0x303C); type 2 only by the basic attack
    // (0x3006); the others in sight (0x3042).
    private bool CheckObjectTarget(PlayerCharacter pc, Objects.Siege.SiegeObject target, out ushort wError)
    {
        wError = 0;
        if (target.OwnerGuildID != 0)
        {
            if (Siege!.Game.Guilds.FindGuild(target.OwnerGuildID) is not { } guild)
            {
                Diagnostics.AssertFail("CGObjPC::CheckAttackableInSiege: no owner guild");
                return Refuse(out wError, 0x3042);
            }
            if (target.OwnerGuildID == pc.GuildID)
                return Refuse(out wError, 0x303C);
            if (pc.AllianceID != 0 && pc.AllianceID == guild.AllianceIDChecked)
                return Refuse(out wError, 0x303C);
        }
        if (target.IsSiegeObjectOfType(2))
        {
            if (pc.BasicAttackSkillID == pc.SkillBlock.LastSkillID)
                return true;
            return Refuse(out wError, 0x3006);
        }
        if (Siege!.CanSee(pc, target))
            return true;
        return Refuse(out wError, 0x3042);
    }

    /// <summary>
    /// CGObjCOS::CheckAttackableInSiege (vf395, 0x52BDC0): no owner or target (0x3006), the safe
    /// body modes (0x3020), a siege structure target of the COS (0x3045), a player or COS target out
    /// of sight (0x3042, event 19 of the command source), then the owner's rule (refused: event 19).
    /// </summary>
    private bool CheckAttackableByCos(Objects.Cos.CosObject cos, CharacterObject? target, int nFlags, out ushort wError)
    {
        if (cos.Owner is not { } owner || target == null)
            return Refuse(out wError, 0x3006);
        if (cos.BodyMode == 2 || target.BodyMode is 2 or 3 or 4)
            return Refuse(out wError, 0x3020);
        if (target is not PlayerCharacter && !target.IsCos)
        {
            if (target.IsSiegeStruct)
                return Refuse(out wError, 0x3045);
        }
        else if (Siege != null && !Siege.CanSee(cos, target))
        {
            wError = 0x3042;
            cos.OnCommandEvent(19, target.GameID, wError);
            return false;
        }
        if (CheckAttackableByPlayer(owner, target, nFlags, out wError))
            return true;
        cos.OnCommandEvent(19, target.GameID, wError);
        return false;
    }

    private static bool Refuse(out ushort wError, ushort wValue)
    {
        wError = wValue;
        return false;
    }

    /// <summary>CSiegeWorldContextController::vf06 (0x605560, SiegeWorldContext_RefuseJobMode): 0x18A2.</summary>
    public override bool CanEnterJobMode(PlayerCharacter pc, byte byKind, out ushort wError)
    {
        wError = 0x18A2;
        return false;
    }

    /// <summary>
    /// CSiegeWorldContextController::vf08 (0x605580): CGObjPC::vf404 (0x52DA50): not itself or the
    /// own COS; a monster, an attacker of the player (the self-defence map +0x2030) or a murderer
    /// (PK state 2) is lawful; else not of the own alliance or guild, and only during a siege.
    /// </summary>
    public override bool IsLawfulTarget(PlayerCharacter pc, CharacterObject target)
    {
        if (target == pc || (target is Objects.Cos.CosObject cos && cos.Owner == pc))
            return false;
        if (target.IsMonster)
            return true;
        PlayerCharacter? other = target as PlayerCharacter;
        if (other != null && (other.SelfDefenceCount != 0 || other.PKState == 2))
            return true;
        uint dwAllianceID = other?.AllianceID ?? 0;
        uint dwGuildID = other?.GuildID ?? 0;
        if (pc.AllianceID != 0 && pc.AllianceID == dwAllianceID)
            return false;
        if (pc.GuildID == dwGuildID)
            return false;
        return IsSiegeRunning;
    }

    /// <summary>CSiegeWorldContextController::vf09 (0x6055A0): DieInSiege (slot 307, <see cref="CharacterObject.DieInSiege"/>).</summary>
    public override void Die(Game game, CharacterObject chr) => chr.DieInSiege(game);

    /// <summary>CSiegeWorldContextController::vf10 (0x6055C0): TakeDamageInSiege (slot 318, <see cref="CharacterObject.TakeDamageInSiege"/>).</summary>
    public override void TakeDamage(Game game, CharacterObject chr, CharacterObject? attacker, int nDamage, int nThreat, ushort wHitKind) =>
        chr.TakeDamageInSiege(game, attacker, nDamage, nThreat, wHitKind);

    /// <summary>
    /// CSiegeWorldContextController::vf11 (0x6055F0): CGObjPC::vf416 (<see cref="PlayerCharacter.Tick1sInSiege"/>).
    /// </summary>
    /// <remarks>CGObjPC::vf418 (slot 417, event 14) is not siege specific and has no slot here.</remarks>
    public override void Tick1s(Game? game, PlayerCharacter pc) => pc.Tick1sInSiege(game);
}

/// <summary>
/// CFlagWorldContextController (FlagWorldContextController.cpp; kind 4): the controller of
/// INS_EVENT_RANDOMMATCH, capture the flag. The job mode is refused (vf409: 0x18A2); the enemy,
/// death, damage, tick and select slots forward as in the base.
/// </summary>
/// <remarks>
/// The flag world manager is the one of the character's map (<see cref="GameMap.Worlds"/>); a
/// character without a map takes the default rule. Slot 4 (CGObjPC::vf407) has no caller in the
/// port's controller.
/// </remarks>
public class FlagWorldContextController : WorldContextController
{
    /// <summary>kind 4.</summary>
    public override int Kind => 4;

    /// <summary>
    /// CFlagWorldContextController::vf05: a player CGObjPC::vf406 (0x52BC90): no target 0x3006; while
    /// no flag world runs false (no error); a safe body mode 0x3020; a monster true; an NPC NPC
    /// 0x3006; else the two are enemies in a match (no error). Another character the default (slot 394).
    /// </summary>
    public override bool CheckAttackable(CharacterObject chr, CharacterObject? target, int nFlags, out ushort wError)
    {
        if (chr is not PlayerCharacter || chr.Map?.Worlds.FlagWorlds is not { } flags)
            return base.CheckAttackable(chr, target, nFlags, out wError);
        wError = 0;
        if (target == null)
        {
            wError = 0x3006;
            return false;
        }
        if (flags.State == 0)
            return false;
        if (chr.BodyMode == 2 || target.BodyMode is 2 or 3 or 4)
        {
            wError = 0x3020;
            return false;
        }
        if (target.IsMonster)
            return true;
        if (target.IsNpcNpc)
        {
            wError = 0x3006;
            return false;
        }
        return flags.AreEnemies(target, chr);
    }

    /// <summary>CFlagWorldContextController::vf06: CGObjPC::vf409, 0x18A2.</summary>
    public override bool CanEnterJobMode(PlayerCharacter pc, byte byKind, out ushort wError)
    {
        wError = 0x18A2;
        return false;
    }

    /// <summary>CFlagWorldContextController::vf07: CGObjPC::vf408 (0x559C70, ReturnConst_0_6): false.</summary>
    public override bool IsFreeForJobMode(PlayerCharacter pc) => false;

    /// <summary>
    /// CFlagWorldContextController::vf08: CGObjPC::vf405 (0x52BC10): not the player or his own COS,
    /// a flag world running; a monster, or the two are enemies in a match.
    /// </summary>
    public override bool IsLawfulTarget(PlayerCharacter pc, CharacterObject target)
    {
        if (pc.Map?.Worlds.FlagWorlds is not { } flags)
            return base.IsLawfulTarget(pc, target);
        if (IsSelfOrOwnCos(pc, target))
            return false;
        if (flags.State == 0)
            return false;
        if (target.IsMonster)
            return true;
        return flags.AreEnemies(target, pc);
    }

    /// <summary>
    /// CGObjChar::IsSelfOrOwnCOS (GObjChar.cpp): the same object, a player's own COS, or a COS's
    /// owner.
    /// </summary>
    internal static bool IsSelfOrOwnCos(CharacterObject chr, CharacterObject obj)
    {
        if (chr == obj)
            return true;
        if (chr is PlayerCharacter && obj is Objects.Cos.CosObject cos)
            return cos.Owner == chr;
        return chr is Objects.Cos.CosObject own && obj is PlayerCharacter && own.Owner == obj;
    }
}

/// <summary>
/// CBattleArenaContextController (BattleArenaContextController.cpp; kind 5): the controller of the
/// arena worlds (INS_ARENA_SCORE_* / INS_ARENA_FLAG_*). The job mode is refused (vf413: 0x18A2);
/// the enemy, death, damage, tick and select slots forward as in the base.
/// </summary>
/// <remarks>
/// The battle arena manager is the one of the character's map (<see cref="GameMap.Worlds"/>); a
/// character without a map takes the default rule. Slot 4 (CGObjPC::vf411) has no caller in the
/// port's controller.
/// </remarks>
public class BattleArenaContextController : WorldContextController
{
    /// <summary>kind 5.</summary>
    public override int Kind => 5;

    /// <summary>
    /// CBattleArenaContextController::vf05: CGObjChar::CheckAttackableInBattleArena (vf396, 0x528D70,
    /// every class): no target or no arena in play at the target's world / layer 0x3006; a safe
    /// body mode 0x3020; out of sight 0x3010; an NPC NPC 0x3006; the two enemies in the arena, else
    /// 0x3006.
    /// </summary>
    public override bool CheckAttackable(CharacterObject chr, CharacterObject? target, int nFlags, out ushort wError)
    {
        if (chr.Map is not { } map)
            return base.CheckAttackable(chr, target, nFlags, out wError);
        wError = 0;
        if (target == null || !map.Worlds.BattleArenas.IsArenaInPlay(Arena.BattleArenaManager.WorldKeyOf(target)))
        {
            wError = 0x3006;
            return false;
        }
        if (chr.BodyMode == 2 || target.BodyMode is 2 or 3 or 4)
        {
            wError = 0x3020;
            return false;
        }
        NavMesh.NavPlace own = chr.Place;
        if (!map.Navigation.CanSee(ref own, in target.Place))
        {
            wError = 0x3010;
            return false;
        }
        if (target.IsNpcNpc)
        {
            wError = 0x3006;
            return false;
        }
        if (map.Worlds.BattleArenas.AreEnemies(target, chr))
            return true;
        wError = 0x3006;
        return false;
    }

    /// <summary>CBattleArenaContextController::vf06: CGObjPC::vf413, 0x18A2.</summary>
    public override bool CanEnterJobMode(PlayerCharacter pc, byte byKind, out ushort wError)
    {
        wError = 0x18A2;
        return false;
    }

    /// <summary>CBattleArenaContextController::vf07: CGObjPC::vf412 (0x559C70, ReturnConst_0_6): false.</summary>
    public override bool IsFreeForJobMode(PlayerCharacter pc) => false;

    /// <summary>
    /// CBattleArenaContextController::vf08: CGObjPC::vf410 (0x528CF0): not the player or his own COS,
    /// the arena of the target's world / layer with its slot time over; a monster, or the two are
    /// enemies in the arena.
    /// </summary>
    public override bool IsLawfulTarget(PlayerCharacter pc, CharacterObject target)
    {
        if (pc.Map?.Worlds.BattleArenas is not { } arenas)
            return base.IsLawfulTarget(pc, target);
        if (FlagWorldContextController.IsSelfOrOwnCos(pc, target))
            return false;
        if (!arenas.IsArenaSlotTimeOver(Arena.BattleArenaManager.WorldKeyOf(target)))
            return false;
        if (target.IsMonster)
            return true;
        return arenas.AreEnemies(target, pc);
    }
}
