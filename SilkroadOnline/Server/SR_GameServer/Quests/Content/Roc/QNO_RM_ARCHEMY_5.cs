using JmxVsro.GameServer.Quests.Content.Shapes;
using JmxVsro.GameServer.Quests.Content.Templates;

namespace JmxVsro.GameServer.Quests.Content.Roc;

/// <summary>
/// CQNO_RM_ARCHEMY_5 (QNO_RM_ARCHEMY_8.cpp; object g_QNO_RM_ARCHEMY_5 0xD63B90, dynamic initializer sub_9113D0, template Q001): a
/// <see cref="QArchemy"/> quest (C140 porter): vf22 0x9116D0 and slot 63 (sub_9108B0) of the shape,
/// SetupConfig vf55 0x911440 (template Q005, QUEST_SETUP_GATHER_AT_NPC: ITEM_QNO_RM_ARCHEMY_5 at NPC_KT_MANAGER, MOB_RM_ROC,
/// three items).
/// </summary>
public sealed class QNO_RM_ARCHEMY_5() : QArchemy("QNO_RM_ARCHEMY_5", "ITEM_QNO_RM_ARCHEMY_5")
{
    /// <summary>vf55 (0x911440; template Q005): QUEST_SETUP_GATHER_AT_NPC.</summary>
    public override int SetupConfig(Game game) =>
        QuestTemplates.SetupGatherAtNpc(game, this, "QNO_RM_ARCHEMY_5", "ITEM_QNO_RM_ARCHEMY_5", "NPC_KT_MANAGER", "MOB_RM_ROC", 3);
}
