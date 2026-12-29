using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.World;
using JmxVsro.NavMesh;

namespace JmxVsro.GameServer.Quests.Content.Taklamakan;

/// <summary>
/// The folded bodies of the TQB .cpp files other tags' classes forward to (QNO_TQ_BAEKRYOUNG_4.cpp).
/// </summary>
public static class SharedTQB
{
    /// <summary>
    /// CQNO_EU_EASTEU_5::RespawnCatchCOS (sub_8E1450, C126/C127; slot 42 of CQNO_EU_EASTEU_5 and, by
    /// identical code folding, of CQNO_EU_EASTEU_17_1 / CQNO_TQ_BAEKRYOUNG_4 / CQNO_TQ_FINDTHIEF_2):
    /// event 30 of a running quest (1 / 7 / 8) while caught (m_w0A 10) without the COS: it is
    /// spawned again at the player (kind 2, the catch monster's AI, radius 5; as
    /// CQNO_RM_FLYSHIP1_3::OnEvent30) and the time left is resent (UpdateQuestTimeLimit with the
    /// minutes and seconds of m_byRemainTime). The event arguments other than the player are not
    /// read.
    /// </summary>
    /// <remarks>
    /// The original returns the third status read when not running, the quest data's address for
    /// another step (here 0 without data, 1 when m_w0A is not 10), and BSAssertFail's result while
    /// the COS is still there (0 here). The catch monster's m_byArg is not passed (the C#
    /// SpawnCatchCosForCatchQuest takes the COS only); the BOOL results come back as 1 / 0.
    /// </remarks>
    public static int RespawnCatchCOS(Game game, BasicQuest quest, PlayerCharacter pc)
    {
        uint dwID = quest.ID;
        if (pc.GetQuestStatus(dwID) != 1 && pc.GetQuestStatus(dwID) != 7)
        {
            byte byStatus = pc.GetQuestStatus(dwID);
            if (byStatus != 8)
                return byStatus;
        }
        if (pc.GetQuestData(dwID) is not { } entry)
            return 0;
        if (new BasicQuestData(entry.Data).W0A != 10)
            return 1;
        QuestCatchMonster? pCatch = quest.CatchMonster;
        uint dwRefObjID = pCatch?.RefObjID ?? 0;
        if (pc.SearchHaveCatchMob(dwRefObjID))
        {
            Util.Diagnostics.AssertFail("CQNO_EU_EASTEU_5::RespawnCatchCOS: SearchHaveCatchMob");
            return 0;
        }
        NavPlace place = QuestScriptUtil.ClearPlace();
        quest.GetObjPlace(game, pc, ref place);
        NpcObject? cos = game.Quests.Server.SpawnMonster(GameWorldManager.MakeKey(pc.WorldID, pc.LayerID), 2,
                                                          unchecked((int)dwRefObjID), pCatch?.AI ?? 0, place, 0, 5.0f, pc, 0);
        if (cos == null)
            return 0;
        if (!pc.SpawnCatchCosForCatchQuest(cos))
            return 0;
        byte byRemain = new BasicQuestData(entry.Data).RemainTime;
        return pc.UpdateQuestTimeLimit(game, dwID, (uint)(byRemain / 60), (uint)(byRemain % 60), 0) ? 1 : 0;
    }
}
