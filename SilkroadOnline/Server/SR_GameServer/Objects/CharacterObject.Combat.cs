using JmxVsro.GameServer.Items;

namespace JmxVsro.GameServer.Objects;

/// <summary>The values of a character the combat formulas read (<see cref="Skills.Formulae"/>).</summary>
public abstract partial class CharacterObject
{
    // CGCharSkillBlock +0xA30 (sub_5A0330 FindParam): the active parameter values by ID.
    private readonly Dictionary<uint, uint> _skillParamValues = [];

    /// <summary>
    /// CGCharSkillBlock::FindParam (sub_5A0330 on +0xA30): the active parameter value of the ID that a
    /// skill's passive or buff gave the character. False without one.
    /// </summary>
    /// <remarks>The buffs and passives that set the values come with the abnormal-state fan-out.</remarks>
    public bool TryGetSkillParamValue(uint dwID, out uint dwValue) => _skillParamValues.TryGetValue(dwID, out dwValue);

    /// <summary>Sets (or with <c>null</c> removes) an active parameter value of the skill block.</summary>
    internal void SetSkillParamValue(uint dwID, uint? dwValue)
    {
        if (dwValue is { } value)
            _skillParamValues[dwID] = value;
        else
            _skillParamValues.Remove(dwID);
    }

    /// <summary>
    /// CGObjChar::GetRefObjDword250 (slot 332): the experience the character gives (the record's
    /// ExpToGive; a player's level row GUST_Mob_Exp).
    /// </summary>
    public virtual int GetRefObjDword250() => 0;

    /// <summary>CGObjChar::vf359 (slot 359): the experience factor of the kind (1; a monster's by its kind).</summary>
    public virtual float ExpKindFactor => 1f;

    /// <summary>CGObjChar::GetInventoryItem (slot 350): the item of the slot; null without an inventory.</summary>
    public virtual InventoryItem? GetInventoryItem(int nSlot) => null;

    /// <summary>
    /// GetJobState (slot 71): a player's job state byte; 0 for other characters (the IGObj stub).
    /// </summary>
    public virtual byte GetJobState() => 0;

    /// <summary>GetMaxLevel (slot 74): a player's highest level; 0 for other characters (the IGObj stub).</summary>
    public virtual byte GetMaxLevel() => 0;

    /// <summary>CGObj::IsGoldPet (slot 270): a gold pet (the COS of Phase 6); false here.</summary>
    public virtual bool IsGoldPet => false;
}
