using JmxVsro.GameServer.Quests.Content.Shapes;
using JmxVsro.GameServer.Quests.Content.Templates;

namespace JmxVsro.GameServer.Quests.Content.Roc;

/// <summary>
/// CQNO_RM_ARCHEMY_2 (QNO_RM_ARCHEMY_2.cpp; object g_QNO_RM_ARCHEMY_2 0xD62B28, dynamic initializer sub_90F800, template Q001): a
/// <see cref="QArchemy"/> quest (C140 porter): vf22 0x90FB00 and slot 63 (sub_9108B0) of the shape,
/// SetupConfig vf55 0x90F870 (template Q005, QUEST_SETUP_GATHER_AT_NPC: ITEM_QNO_RM_ARCHEMY_2 at NPC_KT_ARMOR, MOB_RM_ROC,
/// three items).
/// </summary>
public sealed class QNO_RM_ARCHEMY_2() : QArchemy("QNO_RM_ARCHEMY_2", "ITEM_QNO_RM_ARCHEMY_2")
{
    /// <summary>vf55 (0x90F870; template Q005): QUEST_SETUP_GATHER_AT_NPC.</summary>
    public override int SetupConfig(Game game) =>
        QuestTemplates.SetupGatherAtNpc(game, this, "QNO_RM_ARCHEMY_2", "ITEM_QNO_RM_ARCHEMY_2", "NPC_KT_ARMOR", "MOB_RM_ROC", 3);
}
