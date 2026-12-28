using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Objects;

/// <summary>The achievement count of a quest by its code name (CGObjPC_QuestManager::GetAchievementCountByName).</summary>
public sealed partial class PlayerCharacter
{
    /// <summary>
    /// CGObjPC_QuestManager::GetAchievementCountByName (sub_571450): the AchievementCount of the
    /// player's record of the quest of the code name (CQuestManager::FindQuestByCodeName), 0
    /// without a record; a code name the quest manager does not know is logged
    /// "QuestCodeName(%s) is not RefQuest in Database." (0).
    /// </summary>
    public ushort GetAchievementCountByName(Game game, string codeName)
    {
        if (game.Quests.FindQuestByCodeName(codeName) is not { } refQuest)
        {
            Diagnostics.Log(0x2000000, $"QuestCodeName({codeName}) is not RefQuest in Database.");
            return 0;
        }
        foreach (InstanceQuest quest in Quests.Quests)
        {
            if (quest.QuestID == refQuest.ID)
                return unchecked((ushort)quest.AchievementCount);
        }
        return 0;
    }
}
