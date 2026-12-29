using JmxVsro.GameServer.Quests.Content.Shapes;

namespace JmxVsro.GameServer.Quests.Content.Europe;

/// <summary>
/// CQNO_EU_HWAN_2_4 (QNO_EU_HWAN_2_5.cpp; object g_QNO_EU_HWAN_2_4 0xD5F478, dynamic initializer sub_9090D0, template Q001): the shape
/// <see cref="QHwan24"/> (CQHwan24&lt;TQuest&gt;, QHwan2x.h / QHwan2x.inl; vf55 0x909140, vf01 0x909460, vf38 0x909600, slot 37 sub_8C8770; the CH items) with the texts of the quest
/// (QHWAN2X_TEXT): after QNO_EU_HWAN_2_3, at NPC_EU_WITCH.
/// </summary>
public sealed class QNO_EU_HWAN_2_4() : QHwan24("QNO_EU_HWAN_2_4", Texts)
{
    /// <summary>CQNO_EU_HWAN_2_4::s_Text (QHWAN2X_TEXT).</summary>
    private static readonly QHwan2xText Texts = new("QNO_EU_HWAN_2_4", "QNO_EU_HWAN_2_3", "NPC_EU_WITCH");
}
