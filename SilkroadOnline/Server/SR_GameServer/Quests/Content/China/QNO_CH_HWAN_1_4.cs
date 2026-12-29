using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.China;

/// <summary>
/// CQNO_CH_HWAN_1_4 (QNO_CH_HWAN_1_4.cpp; object g_QNO_CH_HWAN_1_4 0xD581A0, dynamic initializer sub_8F4C90, template Q001): after QNO_CH_HWAN_1_3_1 (level and
/// party level 95) NPC_CH_SHAMAN gives the quest and NPC_CH_GENARAL_SW takes ITEM_QNO_CH_HWAN_1_4_03 (one deliver mission, kind 3); the other
/// slots are CBasicQuest's.
/// </summary>
public sealed class QNO_CH_HWAN_1_4() : BasicQuest("QNO_CH_HWAN_1_4")
{
    /// <summary>
    /// vf55 (0x8F4D00; C141): the stores in the binary's order (two NPCs, the mission NPC NPC_CH_GENARAL_SW, one
    /// deliver mission paid at once), then the reward (slot 95 with 0): 1 when it loaded.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("QNO_CH_HWAN_1_4::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_CH_HWAN_1_3_1");
        cond.Flags |= 1;
        cond.PartyLevel = 95;
        cond.MinLevel = 95;
        npcList.Flags |= 1;
        npcList.Count = 2;
        npcList.Npcs[0] = "NPC_CH_SHAMAN";
        npcList.Npcs[1] = "NPC_CH_GENARAL_SW";
        MissionNpcs.Add("NPC_CH_GENARAL_SW");
        RewardChoices = 1;
        QuestMission3 deliver = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            NpcCodeName = "NPC_CH_GENARAL_SW",
            Contents = "SN_CON_QNO_CH_HWAN_1_4",
            PayFlag = 1,
            DeliverCount = 1,
        };
        deliver.DeliverItemCounts[0] = 1;
        deliver.DeliverItems[0] = "ITEM_QNO_CH_HWAN_1_4_03";
        deliver.Talks[0] = "SN_TALK_QNO_CH_HWAN_1_4_05";
        Missions.Add(deliver);
        TalkMenuTitles[0] = "SN_NPC_CH_SHAMAN_QS";
        TalkMenuTitles[1] = "SN_NPC_CH_GENARAL_SW_QS";
        TalkProgress = "SN_TALK_QNO_CH_HWAN_1_4_01";
        TalkAccept = "SN_TALK_QNO_CH_HWAN_1_4_02";
        TalkNoReward = "SN_TALK_QNO_CH_HWAN_1_4_03";
        TalkCannot = "SN_TALK_QNO_CH_HWAN_1_4_07";
        TalkFail = "SN_TALK_QNO_CH_HWAN_1_4_04";
        ChatDeliver = "SN_TALK_QNO_CH_HWAN_1_4_06";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }
}
