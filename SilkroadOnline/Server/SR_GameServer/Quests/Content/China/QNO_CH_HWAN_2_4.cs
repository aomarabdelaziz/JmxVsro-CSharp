using JmxVsro.GameServer.Quests.Content.Shapes;

namespace JmxVsro.GameServer.Quests.Content.China;

/// <summary>
/// CQNO_CH_HWAN_2_4 (QNO_EU_HWAN_2_1.cpp; object g_QNO_CH_HWAN_2_4 0xD5D3A8, dynamic initializer sub_9033A0, template Q001): the shape
/// <see cref="QHwan24"/> (CQHwan24&lt;TQuest&gt;, QHwan2x.h / QHwan2x.inl; vf55 0x903410, vf01 0x903730, vf38 0x9038D0, slot 37 sub_8C8770) with the texts of the quest
/// (QHWAN2X_TEXT): after QNO_CH_HWAN_2_3, at NPC_CH_SHAMAN.
/// </summary>
public sealed class QNO_CH_HWAN_2_4() : QHwan24("QNO_CH_HWAN_2_4", Texts)
{
    /// <summary>CQNO_CH_HWAN_2_4::s_Text (QHWAN2X_TEXT).</summary>
    private static readonly QHwan2xText Texts = new("QNO_CH_HWAN_2_4", "QNO_CH_HWAN_2_3", "NPC_CH_SHAMAN");
}
