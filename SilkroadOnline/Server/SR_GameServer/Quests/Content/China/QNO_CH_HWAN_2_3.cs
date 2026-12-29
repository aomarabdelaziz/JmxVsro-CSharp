using JmxVsro.GameServer.Quests.Content.Shapes;

namespace JmxVsro.GameServer.Quests.Content.China;

/// <summary>
/// CQNO_CH_HWAN_2_3 (QNO_CH_HWAN_2_3.cpp; object g_QNO_CH_HWAN_2_3 0xD5CE30, dynamic initializer sub_902BF0, template Q001): the shape
/// <see cref="QHwan23"/> (CQHwan23&lt;TQuest&gt;, QHwan2x.h / QHwan2x.inl; vf55 0x902C60, vf01 0x902F80, vf27 0x9032A0) with the texts of the quest
/// (QHWAN2X_TEXT): after QNO_CH_HWAN_2_2, at NPC_CH_SHAMAN.
/// </summary>
public sealed class QNO_CH_HWAN_2_3() : QHwan23("QNO_CH_HWAN_2_3", Texts)
{
    /// <summary>CQNO_CH_HWAN_2_3::s_Text (QHWAN2X_TEXT).</summary>
    private static readonly QHwan2xText Texts = new("QNO_CH_HWAN_2_3", "QNO_CH_HWAN_2_2", "NPC_CH_SHAMAN");
}
