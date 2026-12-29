using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Player;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Quests.Content.Taklamakan;

/// <summary>
/// The shared pieces of the quests of QNO_TQ_BAEKRYOUNG_16.cpp (C128 .. C141: QNO_TQ_BAEKRYOUNG_12 ..
/// 17, QNO_CH_HWAN_1_1 / 1_2) that the C++ keeps in the .cpp's anonymous namespace or inlines.
/// </summary>
internal static class HelpersTQA
{
    /// <summary>
    /// The instance world of a set-up (CReferenceData::FindGameWorldByCodeName, the map find
    /// inlined; a missing reference data asserts in the original, here it is always there): the
    /// world row of the code name, null without one.
    /// </summary>
    public static RefGameWorld? FindGameWorld(Game game, string codeName) =>
        game.RefData.GameWorldsByCodeName.GetValueOrDefault(codeName);

    /// <summary>
    /// CloseScriptInstanceQuest (QNO_TQ_BAEKRYOUNG_16.cpp, anonymous namespace; inlined by the
    /// binary in the script instance quests' OnUpdate: QNO_TQ_BAEKRYEOUNG_13 step 2, _14 step 4
    /// state 9, BAEKRYOUNG_15 step 2): the reward key 1, status 8, the pay step 1, saved, one
    /// achievement, status 4, saved, the player handlers of the events 21 / 26 / 27 unregistered,
    /// the spots of the quest removed, logged 201 with the achievement count, the quest block
    /// reset (CBasicQuest::CloseQuest's tail without the script and the missions).
    /// </summary>
    /// <remarks>The quest data is the player's entry of <paramref name="dwQuestID"/> (the caller tested it).</remarks>
    public static void CloseScriptInstanceQuest(Game game, PlayerCharacter pc, QuestEntry entry, uint dwQuestID)
    {
        new BasicQuestData(entry.Data).RewardKey = 1;
        pc.UpdateQuestStatus(game, dwQuestID, 8, true, true);
        new BasicQuestData(entry.Data).PayStep = 1;
        pc.SaveQuestNow(game, dwQuestID);
        pc.AddQuestAchievementCount(game, dwQuestID);
        pc.UpdateQuestStatus(game, dwQuestID, 4, true, true);
        pc.SaveQuestNow(game, dwQuestID);
        object?[]? handlers = pc.GetVolatileQuestData(dwQuestID);
        pc.UnregisterEventHandler(handlers?[BasicQuestHandlerSlot.Event21] as QuestEventRegistration);
        pc.UnregisterEventHandler(handlers?[BasicQuestHandlerSlot.Event26] as QuestEventRegistration);
        pc.UnregisterEventHandler(handlers?[BasicQuestHandlerSlot.Event27] as QuestEventRegistration);
        pc.UnregisterSpotByQuest(dwQuestID);
        ushort wCount = pc.GetQuestAchievementCount(dwQuestID);
        game.Quests.Server.LogChar(pc, 201, dwQuestID, wCount);
        pc.Quests.ResetQuestBlock(game);
    }

    /// <summary>"Failed to add item to player [JID: %d]" (0x2000000); the log's result.</summary>
    public static int LogAddItemFailed(Game game, PlayerCharacter pc) =>
        game.Quests.Server.Log(0x2000000, $"Failed to add item to player [JID: {unchecked((int)pc.JID)}]");

    /// <summary>"fail pay quest. because don`t have QuestData : %s[%d] - &gt;%s" (0x2000000); the log's result.</summary>
    public static int LogNoQuestData(Game game, BasicQuest quest, PlayerCharacter pc) =>
        game.Quests.Server.Log(0x2000000, $"fail pay quest. because don`t have QuestData : {quest.CodeName}[{unchecked((int)quest.ID)}] - >{pc.Name}");

    /// <summary>"fail pay quest : %s[%d] -&gt; %s" (0x2000000); the log's result.</summary>
    public static int LogPayFailed(Game game, BasicQuest quest, PlayerCharacter pc) =>
        game.Quests.Server.Log(0x2000000, $"fail pay quest : {quest.CodeName}[{unchecked((int)quest.ID)}] -> {pc.Name}");

    /// <summary>The set-up blocks are missing (not made by slot 17): asserted, the set-up fails.</summary>
    public static int NoSetupBlocks(string codeName)
    {
        Diagnostics.AssertFail(codeName + "::SetupConfig: no set-up blocks");
        return 0;
    }
}
