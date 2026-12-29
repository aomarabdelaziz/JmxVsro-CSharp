using JmxVsro.GameServer.Quests.Content.Shapes;
using JmxVsro.GameServer.Quests.Content.Templates;

namespace JmxVsro.GameServer.Quests.Content.Roc;

/// <summary>
/// CQNO_RM_MEETROC_ECT_2 (QNO_RM_MEETROC_ECT_2.cpp; object g_QNO_RM_MEETROC_ECT_2 0xD61AC0, dynamic initializer sub_90DEC0, template Q001; C140 porter): a
/// <see cref="QMeetrocEct"/> quest, the repeatable deliver of 10 ITEM_QNO_RM_MEETROC_ECT_02 at NPC_RM_YOUNGWOMAN2 (level 80,
/// party level 100; the item needed to start): vf22 0x90E1C0 and slot 63 (sub_9108B0) of the shape,
/// SetupConfig vf55 0x90DF30 (template Q005).
/// </summary>
public sealed class QNO_RM_MEETROC_ECT_2() : QMeetrocEct("QNO_RM_MEETROC_ECT_2", "ITEM_QNO_RM_MEETROC_ECT_02", 10)
{
    /// <summary>vf55 (0x90DF30; template Q005): QUEST_SETUP_GATHER_AT_NPC.</summary>
    public override int SetupConfig(Game game) =>
        QuestTemplates.SetupGatherAtNpc(game, this, "QNO_RM_MEETROC_ECT_2", "ITEM_QNO_RM_MEETROC_ECT_02", "NPC_RM_YOUNGWOMAN2", "MOB_RM_ROC", 10);
}
