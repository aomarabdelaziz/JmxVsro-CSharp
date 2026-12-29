using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Content.Shapes;

namespace JmxVsro.GameServer.Quests.Content.Tutorial;

/// <summary>
/// CQTUTORIAL2_EU_3 (QTUTORIAL2_EU_3.h / .cpp; vftable 0xB2D054, the object 0xD2CA78, dynamic
/// initializer sub_885490, template Q001): the European tutorial step 3 (<see cref="QTutorial2Step3"/>,
/// C130) with ITEM_EU_NECKLACE_01_A, NPC_EU_ACCESSORY / NPC_EU_ADVICE3, the QTUTORIAL2_EU_* texts,
/// country 1 and the European helmets.
/// </summary>
/// <remarks>
/// The addresses: 22 0x885C40, 52 0x885B60, 55 0x885500, 58 0x885AE0, 67 0x8857C0, 85 0x8862D0;
/// TalkDialogMission sub_886810; GiveHelmet sub_8859D0 (template Q035); the slots 61 / 62 / 66 /
/// 70 are CQTUTORIAL2_CH_3's code, 63 sub_885A90.
/// </remarks>
public sealed class QTUTORIAL2_EU_3() : QTutorial2Step3("QTUTORIAL2_EU_3", EU3Text)
{
    /// <summary>The texts of the quest (CQTUTORIAL2_EU_3::s_Text).</summary>
    private static readonly QTutorial2Step3Text EU3Text = new(
        "QTUTORIAL2_EU_3", "QTUTORIAL2_EU_2", "QTUTORIAL2_EU_4", "ITEM_EU_NECKLACE_01_A", "SN_CON_QTUTORIAL2_EU_3",
        "NPC_EU_ACCESSORY", "NPC_EU_ADVICE3", "SN_NPC_EU_ACCESSORY_QS", "SN_NPC_EU_ADVICE3_QS",
        [
            null,
            "SN_TALK_QTUTORIAL2_EU_3_01",
            "SN_TALK_QTUTORIAL2_EU_3_02",
            "SN_TALK_QTUTORIAL2_EU_3_03",
            "SN_TALK_QTUTORIAL2_EU_3_04",
            null,
            "SN_TALK_QTUTORIAL2_EU_3_06",
            "SN_TALK_QTUTORIAL2_EU_3_07",
            "SN_TALK_QTUTORIAL2_EU_3_08",
            "SN_TALK_QTUTORIAL2_EU_3_09",
        ],
        [
            null,
            "SN_TALK_QTUTORIAL2_EU_4_01",
            "SN_TALK_QTUTORIAL2_EU_4_02",
            null,
            null,
            null,
            null,
            null,
            "SN_TALK_QTUTORIAL2_EU_4_08",
            null,
            "SN_TALK_QTUTORIAL2_EU_4_10",
        ],
        1);

    /// <summary>The helmets of sub_8859D0: man clothes / light / heavy, woman clothes / light / heavy.</summary>
    private static readonly string[] Helmets =
    [
        "ITEM_EU_M_CLOTHES_01_HA_A", "ITEM_EU_M_LIGHT_01_HA_A", "ITEM_EU_M_HEAVY_01_HA_A",
        "ITEM_EU_W_CLOTHES_01_HA_A", "ITEM_EU_W_LIGHT_01_HA_A", "ITEM_EU_W_HEAVY_01_HA_A",
    ];

    /// <summary>
    /// GiveHelmet (sub_8859D0, template Q035): QuestScript::GiveArmorPiece with the helmets (armour
    /// types 9 clothes, 10 light).
    /// </summary>
    protected override bool GiveHelmet(Game game, ref ushort wResult, PlayerCharacter pc) =>
        QuestScriptUtil.GiveArmorPiece(game, ref wResult, pc, Helmets);
}
