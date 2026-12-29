using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Europe;

/// <summary>
/// CQNO_EU_EASTEU_2 (QNO_EU_EASTEU_2.cpp; object g_QNO_EU_EASTEU_2 0xD3D710, dynamic initializer sub_8AA990, template
/// Q001): a deliver quest (ITEM_QNO_EU_EASTEU_2_01 from NPC_EU_PRIEST to NPC_EU_UNION2) while QNO_EU_EASTEU_1 runs. Only SetupConfig is its own.
/// </summary>
public sealed class QNO_EU_EASTEU_2() : BasicQuest("QNO_EU_EASTEU_2")
{
    /// <summary>
    /// vf55 (0x8AAA00; C141): the stores in the binary's order, then the reward (slot 95 with 0): 1 when
    /// it loaded.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("QNO_EU_EASTEU_2::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        RunningQuests.Add("QNO_EU_EASTEU_1");
        cond.Flags |= 1;
        cond.PartyLevel = 11;
        cond.MinLevel = 1;
        npcList.Flags |= 1;
        npcList.Count = 2;
        npcList.Npcs[0] = "NPC_EU_PRIEST";
        npcList.Npcs[1] = "NPC_EU_UNION2";
        MissionNpcs.Add("NPC_EU_UNION2");
        Npcs2.Add("NPC_EU_PRIEST");
        RewardChoices = 1;
        QuestMission3 deliver = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            NpcCodeName = "NPC_EU_UNION2",
            Contents = "SN_CON_QNO_EU_EASTEU_2",
            DeliverCount = 1,
            PayFlag = 1,
        };
        deliver.DeliverItemCounts[0] = 1;
        deliver.DeliverItems[0] = "ITEM_QNO_EU_EASTEU_2_01";
        deliver.Talks[0] = "SN_TALK_QNO_EU_EASTEU_2_06";
        Missions.Add(deliver);
        TalkMenuTitles[0] = "SN_NPC_EU_PRIEST_QS";
        TalkMenuTitles[1] = "SN_NPC_EU_UNION2_QS";
        TalkProgress = "SN_TALK_QNO_EU_EASTEU_2_01";
        TalkAccept = "SN_TALK_QNO_EU_EASTEU_2_02";
        TalkNoReward = "SN_TALK_QNO_EU_EASTEU_2_03";
        TalkCannot = "SN_TALK_QNO_EU_EASTEU_2_04";
        TalkFail = "SN_TALK_QNO_EU_EASTEU_2_05";
        ChatDeliver = "SN_TALK_QNO_EU_EASTEU_2_07";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }
}
