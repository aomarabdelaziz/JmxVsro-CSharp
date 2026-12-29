using JmxVsro.GameServer.Quests.Content.Shapes;
using JmxVsro.GameServer.Quests.Content.Templates;

namespace JmxVsro.GameServer.Quests.Content.Roc;

/// <summary>
/// CQNO_RM_ARCHEMY_7 (QNO_RM_ARCHEMY_8.cpp; object g_QNO_RM_ARCHEMY_7 0xD64680, dynamic initializer sub_9124F0, template Q001): a
/// <see cref="QArchemy"/> quest (C140 porter): vf22 0x9127F0 and slot 63 (sub_9108B0) of the shape,
/// SetupConfig vf55 0x912560 (template Q005, QUEST_SETUP_GATHER_AT_NPC: ITEM_QNO_RM_ARCHEMY_7 at NPC_KT_MANAGER, MOB_RM_ROC,
/// three items).
/// </summary>
public sealed class QNO_RM_ARCHEMY_7() : QArchemy("QNO_RM_ARCHEMY_7", "ITEM_QNO_RM_ARCHEMY_7")
{
    /// <summary>vf55 (0x912560; template Q005): QUEST_SETUP_GATHER_AT_NPC.</summary>
    public override int SetupConfig(Game game) =>
        QuestTemplates.SetupGatherAtNpc(game, this, "QNO_RM_ARCHEMY_7", "ITEM_QNO_RM_ARCHEMY_7", "NPC_KT_MANAGER", "MOB_RM_ROC", 3);
}
