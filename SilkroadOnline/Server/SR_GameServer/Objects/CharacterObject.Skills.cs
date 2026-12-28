using JmxVsro.GameServer.Objects.Params;
using JmxVsro.GameServer.Skills;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Objects;

/// <summary>The skill block of a character and the values the skill engine reads from it.</summary>
public abstract partial class CharacterObject
{
    /// <summary>The inventory slots of the weapon and the shield (INVENTORY_SLOT_WEAPON / _SHIELD).</summary>
    public const int WeaponSlot = 6, ShieldSlot = 7;

    // s_anArmorSlot (GObjPC.cpp): the inventory slot of each equipment kind 1 .. 6 (kind 0 reads
    // the slot 0x80000000, which has no item).
    private static readonly int[] s_armorSlots = [int.MinValue, 0, 2, 1, 4, 3, 5];

    /// <summary>+A30 m_SkillBlock: the casts, buffs and passives of the character.</summary>
    public SkillBlock SkillBlock { get; } = new();

    private AutoCommandActor? _autoCommands;
    private AutoNavigator? _navigator;

    /// <summary>+1BC0 m_AutoCommandActor: the automatic commands of 0x7074.</summary>
    public AutoCommandActor AutoCommands => _autoCommands ??= new AutoCommandActor(this);
    /// <summary>+1BF4 m_AutoNavigator: walks the character to the target of its command.</summary>
    public AutoNavigator Navigator => _navigator ??= new AutoNavigator(this);

    /// <summary>CGObjChar::GetBCRadius (slot 344): the radius of the reference object.</summary>
    public virtual ushort BCRadius => Ref is { } refObj ? unchecked((ushort)refObj.BCRadius) : (ushort)0;

    /// <summary>CGObjChar::GetDefaultRange: parameter 33 (the attack range of the weapon).</summary>
    public ushort DefaultRange => unchecked((ushort)(int)GetParam(ParamID.AttackRange));

    /// <summary>CGObjChar::IsRiding (slot 336): false; a player rides a COS (Phase 6).</summary>
    public virtual bool IsRiding => false;

    /// <summary>
    /// m_AsyncJobMgr.FindJob(1): a timed change of the motion state (AJ_STATE_SLOT343) waits. Only
    /// the players have timed state changes so far.
    /// </summary>
    public virtual bool HasMotionStateChange => false;

    // The note of a timed motion change of a character that is not a player (once).
    private static int s_nTimedMotionNoted;

    /// <summary>
    /// CGObjChar::SetMotionState (slot 343): standing becomes the restricting abnormal state when
    /// there is one (<see cref="RestrictState"/>); then the motion state byte. The player's override
    /// adds the timed next state.
    /// </summary>
    /// <remarks>Not ported yet: the timed next state of the NPCs (their async jobs).</remarks>
    public virtual void SetMotionState(byte byState, byte byNext = 0xFF, float fTime = 0f)
    {
        if (_state[CharStateByte.Motion] == byState && byNext == 0xFF)
            return;
        if (byState == MotionStates.Standing)
        {
            byte byRestrict = RestrictState;
            if (byRestrict != MotionStates.NoRestriction)
                byState = byRestrict;
        }
        _state[CharStateByte.Motion] = byState;
        if (byNext != 0xFF && fTime > 0f && Interlocked.Exchange(ref s_nTimedMotionNoted, 1) == 0)
            Diagnostics.Log(LogFlags.Notify, "Not ported yet: the timed motion state of a character that is not a player");
    }

    /// <summary>CGObjChar::IsCasting (slot 360): a cast in progress or the stone state.</summary>
    public virtual bool IsCasting => SkillBlock.Casting != null || SkillBlock.StoneBuff != null;

    /// <summary>
    /// The TypeID of the equipment in an inventory slot (GetEquipTypeID, GObjPC.cpp): 0 for an empty
    /// slot or a broken equipment.
    /// </summary>
    private ushort GetEquipTypeID(int nSlot) =>
        GetInventoryItem(nSlot) is { } item && !item.IsBroken ? item.TypeID : (ushort)0;

    /// <summary>CGObjChar::GetWeaponTypeID (sub_4EAD40): the weapon's TypeID, 0 without one.</summary>
    public ushort WeaponTypeID => GetEquipTypeID(WeaponSlot);

    /// <summary>CGObjChar::GetSlot7TypeID (sub_4EAD80): the shield slot's TypeID, 0 without one.</summary>
    public ushort ShieldTypeID => GetEquipTypeID(ShieldSlot);

    /// <summary>
    /// CGObjChar::GetArmorTypeID (sub_4EADC0): the TypeID of the equipment of kind 1 .. 6 (an equip
    /// that is not broken), 0 otherwise; a kind above 6 reads 0.
    /// </summary>
    public ushort GetArmorTypeID(int nIndex)
    {
        if (nIndex > 6 || nIndex < 0)
            return 0;
        int nSlot = s_armorSlots[nIndex];
        if (nSlot < 0)
            return 0;
        return GetInventoryItem(nSlot) is { IsEquip: true, IsBroken: false } item ? item.TypeID : (ushort)0;
    }

    /// <summary>CGObjChar::vf372 (1): the weapon can be used (a player: missing or not broken).</summary>
    public virtual bool IsWeaponUsable => true;
    /// <summary>CGObjPC::vf399: the shield slot can be used (a player: missing or not broken).</summary>
    public virtual bool IsShieldUsable => true;
    /// <summary>CGObjPC::vf400: the equipment slot of the kind can be used (0 above kind 6).</summary>
    public virtual bool IsArmorUsable(int nKind) => true;

    /// <summary>
    /// CCmdSource::OnEvent (vf07) of the character's command source: 0 for a player's net source;
    /// an AI's tactics pass it to their state (the AI fan-out).
    /// </summary>
    public virtual int OnCommandEvent(int nEvent, uint dwParam1, uint dwParam2) => 0;

    /// <summary>
    /// CGObjChar::CheckAttackableDefault (vf394, 0x5291D0, also NPCs): no skill object, silk pet or
    /// COS 1-2-3-7, no safe body mode of the target; a target of body mode 6 / 7 only when its skill
    /// block lets the character through; the free battle teams and a COS owner's safe modes.
    /// </summary>
    /// <remarks>
    /// Two players of one free battle team (5: none) are friends (0x3020). The skill objects, the
    /// silk pets and the COS come with their phases.
    /// CGCharSkillBlock::IsIncompatibleWith lets the character through while the target has no hide
    /// buff; the detection rules of a hide buff ('dttp' / 'dtt') come with the buffs, until then a
    /// hidden target refuses.
    /// </remarks>
    public virtual bool CheckAttackableDefault(CharacterObject? target, int nFlags, out ushort wError)
    {
        wError = 0;
        if (target == null || target == this)
        {
            wError = 0x3006;
            return false;
        }
        if (RefTypeID.Is(target.TypeID, 1, 1, 2, 3, 7))
        {
            wError = 0x3006;
            return false;
        }
        // CGObjChar::IsSafeBodyMode: the character 2, the target 2 .. 4.
        if (BodyMode == 2 || target.BodyMode is 2 or 3 or 4)
        {
            wError = 0x3020;
            return false;
        }
        if (target.BodyMode is 6 or 7 && target.SkillBlock.HideBuff != null)
        {
            wError = 0x3006;
            return false;
        }
        if (target is PlayerCharacter targetPC && this is PlayerCharacter { IsInFreeBattleTeam: true } pc
            && pc.FreeBattleTeam != 5 && pc.FreeBattleTeam == targetPC.FreeBattleTeam)
        {
            wError = 0x3020;
            return false;
        }
        return true;
    }

    /// <summary>
    /// CGObjChar::IsEnemy (CallController3, the world context controller's slot 3): the world's
    /// enemy rule with the monster filter <paramref name="byFilter"/> (CGObjChar +m_byAllowFilter,
    /// 1 again after the call).
    /// </summary>
    public bool IsEnemy(CharacterObject? target, byte byFilter) => Controller.IsEnemy(this, target, byFilter);

    /// <summary>
    /// CGObjChar::IsEnemyDefault (vf356, 0x5299E0, also NPCs and players): not a silk pet, not in a
    /// safe body mode (2 .. 4); body modes 6 / 7 only for a monster whose AI takes them; not the
    /// caster of abnormal status 9 on the character, and the 'hitm' caster when there is one.
    /// </summary>
    /// <remarks>
    /// The AI flags of a monster's command source (GetAIFlags) are its reference tactics' Dw90.
    /// </remarks>
    public virtual bool IsEnemyDefault(CharacterObject? target, byte byFilter)
    {
        if (target == null || Items.CosSummonerItem.IsSilkPet(target.TypeID))
            return false;
        byte byMode = target.BodyMode;
        if (byMode is >= 2 and <= 4)
            return false;
        if (byMode is 6 or 7)
        {
            if (IsMonster)
            {
                if (this is not Npc.NpcObject { Tactics.Ref: { } tactics })
                {
                    Diagnostics.AssertFail("CGObjChar::IsEnemyDefault: no command source");
                    return false;
                }
                if ((tactics.Dw90 & 0x200) != 0)
                    return true;
            }
            return false;
        }
        // The caster of status 9 (sleep) on the character is spared.
        if (Abnormal.IsActive(9) && target.GameID == Abnormal[9].CasterID)
            return false;
        return SkillBlock.HitmBuff is not { } forced || forced.Data.CasterID == target.GameID;
    }

    /// <summary>CGObjChar::CheckAttackable (the world context controller's slot 5): the world's attack rule.</summary>
    public bool CheckAttackable(CharacterObject? target, int nFlags, out ushort wError) =>
        Controller.CheckAttackable(this, target, nFlags, out wError);

    /// <summary>
    /// The world context controller of the character's world (GameWorldContextEX +0x64, set by
    /// CGObj::EnterWorld from CGameWorld::GetWorldContextController).
    /// </summary>
    /// <remarks>
    /// A character outside any world (the original asserts) gets the forwarding rule of the
    /// field (<see cref="World.Controllers.WorldContextController.Detached"/>).
    /// </remarks>
    public World.Controllers.WorldContextController Controller =>
        World?.Controller ?? JmxVsro.GameServer.World.Controllers.WorldContextController.Detached;

    /// <summary>
    /// CGObjChar::Despawn (slot 219, GObjChar.cpp:667): the world context controller's slot 9, the
    /// death of the world (<see cref="DieDefault"/> outside the siege worlds; a cart then leaves its
    /// owner).
    /// </summary>
    public void Despawn(Game game) => Controller.Die(game, this);
}
