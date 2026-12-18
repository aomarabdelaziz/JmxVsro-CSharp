using OpenVSRO.SMC.Core;
using OpenVSRO.SMC.UI;

namespace OpenVSRO.SMC.Plugins.UserEdit;

// "Select New Item" (dialog 111): free or cash item, TID 2, TID 3 and the item of ItemData.
public sealed class ItemChooseDialog : EditDialog
{
    private static readonly (int Type, int Id, string Text)[] s_subtypes =
    [
        (1, 9, "Robe (European)"), (1, 1, "Robe (Chinese)"), (1, 2, "Armor (Chinese)"), (1, 10, "Armor (European)"),
        (1, 3, "Heavy Armor (Chinese)"), (1, 11, "Heavy Armor (European)"), (1, 12, "Accessory (European)"),
        (1, 5, "Accessory (Chinese)"), (1, 4, "Shield"), (1, 6, "Weapon"), (1, 7, "Extra"),
        (3, 1, "Recovery Potion"), (3, 2, "Cure Potion"), (3, 3, "Scroll"), (3, 4, "Bullet"), (3, 5, "Gold"),
        (3, 6, "Firework"), (3, 7, "CampFire"), (3, 8, "Specialty"), (3, 9, "Quest&Event"), (3, 10, "Alchemy-Reinforce"),
        (3, 11, "Alchemy-Enchant"), (3, 13, "Special"), (3, 14, "Gamble"), (3, 15, "Event Scripter"),
    ];

    private static readonly string[] s_genders = ["F", "M", "A"];
    private static readonly string[] s_countries = ["C", "I", "E", "A"];

    private readonly ComboBox _payment, _types, _subtypes, _items;
    // CB_RESETCONTENT sends no selection change: clearing a combo must not run its handler.
    private bool _bFilling;
    private uint _cash;
    private ushort _type, _subtype;

    public uint ItemId { get; private set; }

    public ItemChooseDialog() : base("Select New Item", 214, 97, (105, 77, 50, 13), (157, 77, 50, 13))
    {
        RLabel("TID 1", 10, 9, 37, 11);
        RLabel("Item Name", 11, 58, 37, 11);
        RLabel("TID 2", 10, 23, 37, 11);
        RLabel("TID 3", 10, 38, 37, 11);
        _payment = D.Combo(this, 54, 7, 153, 127);
        _items = D.Combo(this, 54, 56, 153, 186);
        _subtypes = D.Combo(this, 54, 36, 153, 127);
        _types = D.Combo(this, 54, 21, 153, 127);
        _payment.SelectedIndexChanged += (_, _) => _cash = (ushort)ComboData(_payment);
        _types.SelectedIndexChanged += (_, _) =>
        {
            _type = (ushort)ComboData(_types);
            FillSubtypes();
        };
        _subtypes.SelectedIndexChanged += (_, _) =>
        {
            if (_bFilling)
                return;
            _subtype = (ushort)ComboData(_subtypes);
            FillItems();
        };
        // The ID is kept as a WORD, as the original (CB_GETITEMDATA cast to WORD).
        _items.SelectedIndexChanged += (_, _) =>
        {
            if (!_bFilling)
                ItemId = (ushort)ComboData(_items);
        };
        AddItem(_payment, "Free Item", 0);
        AddItem(_payment, "Cash Item", 1);
        AddItem(_types, "Equip Item", 1);
        AddItem(_types, "Container Item", 2);
        AddItem(_types, "Expendable Item", 3);
        _items.DropDownWidth = 450;
    }

    protected override bool OnOk()
    {
        if (ItemId != 0)
            return true;
        SmcLog.Write(SmcLog.Warning, "Invalid Item id 0!");
        return false;
    }

    private void FillSubtypes()
    {
        _bFilling = true;
        _subtypes.Items.Clear();
        _bFilling = false;
        foreach ((int nType, int nId, string text) in s_subtypes)
        {
            if (_type == nType)
                AddItem(_subtypes, text, nId);
        }
    }

    private void FillItems()
    {
        _bFilling = true;
        _items.Items.Clear();
        _bFilling = false;
        GameRefData? data = GameRefData.Instance;
        if (data == null)
            return;
        _items.BeginUpdate();
        foreach (RefObjItem item in data.GetItemList(_cash == 1, _type, _subtype))
        {
            string gender = (uint)item.ReqGender < s_genders.Length ? s_genders[item.ReqGender] : string.Empty;
            string country = item.Country < s_countries.Length ? s_countries[item.Country] : string.Empty;
            AddItem(_items, $"{country}{gender} {ItemText.Name((uint)item.Id)} [{item.Id}][{item.CodeName128}]", item.Id);
        }
        _items.EndUpdate();
    }
}

// "Edit Gold In Chest" (dialog 112).
public sealed class ChestGoldDialog : EditDialog
{
    private readonly TextBox _new;

    public long Gold { get; private set; }

    public ChestGoldDialog(long gold) : base("Edit Gold In Chest", 188, 60, (77, 39, 50, 14), (131, 39, 50, 14))
    {
        Gold = gold;
        RLabel("Gold In Chest", 7, 9, 46, 11);
        ReadOnlyEdit(56, 7, 125, 12).Text = gold.ToString();
        RLabel("New!", 7, 22, 46, 11);
        _new = EditUi.NumberOnly(D.Edit(this, 56, 21, 125, 12));
        _new.Text = gold.ToString();
    }

    protected override bool OnOk()
    {
        if (!EditNumber.Int64(_new.Text, out long gold))
            return false;
        Gold = gold;
        return true;
    }
}

// The names of the variance slots of an equipment (GetUserEditVarianceName); "" for a slot the
// item has not.
public static class ItemVariance
{
    private static readonly string[] s_armor =
    [
        "IVS_ARMOR_DURABILITY", "IVS_ARMOR_PHY_SPECIALIZE", "IVS_ARMOR_MAG_SPECIALIZE", "IVS_ARMOR_PHY_DEFENSE",
        "IVS_ARMOR_MAG_DEFENSE", "IVS_ARMOR_EVASION_RATIO",
    ];

    private static readonly string[] s_weapon =
    [
        "IVS_WEAPON_DURABILITY", "IVS_WEAPON_PHY_SPECIALIZE", "IVS_WEAPON_MAG_SPECIALIZE", "IVS_WEAPON_HIT_RATIO",
        "IVS_WEAPON_PHY_DMG", "IVS_WEAPON_MAG_DMG", "IVS_WEAPON_CRITICAL_HITRATIO",
    ];

    private static readonly string[] s_shield =
    [
        "IVS_SHIELD_DURABILITY", "IVS_SHIELD_PHY_SPECIALIZE", "IVS_SHIELD_MAG_SPECIALIZE", "IVS_SHIELD_BLOCK_RATIO",
        "IVS_SHIELD_PHY_DEFENSE", "IVS_SHIELD_MAG_DEFENSE",
    ];

    private static readonly string[] s_accessory = ["IVS_ACCESSORY_PHY_ABSORB_RATIO", "IVS_ACCESSORY_MAG_ABSORB_RATIO"];

    public static string Name(RefObjItem item, int nSlot)
    {
        RefTypeId type = item.TypeId;
        if (!type.IsEquip)
            return string.Empty;
        string[]? names = type.TypeId3 switch
        {
            1 or 2 or 3 or 9 or 10 or 11 => s_armor,
            4 when type.TypeId4 is 1 or 2 => s_shield,
            5 or 12 => s_accessory,
            6 => s_weapon,
            _ => null,
        };
        return names != null && nSlot >= 0 && nSlot < names.Length ? names[nSlot] : string.Empty;
    }
}

// "Item Variance" (dialog 109): a slot (fixed when editing one) and its value 1..31.
public sealed class ItemVarianceDialog : EditDialog
{
    private readonly ComboBox _slots;
    private readonly TextBox _value;

    public byte Slot { get; private set; }
    public byte Value { get; private set; }

    // bySlot 255: a new slot.
    public ItemVarianceDialog(RefObjItem item, byte bySlot, byte byValue) :
        base("Item Variance", 234, 75, (123, 54, 50, 14), (177, 54, 50, 14))
    {
        Slot = bySlot;
        Value = byValue;
        RLabel("ItemName", 7, 8, 45, 10);
        ReadOnlyEdit(58, 7, 169, 12).Text = ItemText.Name((uint)item.Id);
        RLabel("Variance Slot", 7, 23, 45, 10);
        RLabel("Value", 7, 37, 45, 10);
        _slots = D.Combo(this, 58, 21, 169, 100);
        _value = EditUi.NumberOnly(D.Edit(this, 58, 36, 169, 12));
        for (byte by = 0; by < 12; ++by)
        {
            string name = ItemVariance.Name(item, by);
            if (name.Length != 0)
                AddItem(_slots, name, by);
        }
        if (_slots.Items.Count <= 0)
        {
            SmcLog.Write(SmcLog.Warning, "Invalid Equip Item");
            return;
        }
        int nIndex = bySlot == 255 ? 0 : bySlot;
        _slots.SelectedIndex = nIndex < _slots.Items.Count ? nIndex : -1;
        _value.Text = byValue.ToString();
        if (bySlot != 255)
            _slots.Enabled = false;
    }

    protected override bool OnOk()
    {
        if (!EditNumber.Byte(_value.Text, out byte byValue))
            return false;
        if (byValue == 0 || byValue > 31)
        {
            SmcLog.Write(SmcLog.Warning, "Invalid Value Range. 1 ~ 31");
            return false;
        }
        if (_slots.SelectedIndex < 0)
            return false;
        Slot = (byte)ComboData(_slots);
        Value = byValue;
        return true;
    }
}

// "Magic Option Edit" (dialog 110): an option the item can have (by the race of its country,
// its degree and groups, not one whose kind (Param1) it already has) and its value in the
// option's range.
public sealed class ItemMagOptDialog : EditDialog
{
    private static readonly string[] s_boundedNames =
    [
        "MATTR_STR", "MATTR_INT", "MATTR_ATHANASIA", "MATTR_SOLID", "MATTR_LUCK", "MATTR_RESIST_FROSTBITE",
        "MATTR_RESIST_ESHOCK", "MATTR_RESIST_BURN", "MATTR_RESIST_POISON", "MATTR_RESIST_ZOMBIE", "MATTR_DUR", "MATTR_HR",
        "MATTR_EVADE_BLOCK", "MATTR_EVADE_CRITICAL", "MATTR_ER", "MATTR_HP", "MATTR_MP", "MATTR_ASTRAL", "MATTR_REPAIR",
        "MATTR_AVATAR_STR", "MATTR_AVATAR_INT", "MATTR_AVATAR_HR", "MATTR_AVATAR_ER", "MATTR_AVATAR_HP", "MATTR_AVATAR_MP",
        "MATTR_STR_AVATAR", "MATTR_INT_AVATAR",
    ];

    private readonly RefObjItem _item;
    private readonly IReadOnlyList<MagicValue> _existing;
    private readonly ComboBox _options;
    private readonly TextBox _minimum, _maximum, _value;

    public MagicValue Option { get; private set; }

    public ItemMagOptDialog(RefObjItem item, MagicValue option, IReadOnlyList<MagicValue> existing) :
        base("Magic Option Edit", 238, 100, (126, 79, 50, 14), (179, 79, 50, 14))
    {
        _item = item;
        _existing = existing;
        Option = option;
        RLabel("Magic Option", 7, 23, 45, 10);
        _options = D.Combo(this, 59, 21, 169, 137);
        RLabel("OptVal (MIN)", 7, 36, 45, 10);
        RLabel("OptVal (MAX)", 7, 51, 45, 10);
        _minimum = ReadOnlyEdit(59, 35, 169, 12);
        _value = EditUi.NumberOnly(D.Edit(this, 59, 63, 169, 12));
        RLabel("OptVal", 7, 64, 45, 10);
        _maximum = ReadOnlyEdit(59, 49, 169, 12);
        RLabel("ItemName", 8, 9, 45, 10);
        ReadOnlyEdit(59, 7, 169, 12).Text = ItemText.Name((uint)item.Id);
        FillOptions();
        _options.SelectedIndexChanged += (_, _) => ShowRange((ushort)ComboData(_options), -1);
        if (option.Id != 0)
        {
            _options.Enabled = false;
            ShowRange((ushort)option.Id, option.Value);
        }
    }

    // MATTR_REINFORCE_ITEM, MATTR_DEC_MAXDUR and MATTR_NOT_REPARABLE take any degree.
    public static bool SpecialLevel(RefMagicOption option) =>
        option.Is("MATTR_REINFORCE_ITEM") || option.Is("MATTR_DEC_MAXDUR") || option.Is("MATTR_NOT_REPARABLE");

    // The value range of an option: MATTR_DEC_MAXDUR from Param3 to Param4, the special ones 0,
    // the known kinds the smallest and largest non-zero WORD of Param2..Param4.
    public static (int Minimum, int Maximum) GetRange(RefMagicOption? option)
    {
        if (option == null)
            return (0, 0);
        if (option.Is("MATTR_DEC_MAXDUR"))
            return (option.Param[2], option.Param[3]);
        if (SpecialLevel(option))
            return (0, 0);
        foreach (string name in s_boundedNames)
        {
            if (!option.Is(name))
                continue;
            int nMinimum = 100000, nMaximum = 0;
            for (int nParam = 1; nParam <= 3; ++nParam)
            {
                uint dwPair = (uint)option.Param[nParam];
                foreach (int nValue in new[] { (int)(dwPair & 0xFFFF), (int)(dwPair >> 16) })
                {
                    if (nValue != 0 && nValue < nMinimum)
                        nMinimum = nValue;
                    if (nValue > nMaximum)
                        nMaximum = nValue;
                }
            }
            return (nMinimum, nMaximum);
        }
        SmcLog.Write(SmcLog.Warning, "Unknown Magic Option Code!!");
        return (0, 0);
    }

    private static bool MatchesGroup(string group, RefObjItem item)
    {
        int nSubtype = item.TypeId.TypeId3, nKind = item.TypeId.TypeId4;
        bool bArmor = nSubtype is 1 or 2 or 3 or 9 or 10 or 11;
        bool bAccessory = nSubtype is 5 or 12;
        bool? bMatch = group switch
        {
            "weapon" => nSubtype == 6,
            "armor" => bArmor,
            "accessory" => bAccessory,
            "sword" => nSubtype == 6 && nKind == 2,
            "blade" => nSubtype == 6 && nKind == 3,
            "spear" => nSubtype == 6 && nKind == 4,
            "tblade" => nSubtype == 6 && nKind == 5,
            "bow" => nSubtype == 6 && nKind == 6,
            "helm" => bArmor && nKind == 1,
            "shoulderguard" => bArmor && nKind == 2,
            "mail" => bArmor && nKind == 3,
            "pants" => bArmor && nKind == 4,
            "gauntlet" => bArmor && nKind == 5,
            "boots" => bArmor && nKind == 6,
            "shield" => nSubtype == 4 && nKind is 1 or 2,
            "earring" => bAccessory && nKind == 1,
            "necklace" => bAccessory && nKind == 2,
            "ring" => bAccessory && nKind == 3,
            "avatar_helm" => nSubtype == 13 && nKind == 1,
            "avatar_mail" => nSubtype == 13 && nKind == 2,
            "avatar_mail_addon" => nSubtype == 13 && nKind == 3,
            "avatar_extra" => nSubtype == 13 && nKind == 4,
            _ => null,
        };
        return bMatch ?? group == item.CodeName128;
    }

    private static bool MatchesItem(RefMagicOption option, RefObjItem item)
    {
        int nDegree = (item.ItemClass - 1) / 3 + 1;
        if (option.Service != 1 || (option.MLevel != nDegree && !SpecialLevel(option)))
            return false;
        for (int i = 0; i < option.AvailItemGroup.Length; ++i)
        {
            if (item.ItemClass >= option.ReqClass[i] && MatchesGroup(option.AvailItemGroup[i], item))
                return true;
        }
        return false;
    }

    private void FillOptions()
    {
        GameRefData? data = GameRefData.Instance;
        SortedSet<ushort>? ids = data?.GetMagicOptionSet(_item.Country);
        if (data == null || ids == null)
        {
            SmcLog.Write(SmcLog.Warning, "Cannot find MagicOptAssign By Country");
            return;
        }
        HashSet<int> used = [];
        foreach (MagicValue existing in _existing)
        {
            RefMagicOption? option = data.GetMagicOption(existing.Id);
            if (option != null)
                used.Add(option.Param[0]);
        }
        foreach (ushort wId in ids)
        {
            RefMagicOption? option = data.GetMagicOption(wId);
            if (option == null || (wId != Option.Id && (!MatchesItem(option, _item) || used.Contains(option.Param[0]))))
                continue;
            string title = SpecialLevel(option) || wId == Option.Id ? $"{option.MOptName128} [+ {option.MLevel}]" : option.MOptName128;
            AddItem(_options, title, wId);
            if (wId == Option.Id)
            {
                // SelectUserEditComboString: the first item starting with the title.
                for (int i = 0; i < _options.Items.Count; ++i)
                {
                    if ((_options.Items[i]?.ToString() ?? string.Empty).StartsWith(title, StringComparison.OrdinalIgnoreCase))
                    {
                        _options.SelectedIndex = i;
                        break;
                    }
                }
            }
        }
    }

    private void ShowRange(ushort wId, int nInitial)
    {
        (int nMinimum, int nMaximum) = GetRange(GameRefData.Instance?.GetMagicOption(wId));
        _minimum.Text = EditNumber.Signed(nMinimum);
        _maximum.Text = EditNumber.Signed(nMaximum);
        _value.Text = EditNumber.Signed(nInitial == -1 ? nMinimum : nInitial);
        _minimum.Enabled = false;
        _maximum.Enabled = false;
        _value.Enabled = nMaximum != nMinimum;
    }

    protected override bool OnOk()
    {
        ushort wId = (ushort)ComboData(_options);
        if (wId == 0)
        {
            SmcLog.Write(SmcLog.Warning, "No Magic Option Selected!");
            return false;
        }
        if (!EditNumber.Int32(_value.Text, out int nValue))
            return false;
        (int nMinimum, int nMaximum) = GetRange(GameRefData.Instance?.GetMagicOption(wId));
        if ((uint)nValue < (uint)nMinimum || (uint)nValue > (uint)nMaximum)
        {
            MessageBox.Show(this, "Insert Invalid data", "error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }
        Option = new MagicValue(wId, nValue);
        return true;
    }
}

// "Editing Item" (dialog 108): an item row in steps (option level, variance, magic options,
// creator and count / durability); OK asks and keeps the edited row in Item.
public sealed class ItemEditDialog : EditDialog
{
    private const int StageNone = 0, StageEnhancement = 1, StageVariance = 2, StageMagic = 3, StageCount = 4, StageDone = 5;

    private static readonly (string Name, string Text)[] s_descriptions =
    [
        ("MATTR_STR", "STR +{0}"), ("MATTR_INT", "INT +{0}"), ("MATTR_RESIST_FROSTBITE", "Frozen Time -{0}%"),
        ("MATTR_RESIST_ESHOCK", "Electric Shock -{0}%"), ("MATTR_RESIST_BURN", "Burning Time -{0}%"),
        ("MATTR_RESIST_POISON", "Poisoned Time -{0}%"), ("MATTR_RESIST_ZOMBIE", "Zombied Time -{0}%"),
        ("MATTR_ATHANASIA", "Athanasia({0} Times)"), ("MATTR_SOLID", "Solid({0} Times)"), ("MATTR_LUCK", "Luck({0} Times)"),
        ("MATTR_DUR", "Dur +{0}%"), ("MATTR_HR", "HR +{0}%"), ("MATTR_EVADE_BLOCK", "Evade Block +{0}%"),
        ("MATTR_EVADE_CRITICAL", "Evade Critical +{0}%"), ("MATTR_ER", "Er +{0}%"), ("MATTR_HP", "HP +{0}"),
        ("MATTR_MP", "MP +{0}"), ("MATTR_ASTRAL", "Astral +{0}"), ("MATTR_REPAIR", "Rep +{0}"),
        ("MATTR_AVATAR_STR", "Avatar STR +{0}"), ("MATTR_AVATAR_INT", "Avatar INT +{0}"), ("MATTR_AVATAR_HR", "Avatar HR +{0}%"),
        ("MATTR_AVATAR_ER", "Avatar ER +{0}%"), ("MATTR_AVATAR_HP", "Avatar HP +{0}"), ("MATTR_AVATAR_MP", "Avatar MP +{0}"),
        ("MATTR_AVATAR_DRUA", "Avatar Damage Rate Up +{0}%"), ("MATTR_AVATAR_DARA", "Avatar Damage Absorption Rate Up +{0}%"),
        ("MATTR_AVATAR_MDIA", "Avatar Monster Defence Ignore {0} Percentage"),
        ("MATTR_AVATAR_HPRG", "Avatar HP Regeneration Ratio +{0}%"), ("MATTR_AVATAR_MPRG", "Avatar MP Regeneration Ratio +{0}%"),
        ("MATTR_STR_AVATAR", "Avatar Extra MP Regeneration Ratio +{0}%"),
        ("MATTR_INT_AVATAR", "Avatar Extra MP Regeneration Ratio +{0}%"),
    ];

    private readonly RefObjItem? _reference;
    private readonly ListView _variances, _magic;
    private readonly TextBox _owner, _slot, _itemId, _itemName, _creator, _count, _variance, _enhancement, _newVariance,
                             _newEnhancement, _newCreator, _newCount, _maxCount;
    private readonly Button _validateVariance, _validateMagic, _validateEnhancement, _validateCount, _applyVariance;
    private long _varianceBits;
    private List<MagicValue> _options = [];

    public ItemRecord Item { get; }

    public ItemEditDialog(ItemRecord item) : base("Editing Item", 514, 266, (398, 242, 50, 14), (452, 242, 54, 14), "Update")
    {
        Item = item.Clone();
        D.Group(this, "Basic", 7, 7, 247, 69);
        RLabel("ItemName", 15, 59, 31, 11);
        _owner = ReadOnlyEdit(55, 19, 124, 12);
        RLabel("Slot", 15, 33, 31, 11);
        _slot = ReadOnlyEdit(55, 32, 124, 12);
        RLabel("ItemID", 15, 46, 31, 11);
        _itemId = ReadOnlyEdit(55, 45, 124, 12);
        D.Group(this, "Step 2 : Edit Variance", 7, 130, 248, 129);
        D.Group(this, "Step 3: Edit Magic Options", 259, 7, 247, 141);
        _magic = D.List(this, 265, 21, 236, 107, ("Idx", 30), ("ID", 25), ("OptName", 140), ("Desc", 110), ("Value", 60));
        _magic.Columns[1].TextAlign = HorizontalAlignment.Center;
        _variances = D.List(this, 13, 164, 236, 75, ("Slot", 40), ("VarName", 200), ("Value", 40));
        RLabel("Creator", 291, 170, 26, 11);
        _creator = ReadOnlyEdit(319, 167, 66, 12);
        RLabel("Cnt / Dur", 285, 194, 32, 11);
        _count = ReadOnlyEdit(319, 193, 66, 12);
        D.Label(this, "Variance", 19, 147, 31, 11);
        _variance = ReadOnlyEdit(55, 146, 66, 12);
        D.Label(this, "OptLvl", 25, 94, 26, 11);
        _enhancement = ReadOnlyEdit(55, 93, 66, 12);
        _newVariance = EditUi.NumberOnly(D.Edit(this, 143, 146, 66, 12));
        _newEnhancement = EditUi.NumberOnly(D.Edit(this, 143, 93, 66, 12));
        D.Label(this, "==>", 125, 147, 12, 11);
        D.Label(this, "==>", 126, 95, 12, 11);
        _validateVariance = D.Button(this, "Validate", 179, 242, 70, 11, (_, _) => ValidateVariance());
        _validateMagic = D.Button(this, "Validate", 431, 131, 70, 12, (_, _) => ValidateMagic());
        _newCreator = D.Edit(this, 405, 167, 66, 12);
        _newCreator.MaxLength = 16;
        _newCount = EditUi.NumberOnly(D.Edit(this, 405, 193, 66, 12));
        D.Label(this, "==>", 389, 167, 12, 11);
        D.Label(this, "==>", 389, 194, 12, 11);
        _validateEnhancement = D.Button(this, "Validate", 179, 110, 70, 12, (_, _) => ValidateEnhancement());
        D.Button(this, "Clear", 328, 242, 65, 14, (_, _) => RefreshFields());
        RLabel("Owner", 15, 21, 31, 11);
        _itemName = ReadOnlyEdit(55, 58, 124, 12);
        D.Group(this, "Step 1 : Edit Option Level", 7, 79, 247, 48);
        D.Group(this, "Step 4: Edit Creator && Count/Duration", 259, 152, 247, 76);
        _validateCount = D.Button(this, "Validate", 430, 211, 70, 12, (_, _) => ValidateCount());
        D.Label(this, "Notice: Generally Maximum OptLvl Is 8!", 23, 110, 128, 9);
        _applyVariance = D.Button(this, "Apply!", 214, 146, 35, 12, (_, _) => ApplyVariance());
        RLabel("Max Cnt / Dur", 265, 182, 52, 11);
        _maxCount = ReadOnlyEdit(319, 180, 66, 12);
        foreach (Control control in Controls)
        {
            if (control is GroupBox)
                control.SendToBack();
        }
        EditUi.OnRightClick(_variances, () => OnListMenu(_variances));
        EditUi.OnRightClick(_magic, () => OnListMenu(_magic));
        _reference = GameRefData.Instance?.GetItem(Item.RefItemId);
        RefreshFields();
    }

    // DescribeMagic: the text of an option and its value.
    private static string DescribeMagic(RefMagicOption option, int nValue)
    {
        if (!option.AttrType.Contains('+'))
        {
            if (!option.AttrType.Contains('-'))
                return "Unknown";
            if (option.Is("MATTR_DEC_MAXDUR"))
                return $"Max Dura -{nValue}%";
            if (option.Is("MATTR_NOT_REPARABLE"))
                return $"Unrepairable (Max Dura +{option.Param[2]}%)";
            return "Unknown";
        }
        if (option.Is("MATTR_REINFORCE_ITEM"))
        {
            uint dwMilliseconds = (uint)nValue;
            return dwMilliseconds < 60000
                ? $"Reinforce +{option.Param[2]} ({(int)(dwMilliseconds / 1000)} Sec)"
                : $"Reinforce +{option.Param[2]} ({(int)(dwMilliseconds / 60000)} Min {(int)(dwMilliseconds % 60000 / 1000)} Sec)";
        }
        foreach ((string name, string text) in s_descriptions)
        {
            if (option.Is(name))
                return string.Format(text, nValue);
        }
        return "Unknown";
    }

    private void RefreshFields()
    {
        ShowBasicFields();
        _variances.Items.Clear();
        _magic.Items.Clear();
        if (_reference == null)
        {
            EnableStage(StageNone);
            return;
        }
        if (!_reference.TypeId.IsEquip)
        {
            UpdateMaximum();
            EnableStage(StageCount);
            return;
        }
        _varianceBits = Item.Variance;
        _variance.Text = Item.Variance.ToString();
        _newVariance.Text = Item.Variance.ToString();
        _enhancement.Text = Item.Enhancement.ToString();
        _newEnhancement.Text = Item.Enhancement.ToString();
        _options = [.. Enumerable.Repeat(new MagicValue(0, 0), ItemRecord.MagicSlots)];
        GameRefData? data = GameRefData.Instance;
        for (int i = 0; i < _options.Count && i < Item.MagicCount; ++i)
        {
            MagicValue value = Item.GetMagic(i);
            RefMagicOption? option = data?.GetMagicOption(value.Id);
            // The value of MATTR_REPAIR is edited one less than it is stored.
            if (option != null && option.Is("MATTR_REPAIR"))
                value = value with { Value = value.Value - 1 };
            _options[i] = value;
        }
        ShowVariance();
        ShowMagic();
        EnableStage(StageEnhancement);
    }

    private void ShowBasicFields()
    {
        _itemId.Text = EditNumber.Signed((long)(uint)Item.Id);
        _itemName.Text = ItemText.Name(Item.RefItemId);
        _slot.Text = Item.Slot.ToString();
        _owner.Text = Item.Owner;
        string creator = Item.Creator;
        _creator.Text = creator;
        _count.Text = EditNumber.Signed(Item.CountOrDurability);
        // EM_SETLIMITTEXT 16 only limits typing: a longer creator shows whole (OK cuts it, see
        // ItemRecord.SetCreator).
        _newCreator.Text = creator;
        _newCount.Text = EditNumber.Signed(Item.CountOrDurability);
        _maxCount.Text = string.Empty;
    }

    private void ShowVariance()
    {
        _variances.Items.Clear();
        for (int nSlot = 0; nSlot < 12; ++nSlot)
        {
            int nValue = (int)((_varianceBits >> (5 * nSlot)) & 31);
            if (nValue == 0)
                continue;
            Lists.AddRow(_variances, nSlot, nSlot, ItemVariance.Name(_reference!, nSlot), nValue);
        }
    }

    private void ShowMagic()
    {
        _magic.Items.Clear();
        GameRefData? data = GameRefData.Instance;
        for (int nSlot = 0; nSlot < _options.Count; ++nSlot)
        {
            MagicValue value = _options[nSlot];
            if (value.Id == 0)
                continue;
            RefMagicOption? option = data?.GetMagicOption(value.Id);
            Lists.AddRow(_magic, nSlot, nSlot, (ushort)value.Id, option?.MOptName128 ?? string.Empty,
                         option != null ? DescribeMagic(option, value.Value) : string.Empty, value.Value);
        }
    }

    private void EnableStage(int nStage)
    {
        _newEnhancement.Enabled = nStage == StageEnhancement;
        _validateEnhancement.Enabled = nStage == StageEnhancement;
        _newVariance.Enabled = nStage == StageVariance;
        _variances.Enabled = nStage == StageVariance;
        _validateVariance.Enabled = nStage == StageVariance;
        _applyVariance.Enabled = nStage == StageVariance;
        _magic.Enabled = nStage == StageMagic;
        _validateMagic.Enabled = nStage == StageMagic;
        _newCreator.Enabled = nStage == StageCount;
        _newCount.Enabled = nStage == StageCount;
        _validateCount.Enabled = nStage == StageCount;
        OkButton.Enabled = nStage == StageDone;
    }

    private void ValidateEnhancement()
    {
        if (EditNumber.Byte(_newEnhancement.Text, out _))
            EnableStage(StageVariance);
        else
            SmcLog.Write(SmcLog.Warning, "Invalid OptLvl Value, OptLvl : 0 ~ 255");
    }

    private void ValidateVariance()
    {
        if (EditNumber.Int64(_newVariance.Text, out _))
            EnableStage(StageMagic);
    }

    private void ValidateMagic()
    {
        EnableStage(StageCount);
        UpdateMaximum();
    }

    private void ValidateCount()
    {
        if (_reference == null)
            return;
        RefTypeId type = _reference.TypeId;
        if (type.IsEquip && type.TypeId3 is 5 or 7 or 12 or 13)
        {
            EnableStage(StageDone);
            return;
        }
        if (!EditNumber.Int32(_maxCount.Text, out int nMaximum) || !EditNumber.Int32(_newCount.Text, out int nCount))
            return;
        if (nCount <= 0)
            SmcLog.Write(SmcLog.Warning, "Count/Duration must be lager than 0");
        else if (nCount > nMaximum)
            SmcLog.Write(SmcLog.Warning, "Count/Duration is lager than maximum");
        else
            EnableStage(StageDone);
    }

    // The maximum count / durability: MaxStack, or for equipment the durability of the variance
    // (the item's Dur_L..Dur_U by the first slot) changed by the first durability option.
    // Accessories have none.
    private void UpdateMaximum()
    {
        RefObjItem reference = _reference!;
        RefTypeId type = reference.TypeId;
        int nMaximum = reference.MaxStack;
        if (type.IsEquip)
        {
            if (type.TypeId3 is 5 or 12)
            {
                _maxCount.Text = "0";
                _count.Text = "0";
                _newCount.Text = "0";
                _newCount.Enabled = false;
                return;
            }
            if (!EditNumber.Int64(_newVariance.Text, out long bits))
                return;
            float fBase = (float)(reference.DurL + (bits & 31) * (reference.DurU - reference.DurL) / 32.0);
            nMaximum = (int)fBase;
            GameRefData? data = GameRefData.Instance;
            for (int i = 0; data != null && i < _options.Count; ++i)
            {
                MagicValue value = _options[i];
                RefMagicOption? option = value.Id != 0 ? data.GetMagicOption(value.Id) : null;
                if (option == null)
                    continue;
                double dPercent;
                if (option.Is("MATTR_DEC_MAXDUR"))
                    dPercent = -(double)(uint)value.Value;
                else if (option.Is("MATTR_INC_MAXDUR"))
                    dPercent = (uint)value.Value;
                else if (option.Is("MATTR_NOT_REPARABLE"))
                    dPercent = (uint)option.Param[2];
                else
                    continue;
                nMaximum = (int)(float)(fBase + dPercent * fBase / 100.0);
                break;
            }
        }
        _maxCount.Text = EditNumber.Signed(nMaximum);
        _count.Text = EditNumber.Signed(Item.CountOrDurability);
        _newCount.Text = EditNumber.Signed(Item.CountOrDurability);
    }

    private void ApplyVariance()
    {
        if (_reference == null || !EditNumber.Int64(_newVariance.Text, out long bits))
            return;
        _varianceBits = bits;
        ShowVariance();
    }

    private const int AddEntry = 1, RemoveEntry = 2, ModifyEntry = 3;

    private void OnListMenu(ListView list)
    {
        if (_reference == null)
            return;
        int nSlot = list.SelectedItems.Count != 0 && list.SelectedItems[0].Tag is int n ? n : -1;
        List<(string, bool, Action)> items = [("Add New", true, () => OnListCommand(list, AddEntry, nSlot))];
        if (nSlot != -1)
        {
            items.Add(("Remove Selected", true, () => OnListCommand(list, RemoveEntry, nSlot)));
            items.Add(("Modify Selected", true, () => OnListCommand(list, ModifyEntry, nSlot)));
        }
        EditUi.ShowMenu(this, [.. items]);
    }

    private void OnListCommand(ListView list, int nCommand, int nSlot)
    {
        if (list == _variances)
            EditVariance(nCommand, nSlot);
        else
            EditMagic(nCommand, nSlot);
    }

    private void EditVariance(int nCommand, int nSlot)
    {
        byte byValue = 0;
        if (nCommand != RemoveEntry)
        {
            byte byInitial = nSlot < 0 ? (byte)0 : (byte)((_varianceBits >> (5 * nSlot)) & 31);
            using ItemVarianceDialog dialog = new(_reference!, nCommand == AddEntry ? (byte)255 : (byte)nSlot,
                                                  nCommand == AddEntry ? (byte)0 : byInitial);
            if (dialog.ShowDialog(this) != DialogResult.OK)
                return;
            nSlot = dialog.Slot;
            byValue = dialog.Value;
            if (nCommand == AddEntry && ((_varianceBits >> (nSlot * 5)) & 31) != 0
                && MessageBox.Show(this, "Same Slot Exists! Overwrite?", "Variance Slot", MessageBoxButtons.YesNo,
                                   MessageBoxIcon.Warning) != DialogResult.Yes)
                return;
        }
        if (nSlot < 0 || nSlot >= 12)
            return;
        int nShift = 5 * nSlot;
        _varianceBits = (long)(((ulong)_varianceBits & ~(31UL << nShift)) | ((ulong)byValue << nShift));
        _newVariance.Text = _varianceBits.ToString();
        ShowVariance();
    }

    private void EditMagic(int nCommand, int nSlot)
    {
        MagicValue option = new(0, 0);
        if (nCommand == AddEntry)
        {
            nSlot = 0;
            while (nSlot < _options.Count && _options[nSlot].Id != 0)
                ++nSlot;
        }
        if (nSlot < 0 || nSlot >= _options.Count)
            return;
        if (nCommand != RemoveEntry)
        {
            option = _options[nSlot];
            using ItemMagOptDialog dialog = new(_reference!, option, _options);
            if (dialog.ShowDialog(this) != DialogResult.OK)
                return;
            option = dialog.Option;
        }
        _options[nSlot] = option;
        ShowMagic();
    }

    protected override bool OnOk()
    {
        if (_reference == null)
            return false;
        // Only equipment goes through the option level and variance steps.
        if (_reference.TypeId.IsEquip)
        {
            if (!EditNumber.Byte(_newEnhancement.Text, out byte byEnhancement))
                return false;
            Item.Enhancement = byEnhancement;
            if (!EditNumber.Int64(_newVariance.Text, out long variance))
                return false;
            Item.Variance = variance;
        }
        if (!EditNumber.UInt32(_newCount.Text, out uint dwCount))
            return false;
        Item.CountOrDurability = dwCount;
        GameRefData? data = GameRefData.Instance;
        // The options in slot order; the slots after the count keep their bytes. A non-equipment
        // item (no option list) ends with no options, as the original.
        byte byCount = 0;
        foreach (MagicValue value in _options)
        {
            if (value.Id == 0)
                continue;
            MagicValue stored = value;
            RefMagicOption? option = data?.GetMagicOption(value.Id);
            if (option != null && option.Is("MATTR_REPAIR"))
                stored = value with { Value = value.Value + 1 };
            Item.SetMagic(byCount++, stored);
        }
        Item.MagicCount = byCount;
        Item.SetCreator(_newCreator.Text);
        return MessageBox.Show(this, "CAUTION: Are you want to modify this item permanantly?", "Item modify",
                               MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes;
    }
}
