using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Content.Shapes;

namespace JmxVsro.GameServer.Quests.Content.Tutorial;

/// <summary>
/// CQTUTORIAL2_EU_4 (QTUTORIAL2_EU_4.h / .cpp; dynamic initializer sub_886BA0, template Q001): the
/// European tutorial step 4 (<see cref="QTutorial2Step4"/>, C134): 20 MOB_EU_MOVOI_CLON for
/// NPC_EU_ADVICE3; the reward adds the shoulder piece of the gender and armour type; the paid talk
/// leads to QTUTORIAL2_EU_5.
/// </summary>
/// <remarks>
/// The addresses: 22 0x8871D0, 55 0x886C10, 66 sub_87F2C0 (folded), 67 0x886F00; GiveShoulder
/// sub_887110.
/// </remarks>
public sealed class QTUTORIAL2_EU_4() : QTutorial2Step4("QTUTORIAL2_EU_4", EU4Text)
{
    /// <summary>The texts of the quest (CQTUTORIAL2_EU_4::s_Text).</summary>
    private static readonly QTutorial2Step4Text EU4Text = new(
        "QTUTORIAL2_EU_3", "QTUTORIAL2_EU_5", "NPC_EU_ADVICE3", "NPC_EU_ADVICE3", "SN_CON_QTUTORIAL2_EU_4_1",
        "MOB_EU_MOVOI_CLON", "SN_NPC_EU_ADVICE3_QS",
        [
            null,
            "SN_TALK_QTUTORIAL2_EU_4_01",
            "SN_TALK_QTUTORIAL2_EU_4_02",
            "SN_TALK_QTUTORIAL2_EU_4_03",
            "SN_TALK_QTUTORIAL2_EU_4_04",
            "SN_TALK_QTUTORIAL2_EU_4_05",
            "SN_TALK_QTUTORIAL2_EU_4_06",
            "SN_TALK_QTUTORIAL2_EU_4_07",
            "SN_TALK_QTUTORIAL2_EU_4_08",
            "SN_TALK_QTUTORIAL2_EU_4_09",
            "SN_TALK_QTUTORIAL2_EU_4_10",
        ],
        [
            null,
            "SN_TALK_QTUTORIAL2_EU_5_01",
            "SN_TALK_QTUTORIAL2_EU_5_02",
        ],
        1);

    /// <summary>The shoulder pieces of sub_887110: man clothes / light / heavy, woman clothes / light / heavy.</summary>
    private static readonly string[] Shoulders =
    [
        "ITEM_EU_M_CLOTHES_01_SA_B", "ITEM_EU_M_LIGHT_01_SA_B", "ITEM_EU_M_HEAVY_01_SA_B",
        "ITEM_EU_W_CLOTHES_01_SA_B", "ITEM_EU_W_LIGHT_01_SA_B", "ITEM_EU_W_HEAVY_01_SA_B",
    ];

    /// <summary>
    /// GiveShoulder (sub_887110, template Q035): QuestScript::GiveArmorPiece with the shoulder pieces
    /// (armour types 9 clothes, 10 light).
    /// </summary>
    protected override bool GiveShoulder(Game game, ref ushort wResult, PlayerCharacter pc) =>
        QuestScriptUtil.GiveArmorPiece(game, ref wResult, pc, Shoulders);
}
