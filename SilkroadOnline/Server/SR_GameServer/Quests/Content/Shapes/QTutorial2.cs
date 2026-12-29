using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Basic;

namespace JmxVsro.GameServer.Quests.Content.Shapes;

/// <summary>
/// The armour piece of a tutorial reward (PFN_GIVE_ARMOR: GiveHelmet / GiveShoulder / GiveArmor;
/// the player, the WORD result): <paramref name="wResult"/> holds the reward's result so far and
/// keeps it when nothing is given. True when the result is 1.
/// </summary>
public delegate bool TutorialArmorGiver(Game game, ref ushort wResult, PlayerCharacter pc);

/// <summary>
/// namespace QTutorial2 (QTutorial2Step3.h, QTUTORIAL2_CH_3.cpp) and the weapon helpers of the
/// tutorial quests (QTUTORIAL2_CH_5.cpp sub_8821A0, QTUTORIAL2_EU_6.cpp sub_88A730).
/// </summary>
public static class QTutorial2
{
    /// <summary>
    /// QTutorial2::GiveReward (slot 67 of CQTUTORIAL2_CH_3 0x87EFF0 / EU_3 0x8857C0 / CH_4 0x880BF0 /
    /// EU_4 0x886F00; QuestScript::GiveSlotReward with the armour piece): the reward slot items
    /// (pay step 1 only), the armour piece, exp / SP, gold, the inventory expansion; logged 204. 1
    /// without a reward, 0 when an item does not fit.
    /// </summary>
    /// <remarks>
    /// The original hands the armour piece the result DWORD of the slot items; the port gives it the
    /// same value (1 after a given slot item, else 0), so a gender without a piece keeps it.
    /// </remarks>
    public static int GiveReward(Game game, BasicQuest quest, PlayerCharacter pc, GameObject? npc,
                                 TutorialArmorGiver giveArmor) =>
        QuestScriptUtil.GiveSlotReward(game, quest, pc, npc, (g, p) =>
        {
            ushort wResult = SlotItemsResult(quest, p);
            return giveArmor(g, ref wResult, p);
        });

    /// <summary>
    /// sub_87F2C0 (QTutorial2::CanPayReward, slot 66 of CQTUTORIAL2_CH_3 / EU_3 / CH_4 / EU_4):
    /// QuestScript::CanPaySlotReward with one extra item (the armour piece).
    /// </summary>
    public static int CanPayReward(Game game, BasicQuest quest, PlayerCharacter pc) =>
        QuestScriptUtil.CanPaySlotReward(game, quest, pc, 1);

    /// <summary>
    /// The result DWORD of GiveSlotReward's slot loop when it reaches the extra items: 1 when a slot
    /// item was given (pay step 1, a slot with a count and kind 1 or 2; a failed one ends the loop
    /// before), else its initial 0.
    /// </summary>
    public static ushort SlotItemsResult(BasicQuest quest, PlayerCharacter pc)
    {
        if (pc.Quests.Find(quest.ID) is not { } entry || new BasicQuestData(entry.Data).PayStep != 1 ||
            quest.GetReward(pc) is not { } reward)
            return 0;
        for (int nSlot = 0; nSlot < QuestReward.Slots; ++nSlot)
        {
            if (unchecked((int)reward.SlotCounts[nSlot]) > 0 && reward.SlotKinds[nSlot] is 1 or 2)
                return 1;
        }
        return 0;
    }

    /// <summary>
    /// QTutorial2_GiveWeapon (sub_8821A0, QTUTORIAL2_CH_5.cpp; the step 5 / 6 CH quests): the
    /// weapon of the player's equipped weapon type (slot 154's second output: 3 blade, 4 spear, 5
    /// glaive, 6 bow, else sword; ITEM_CH_*_01_C) given (one piece, a new stack). AddItem_EXT's
    /// result (1 / 0).
    /// </summary>
    public static int GiveWeapon(Game game, PlayerCharacter pc)
    {
        pc.GetEquipedWeaponType(out _, out uint dwType);
        string weapon = dwType switch
        {
            3 => "ITEM_CH_BLADE_01_C",
            4 => "ITEM_CH_SPEAR_01_C",
            5 => "ITEM_CH_TBLADE_01_C",
            6 => "ITEM_CH_BOW_01_C",
            _ => "ITEM_CH_SWORD_01_C",
        };
        return pc.AddItemExt(game, 0, weapon, 1, out _, 0, 0, 0, 0, true) ? 1 : 0;
    }

    /// <summary>
    /// QTutorial2_GiveEuWeapon (sub_88A730, QTUTORIAL2_EU_6.cpp; the step 5 / 6 EU quests): the
    /// weapon of the player's equipped weapon type (8 .. 15 ITEM_EU_TSWORD / AXE / DARKSTAFF /
    /// TSTAFF / CROSSBOW / DAGGER / HARP / STAFF_01_C, else ITEM_EU_SWORD_01_C) given. AddItem_EXT's
    /// result (1 / 0).
    /// </summary>
    public static int GiveEuWeapon(Game game, PlayerCharacter pc)
    {
        pc.GetEquipedWeaponType(out _, out uint dwType);
        string weapon = dwType switch
        {
            8 => "ITEM_EU_TSWORD_01_C",
            9 => "ITEM_EU_AXE_01_C",
            10 => "ITEM_EU_DARKSTAFF_01_C",
            11 => "ITEM_EU_TSTAFF_01_C",
            12 => "ITEM_EU_CROSSBOW_01_C",
            13 => "ITEM_EU_DAGGER_01_C",
            14 => "ITEM_EU_HARP_01_C",
            15 => "ITEM_EU_STAFF_01_C",
            _ => "ITEM_EU_SWORD_01_C",
        };
        return pc.AddItemExt(game, 0, weapon, 1, out _, 0, 0, 0, 0, true) ? 1 : 0;
    }
}
