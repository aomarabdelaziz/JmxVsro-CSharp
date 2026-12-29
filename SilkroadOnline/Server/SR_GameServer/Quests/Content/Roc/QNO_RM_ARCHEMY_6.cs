using JmxVsro.GameServer.Quests.Content.Shapes;
using JmxVsro.GameServer.Quests.Content.Templates;

namespace JmxVsro.GameServer.Quests.Content.Roc;

/// <summary>
/// CQNO_RM_ARCHEMY_6 (QNO_RM_ARCHEMY_8.cpp; object g_QNO_RM_ARCHEMY_6 0xD64108, dynamic initializer sub_911C60, template Q001): a
/// <see cref="QArchemy"/> quest (C140 porter): vf22 0x911F60 and slot 63 (sub_9108B0) of the shape,
/// SetupConfig vf55 0x911CD0 (template Q005, QUEST_SETUP_GATHER_AT_NPC: ITEM_QNO_RM_ARCHEMY_6 at NPC_KT_MANAGER, MOB_RM_ROC,
/// three items).
/// </summary>
public sealed class QNO_RM_ARCHEMY_6() : QArchemy("QNO_RM_ARCHEMY_6", "ITEM_QNO_RM_ARCHEMY_6")
{
    /// <summary>vf55 (0x911CD0; template Q005): QUEST_SETUP_GATHER_AT_NPC.</summary>
    public override int SetupConfig(Game game) =>
        QuestTemplates.SetupGatherAtNpc(game, this, "QNO_RM_ARCHEMY_6", "ITEM_QNO_RM_ARCHEMY_6", "NPC_KT_MANAGER", "MOB_RM_ROC", 3);
}
