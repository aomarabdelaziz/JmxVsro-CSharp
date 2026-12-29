using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Content.Shapes;
using JmxVsro.GameServer.Quests.Content.Templates;

namespace JmxVsro.GameServer.Quests.Content.Roc;

/// <summary>
/// CQNO_RM_MEETROC_ECT_3 (QNO_RM_MEETROC_ECT_3.cpp; object g_QNO_RM_MEETROC_ECT_3 0xD62038, dynamic
/// initializer sub_90E6D0, template Q001; C136): a <see cref="QMeetrocEct"/> quest, the repeatable
/// deliver of fifteen ITEM_QNO_RM_MEETROC_ECT_03 at NPC_RM_VILLAGECHIEF (level 80, party level
/// 100): vf22 0x90E9C0 and slot 63 (sub_9108B0) of the shape, SetupConfig vf55 0x90E740 (template
/// Q005); slot 28 refreshes the contents texts of ECT_1 / ECT_2.
/// </summary>
public sealed class QNO_RM_MEETROC_ECT_3() : QMeetrocEct("QNO_RM_MEETROC_ECT_3", "ITEM_QNO_RM_MEETROC_ECT_03", 15)
{
    /// <summary>vf55 (0x90E740; template Q005): QUEST_SETUP_GATHER_AT_NPC.</summary>
    public override int SetupConfig(Game game) =>
        QuestTemplates.SetupGatherAtNpc(game, this, "QNO_RM_MEETROC_ECT_3", "ITEM_QNO_RM_MEETROC_ECT_03",
                                        "NPC_RM_VILLAGECHIEF", "MOB_RM_ROC", 15);

    /// <summary>
    /// Slot 28 (vf28 0x90EE60; event 7, the player first; nothing without it): the _03 count
    /// (InquireSameItem 2, -1) goes into the contents of QNO_RM_MEETROC_ECT_1 and _2 (mission 1,
    /// the SN_CON text, one value, kind 1). The last call's result (the binary returns void).
    /// </summary>
    public override int OnEvent07(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (obj is not PlayerCharacter pc)
            return 0;
        uint dwCount = unchecked((uint)QuestScriptUtil.InquireItem(game, pc, Item, 2, -1));
        pc.UpdateQuestContentsString(game, game.Quests.Server.GetQuestIDByCodeName("QNO_RM_MEETROC_ECT_1"),
                                     1, "SN_CON_QNO_RM_MEETROC_ECT_1", 1, dwCount, 0, 0, 1, false);
        return pc.UpdateQuestContentsString(game, game.Quests.Server.GetQuestIDByCodeName("QNO_RM_MEETROC_ECT_2"),
                                            1, "SN_CON_QNO_RM_MEETROC_ECT_2", 1, dwCount, 0, 0, 1, false) ? 1 : 0;
    }
}
