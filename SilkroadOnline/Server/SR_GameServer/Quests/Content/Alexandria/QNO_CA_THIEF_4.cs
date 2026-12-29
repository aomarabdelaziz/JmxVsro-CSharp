using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Alexandria;

/// <summary>
/// CQNO_CA_THIEF_4 (QNO_CA_THIEF_4.cpp; object g_QNO_CA_THIEF_4, dynamic initializer sub_8C5AA0,
/// template Q001): after QNO_CA_THIEF_3 at NPC_CA_HUNTER, ITEM_QNO_CA_THIEF_2_01 delivered to
/// NPC_CA_SPECIAL. Only SetupConfig is its own.
/// </summary>
public sealed class QNO_CA_THIEF_4() : BasicQuest("QNO_CA_THIEF_4")
{
    /// <summary>
    /// vf55 (0x8C5B10; C141): the stores in the binary's order (party level 32, minimum level 21,
    /// the two NPCs, one deliver mission at NPC_CA_SPECIAL with its talks), then the reward: 1 when
    /// it loaded.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("QNO_CA_THIEF_4::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_CA_THIEF_3");
        cond.Flags |= 1;
        cond.PartyLevel = 32;
        cond.MinLevel = 21;
        npcList.Flags |= 1;
        npcList.Count = 2;
        npcList.Npcs[0] = "NPC_CA_HUNTER";
        npcList.Npcs[1] = "NPC_CA_SPECIAL";
        MissionNpcs.Add("NPC_CA_SPECIAL");
        Npcs2.Add("NPC_CA_HUNTER");
        RewardChoices = 1;
        QuestMission3 deliver = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            NpcCodeName = "NPC_CA_SPECIAL",
            Contents = "SN_CON_QNO_CA_THIEF_4",
            DeliverCount = 1,
        };
        deliver.DeliverItemCounts[0] = 1;
        deliver.DeliverItems[0] = "ITEM_QNO_CA_THIEF_2_01";
        deliver.PayFlag = 1;
        deliver.TalkCount = 3;
        deliver.Talks[0] = "SN_TALK_QNO_CA_THIEF_4_06";
        deliver.Talks[1] = "SN_TALK_QNO_CA_THIEF_4_06";
        deliver.Talks[2] = "SN_TALK_QNO_CA_THIEF_4_06";
        deliver.Talks[3] = "SN_TALK_QNO_CA_THIEF_4_08";
        deliver.Talks[4] = "SN_TALK_QNO_CA_THIEF_4_10";
        deliver.Talks[5] = "SN_TALK_QNO_CA_THIEF_4_12";
        deliver.DeliverTalks[0] = "SN_TALK_QNO_CA_THIEF_4_07";
        deliver.DeliverTalks[1] = "SN_TALK_QNO_CA_THIEF_4_09";
        deliver.DeliverTalks[2] = "SN_TALK_QNO_CA_THIEF_4_11";
        Missions.Add(deliver);
        TalkMenuTitles[0] = "SN_NPC_CA_HUNTER_QS";
        TalkMenuTitles[1] = "SN_NPC_CA_SPECIAL_QS";
        TalkProgress = "SN_TALK_QNO_CA_THIEF_4_01";
        TalkAccept = "SN_TALK_QNO_CA_THIEF_4_02";
        TalkNoReward = "SN_TALK_QNO_CA_THIEF_4_03";
        TalkCannot = "SN_TALK_QNO_CA_THIEF_4_04";
        TalkFail = "SN_TALK_QNO_CA_THIEF_4_05";
        ChatDeliver = "SN_TALK_QNO_CA_THIEF_4_13";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }
}
