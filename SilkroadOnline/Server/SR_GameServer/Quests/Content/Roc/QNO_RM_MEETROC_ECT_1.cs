using JmxVsro.GameServer.Quests.Content.Shapes;
using JmxVsro.GameServer.Quests.Content.Templates;

namespace JmxVsro.GameServer.Quests.Content.Roc;

/// <summary>
/// CQNO_RM_MEETROC_ECT_1 (QNO_RM_MEETROC_ECT_1.cpp; object g_QNO_RM_MEETROC_ECT_1 0xD61548, dynamic initializer sub_90D6B0, template Q001; C136): a
/// <see cref="QMeetrocEct"/> quest, the repeatable deliver of 7 ITEM_QNO_RM_MEETROC_ECT_01 at NPC_RM_YOUNGWOMAN1 (level 80,
/// party level 100; the item needed to start): vf22 0x90D9B0 and slot 63 (sub_9108B0) of the shape,
/// SetupConfig vf55 0x90D720 (template Q005).
/// </summary>
public sealed class QNO_RM_MEETROC_ECT_1() : QMeetrocEct("QNO_RM_MEETROC_ECT_1", "ITEM_QNO_RM_MEETROC_ECT_01", 7)
{
    /// <summary>vf55 (0x90D720; template Q005): QUEST_SETUP_GATHER_AT_NPC.</summary>
    public override int SetupConfig(Game game) =>
        QuestTemplates.SetupGatherAtNpc(game, this, "QNO_RM_MEETROC_ECT_1", "ITEM_QNO_RM_MEETROC_ECT_01", "NPC_RM_YOUNGWOMAN1", "MOB_RM_ROC", 7);
}
