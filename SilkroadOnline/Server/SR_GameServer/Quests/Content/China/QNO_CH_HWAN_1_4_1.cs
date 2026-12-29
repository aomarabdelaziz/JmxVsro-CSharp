using JmxVsro.GameServer.Quests.Content.Shapes;

namespace JmxVsro.GameServer.Quests.Content.China;

/// <summary>
/// CQNO_CH_HWAN_1_4_1 (QNO_EU_HWAN_1_1.cpp; object g_QNO_CH_HWAN_1_4_1 0xD58718, dynamic initializer sub_8F5370, template Q001): the shape
/// <see cref="QHwan141"/> (CQHwan141, QHwan141.h / QHwan141.inl) with the texts of the quest (s_Text)
/// and the handler namespace QNO_CH_HWAN_1_4_1 (g_pQuestServer 0xC82750, g_dwQuestID 0xC82754): OnPreUseItem
/// QUEST_ON_PRE_USE_ITEM_SLOT (template Q096), OnSetupQuest QUEST_ON_SETUP_PRE_USE_ITEM, OnAbortQuest
/// QUEST_ON_ABORT_PRE_USE_ITEM3 (template Q097).
/// </summary>
public sealed class QNO_CH_HWAN_1_4_1() : QHwan141("QNO_CH_HWAN_1_4_1", Texts, new QHwan141Namespace("QNO_CH_HWAN_1_4_1", "SN_TALK_QNO_CH_HWAN_1_4_1_11"))
{
    /// <summary>CQNO_CH_HWAN_1_4_1::s_Text (sQHwan141Text).</summary>
    private static readonly QHwan141Text Texts = new("QNO_CH_HWAN_1_4", "NPC_CH_GENARAL_SW", "NPC_CH_SHAMAN", "SN_CON_QNO_CH_HWAN_1_4_1",
        "SN_NPC_CH_GENARAL_SW_QS", "SN_NPC_CH_SHAMAN_QS", "QNO_CH_HWAN_1_4_1", "SN_TALK_QNO_EU_EASTEU_14_1_10",
        "ITEM_QNO_CH_HWAN_1_4_10", false);
}
