using JmxVsro.GameServer.World.Siege;

namespace JmxVsro.GameServer.Objects;

// The siege slots of the characters (GObjPC_2.cpp: CGObjChar::TakeDamageInSiege slot 318,
// 0x52D460; CGObjChar::DieInSiege slot 307, 0x52D010).
public abstract partial class CharacterObject
{
    // Set while TakeDamageInSiege runs the class's damage slot: the base slot then takes the
    // siege branch (slot 318) instead of the default one (slot 317).
    private bool _siegeDamage;

    /// <summary>
    /// Whether the damage slot runs for slot 318 (<see cref="TakeDamageInSiege"/>): the siege
    /// classes' preludes of slot 318 differ from slot 317's.
    /// </summary>
    private protected bool IsTakingSiegeDamage => _siegeDamage;

    /// <summary>
    /// CGObjChar::TakeDamageInSiege (slot 318): the damage of a siege world. The classes' preludes
    /// of slot 318 are those of slot 317 (the NPC's damage map, the player's OnAttacked, the thief
    /// or hunter monster's life time), so the class's <see cref="TakeDamageDefault"/> runs with a
    /// flag that turns the base slot into <see cref="TakeDamageInSiegeCore"/>.
    /// </summary>
    /// <remarks>Deviation: one virtual slot with a flag instead of the two slots 317 / 318.</remarks>
    internal void TakeDamageInSiege(Game game, CharacterObject? attacker, int nDamage, int nThreat, ushort wHitKind)
    {
        bool bSaved = _siegeDamage;
        _siegeDamage = true;
        try
        {
            TakeDamageDefault(game, attacker, nDamage, nThreat, wHitKind);
        }
        finally
        {
            _siegeDamage = bSaved;
        }
    }

    /// <summary>
    /// The body of CGObjChar::TakeDamageInSiege (0x52D460): nothing from the character itself or
    /// for a dead character; the damage is taken (<see cref="ApplyDamage"/>) without the kill
    /// events. A killed player during a siege: without an attacker it dies at once; a player
    /// attacker makes the fortress manager count the battle death (Sub635290). A player attacker of a
    /// victim with a siege quest type (CSiegeFortressMgr::GetSiegeQuestType sub_630F90) adds its
    /// damage (AddQuestDamage sub_6317D0) and, on the kill, the quest kill (OnQuestKill sub_631050).
    /// Then the death of the siege world (<see cref="DieInSiege"/>).
    /// </summary>
    private void TakeDamageInSiegeCore(Game game, CharacterObject? attacker, int nDamage, ushort wHitKind)
    {
        _siegeDamage = false;
        if (attacker == this || LifeState == 2)
            return;
        bool bKilled = ApplyDamage(game, attacker, nDamage, wHitKind);
        int nQuestType = SiegeFortressManager.GetSiegeQuestType(this);
        if (attacker is PlayerCharacter && nQuestType != 0)
            game.Siege.AddQuestDamage(attacker, this, nDamage);
        if (!bKilled)
            return;
        uint dwFortressID = game.Siege.FortressIDOfWorld(WorldID);
        if (game.Siege.IsSiegeRunning && this is PlayerCharacter)
        {
            if (attacker == null)
            {
                DieInSiege(game);
                return;
            }
            if (attacker is PlayerCharacter)
                game.Siege.Sub635290(dwFortressID, attacker, this);
        }
        if (attacker is PlayerCharacter && nQuestType != 0)
            game.Siege.OnQuestKill(dwFortressID, attacker, this, nQuestType);
        DieInSiege(game);
    }

    /// <summary>
    /// CGObjChar::DieInSiege (slot 307, 0x52D010): the body of CGObjChar::DieDefault (slot 306)
    /// without the kind's death; here the kind's <see cref="DieDefault"/>.
    /// </summary>
    /// <remarks>
    /// Deviation: the COS kinds keep their slot 306 (CGObjCOS::DieInSiege releases the COS from
    /// its owner before the character's death, slot 306 after it; the captured COS asserts in
    /// slot 307). The player overrides it (<see cref="PlayerCharacter.DieInSiege"/>).
    /// </remarks>
    public virtual void DieInSiege(Game game) => DieDefault(game);
}
