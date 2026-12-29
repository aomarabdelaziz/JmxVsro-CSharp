using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Content.Shapes;

namespace JmxVsro.GameServer.Quests.Content.Tutorial;

/// <summary>
/// CQTUTORIAL2_EU_6 (QTUTORIAL2_EU_6.h / .cpp; vftable 0xB2D874, the object 0xD2E5D0, dynamic
/// initializer sub_889DC0, template Q001): the European tutorial step 6 (<see cref="QTutorial2Step6"/>,
/// C133): the CH_6 code with QTUTORIAL2_EU_5, NPC_EU_ADVICE3, the QTUTORIAL2_EU_6 texts, country 1,
/// the European armour (types 9 / 10) and weapons (sub_88A730).
/// </summary>
/// <remarks>
/// The addresses: 22 0x88A970, 51 0x88A690, 55 0x889E30, 58 0x88A610, 67 0x88A0D0, GiveArmor
/// sub_88A2E0; folded: 61 sub_889650, 62 sub_889590, 63 sub_88A5C0, 66 sub_88A490.
/// </remarks>
public sealed class QTUTORIAL2_EU_6() : QTutorial2Step6("QTUTORIAL2_EU_6", EU6Text)
{
    /// <summary>The texts of the quest (CQTUTORIAL2_EU_6::s_Text).</summary>
    private static readonly QTutorial2Step6Text EU6Text = new(
        "QTUTORIAL2_EU_5", 1, "NPC_EU_ADVICE3", "SN_CON_QTUTORIAL2_EU_6_1",
        ["SN_TALK_QTUTORIAL2_EU_6_04", "SN_TALK_QTUTORIAL2_EU_6_10"],
        "SN_NPC_EU_ADVICE3_QS",
        [
            null,
            "SN_TALK_QTUTORIAL2_EU_6_01",
            "SN_TALK_QTUTORIAL2_EU_6_02",
            "SN_TALK_QTUTORIAL2_EU_6_03",
            "SN_TALK_QTUTORIAL2_EU_6_04",
            "SN_TALK_QTUTORIAL2_EU_6_05",
            "SN_TALK_QTUTORIAL2_EU_6_06",
            "SN_TALK_QTUTORIAL2_EU_6_07",
            "SN_TALK_QTUTORIAL2_EU_6_08",
            "SN_TALK_QTUTORIAL2_EU_6_09",
            "SN_TALK_QTUTORIAL2_EU_6_10",
            "SN_TALK_QTUTORIAL2_EU_6_11",
        ],
        "SN_TALK_QTUTORIAL2_EU_6_07",
        9,
        10,
        new string[,,]
        {
            {
                { "ITEM_EU_W_CLOTHES_01_AA_C", "ITEM_EU_W_CLOTHES_01_FA_B" },
                { "ITEM_EU_W_LIGHT_01_AA_C", "ITEM_EU_W_LIGHT_01_FA_B" },
                { "ITEM_EU_W_HEAVY_01_AA_C", "ITEM_EU_W_HEAVY_01_FA_B" },
            },
            {
                { "ITEM_EU_M_CLOTHES_01_AA_C", "ITEM_EU_M_CLOTHES_01_FA_B" },
                { "ITEM_EU_M_LIGHT_01_AA_C", "ITEM_EU_M_LIGHT_01_FA_B" },
                { "ITEM_EU_M_HEAVY_01_AA_C", "ITEM_EU_M_HEAVY_01_FA_B" },
            },
        });

    /// <summary>GiveWeapon (sub_88A730): QTutorial2_GiveEuWeapon.</summary>
    protected override int GiveWeapon(Game game, PlayerCharacter pc) => QTutorial2.GiveEuWeapon(game, pc);
}
