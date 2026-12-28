using JmxVsro.GameServer.Quests.Engine;

namespace JmxVsro.GameServer.Quests.Content;

/// <summary>
/// The quest and event objects written in code (the CQEV_* / CQNO_* / CQSP_* / CQTUTORIAL* classes,
/// static objects of the original such as g_QEVENT_GUIDE) that QuestScripts_Initialize adds to the
/// registry before the objects of the script lists, and the scripts' event handler.
/// </summary>
/// <remarks>
/// QEVENT_GUIDE (<see cref="QuestEventGuide"/>) and the event handler (<see cref="GetHaveQuestID"/>)
/// are here; the other content classes (CQEV_* / CQNO_* / CQSP_* / CQTUTORIAL*) are not ported yet
/// (Phase 8 wave 2): until they come the registry holds QEVENT_GUIDE and the objects of the script
/// lists.
/// </remarks>
internal static class QuestContent
{
    /// <summary>
    /// sub_9155B0 (QuestScripts_RegisterEvents): QEV_GUILD_SUPPORT, QEV_PANDORA_BOX_100LV,
    /// QEV_CHINS_COURAGE_BOX, QEV_CHINS_TRIAL_BOX, QEV_CHINS_CHALLENGE_BOX, QEV_CHINS_HERO_BOX;
    /// QEV_CH_EVENT_KISAENG_081201 when the shard's bFlagEvent is 1 (slot 39); QEV_WINTER_EVENT_2009
    /// when g_bWinterEvent2009 is 1.
    /// </summary>
    public static IEnumerable<QuestObject> CreateEvents(Game game, QuestServer server)
    {
        QuestNotes.NotPorted("the event objects of the content (QuestScripts_RegisterEvents, sub_9155B0)");
        return [];
    }

    /// <summary>
    /// sub_915680 (QuestScripts_RegisterObjects): the quest objects of the content, in the
    /// original's order (QEVENT_GUIDE, QSP_ALL_POTION_3, QNO_CH_PRIEST_1, ...).
    /// </summary>
    /// <remarks>Only the first, QEVENT_GUIDE (g_QEVENT_GUIDE 0xD2EB44), is ported; the others are wave 2's content classes.</remarks>
    public static IEnumerable<QuestObject> CreateObjects(Game game)
    {
        QuestNotes.NotPorted("the quest objects of the content after QEVENT_GUIDE (QuestScripts_RegisterObjects, sub_915680)");
        return [new QuestEventGuide()];
    }

    /// <summary>g_GetHaveQuestID (CGetHaveQuestID, QEV_WINTER_EVENT_2009.h; BasicQuest.cpp SetQuestEventHandler): the scripts' event handler.</summary>
    public static IQuestEventHandler? CreateEventHandler(Game game, QuestManager manager) => new GetHaveQuestID(manager);
}
