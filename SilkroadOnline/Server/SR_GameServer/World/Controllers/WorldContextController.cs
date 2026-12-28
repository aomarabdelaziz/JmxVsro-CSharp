using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.World.Controllers;

/// <summary>
/// CWorldContextController (WorldContextController.h; vftable 0xB01258, 14 slots): the rules of a
/// world for the characters in it. Each world has one (CGameWorld +0x38, slots 22 / 23); a
/// character reaches it through its world (<see cref="CharacterObject.Controller"/>; the
/// original keeps the pointer in GameWorldContextEX +0x64 from CGObj::EnterWorld).
/// </summary>
/// <remarks>
/// <para>
/// The base's slots forward to the character's own default rule (the folded bodies
/// CWorldContextController::Forward*, 0x604E00 .. 0x605400). The derived controllers override
/// the slots their world answers otherwise.
/// </para>
/// <para>
/// Slot 4 (CGObjPC::vf401, the job state check 0x3027 through vf414) has no caller in the
/// original and is not ported. Slot 12 (the 60 s tick, CGObjPC::vf417: the quest event 14)
/// comes with the player's 60 s tick.
/// </para>
/// </remarks>
public abstract class WorldContextController
{
    /// <summary>Slot 1 (ReturnConst_0_6, 0x559C70): the kind of the controller.</summary>
    public virtual int Kind => 0;

    /// <summary>Slot 2 (ReturnConst_1_4, 0x677A00): the set-up for the world; true.</summary>
    public virtual bool Init(ReferenceData refData, ushort wWorldID) => true;

    /// <summary>Slot 3 (sub_604E00): the character's slot 356 (<see cref="CharacterObject.IsEnemyDefault"/>).</summary>
    public virtual bool IsEnemy(CharacterObject chr, CharacterObject? target, byte byFilter) =>
        chr.IsEnemyDefault(target, byFilter);

    /// <summary>Slot 5 (sub_604E20): the character's slot 394 (<see cref="CharacterObject.CheckAttackableDefault"/>).</summary>
    public virtual bool CheckAttackable(CharacterObject chr, CharacterObject? target, int nFlags, out ushort wError) =>
        chr.CheckAttackableDefault(target, nFlags, out wError);

    /// <summary>Slot 6 (sub_605120): CGObjPC::CanEnterJobMode (sub_5297E0) with the kind byte.</summary>
    public virtual bool CanEnterJobMode(PlayerCharacter pc, byte byKind, out ushort wError) =>
        pc.CanEnterJobModeDefault(byKind, out wError);

    /// <summary>Slot 7 (sub_604E40): CGObjPC::IsFreeForJobMode (sub_529880).</summary>
    public virtual bool IsFreeForJobMode(PlayerCharacter pc) => pc.IsFreeForJobModeDefault();

    /// <summary>Slot 8 (sub_604E50): CGObjPC::vf403, the lawful target rule (<see cref="PlayerCharacter.IsLawfulTargetDefault"/>).</summary>
    public virtual bool IsLawfulTarget(PlayerCharacter pc, CharacterObject target) => pc.IsLawfulTargetDefault(target);

    /// <summary>Slot 9 (sub_604FF0): the character's slot 306 (<see cref="CharacterObject.DieDefault"/>).</summary>
    public virtual void Die(Game game, CharacterObject chr) => chr.DieDefault(game);

    /// <summary>Slot 10 (sub_605140): the character's slot 317 (CGObjChar::TakeDamageDefault).</summary>
    public virtual void TakeDamage(Game game, CharacterObject chr, CharacterObject? attacker, int nDamage, int nThreat, ushort wHitKind) =>
        chr.TakeDamageDefault(game, attacker, nDamage, nThreat, wHitKind);

    /// <summary>Slot 11 (sub_605010): CGObjPC::vf415, the player's 1 s tick.</summary>
    public virtual void Tick1s(Game? game, PlayerCharacter pc) => pc.Tick1sDefault(game);

    /// <summary>Slot 13 (NoOp_10, 0x605310): CGObjPC::SelectObject (sub_52B040).</summary>
    public virtual void SelectObject(Game game, PlayerCharacter pc, GameObject target) =>
        Commands.NpcCommands.SelectObject(game, pc, target);

    /// <summary>
    /// The rule of a character outside any world (a character that has not entered one: the
    /// original asserts there). Stateless: it only forwards to the character's defaults.
    /// </summary>
    internal static WorldContextController Detached { get; } = new DefaultWorldContextController();

    /// <summary>The "Not ported yet" log of a controller slot, once per process.</summary>
    protected static void NoteOnce(ref int nFlag, string what)
    {
        if (Interlocked.Exchange(ref nFlag, 1) == 0)
            Diagnostics.Log(LogFlags.Notify, "Not ported yet: " + what);
    }
}

/// <summary>
/// CDefaultWorldContextController (BattleArenaContextController.h; kind 1): the controller of
/// INS_DEFAULT, the field; every slot forwards.
/// </summary>
public sealed class DefaultWorldContextController : WorldContextController
{
    /// <inheritdoc/>
    public override int Kind => 1;
}

/// <summary>
/// CInstanceWorldContextController (InstanceWorldContextController.h; kind 2): the controller of
/// the instance worlds without their own (the quest instances, Qin-Shi, Roc, a world without a
/// normalize type); every slot forwards.
/// </summary>
public sealed class InstanceWorldContextController : WorldContextController
{
    /// <inheritdoc/>
    public override int Kind => 2;
}

/// <summary>
/// CDataDrivenWorldContextController (vftable 0xB01294): a controller set up from the world's
/// _RefGame_World row.
/// </summary>
public abstract class DataDrivenWorldContextController : WorldContextController
{
    /// <summary>+04 m_pWorldRef: the world's reference row (null before <see cref="Init"/>).</summary>
    public RefGameWorld? WorldRef { get; private set; }

    /// <summary>CDataDrivenWorldContextController::vf02 (chunk 94): the reference world of the ID; true when there is one.</summary>
    public override bool Init(ReferenceData refData, ushort wWorldID)
    {
        WorldRef = refData.GameWorlds.GetValueOrDefault(wWorldID);
        return WorldRef != null;
    }
}

/// <summary>
/// CDataDrivenWCC_NormalizeA (DataDrivenWCC_NormalizeA.cpp; vftable 0xB0133C, kind 7): the
/// controller of the GAME_WORLD_NORMALIZE_TYPE_A worlds. Its three flags are the world group's
/// NOTEXIST_PARTY_RESTRICTION_* "STRING" parameters; every slot forwards.
/// </summary>
public sealed class NormalizeAWorldContextController : DataDrivenWorldContextController
{
    /// <inheritdoc/>
    public override int Kind => 7;

    /// <summary>+08: NOTEXIST_PARTY_RESTRICTION_ATTACK is "ON".</summary>
    public bool NoPartyRestrictAttack { get; private set; }
    /// <summary>+0C: NOTEXIST_PARTY_RESTRICTION_ITEM is "ON".</summary>
    public bool NoPartyRestrictItem { get; private set; }
    /// <summary>+10: NOTEXIST_PARTY_RESTRICTION_EXP is "ON".</summary>
    public bool NoPartyRestrictExp { get; private set; }

    /// <summary>
    /// CDataDrivenWCC_NormalizeA::vf02: the base's Init, then the three parameters (default "OFF");
    /// "ON" (case-sensitive) sets the flag, anything else keeps it. True, or the base's false.
    /// </summary>
    public override bool Init(ReferenceData refData, ushort wWorldID)
    {
        if (!base.Init(refData, wWorldID))
            return false;
        string group = WorldRef!.ConfigGroupCodeName128;
        if (IsOn(refData, "NOTEXIST_PARTY_RESTRICTION_ATTACK", group))
            NoPartyRestrictAttack = true;
        if (IsOn(refData, "NOTEXIST_PARTY_RESTRICTION_ITEM", group))
            NoPartyRestrictItem = true;
        if (IsOn(refData, "NOTEXIST_PARTY_RESTRICTION_EXP", group))
            NoPartyRestrictExp = true;
        return true;
    }

    private static bool IsOn(ReferenceData refData, string name, string group) =>
        string.Equals(refData.GetGameWorldParamString(name, group), "ON", StringComparison.Ordinal);
}
