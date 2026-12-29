using JmxVsro.GameServer.Quests.Content.Shapes;

namespace JmxVsro.GameServer.Quests.Content.Europe;

/// <summary>
/// CQNO_EU_HWAN_1_6 (QNO_CH_HWAN_2_1.cpp; object g_QNO_EU_HWAN_1_6 0xD5BDC8, dynamic initializer sub_8FF9F0, template Q001): the shape
/// <see cref="QHwan16"/> (CQHwan16, QHwan16.h / QHwan16.inl) with the texts of the quest (QHWAN16_TEXT).
/// After QNO_EU_HWAN_1_5 (level and party level 95) NPC_EU_WITCH gives it, NPC_EU_GENERAL takes ITEM_QNO_CH_HWAN_1_5_02 (C135: vf55 0x8FFA60, vf103 0x8FFCF0, vf22 sub_90B7C0).
/// </summary>
public sealed class QNO_EU_HWAN_1_6() : QHwan16("QNO_EU_HWAN_1_6", Texts)
{
    /// <summary>CQNO_EU_HWAN_1_6::s_Text (sQHwan16Text, QHWAN16_TEXT).</summary>
    private static readonly QHwan16Text Texts = QHwan16Text.Hwan16("QNO_EU_HWAN_1_6", "QNO_EU_HWAN_1_5", "NPC_EU_WITCH", "NPC_EU_GENERAL", true);
}
