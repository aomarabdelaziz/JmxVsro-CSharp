using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Content.Shapes;
using JmxVsro.GameServer.Quests.Content.Templates;

namespace JmxVsro.GameServer.Quests.Content.China;

/// <summary>
/// CQNO_CH_HWAN_1_3_1 (QNO_CH_HWAN_1_3_1.cpp; object g_QNO_CH_HWAN_1_3_1 0xD57C28, dynamic initializer
/// sub_8F3930, template Q001): the shape <see cref="QHwan131"/> (CQHwan131, QHwan131.h) with the texts
/// of the quest (s_Text): after QNO_CH_HWAN_1_3, paid at NPC_CH_SHAMAN.
/// </summary>
public sealed class QNO_CH_HWAN_1_3_1() : QHwan131("QNO_CH_HWAN_1_3_1", Texts)
{
    /// <summary>CQNO_CH_HWAN_1_3_1::s_Text (sQHwan131Text).</summary>
    private static readonly QHwan131Text Texts =
        new("QNO_CH_HWAN_1_3", "NPC_CH_SHAMAN", "SN_CON_QNO_CH_HWAN_1_3_1", "SN_NPC_CH_SHAMAN_QS", "QNO_CH_HWAN_1_3_1");

    /// <summary>
    /// 29 (sub_8F45A0, template Q012 QUEST_DROP_TAKE_ITEMS; one body for both quests): the bell
    /// ITEM_QNO_CH_HWAN_1_3_02 and ITEM_QNO_CH_HWAN_1_3_03 taken back.
    /// </summary>
    public override int OnEvent08(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        QuestTemplates.DropResetTakeItems(game, this, obj, false, "ITEM_QNO_CH_HWAN_1_3_02", "ITEM_QNO_CH_HWAN_1_3_03");
}
