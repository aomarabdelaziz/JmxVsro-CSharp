using JmxVsro.GameServer.Quests.Content.Shapes;

namespace JmxVsro.GameServer.Quests.Content.China;

/// <summary>
/// CQNO_CH_HWAN_2_6 (QNO_EU_HWAN_2_1.cpp; object g_QNO_CH_HWAN_2_6 0xD5DE98, dynamic initializer sub_9057B0, template Q001): the shape
/// <see cref="QHwan16"/> (CQHwan16, QHwan16.h / QHwan16.inl) with the texts of the quest (QHWAN16_TEXT_EX).
/// After QNO_CH_HWAN_2_5 (level and party level 100) NPC_CH_SHAMAN gives it, NPC_CH_GENARAL takes ITEM_QNO_CH_HWAN_2_5_02 (C140: vf55 0x905820, vf103 sub_905AB0 folded with CQNO_EU_HWAN_2_6, vf22 sub_8F8610).
/// </summary>
public sealed class QNO_CH_HWAN_2_6() : QHwan16("QNO_CH_HWAN_2_6", Texts)
{
    /// <summary>CQNO_CH_HWAN_2_6::s_Text (sQHwan16Text, QHWAN16_TEXT_EX).</summary>
    private static readonly QHwan16Text Texts = new("QNO_CH_HWAN_2_6", "QNO_CH_HWAN_2_5", "NPC_CH_SHAMAN", "NPC_CH_GENARAL", false, 100, "ITEM_QNO_CH_HWAN_2_5_02", false, true, 2);
}
