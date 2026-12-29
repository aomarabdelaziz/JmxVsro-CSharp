namespace JmxVsro.GameServer.Quests.Content.Tutorial;

/// <summary>
/// CQTUTORIAL2_EU_2 (QTUTORIAL2_EU_2.h / .cpp; the object 0xD2C500, dynamic initializer sub_884710,
/// template Q001; C134): the European tutorial step 2 (NPC_EU_ADVICE3 / NPC_EU_ACCESSORY), the code
/// of CQTUTORIAL2_CH_2 with the EU texts: the folded slots 22 sub_87E0E0, 61 sub_884A50, 62
/// sub_87DF40, 63 sub_87DEF0, 70 sub_87F5D0; its own copies 50 (0x884A90), 55 (0x884780), 58
/// (0x8849D0) and 85 (0x884B70, with CQTUTORIAL2_CH_2::TalkDialogMission sub_8850D0) take the texts
/// below.
/// </summary>
public sealed class QTUTORIAL2_EU_2() : QTUTORIAL2_CH_2("QTUTORIAL2_EU_2", EU2Text)
{
    /// <summary>The texts of the quest (CQTUTORIAL2_EU_2::s_Text).</summary>
    private static readonly QTutorial2Step2Text EU2Text = new(
        "QTUTORIAL2_EU_2", "QTUTORIAL2_EU_1", "QTUTORIAL2_EU_3", "ITEM_EU_NECKLACE_01_A", "SN_CON_QTUTORIAL2_EU_2",
        "NPC_EU_ADVICE3", "NPC_EU_ACCESSORY", "SN_NPC_EU_ADVICE3_QS", "SN_NPC_EU_ACCESSORY_QS",
        [
            null,
            "SN_TALK_QTUTORIAL2_EU_2_01",
            "SN_TALK_QTUTORIAL2_EU_2_02",
            "SN_TALK_QTUTORIAL2_EU_2_03",
            "SN_TALK_QTUTORIAL2_EU_2_04",
            null,
            null,
            "SN_TALK_QTUTORIAL2_EU_2_07",
            "SN_TALK_QTUTORIAL2_EU_2_08",
            "SN_TALK_QTUTORIAL2_EU_2_09",
        ],
        [
            null,
            "SN_TALK_QTUTORIAL2_EU_3_01",
            "SN_TALK_QTUTORIAL2_EU_3_02",
            null,
            null,
            null,
            "SN_TALK_QTUTORIAL2_EU_3_06",
        ],
        1);
}
