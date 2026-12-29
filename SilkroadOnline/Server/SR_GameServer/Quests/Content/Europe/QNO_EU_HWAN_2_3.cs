using JmxVsro.GameServer.Quests.Content.Shapes;

namespace JmxVsro.GameServer.Quests.Content.Europe;

/// <summary>
/// CQNO_EU_HWAN_2_3 (QNO_EU_HWAN_2_3.cpp; object g_QNO_EU_HWAN_2_3 0xD5EF00, dynamic initializer sub_908920, template Q001): the shape
/// <see cref="QHwan23"/> (CQHwan23&lt;TQuest&gt;, QHwan2x.h / QHwan2x.inl; vf55 0x908990, vf01 0x908CB0, vf27 0x908FD0) with the texts of the quest
/// (QHWAN2X_TEXT): after QNO_EU_HWAN_2_2, at NPC_EU_WITCH.
/// </summary>
public sealed class QNO_EU_HWAN_2_3() : QHwan23("QNO_EU_HWAN_2_3", Texts)
{
    /// <summary>CQNO_EU_HWAN_2_3::s_Text (QHWAN2X_TEXT).</summary>
    private static readonly QHwan2xText Texts = new("QNO_EU_HWAN_2_3", "QNO_EU_HWAN_2_2", "NPC_EU_WITCH");
}
