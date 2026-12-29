using JmxVsro.GameServer.Quests.Content.Shapes;

namespace JmxVsro.GameServer.Quests.Content.Europe;

/// <summary>
/// CQNO_EU_HWAN_2_6 (QNO_EU_HWAN_2_5.cpp; object g_QNO_EU_HWAN_2_6 0xD5FF68, dynamic initializer sub_90B4C0, template Q001): the shape
/// <see cref="QHwan16"/> (CQHwan16, QHwan16.h / QHwan16.inl) with the texts of the quest (QHWAN16_TEXT_EX).
/// After QNO_EU_HWAN_2_5 (level and party level 100) NPC_EU_WITCH gives it, NPC_EU_GENERAL takes the CH item ITEM_QNO_CH_HWAN_2_5_02, as the binary (C141: vf55 0x90B530, vf22 sub_90B7C0, vf103 sub_905AB0 folded with CQNO_CH_HWAN_2_6; vftable 0xB3CDBC).
/// </summary>
public sealed class QNO_EU_HWAN_2_6() : QHwan16("QNO_EU_HWAN_2_6", Texts)
{
    /// <summary>CQNO_EU_HWAN_2_6::s_Text (sQHwan16Text, QHWAN16_TEXT_EX).</summary>
    private static readonly QHwan16Text Texts = new("QNO_EU_HWAN_2_6", "QNO_EU_HWAN_2_5", "NPC_EU_WITCH", "NPC_EU_GENERAL", false, 100, "ITEM_QNO_CH_HWAN_2_5_02", false, true, 2);
}
