using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Content.Shapes;

namespace JmxVsro.GameServer.Quests.Content.Tutorial;

/// <summary>
/// CQTUTORIAL2_CH_6 (QTUTORIAL2_EU_6.h / .cpp; vftable 0xB2D6D4, the object 0xD2E058, dynamic
/// initializer sub_888ED0, template Q001): the Chinese tutorial step 6 (<see cref="QTutorial2Step6"/>,
/// C133) after QTUTORIAL2_CH_5: NPC_CH_SOLDIER_SO1 gives the quest with a weapon by the equipped
/// weapon type (sub_8821A0); wearing armour (event 40) completes the dialog mission; the reward
/// (1100 exp, the reward slots) adds a pair of armour items by gender and armour type.
/// </summary>
/// <remarks>
/// The addresses: 22 0x889730, 51 0x889690, 55 0x888F40, 58 0x8895D0, 67 0x8891D0, GiveArmor
/// sub_8893E0; folded: 61 sub_889650, 62 sub_889590, 63 sub_88A5C0, 66 sub_88A490.
/// </remarks>
public sealed class QTUTORIAL2_CH_6() : QTutorial2Step6("QTUTORIAL2_CH_6", CH6Text)
{
    /// <summary>The texts of the quest (CQTUTORIAL2_CH_6::s_Text).</summary>
    private static readonly QTutorial2Step6Text CH6Text = new(
        "QTUTORIAL2_CH_5", 0, "NPC_CH_SOLDIER_SO1", "SN_CON_QTUTORIAL2_CH_6_1",
        ["SN_TALK_QTUTORIAL2_CH_3_04", "SN_TALK_QTUTORIAL2_CH_6_09"],
        "SN_NPC_CH_SOLDIER_SO1_QS",
        [
            null,
            "SN_TALK_QTUTORIAL2_CH_6_01",
            "SN_TALK_QTUTORIAL2_CH_6_02",
            "SN_TALK_QTUTORIAL2_CH_6_03",
            "SN_TALK_QTUTORIAL2_CH_6_04",
            "SN_TALK_QTUTORIAL2_CH_6_05",
            "SN_TALK_QTUTORIAL2_CH_6_06",
            "SN_TALK_QTUTORIAL2_CH_6_07",
            "SN_TALK_QTUTORIAL2_CH_6_08",
            "SN_TALK_QTUTORIAL2_CH_6_09",
            "SN_TALK_QTUTORIAL2_CH_6_10",
            "SN_TALK_QTUTORIAL2_CH_6_11",
        ],
        "SN_TALK_QTUTORIAL2_CH_6_11",
        1,
        2,
        new string[,,]
        {
            {
                { "ITEM_CH_W_CLOTHES_01_AA_C", "ITEM_CH_W_CLOTHES_01_FA_B" },
                { "ITEM_CH_W_LIGHT_01_AA_C", "ITEM_CH_W_LIGHT_01_FA_B" },
                { "ITEM_CH_W_HEAVY_01_AA_C", "ITEM_CH_W_HEAVY_01_FA_B" },
            },
            {
                { "ITEM_CH_M_CLOTHES_01_AA_C", "ITEM_CH_M_CLOTHES_01_FA_B" },
                { "ITEM_CH_M_LIGHT_01_AA_C", "ITEM_CH_M_LIGHT_01_FA_B" },
                { "ITEM_CH_M_HEAVY_01_AA_C", "ITEM_CH_M_HEAVY_01_FA_B" },
            },
        });

    /// <summary>GiveWeapon (sub_8821A0): QTutorial2_GiveWeapon.</summary>
    protected override int GiveWeapon(Game game, PlayerCharacter pc) => QTutorial2.GiveWeapon(game, pc);
}
