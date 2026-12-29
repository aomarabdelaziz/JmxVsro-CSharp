using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects.Params;
using JmxVsro.GameServer.Skills;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Objects;

// The stats of the items a player wears (GObjPC_Equip.cpp: sub_4E3760, CGObjPC::RemoveItemParamEntries;
// RemoveParamKeeperItemEntry 0x497830) and the stats message (CGObjPC::SendCharStats).
public sealed partial class PlayerCharacter
{
    /// <summary>The stats of a player to its client (CGObjPC::SendCharStats).</summary>
    public const ushort MsgCharStats = 0x303D;

    private const int EquipStatSlots = 13;
    private const int ArmorSlots = 6;

    // The skill system's data (set by the load; null in tests that build a player by hand).
    private SkillTable? _skillTable;

    /// <summary>The skill system's data of a player built by hand (tests).</summary>
    internal void UseSkillTable(SkillTable table) => _skillTable = table;

    /// <summary>
    /// CGObjPC::GetEquipSetType (0x4EF3B0): the armour type (TypeID bits 7 .. 10) of the six armour
    /// slots when all hold armour of one type; false otherwise.
    /// </summary>
    public bool GetEquipSetType(out byte byType)
    {
        byType = 0xFF;
        for (int i = 0; i < ArmorSlots; i++)
        {
            if (Inventory[i] is not { IsArmor: true } item)
                return false;
            byte byItemType = (byte)((item.TypeID >> 7) & 0x0F);
            if (i == 0)
                byType = byItemType;
            else if (byType != byItemType)
                return false;
        }
        if (byType == 0xFF)
            Diagnostics.AssertFail("CGObjPC::GetEquipSetType");
        return true;
    }

    /// <summary>
    /// The set bonus of the armour type: (speed multiply, parameter 141): light (1 / 9) +20 % and
    /// 80, medium (2 / 10) +10 % and 90, heavy (3 / 11) nothing; another type is asserted and
    /// logged, nothing. No full set: nothing.
    /// </summary>
    private (float Speed, float Value141) EquipSetBonus()
    {
        if (!GetEquipSetType(out byte bySetType))
            return (0f, 100f);
        switch (bySetType)
        {
            case 3:
            case 11:
                return (0f, 100f);
            case 2:
            case 10:
                return (10f, 90f);
            case 1:
            case 9:
                return (20f, 80f);
            default:
                Diagnostics.AssertFail("RemoveParamKeeperItemEntry: set type");
                Diagnostics.Log(LogFlags.Fatal, $"RemoveParamKeeperItemEntry() - What the hell this equip set type? -_-; (btType: {bySetType})");
                return (0f, 100f);
        }
    }

    /// <summary>
    /// RemoveParamKeeperItemEntry (0x497830): the stats of a worn, unbroken equipment item onto the
    /// player under the item's key (5 .. 16, 190 .. 193, 11, 12); a weapon sets the range (33) and
    /// the strength / intellect percentages (34 .. 37) and a harp (weapon kind 14) MP +50 %; an
    /// armour piece its defence percentages (37 / 43 + the slot kind) and the set bonus; a shield
    /// 58 / 59. False for an item that is not equipment or broken.
    /// </summary>
    public bool ApplyItemParamEntries(InventoryItem item)
    {
        if (!item.IsEquip || item.IsBroken || item.Stats is not { } st)
            return false;
        ParamKeeper p = Params;
        uint dwKey = item.ParamKey;
        p.Set(5, ParamCategory.Base, dwKey, st.PD);
        p.Set(6, ParamCategory.Base, dwKey, st.MD);
        p.Set(7, ParamCategory.Base, dwKey, st.PAR);
        p.Set(8, ParamCategory.Base, dwKey, st.MAR);
        p.Set(9, ParamCategory.Base, dwKey, st.ER);
        p.Set(10, ParamCategory.Base, dwKey, st.BR);
        p.Set(13, ParamCategory.Base, dwKey, st.PAttackMin);
        p.Set(14, ParamCategory.Base, dwKey, st.PAttackMax);
        p.Set(191, ParamCategory.Base, dwKey, st.PAttackMin);
        p.Set(190, ParamCategory.Base, dwKey, st.PAttackMax);
        p.Set(193, ParamCategory.Base, dwKey, st.MAttackMin);
        p.Set(192, ParamCategory.Base, dwKey, st.MAttackMax);
        p.Set(15, ParamCategory.Base, dwKey, st.MAttackMin);
        p.Set(16, ParamCategory.Base, dwKey, st.MAttackMax);
        p.Set(11, ParamCategory.Base, dwKey, st.HR);

        if (item.IsWeapon)
        {
            p.Set(33, ParamCategory.Base, 0, item.RefItem?.Range ?? 0);
            p.Set(34, ParamCategory.Base, 0, (float)(st.PAStrMin * 100.0));
            p.Set(35, ParamCategory.Base, 0, (float)(st.MAIntMin * 100.0));
            p.Set(36, ParamCategory.Base, 0, (float)(st.PAStrMax * 100.0));
            p.Set(37, ParamCategory.Base, 0, (float)(st.MAIntMax * 100.0));
            if ((item.TypeID & 0xF800) == 0x7000)
                p.Set(ParamID.MaxMP, ParamCategory.Rate, dwKey, 50f);
        }
        else if (item.IsArmor)
        {
            p.Set((ushort)((item.TypeID >> 11) + 37), ParamCategory.Base, 0, (float)(st.PDStr * 100.0));
            p.Set((ushort)((item.TypeID >> 11) + 43), ParamCategory.Base, 0, (float)(st.MDInt * 100.0));
            (float fSpeed, float fRest) = EquipSetBonus();
            p.Set(ParamID.WalkSpeed, ParamCategory.Multiply, 0, fSpeed);
            p.Set(ParamID.RunSpeed, ParamCategory.Multiply, 0, fSpeed);
            p.Set(141, ParamCategory.Base, 0, fRest);
        }
        else if (item.IsShield)
        {
            p.Set(58, ParamCategory.Base, 0, (float)(st.PDStr * 100.0));
            p.Set(59, ParamCategory.Base, 0, (float)(st.MDInt * 100.0));
        }
        p.Set(12, ParamCategory.Base, dwKey, st.CHR);
        return true;
    }

    /// <summary>
    /// CGItem::ApplyEquipToOwner (sub_4E3760): an equipment item the player may wear (a devil
    /// spirit also needs its plus bonus, <see cref="AttachOptLevelBonus"/>) puts its stats on him
    /// (<see cref="ApplyItemParamEntries"/>) and the item abilities 1 (the magic options), 2 (the
    /// set options) and 3 (the socket options put on) (<see cref="ApplyItemAbility"/>); a weapon
    /// then refreshes the automatic command's ranges, an armour piece updates the speeds.
    /// </summary>
    public void ApplyEquipToOwner(InventoryItem item)
    {
        if (!item.IsEquip)
            return;
        if (!item.CheckReqLevel(this, out _))
            return;
        if (item.IsDevilSpirit && AttachOptLevelBonus(item) != 1)
            return;
        if (!ApplyItemParamEntries(item))
            return;
        if (ApplyItemAbility(item, 1, 0) != 1)
            return;
        if (ApplyItemAbility(item, 2, 0) != 1)
            return;
        if (ApplyItemAbility(item, 3, 1) != 1)
            return;
        if (item.IsWeapon)
            AutoCommands.RefreshRange();
        else if (item.IsArmor)
            UpdateSpeed();
    }

    /// <summary>
    /// CGObjPC::RemoveItemParamEntries (0x4E3860): the item's modifiers leave every parameter
    /// (<paramref name="bQuiet"/>: without the notices), a set item's set key too; then a weapon
    /// gives back the bare-hand range and percentages, an armour piece the base defence
    /// percentages of its kind and the set bonus again (and the speeds), a shield 58 / 59 = 0.
    /// </summary>
    /// <remarks>
    /// The item's resistances leave the skill block (CGCharSkillBlock::RemoveItemResists); the set's
    /// resistances ('rals' of the set options) leave when the set's group changes
    /// (<see cref="ApplySetOptions"/>).
    /// </remarks>
    public void RemoveItemParamEntries(InventoryItem item, bool bQuiet)
    {
        if (!item.IsEquip)
            Diagnostics.AssertFail("CGObjPC::RemoveItemParamEntries");
        ParamKeeper p = Params;
        if (bQuiet)
            p.RemoveFromAll(item.ParamKey);
        else
            p.RemoveFromAllAndNotify(item.ParamKey);
        SkillBlock.RemoveItemResists(item);
        if (item.RefItem is { SetID: not 0 } setItem)
            p.RemoveFromAllAndNotify(unchecked((uint)setItem.SetID));

        if (item.IsWeapon)
        {
            p.Set(33, ParamCategory.Base, 0, 15.0f);
            p.Set(34, ParamCategory.Base, 0, 30.599998f);
            p.Set(36, ParamCategory.Base, 0, 34.2f);
            p.Set(35, ParamCategory.Base, 0, 49.0f);
            p.Set(37, ParamCategory.Base, 0, 54.8f);
            AutoCommands.RefreshRange();
            return;
        }
        if (item.IsArmor)
        {
            // pafRate = g_afPCResistRate - 2 floats: the pair of the kind, one row up.
            int nKind = item.TypeID >> 11;
            p.Set((ushort)(nKind + 37), ParamCategory.Base, 0, (float)(ResistRate(2 * nKind - 2) * 100.0));
            p.Set((ushort)(nKind + 43), ParamCategory.Base, 0, (float)(ResistRate(2 * nKind - 1) * 100.0));
            (float fSpeed, float fRest) = EquipSetBonus();
            p.Set(ParamID.WalkSpeed, ParamCategory.Multiply, 0, fSpeed);
            p.Set(ParamID.RunSpeed, ParamCategory.Multiply, 0, fSpeed);
            p.Set(141, ParamCategory.Base, 0, fRest);
            UpdateSpeed();
            return;
        }
        if (item.IsShield)
        {
            p.Set(58, ParamCategory.Base, 0, 0f);
            p.Set(59, ParamCategory.Base, 0, 0f);
        }
    }

    // The flat g_afPCResistRate by float index (0xC640D0 + 4 n); the armour kinds 1 .. 6 read the
    // pairs 0 .. 5. An index outside the table reads 0 (the original reads the bytes around it).
    private static float ResistRate(int nIndex) =>
        nIndex is >= 0 and < 12 ? s_resistRates[nIndex / 2, nIndex % 2] : 0f;

    /// <summary>
    /// Slot 31 of the inventory operators (CGStorage::RefreshEquipParamEntry): for the worn items
    /// (the 13 equipment slots, or the 5 avatar slots for avatar items and devil spirits): with
    /// <paramref name="bRemoveFirst"/> their modifiers leave first; an item whose rent is in force is
    /// put on again.
    /// </summary>
    public void RefreshEquipParamEntries(bool bAvatar, bool bRemoveFirst, DateTime localNow)
    {
        ItemStorage storage = bAvatar ? AvatarInventory : Inventory;
        int nSlots = bAvatar ? AvatarSlots : EquipStatSlots;
        for (int i = 0; i < nSlots && i < storage.Size; i++)
        {
            if (storage[i] is not { } item)
                continue;
            if (bAvatar ? !(item.IsAvatarItem || item.IsDevilSpirit) : !item.IsEquip)
                continue;
            if (bRemoveFirst)
                RemoveItemParamEntries(item, bQuiet: false);
            if (item.GetRentState(localNow) == 1)
                ApplyEquipToOwner(item);
        }
    }

    /// <summary>
    /// CGCharSkillBlock::GetWeaponSkillID (sub_59E650): the basic attack of the weapon kind (TypeID
    /// bits 11 .. 15; kind 0 counts as 1), the fortress weapon of the country for kind 16, 0 when the
    /// player has not learned it. A player transformed by an 'msch' 1 buff attacks with the look's
    /// first default skill (0 without a look).
    /// </summary>
    public uint GetWeaponSkillID(ushort wTypeID)
    {
        if (SkillBlock.TransformBuff?.Data.Skill is { } transform && transform.Params.Get(SkillSlot.Msch) == 1)
            return Transform.RefObj is RefObjChar look ? unchecked((uint)look.DefaultSkill[0]) : 0;
        if (_skillTable is not { } table)
            return 0;
        if ((wTypeID & 0xF800) == 0)
            wTypeID = (ushort)((wTypeID & 0x7FF) | 0x800);
        if ((wTypeID & 0xF800) == 0x8000)
            return (Ref?.Country ?? 0) != 0 ? table.EuFortressWeaponSkillID : table.ChFortressWeaponSkillID;
        uint dwSkillID = table.BasicAttackSkillID(wTypeID >> 11);
        return Skills.FindLearned(dwSkillID) != null ? dwSkillID : 0;
    }

    /// <summary>
    /// CGCharSkillBlock::FindUsableSkill (sub_59D600): the skill when the player has learned it (not
    /// hidden), null otherwise; a riding player, or one transformed by an 'msch' 1 buff, may use
    /// any skill.
    /// </summary>
    public SkillData? FindUsableSkill(uint dwSkillID)
    {
        if (!IsRiding)
        {
            SkillData? transform = SkillBlock.TransformBuff?.Data.Skill;
            if (transform == null || transform.Params.Get(SkillSlot.Msch) != 1)
            {
                if (Skills.FindLearned(dwSkillID) == null)
                    return null;
            }
        }
        return _skillTable?.Find(dwSkillID);
    }

    /// <summary>
    /// CGCharSkillBlock::GetSkillMasteryLevel (sub_59E770): for a skill with the GET_MAAT parameter,
    /// the higher level of its two required masteries (a missing one counts as 1); 0 otherwise.
    /// </summary>
    public byte GetSkillMasteryLevel(SkillData? skill)
    {
        if (skill == null || !skill.Params.Has(SkillSlot.GetMAAT))
            return 0;
        byte byLevel1 = 1, byLevel2 = 1;
        if (skill.Ref.ReqCommonMastery1 != 0)
            byLevel1 = Skills.GetMasteryLevel(unchecked((uint)skill.Ref.ReqCommonMastery1));
        if (skill.Ref.ReqCommonMastery2 != 0)
            byLevel2 = Skills.GetMasteryLevel(unchecked((uint)skill.Ref.ReqCommonMastery2));
        return byLevel1 <= byLevel2 ? byLevel2 : byLevel1;
    }

    /// <summary>
    /// CGObjPC::SendCharStats (0x303D): the attacks (13 / 14 raised by the weapon skill's mastery
    /// level percent), 15, 16, the defences 5 / 6, HR 11, ER 9, max HP / MP and strength /
    /// intellect, to the client.
    /// </summary>
    public override void SendCharStats()
    {
        Msg? msg = AllocClientMsg(MsgCharStats);
        float fParam13 = GetParam(13);
        float fParam14 = GetParam(14);
        if (Inventory[Commands.StorageCommands.WeaponSlot] is { } weapon)
        {
            SkillData? skill = FindUsableSkill(GetWeaponSkillID(weapon.TypeID));
            if (skill != null)
            {
                int nLevel = GetSkillMasteryLevel(skill);
                double dFactor = nLevel / 100.0 + 1.0;
                fParam13 = (float)(fParam13 * dFactor);
                fParam14 = (float)(dFactor * fParam14);
            }
        }
        if (msg == null)
            return;
        msg.WriteUInt32(unchecked((uint)(long)fParam13))
           .WriteUInt32(unchecked((uint)(long)fParam14))
           .WriteUInt32(ParamDword(15))
           .WriteUInt32(ParamDword(16))
           .WriteUInt16(ParamWord(5))
           .WriteUInt16(ParamWord(6))
           .WriteUInt16(ParamWord(11))
           .WriteUInt16(ParamWord(9))
           .WriteUInt32(ParamDword(ParamID.MaxHP))
           .WriteUInt32(ParamDword(ParamID.MaxMP))
           .WriteUInt16(ParamWord(ParamID.Strength))
           .WriteUInt16(ParamWord(ParamID.Intellect));
        SendClientMsg(msg);
    }

    // Param_ToWord / Param_ToDword64 (GObjPC.cpp).
    private ushort ParamWord(ushort wID) => unchecked((ushort)(int)GetParam(wID));
    private uint ParamDword(ushort wID) => unchecked((uint)(long)GetParam(wID));
}
