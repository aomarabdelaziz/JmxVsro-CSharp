using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Alexandria;

/// <summary>
/// CQNO_CA_TREASURE_4 (QNO_CA_TREASURE_4.cpp; object g_QNO_CA_TREASURE_4 0xD48B88, dynamic
/// initializer sub_8C6A30, template Q001): after QNO_CA_TREASURE_3 at NPC_CA_SMITH, two gather
/// missions and a deliver mission at NPC_CA_POTION. Only SetupConfig is its own.
/// </summary>
public sealed class QNO_CA_TREASURE_4() : BasicQuest("QNO_CA_TREASURE_4")
{
    /// <summary>
    /// vf55 (0x8C6AA0; C141): the stores in the binary's order; the two gather missions in a loop
    /// of two (drop ratio 100 / 10, a local double stored as float), then the deliver mission and
    /// the texts, then the reward: 1 when it loaded.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("QNO_CA_TREASURE_4::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_CA_TREASURE_3");
        cond.Flags |= 1;
        cond.PartyLevel = 34;
        cond.MinLevel = 23;
        npcList.Flags |= 1;
        npcList.Count = 2;
        npcList.Npcs[0] = "NPC_CA_SMITH";
        npcList.Npcs[1] = "NPC_CA_POTION";
        MissionNpcs.Add("NPC_CA_POTION");
        Npcs2.Add("NPC_CA_SMITH");
        RewardChoices = 3;
        for (int i = 0; i < 2; ++i)
        {
            QuestMission1 gather = new()
            {
                Server = game.Quests.Server,
                QuestID = ID,
                Index = (byte)i,
                NpcCodeName = "NPC_CA_SMITH",
            };
            double dRatio;
            if (i != 0)
            {
                dRatio = 10.0;
                gather.Contents = "SN_CON_QNO_CA_TREASURE_4_02";
                gather.Monsters[0] = "MOB_CA_ONG";
                gather.ItemCodeName = "ITEM_QNO_CA_TREASURE_4_02";
            }
            else
            {
                dRatio = 100.0;
                gather.Contents = "SN_CON_QNO_CA_TREASURE_4_01";
                gather.Monsters[0] = "MOB_QT_01_ONG_CLON";
                gather.ItemCodeName = "ITEM_QNO_CA_TREASURE_4_01";
            }
            gather.DropRatios[0] = (float)dRatio;
            gather.ItemNeed = 1;
            gather.MonsterCount = 1;
            Missions.Add(gather);
        }
        QuestMission3 deliver = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 2,
            NpcCodeName = "NPC_CA_POTION",
            Contents = "SN_CON_QNO_CA_TREASURE_4_03",
            Deliver2Count = 1,
        };
        deliver.Deliver2ItemCounts[0] = 1;
        deliver.Deliver2Items[0] = "ITEM_QNO_CA_TREASURE_4_03";
        deliver.Talks[0] = "SN_TALK_QNO_CA_TREASURE_4_07";
        deliver.Talks[1] = "SN_TALK_QNO_CA_TREASURE_4_09";
        deliver.Talks[2] = "SN_TALK_QNO_CA_TREASURE_4_08";
        Missions.Add(deliver);
        TalkMenuTitles[0] = "SN_NPC_CA_SMITH_QS";
        TalkMenuTitles[1] = "SN_NPC_CA_POTION_QS";
        TalkProgress = "SN_TALK_QNO_CA_TREASURE_4_01";
        TalkAccept = "SN_TALK_QNO_CA_TREASURE_4_02";
        TalkNoReward = "SN_TALK_QNO_CA_TREASURE_4_03";
        TalkCannot = "SN_TALK_QNO_CA_TREASURE_4_04";
        TalkReward = "SN_TALK_QNO_CA_TREASURE_4_05";
        ChatComplete = "SN_TALK_QNO_CA_TREASURE_4_06";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }
}
