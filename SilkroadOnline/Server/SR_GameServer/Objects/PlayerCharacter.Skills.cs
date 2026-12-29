namespace JmxVsro.GameServer.Objects;

/// <summary>The player's values of the skill engine: the usable equipment slots and the basic attack.</summary>
public sealed partial class PlayerCharacter
{
    // s_adwEquipKindSlot (GObjPC.cpp): the inventory slot of each equipment kind 1 .. 6.
    private static readonly int[] s_equipKindSlots = [int.MinValue, 0, 2, 1, 4, 3, 5];

    /// <summary>CGObjPC::IsSlotUsable (sub_4E1D10): the slot is empty or its equipment is not broken.</summary>
    private bool IsSlotUsable(int nSlot) => nSlot < 0 || GetInventoryItem(nSlot) is not { } item || !item.IsBroken;

    /// <summary>CGObjPC::vf372 (0x4EC5A0): the weapon is missing or not broken.</summary>
    public override bool IsWeaponUsable => IsSlotUsable(WeaponSlot);

    /// <summary>CGObjPC::vf399 (0x4EC5D0): the item of the shield slot is missing or not broken.</summary>
    public override bool IsShieldUsable => IsSlotUsable(ShieldSlot);

    /// <summary>CGObjPC::vf400 (0x4EC600): the same for the slot of an equipment kind; false above kind 6.</summary>
    public override bool IsArmorUsable(int nKind) => nKind <= 6 && nKind >= 0 && IsSlotUsable(s_equipKindSlots[nKind]);

    /// <summary>
    /// CGCharSkillBlock::GetBasicAttackSkillID (sub_59E710): the basic attack of the weapon's kind
    /// (<see cref="GetWeaponSkillID"/> of the TypeID's kind bits).
    /// </summary>
    public uint BasicAttackSkillID => GetWeaponSkillID(unchecked((ushort)(WeaponTypeID & 0xF800)));

    /// <summary>CGObjPC::IsCasting (slot 360, 0x4EF880): casting, or the first automatic command runs a skill chain.</summary>
    public override bool IsCasting => base.IsCasting || AutoCommands.IsChainRunning;
}
