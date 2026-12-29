using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Content.Shapes;
using JmxVsro.GameServer.Quests.Content.Templates;

namespace JmxVsro.GameServer.Quests.Content.Europe;

/// <summary>
/// CQNO_EU_HWAN_1_3_1 (QNO_EU_HWAN_1_3_1.cpp; object g_QNO_EU_HWAN_1_3_1 0xD5A7E8, dynamic initializer
/// sub_8FB700, template Q001): the shape <see cref="QHwan131"/> (CQHwan131, QHwan131.h) with the texts
/// of the quest (s_Text): after QNO_EU_HWAN_1_3, paid at NPC_EU_WITCH. The CH items, monster, tomb and NPC_CH_PRIEST are kept; its own addresses 1 0x8FBFA0, 22 0x8FBA30, 24 0x8FC370, 55 0x8FB770 (29 / 70 point at the CH bodies).
/// </summary>
public sealed class QNO_EU_HWAN_1_3_1() : QHwan131("QNO_EU_HWAN_1_3_1", Texts)
{
    /// <summary>CQNO_EU_HWAN_1_3_1::s_Text (sQHwan131Text).</summary>
    private static readonly QHwan131Text Texts =
        new("QNO_EU_HWAN_1_3", "NPC_EU_WITCH", "SN_CON_QNO_EU_HWAN_1_3_1", "SN_NPC_EU_WITCH_QS", "QNO_EU_HWAN_1_3_1");

    /// <summary>
    /// 29 (sub_8F45A0, template Q012 QUEST_DROP_TAKE_ITEMS; one body for both quests): the bell
    /// ITEM_QNO_CH_HWAN_1_3_02 and ITEM_QNO_CH_HWAN_1_3_03 taken back.
    /// </summary>
    public override int OnEvent08(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        QuestTemplates.DropResetTakeItems(game, this, obj, false, "ITEM_QNO_CH_HWAN_1_3_02", "ITEM_QNO_CH_HWAN_1_3_03");
}
