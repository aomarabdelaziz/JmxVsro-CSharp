using JmxVsro.GameServer.Quests.Content.Shapes;

namespace JmxVsro.GameServer.Quests.Content.Europe;

/// <summary>
/// CQNO_EU_HWAN_1_4_1 (QNO_CH_HWAN_2_1.cpp; object g_QNO_EU_HWAN_1_4_1 0xD5B2D8, dynamic initializer sub_8FCBF0, template Q001): the shape
/// <see cref="QHwan141"/> (CQHwan141, QHwan141.h / QHwan141.inl) with the texts of the quest (s_Text)
/// and the handler namespace QNO_EU_HWAN_1_4_1 (g_pQuestServer 0xC82760, g_dwQuestID 0xC82764): OnPreUseItem
/// QUEST_ON_PRE_USE_ITEM_SLOT (template Q096), OnSetupQuest QUEST_ON_SETUP_PRE_USE_ITEM, OnAbortQuest
/// QUEST_ON_ABORT_PRE_USE_ITEM3 (template Q097).
/// </summary>
public sealed class QNO_EU_HWAN_1_4_1() : QHwan141("QNO_EU_HWAN_1_4_1", Texts, new QHwan141Namespace("QNO_EU_HWAN_1_4_1", "SN_TALK_QNO_EU_HWAN_1_4_1_11"))
{
    /// <summary>CQNO_EU_HWAN_1_4_1::s_Text (sQHwan141Text).</summary>
    private static readonly QHwan141Text Texts = new("QNO_EU_HWAN_1_4", "NPC_EU_HUNTER", "NPC_EU_WITCH", "SN_CON_QNO_EU_HWAN_1_4_1",
        "SN_NPC_EU_HUNTER_QS", "SN_NPC_EU_WITCH_QS", "QNO_EU_HWAN_1_4_1", "SN_TALK_QNO_EU_HWAN_1_4_1_11",
        "ITEM_QNO_EU_HWAN_1_4_10", false);
}
