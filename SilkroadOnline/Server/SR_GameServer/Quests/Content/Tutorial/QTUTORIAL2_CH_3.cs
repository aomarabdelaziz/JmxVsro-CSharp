using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Content.Shapes;

namespace JmxVsro.GameServer.Quests.Content.Tutorial;

/// <summary>
/// CQTUTORIAL2_CH_3 (QTUTORIAL2_CH_3.h / .cpp; vftable 0xB2C694, the object 0xD2A9A8, dynamic
/// initializer sub_87ECC0, template Q001): the Chinese tutorial step 3 (<see cref="QTutorial2Step3"/>,
/// C130): the necklace ITEM_CH_NECKLACE_01_A comes with the quest; picking it up completes the
/// dialog mission of NPC_CH_SOLDIER_SO1; the reward adds the helmet of the gender and armour type.
/// </summary>
/// <remarks>
/// The addresses: 22 0x87F930, 52 0x87F4F0, 55 0x87ED30, 58 0x87F430, 61 sub_87F4B0, 62
/// sub_87F3F0, 63 sub_885A90, 66 sub_87F2C0, 67 0x87EFF0, 70 sub_87F5D0, 85 0x87FFC0;
/// TalkDialogMission sub_880500; GiveHelmet sub_87F200.
/// </remarks>
public sealed class QTUTORIAL2_CH_3() : QTutorial2Step3("QTUTORIAL2_CH_3", CH3Text)
{
    /// <summary>The texts of the quest (CQTUTORIAL2_CH_3::s_Text).</summary>
    private static readonly QTutorial2Step3Text CH3Text = new(
        "QTUTORIAL2_CH_3", "QTUTORIAL2_CH_2", "QTUTORIAL2_CH_4", "ITEM_CH_NECKLACE_01_A", "SN_CON_QTUTORIAL2_CH_3",
        "NPC_CH_ACCESSORY", "NPC_CH_SOLDIER_SO1", "SN_NPC_CH_ACCESSORY_QS", "SN_NPC_CH_SOLDIER_SO1_QS",
        [
            null,
            "SN_TALK_QTUTORIAL2_CH_3_01",
            "SN_TALK_QTUTORIAL2_CH_3_02",
            "SN_TALK_QTUTORIAL2_CH_3_03",
            "SN_TALK_QTUTORIAL2_CH_3_04",
            null,
            "SN_TALK_QTUTORIAL2_CH_3_06",
            "SN_TALK_QTUTORIAL2_CH_3_07",
            "SN_TALK_QTUTORIAL2_CH_3_08",
            "SN_TALK_QTUTORIAL2_CH_3_09",
        ],
        [
            null,
            "SN_TALK_QTUTORIAL2_CH_4_01",
            "SN_TALK_QTUTORIAL2_CH_4_02",
            null,
            null,
            null,
            null,
            null,
            "SN_TALK_QTUTORIAL2_CH_4_08",
            null,
            "SN_TALK_QTUTORIAL2_CH_4_10",
        ],
        0);

    /// <summary>
    /// The helmets of sub_87F200: man clothes / light / heavy, woman clothes / light / heavy (the
    /// woman's clothes helmet is the _02 one).
    /// </summary>
    private static readonly string[] Helmets =
    [
        "ITEM_CH_M_CLOTHES_01_HA_A", "ITEM_CH_M_LIGHT_01_HA_A", "ITEM_CH_M_HEAVY_01_HA_A",
        "ITEM_CH_W_CLOTHES_02_HA_A", "ITEM_CH_W_LIGHT_01_HA_A", "ITEM_CH_W_HEAVY_01_HA_A",
    ];

    /// <summary>
    /// GiveHelmet (sub_87F200; the player in esi, the result in edi): the helmet of the player's
    /// gender (147) and armour type (146: 1 clothes, 2 light, else heavy) given; a gender other than
    /// 0 / 1 gives nothing. True when the WORD result is 1.
    /// </summary>
    /// <remarks>The original spells the choice out; it is QuestScript::GiveArmorPiece's with the types 1 / 2.</remarks>
    protected override bool GiveHelmet(Game game, ref ushort wResult, PlayerCharacter pc) =>
        QuestScriptUtil.GiveArmorPiece(game, ref wResult, pc, Helmets, 1, 2);
}
