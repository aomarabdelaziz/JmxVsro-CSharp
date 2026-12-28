using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects.Params;
using JmxVsro.GameServer.Objects.Player;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Objects;

// The magic options of the items a player wears (CGItemEquip::ApplyMagicOptParam sub_498690,
// GItemEquip.cpp:953; CAlchemyMagicOptionOP::Apply 0x66B180, BattleArenaInfoFlag.cpp:1668;
// CGItemEquip::ApplyItemAbility sub_4992E0, GItemEquip.cpp:1286).
public sealed partial class PlayerCharacter
{
    /// <summary>CSetMagicOptionOP (CGObjChar::m_apBindingOptionOP[2]): the counted item sets of the player.</summary>
    public SetMagicOptionOp SetOptions { get; } = new();

    // The skill engine that engages the passive skills an item grants (CGCharSkillBlock::GrantSkill);
    // null without a game (the tests): the skills then join the map without being engaged.
    private Skills.SkillEngine? _grantSkillEngine;
    // The skill levels RebuildSkillLists reads after a granted skill changes.
    private Skills.SkillLevels? _grantSkillLevels;

    /// <summary>The services the granted skills of the items use (set by <see cref="Load"/>).</summary>
    internal void UseGrantedSkillServices(Skills.SkillEngine? engine, Skills.SkillLevels? levels)
    {
        _grantSkillEngine = engine;
        _grantSkillLevels = levels;
    }

    /// <summary>
    /// CGItemEquip::ApplyItemAbility (sub_4992E0): the binding option operator of the type
    /// (CGObjChar::GetBindingOptionOP): 1 CAlchemyMagicOptionOP::Apply (the magic options of the
    /// item, <see cref="ApplyAlchemyMagicOptions"/>), 2 CSetMagicOptionOP::Apply for a set item
    /// (<see cref="ApplySetOptions"/>; 1 for another item), 3 the put on (<paramref name="nOp"/> 1,
    /// <see cref="PutOnSocketOptions"/>) or the take off (2, <see cref="PutOutSocketOptions"/>) of
    /// the socket options, 1; another type asserts (2).
    /// </summary>
    public ushort ApplyItemAbility(InventoryItem item, int nType, int nOp)
    {
        switch (nType)
        {
            case 1:
                return ApplyAlchemyMagicOptions(item);
            case 2:
                if (SetMagicOptionOp.IsSetItem(item))
                    return ApplySetOptions(item);
                return 1;
            case 3:
                if (nOp == 1)
                    PutOnSocketOptions(item);
                else if (nOp == 2)
                    PutOutSocketOptions(item);
                return 1;
            default:
                Diagnostics.AssertFail("CGItemEquip::ApplyItemAbility: type " + nType);
                return 2;
        }
    }

    /// <summary>
    /// CSetMagicOptionOP::Init (vf00): every equipment item of the 13 equipment slots counts for its
    /// set (<see cref="SetMagicOptionOp.PutOn"/>). CGObjPC::Initialize calls it before the worn
    /// items are applied (the other two operators' Init do nothing).
    /// </summary>
    public void InitSetOptions()
    {
        for (int i = 0; i < EquipSlots && i < Inventory.Size; ++i)
        {
            if (Inventory[i] is { IsEquip: true } item)
                SetOptions.PutOn(item);
        }
    }

    /// <summary>
    /// CSetMagicOptionOP::Apply (vf03): every changed set gets the group of its count; a new group
    /// takes the options of the old one off (<see cref="RemoveSetOptions"/>) and puts its magic
    /// options (the type 2 rows of _RefMagicOptGroup) on through the item, with the set as the
    /// target. A set without a group row is logged and asserted (skipped); a row whose magic
    /// option level is not there is logged and asserted: 0x1811. 1.
    /// </summary>
    public ushort ApplySetOptions(InventoryItem item)
    {
        if (_refData is not { } refData)
            return 1;
        foreach (KeyValuePair<uint, SetMagicOptionOp.SetStatus> pair in SetOptions.Status)
        {
            SetMagicOptionOp.SetStatus status = pair.Value;
            if (!status.Dirty)
                continue;
            uint dwGroup = 0;
            if (SetMagicOptionOp.GetSetMagicOptGroup(refData, pair.Key, status.Count, ref dwGroup) != 1)
                continue;
            bool bChanged = dwGroup != status.MagicOptGroup;
            if (bChanged)
                status.MagicOptGroup = dwGroup;
            status.Dirty = false;
            if (!bChanged)
                continue;
            RemoveSetOptions(pair.Key);
            if (dwGroup == 0)
                continue;
            if (!refData.HasMagicOptGroup(dwGroup))
            {
                Diagnostics.Log(LogFlags.Fatal, $"Invalid Set ID is used!! [SetID:{unchecked((int)pair.Key)}] [MagicOptGroupID:{unchecked((int)dwGroup)}]");
                Diagnostics.AssertFail("CSetMagicOptionOP::Apply: group");
                continue;
            }
            SetMagicOptionOp.SetSource source = SetOptions.GetSource(pair.Key);
            IReadOnlyList<RefMagicOptGroup> rows = refData.FindMagicOptGroup(dwGroup);
            for (int i = 0; i < rows.Count; ++i)
            {
                RefMagicOptGroup row = rows[i];
                if (row.Type != 2)
                    continue;
                RefMagicOptLevel? level = refData.MagicOpt.FindMagicOptLevelEntry(unchecked((ushort)row.MagicOptID));
                if (level?.Desc == null)
                {
                    Diagnostics.Log(LogFlags.FatalToFile, $"Magic option ID = {unchecked((int)row.MagicOptID)} is not exist!!");
                    Diagnostics.AssertFail("CSetMagicOptionOP::Apply: magic option");
                    return 0x1811;
                }
                ApplyMagicOptParam(item, level.Desc.Code, unchecked((int)row.CustomValue), row.MLevel, source);
            }
        }
        return 1;
    }

    /// <summary>
    /// CSetMagicOptionOP::RemoveSetOptions (sub_66C6F0): the set's items lose the set item option
    /// level (<see cref="ApplySetItemOptLevel2ThisGroup"/> with 0), the modifiers under the SetID
    /// leave every parameter and the set's resistances leave the skill block.
    /// </summary>
    private void RemoveSetOptions(uint dwSetID)
    {
        ApplySetItemOptLevel2ThisGroup(dwSetID, 0);
        Params.RemoveFromAllAndNotify(dwSetID);
        SkillBlock.RemoveItemResists(SetOptions.GetSource(dwSetID));
    }

    /// <summary>
    /// CGObjChar::ApplySetItemOptLevel2ThisGroup (sub_4AB370) -> CGPCInventoryOP::vf42 (0x4BB680):
    /// the equipped set items of the set get the stats of the extra plus <paramref name="byOptLevel"/>
    /// (UpdateStats), their modifiers and resistances leave and they are applied to the owner
    /// again (their stats and magic options); stops at the first that fails.
    /// </summary>
    public void ApplySetItemOptLevel2ThisGroup(uint dwSetID, byte byOptLevel)
    {
        ReferenceData? refData = _refData;
        for (int i = 0; i < EquipSlots && i < Inventory.Size; ++i)
        {
            if (Inventory[i] is not { IsEquip: true } item || !SetMagicOptionOp.IsSetItem(item))
                continue;
            if (SetMagicOptionOp.GetSetID(item) != dwSetID)
                continue;
            if (refData != null && item.Stats != null)
                item.UpdateStats(refData, byOptLevel);
            Params.RemoveFromAllAndNotify(item.ParamKey);
            SkillBlock.RemoveItemResists(item);
            if (!ApplyItemParamEntries(item))
                return;
            if (ApplyItemAbility(item, 1, 0) != 1)
                return;
        }
    }

    /// <summary>
    /// CSocketOptionOP::PutOnTheBindingItem (vf06, 0x66E200): every socket option (binding option
    /// type 1) of the item with an option ID grants its skill (<see cref="GrantSkill"/>); an
    /// unknown skill asserts and is logged.
    /// </summary>
    public void PutOnSocketOptions(InventoryItem item)
    {
        var list = item.Record.FindBindingOptions(InventoryItem.SocketBindingOptionType);
        if (list == null)
            return;
        foreach (var option in list)
        {
            if (option == null || option.nOptID == 0)
                continue;
            if (GrantSkill(unchecked((uint)option.nOptID)))
                continue;
            Diagnostics.AssertFail("CSocketOptionOP::PutonTheBindingItem");
            // The slot fills the 64-bit InstanceID field of the original's format.
            Diagnostics.Log(LogFlags.Fatal,
                $"## Invalid Skill ID[{option.nOptID}] is used!! [InstanceID:{(long)option.nSlot}][ItemDBID:{option.nItemDBID}] ## D:\\WORK2005\\Source\\SilkroadOnline\\Server\\SR_GameServer\\SocketOptionOP.cpp, CSocketOptionOP::PutonTheBindingItem, 91");
        }
    }

    /// <summary>
    /// CSocketOptionOP::PutoutTheBindingItem (vf07): every socket option of the item with an option
    /// ID takes its granted skill off the owner (<see cref="RemoveGrantedSkill"/>).
    /// </summary>
    public void PutOutSocketOptions(InventoryItem item)
    {
        var list = item.Record.FindBindingOptions(InventoryItem.SocketBindingOptionType);
        if (list == null)
            return;
        foreach (var option in list)
        {
            if (option != null && option.nOptID != 0)
                RemoveGrantedSkill(unchecked((uint)option.nOptID));
        }
    }

    /// <summary>
    /// CGCharSkillBlock::GrantSkill (sub_5A1C10): the skill joins the learned skills in state 3
    /// (an entry of the ID already there stays), a passive skill is engaged (event 3), then the
    /// skill lists are rebuilt. False for an unknown ID.
    /// </summary>
    public bool GrantSkill(uint dwSkillID)
    {
        if (_refData?.FindSkill(dwSkillID) is not { } skill)
            return false;
        Skills.AddGranted(dwSkillID, skill);
        if (skill.BasicActivity == 0)
            _grantSkillEngine?.EngageGrantedSkill(this, dwSkillID);
        if (_grantSkillLevels != null)
            Skills.RebuildLists(_grantSkillLevels);
        return true;
    }

    /// <summary>
    /// CGCharSkillBlock::RemoveGrantedSkill (sub_5A1CE0): the skill leaves the learned skills, its
    /// actions that the player holds end (event 6, 0xB072 for 3, the parameters go; the buffs
    /// another caster put on stay), and the skill lists are rebuilt.
    /// </summary>
    public void RemoveGrantedSkill(uint dwSkillID)
    {
        Skills.RemoveLearned(dwSkillID);
        _grantSkillEngine?.EndActionsOfSkill(this, dwSkillID, bKeepTargetHeld: true);
        if (_grantSkillLevels != null)
            Skills.RebuildLists(_grantSkillLevels);
    }

    /// <summary>
    /// CGItemEquip::AttachOptLevelBonus (sub_498020): the plus bonus of a devil spirit, the abilities
    /// (<see cref="AttachAbilityByItemOptLevel"/>), then, when they answer 1, the granted skills
    /// (<see cref="AttachMagicOptByItemOptLevel"/>).
    /// </summary>
    private ushort AttachOptLevelBonus(InventoryItem item)
    {
        ushort wResult = AttachAbilityByItemOptLevel(item);
        if (wResult == 1)
            wResult = AttachMagicOptByItemOptLevel(item);
        return wResult;
    }

    /// <summary>
    /// CGItemEquip::DetachOptLevelBonus (NoOp_2, 0x498050): DetachMagicOptByItemOptLevel (sub_4984C0):
    /// the skills of the item's plus (_RefSkillByItemOptLevel) leave the learned skills (RemoveSkill:
    /// no rebuild, the actions stay). 1.
    /// </summary>
    public ushort DetachOptLevelBonus(InventoryItem item)
    {
        if (_refData is not { } refData)
            return 0x1811;
        IReadOnlyList<RefSkillByItemOptLevel> rows = refData.FindSkillsByItemOptLevel(unchecked((uint)item.Record.RefItemID), item.Record.OptLevel);
        for (int i = 0; i < rows.Count; ++i)
            Skills.RemoveLearned(rows[i].SkillID);
        return 1;
    }

    /// <summary>
    /// CGItemEquip::AttachAbilityByItemOptLevel (sub_498160): the magic options of the item's plus
    /// (_RefMagicOptByItemOptLevel) go onto the player (<see cref="ApplyMagicOptParam"/> with the
    /// row's value and its level's MLevel); an option without its level asserts: 0x1811. 1.
    /// </summary>
    private ushort AttachAbilityByItemOptLevel(InventoryItem item)
    {
        if (_refData is not { } refData)
            return 0x1811;
        IReadOnlyList<RefMagicOptByItemOptLevel> rows = refData.FindMagicOptsByItemOptLevel(unchecked((uint)item.Record.RefItemID), item.Record.OptLevel);
        for (int i = 0; i < rows.Count; ++i)
        {
            RefMagicOptByItemOptLevel row = rows[i];
            RefMagicOptLevel? level = refData.MagicOpt.FindMagicOptLevelEntry(row.MagicOptID);
            if (level?.Desc == null)
            {
                Diagnostics.AssertFail("CGItemEquip::AttachAbilityByItemOptLevel");
                return 0x1811;
            }
            ApplyMagicOptParam(item, level.Desc.Code, unchecked((int)row.Value), level.MLevel, null);
        }
        return 1;
    }

    /// <summary>
    /// CGItemEquip::AttachMagicOptByItemOptLevel (sub_498370): the skills of the item's plus
    /// (_RefSkillByItemOptLevel) join the learned skills as granted skills (AddGrantedSkill: no
    /// engagement, no rebuild). 1.
    /// </summary>
    private ushort AttachMagicOptByItemOptLevel(InventoryItem item)
    {
        if (_refData is not { } refData)
            return 0x1811;
        IReadOnlyList<RefSkillByItemOptLevel> rows = refData.FindSkillsByItemOptLevel(unchecked((uint)item.Record.RefItemID), item.Record.OptLevel);
        for (int i = 0; i < rows.Count; ++i)
        {
            if (refData.FindSkill(rows[i].SkillID) is { } skill)
                Skills.AddGranted(rows[i].SkillID, skill);
        }
        return 1;
    }

    /// <summary>
    /// CAlchemyMagicOptionOP::Apply (0x66B180): every magic parameter of the item (MagParamNum,
    /// asserted above 12) goes onto the player (<see cref="ApplyMagicOptParam"/> with its MLevel); a
    /// parameter without a descriptor asserts. 1.
    /// </summary>
    public ushort ApplyAlchemyMagicOptions(InventoryItem item)
    {
        ReferenceData? refData = _refData;
        byte byCount = item.GetMagParamNum();
        for (int i = 0; i < byCount; ++i)
        {
            uint dwValue = 0, dwMLevel = 0;
            RefMagicOptFunc? desc = null;
            if (refData != null)
                desc = item.GetMagParamDesc(refData, i, out _, out dwValue, out dwMLevel);
            if (desc != null)
                ApplyMagicOptParam(item, desc.Code, unchecked((int)dwValue), dwMLevel, null);
            else
                Diagnostics.AssertFail("CAlchemyMagicOptionOP::Apply: no descriptor");
        }
        return 1;
    }

    /// <summary>
    /// CGItemEquip::ApplyMagicOptParam (sub_498690): the effect of a magic option code on the
    /// player, under the item's key (the values as an unsigned int). "str" / "int" with 0 take the
    /// signed MLevel; "bri" / "brna" / "cri" add the BR / CHR of the item (0 when broken); "stra" /
    /// "inta" / "luca" / "mdia" add the base modifier of their entry; the resistances go to the
    /// skill block with the item as the source; "rals" / "reis" only with a target. The listed
    /// no-op codes return, any other code asserts.
    /// </summary>
    /// <remarks>
    /// "rals" (the elemental entries 27 .. 32 and four resistances under the set's SetID / source)
    /// and "reis" (<see cref="ApplySetItemOptLevel2ThisGroup"/>) act only with a target, which only
    /// the set item options pass (<see cref="ApplySetOptions"/>); the set's other options go under
    /// the item's key, as in the original.
    /// </remarks>
    public void ApplyMagicOptParam(InventoryItem item, uint dwCode, int nValue, uint dwMLevel, SetMagicOptionOp.SetSource? target)
    {
        ParamKeeper p = Params;
        uint dwKey = item.ParamKey;
        float fValue;
        switch (dwCode)
        {
            // the no-op codes
            case 0x6572:        // "er"
            case 0x6872:        // "hr"
            case 0x617065:      // "ape"
            case 0x726570:      // "rep"
            case 0x61737472:    // "astr"
            case 0x61746861:    // "atha"
            case 0x64757261:    // "dura"
            case 0x64757275:    // "duru"
            case 0x6C75636B:    // "luck"
            case 0x6E726570:    // "nrep"
            case 0x7265696E:    // "rein"
            case 0x736F6C69:    // "soli"
                return;

            // the elemental entries 27 .. 32 (27 and 28 for "fz")
            case 0x667A:        // "fz"
            case 0x6275:        // "bu"
            case 0x6573:        // "es"
            case 0x7073:        // "ps"
            case 0x7A62:        // "zb"
            {
                int nSecond = -1;
                int nID;
                if (dwCode > 0x667A)
                    nID = dwCode == 0x7073 ? 31 : 32;
                else if (dwCode == 0x667A)
                {
                    nID = 27;
                    nSecond = 28;
                }
                else if (dwCode == 0x6275)
                    nID = 30;
                else
                    nID = 29;
                fValue = (uint)nValue;
                p.Set((ushort)nID, ParamCategory.Base, dwKey, fValue);
                if (nSecond != -1)
                    p.Set((ushort)nSecond, ParamCategory.Base, dwKey, fValue);
                return;
            }

            case 0x6870:        // "hp"
            case 0x687061:      // "hpa"
                p.Set(3, ParamCategory.Base, dwKey, (uint)nValue);
                return;
            case 0x6D70:        // "mp"
            case 0x6D7061:      // "mpa"
                p.Set(4, ParamCategory.Base, dwKey, (uint)nValue);
                return;
            case 0x627269:      // "bri"
            case 0x62726E61:    // "brna"
            {
                int nBR = (int)(long)(item.IsBroken ? 0.0f : item.Stats?.BR ?? 0f);
                p.Set(10, ParamCategory.Base, dwKey, unchecked((uint)(nBR + nValue)));
                return;
            }
            case 0x637269:      // "cri"
            {
                int nCHR = (int)(long)(item.IsBroken ? 0.0f : item.Stats?.CHR ?? 0f);
                p.Set(12, ParamCategory.Base, dwKey, unchecked((uint)(nCHR + nValue)));
                return;
            }
            case 0x657261:      // "era"
                p.Set(9, ParamCategory.Rate, dwKey, (uint)nValue);
                return;
            case 0x687261:      // "hra"
                p.Set(11, ParamCategory.Rate, dwKey, (uint)nValue);
                return;
            case 0x6576626C:    // "evbl"
                p.Set(56, ParamCategory.Base, dwKey, (uint)nValue);
                return;
            case 0x65766372:    // "evcr"
                p.Set(57, ParamCategory.Base, dwKey, (uint)nValue);
                return;
            case 0x68706E61:    // "hpna"
                p.Set(52, ParamCategory.Rate, dwKey, (uint)nValue);
                return;
            case 0x6D706E61:    // "mpna"
                p.Set(53, ParamCategory.Rate, dwKey, (uint)nValue);
                return;
            case 0x68707267:    // "hprg"
                p.Set(25, ParamCategory.Rate, dwKey, (uint)nValue);
                return;
            case 0x6D707267:    // "mprg"
                p.Set(26, ParamCategory.Rate, dwKey, (uint)nValue);
                return;
            case 0x68706D70:    // "hpmp"
                fValue = (uint)nValue;
                p.Set(25, ParamCategory.Rate, dwKey, fValue);
                p.Set(26, ParamCategory.Rate, dwKey, fValue);
                return;
            case 0x64727561:    // "drua": entries 128 .. 131
                fValue = (uint)nValue;
                p.Set(128, ParamCategory.Base, dwKey, fValue);
                p.Set(129, ParamCategory.Base, dwKey, fValue);
                p.Set(130, ParamCategory.Base, dwKey, fValue);
                p.Set(131, ParamCategory.Base, dwKey, fValue);
                return;
            case 0x64617261:    // "dara": entries 174 .. 177, negative, multiply
                fValue = -(float)(uint)nValue;
                p.Set(174, ParamCategory.Multiply, dwKey, fValue);
                p.Set(175, ParamCategory.Multiply, dwKey, fValue);
                p.Set(176, ParamCategory.Multiply, dwKey, fValue);
                p.Set(177, ParamCategory.Multiply, dwKey, fValue);
                return;

            // strength (entry 1) and intellect (entry 2)
            case 0x737472:      // "str"
                fValue = nValue != 0 ? (uint)nValue : unchecked((int)dwMLevel);
                p.Set(1, ParamCategory.Base, dwKey, fValue);
                return;
            case 0x7374726A:    // "strj"
            case 0x73747276:    // "strv"
                p.Set(1, ParamCategory.Base, dwKey, (uint)nValue);
                return;
            case 0x73747261:    // "stra"
                nValue = unchecked(nValue + (int)(long)p.GetBaseModifier(1, dwKey));
                p.Set(1, ParamCategory.Base, dwKey, (uint)nValue);
                return;
            case 0x696E74:      // "int"
                fValue = nValue != 0 ? (uint)nValue : unchecked((int)dwMLevel);
                p.Set(2, ParamCategory.Base, dwKey, fValue);
                return;
            case 0x696E746A:    // "intj"
            case 0x696E7476:    // "intv"
                p.Set(2, ParamCategory.Base, dwKey, (uint)nValue);
                return;
            case 0x696E7461:    // "inta"
                nValue = unchecked(nValue + (int)(long)p.GetBaseModifier(2, dwKey));
                p.Set(2, ParamCategory.Base, dwKey, (uint)nValue);
                return;
            case 0x6C756361:    // "luca"
                nValue = unchecked(nValue + (int)(long)p.GetBaseModifier(173, dwKey));
                p.Set(173, ParamCategory.Base, dwKey, (uint)nValue);
                return;
            case 0x6D646961:    // "mdia"
                nValue = unchecked(nValue + (int)(long)p.GetBaseModifier(188, dwKey));
                p.Set(188, ParamCategory.Base, dwKey, (uint)nValue);
                return;
            case 0x756D6475:    // "umdu"
                p.Set(259, ParamCategory.Base, dwKey, (uint)nValue);
                return;

            // the resistances of the skill block (source: the item)
            case 0x72736C69:    // "rsli"
                SkillBlock.AddItemResist(0, (uint)nValue, item);
                return;
            case 0x72666569:    // "rfei"
                SkillBlock.AddItemResist(3, (uint)nValue, item);
                return;
            case 0x72737469:    // "rsti"
                SkillBlock.AddItemResist(7, (uint)nValue, item);
                return;
            case 0x72646969:    // "rdii"
                SkillBlock.AddItemResist(8, (uint)nValue, item);
                return;
            case 0x72637369:    // "rcsi"
                SkillBlock.AddItemResist(15, (uint)nValue, item);
                return;

            // the elemental entries and resistances with the target as the source (nothing without one)
            case 0x72616C73:    // "rals"
                if (target != null)
                {
                    fValue = (uint)nValue;
                    uint dwTargetKey = target.SetID;
                    p.Set(27, ParamCategory.Base, dwTargetKey, fValue);
                    p.Set(28, ParamCategory.Base, dwTargetKey, fValue);
                    p.Set(29, ParamCategory.Base, dwTargetKey, fValue);
                    p.Set(30, ParamCategory.Base, dwTargetKey, fValue);
                    p.Set(31, ParamCategory.Base, dwTargetKey, fValue);
                    p.Set(32, ParamCategory.Base, dwTargetKey, fValue);
                    SkillBlock.AddItemResist(15, (uint)nValue, target);
                    SkillBlock.AddItemResist(8, (uint)nValue, target);
                    SkillBlock.AddItemResist(0, (uint)nValue, target);
                    SkillBlock.AddItemResist(3, (uint)nValue, target);
                }
                return;
            case 0x72656973:    // "reis": the set item option level (only the low byte of the value)
                if (target != null)
                    ApplySetItemOptLevel2ThisGroup(target.SetID, (byte)nValue);
                return;

            default:
                Diagnostics.AssertFail("CGItemEquip::ApplyMagicOptParam: code " + dwCode.ToString("X", System.Globalization.CultureInfo.InvariantCulture));
                return;
        }
    }
}
