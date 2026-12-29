using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Content.Shapes;

namespace JmxVsro.GameServer.Quests.Content.Tutorial;

/// <summary>
/// CQTUTORIAL2_EU_5 (QTUTORIAL2_EU_5.h / .cpp; the object 0xD2D568, dynamic initializer sub_887930,
/// template Q001): the European tutorial step 5 (<see cref="QTutorial2Step5"/>, C136): one
/// MOB_EU_EDENP for NPC_EU_ADVICE3 (counted in body mode 1); the accepted reward page gives the
/// weapon of the equipped weapon type (QTutorial2_GiveEuWeapon sub_88A730) and starts
/// QTUTORIAL2_EU_6.
/// </summary>
/// <remarks>The addresses: 22 0x887C00, 24 sub_8818F0 (folded with CH_5), 55 0x8879A0.</remarks>
public sealed class QTUTORIAL2_EU_5() : QTutorial2Step5("QTUTORIAL2_EU_5", EU5Text)
{
    /// <summary>The texts of the quest (CQTUTORIAL2_EU_5::s_Text).</summary>
    private static readonly QTutorial2Step5Text EU5Text = new(
        "QTUTORIAL2_EU_4", "QTUTORIAL2_EU_6", "NPC_EU_ADVICE3", "SN_CON_QTUTORIAL2_EU_5", "MOB_EU_EDENP",
        "SN_NPC_EU_ADVICE3_QS",
        [
            null,
            "SN_TALK_QTUTORIAL2_EU_5_01",
            "SN_TALK_QTUTORIAL2_EU_5_02",
            "SN_TALK_QTUTORIAL2_EU_5_03",
            "SN_TALK_QTUTORIAL2_EU_5_04",
            "SN_TALK_QTUTORIAL2_EU_5_05",
            "SN_TALK_QTUTORIAL2_EU_5_06",
            "SN_TALK_QTUTORIAL2_EU_5_07",
            "SN_TALK_QTUTORIAL2_EU_5_08",
        ],
        [
            null,
            "SN_TALK_QTUTORIAL2_EU_6_01",
            "SN_TALK_QTUTORIAL2_EU_6_02",
            null,
            null,
            null,
            null,
            "SN_TALK_QTUTORIAL2_EU_6_07",
            null,
            "SN_TALK_QTUTORIAL2_EU_6_09",
        ],
        1);

    /// <summary>GiveWeapon (sub_88A730): QTutorial2_GiveEuWeapon.</summary>
    protected override int GiveWeapon(Game game, PlayerCharacter pc) => QTutorial2.GiveEuWeapon(game, pc);
}
