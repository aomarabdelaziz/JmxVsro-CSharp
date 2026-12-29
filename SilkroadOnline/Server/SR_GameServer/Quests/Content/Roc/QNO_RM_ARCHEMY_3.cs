using JmxVsro.GameServer.Quests.Content.Shapes;
using JmxVsro.GameServer.Quests.Content.Templates;

namespace JmxVsro.GameServer.Quests.Content.Roc;

/// <summary>
/// CQNO_RM_ARCHEMY_3 (QNO_RM_ARCHEMY_3.cpp; object g_QNO_RM_ARCHEMY_3 0xD630A0, dynamic initializer sub_910090, template Q001): a
/// <see cref="QArchemy"/> quest (C140 porter): vf22 0x910390 and slot 63 (sub_9108B0) of the shape,
/// SetupConfig vf55 0x910100 (template Q005, QUEST_SETUP_GATHER_AT_NPC: ITEM_QNO_RM_ARCHEMY_3 at NPC_KT_ACCESSORY, MOB_RM_ROC,
/// three items).
/// </summary>
public sealed class QNO_RM_ARCHEMY_3() : QArchemy("QNO_RM_ARCHEMY_3", "ITEM_QNO_RM_ARCHEMY_3")
{
    /// <summary>vf55 (0x910100; template Q005): QUEST_SETUP_GATHER_AT_NPC.</summary>
    public override int SetupConfig(Game game) =>
        QuestTemplates.SetupGatherAtNpc(game, this, "QNO_RM_ARCHEMY_3", "ITEM_QNO_RM_ARCHEMY_3", "NPC_KT_ACCESSORY", "MOB_RM_ROC", 3);
}
