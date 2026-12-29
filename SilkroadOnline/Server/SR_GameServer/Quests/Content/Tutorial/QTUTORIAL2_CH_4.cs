using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Content.Shapes;

namespace JmxVsro.GameServer.Quests.Content.Tutorial;

/// <summary>
/// CQTUTORIAL2_CH_4 (QTUTORIAL2_CH_4.h / .cpp; the object 0xD2AF20, dynamic initializer sub_880890,
/// template Q001): the Chinese tutorial step 4 (<see cref="QTutorial2Step4"/>, C134): 20
/// MOB_CH_MANGNYANG for NPC_CH_SOLDIER_SO1; the reward adds the shoulder piece of the gender and
/// armour type; the paid talk leads to QTUTORIAL2_CH_5.
/// </summary>
/// <remarks>
/// The addresses: 22 0x880EC0, 55 0x880900, 66 sub_87F2C0 (folded), 67 0x880BF0; GiveShoulder
/// sub_880E00.
/// </remarks>
public sealed class QTUTORIAL2_CH_4() : QTutorial2Step4("QTUTORIAL2_CH_4", CH4Text)
{
    /// <summary>The texts of the quest (CQTUTORIAL2_CH_4::s_Text).</summary>
    private static readonly QTutorial2Step4Text CH4Text = new(
        "QTUTORIAL2_CH_3", "QTUTORIAL2_CH_5", "NPC_CH_SOLDIER_SO1", "NPC_CH_ACCESSORY", "SN_CON_QTUTORIAL2_CH_4_1",
        "MOB_CH_MANGNYANG", "SN_NPC_CH_SOLDIER_SO1_QS",
        [
            null,
            "SN_TALK_QTUTORIAL2_CH_4_01",
            "SN_TALK_QTUTORIAL2_CH_4_02",
            "SN_TALK_QTUTORIAL2_CH_4_03",
            "SN_TALK_QTUTORIAL2_CH_4_04",
            "SN_TALK_QTUTORIAL2_CH_4_05",
            "SN_TALK_QTUTORIAL2_CH_4_06",
            "SN_TALK_QTUTORIAL2_CH_4_07",
            "SN_TALK_QTUTORIAL2_CH_4_08",
            "SN_TALK_QTUTORIAL2_CH_4_09",
            "SN_TALK_QTUTORIAL2_CH_4_10",
        ],
        [
            null,
            "SN_TALK_QTUTORIAL2_CH_5_01",
            "SN_TALK_QTUTORIAL2_CH_5_02",
        ],
        0);

    /// <summary>The shoulder pieces of sub_880E00: man clothes / light / heavy, woman clothes / light / heavy.</summary>
    private static readonly string[] Shoulders =
    [
        "ITEM_CH_M_CLOTHES_01_SA_B", "ITEM_CH_M_LIGHT_01_SA_B", "ITEM_CH_M_HEAVY_01_SA_B",
        "ITEM_CH_W_CLOTHES_01_SA_B", "ITEM_CH_W_LIGHT_01_SA_B", "ITEM_CH_W_HEAVY_01_SA_B",
    ];

    /// <summary>
    /// GiveShoulder (sub_880E00, template Q035): QuestScript::GiveArmorPiece with the shoulder pieces
    /// (the CH armour types 1 clothes, 2 light).
    /// </summary>
    protected override bool GiveShoulder(Game game, ref ushort wResult, PlayerCharacter pc) =>
        QuestScriptUtil.GiveArmorPiece(game, ref wResult, pc, Shoulders, 1, 2);
}
