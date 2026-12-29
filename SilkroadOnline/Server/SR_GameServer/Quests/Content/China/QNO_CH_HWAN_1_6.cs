using JmxVsro.GameServer.Quests.Content.Shapes;

namespace JmxVsro.GameServer.Quests.Content.China;

/// <summary>
/// CQNO_CH_HWAN_1_6 (QNO_EU_HWAN_1_1.cpp; object g_QNO_CH_HWAN_1_6 0xD59208, dynamic initializer sub_8F8310, template Q001): the shape
/// <see cref="QHwan16"/> (CQHwan16, QHwan16.h / QHwan16.inl) with the texts of the quest (QHWAN16_TEXT).
/// After QNO_CH_HWAN_1_5 (level and party level 95) NPC_CH_SHAMAN gives it, NPC_CH_GENARAL takes ITEM_QNO_CH_HWAN_1_5_02 (C135: vf55 0x8F8380, vf103 0x8F8700, vf22 sub_8F8610).
/// </summary>
public sealed class QNO_CH_HWAN_1_6() : QHwan16("QNO_CH_HWAN_1_6", Texts)
{
    /// <summary>CQNO_CH_HWAN_1_6::s_Text (sQHwan16Text, QHWAN16_TEXT).</summary>
    private static readonly QHwan16Text Texts = QHwan16Text.Hwan16("QNO_CH_HWAN_1_6", "QNO_CH_HWAN_1_5", "NPC_CH_SHAMAN", "NPC_CH_GENARAL", false);
}
