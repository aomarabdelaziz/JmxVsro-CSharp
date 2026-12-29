using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Content.Shapes;

namespace JmxVsro.GameServer.Quests.Content.Tutorial;

/// <summary>
/// CQTUTORIAL2_CH_5 (QTUTORIAL2_CH_5.h / .cpp; the object 0xD2B498, dynamic initializer sub_881620,
/// template Q001): the Chinese tutorial step 5 (<see cref="QTutorial2Step5"/>, C134): one
/// MOB_CH_GYO_CLON for NPC_CH_SOLDIER_SO1 (counted in body mode 1); the accepted reward page gives
/// the weapon of the equipped weapon type (QTutorial2_GiveWeapon sub_8821A0) and starts
/// QTUTORIAL2_CH_6.
/// </summary>
/// <remarks>The addresses: 22 0x881B00, 24 sub_8818F0 (folded with EU_5), 55 0x881690.</remarks>
public sealed class QTUTORIAL2_CH_5() : QTutorial2Step5("QTUTORIAL2_CH_5", CH5Text)
{
    /// <summary>The texts of the quest (CQTUTORIAL2_CH_5::s_Text).</summary>
    private static readonly QTutorial2Step5Text CH5Text = new(
        "QTUTORIAL2_CH_4", "QTUTORIAL2_CH_6", "NPC_CH_SOLDIER_SO1", "SN_CON_QTUTORIAL2_CH_5", "MOB_CH_GYO_CLON",
        "SN_NPC_CH_SOLDIER_SO1_QS",
        [
            null,
            "SN_TALK_QTUTORIAL2_CH_5_01",
            "SN_TALK_QTUTORIAL2_CH_5_02",
            "SN_TALK_QTUTORIAL2_CH_5_03",
            "SN_TALK_QTUTORIAL2_CH_5_04",
            "SN_TALK_QTUTORIAL2_CH_5_05",
            "SN_TALK_QTUTORIAL2_CH_5_06",
            "SN_TALK_QTUTORIAL2_CH_5_07",
            "SN_TALK_QTUTORIAL2_CH_5_08",
        ],
        [
            null,
            "SN_TALK_QTUTORIAL2_CH_6_01",
            "SN_TALK_QTUTORIAL2_CH_6_02",
            null,
            null,
            null,
            null,
            "SN_TALK_QTUTORIAL2_CH_6_07",
            null,
            "SN_TALK_QTUTORIAL2_CH_6_09",
        ],
        0);

    /// <summary>GiveWeapon: QTutorial2_GiveWeapon (sub_8821A0).</summary>
    protected override int GiveWeapon(Game game, PlayerCharacter pc) => QTutorial2.GiveWeapon(game, pc);
}
