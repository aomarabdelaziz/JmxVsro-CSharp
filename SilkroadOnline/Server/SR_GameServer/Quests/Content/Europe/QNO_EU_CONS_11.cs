using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Europe;

/// <summary>
/// CQNO_EU_CONS_11 (QNO_EU_CONS_11.cpp; object g_QNO_EU_CONS_11 0xD4AC58, dynamic initializer
/// sub_8CAE70, template Q001): a deliver quest (ITEM_QNO_EU_CONS_11_01 from NPC_EU_UNION1 to
/// NPC_EU_SPECIAL). Only SetupConfig is its own.
/// </summary>
public sealed class QNO_EU_CONS_11() : BasicQuest("QNO_EU_CONS_11")
{
    /// <summary>
    /// vf55 (0x8CAEE0; C141): the stores in the binary's order (party level 10, minimum level 1,
    /// the two NPCs, one deliver mission at NPC_EU_SPECIAL with two talks), then the reward: 1 when
    /// it loaded.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("QNO_EU_CONS_11::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        cond.Flags |= 1;
        cond.PartyLevel = 10;
        cond.MinLevel = 1;
        npcList.Flags |= 1;
        npcList.Count = 2;
        npcList.Npcs[0] = "NPC_EU_UNION1";
        npcList.Npcs[1] = "NPC_EU_SPECIAL";
        MissionNpcs.Add("NPC_EU_SPECIAL");
        RewardChoices = 1;
        QuestMission3 deliver = new()
        {
            Server = game.Quests.Server,
            PayFlag = 1,
            DeliverCount = 1,
            QuestID = ID,
            Index = 0,
            NpcCodeName = "NPC_EU_SPECIAL",
            Contents = "SN_CON_QNO_EU_CONS_11",
        };
        deliver.DeliverItemCounts[0] = 1;
        deliver.DeliverItems[0] = "ITEM_QNO_EU_CONS_11_01";
        deliver.Talks[0] = "SN_TALK_QNO_EU_CONS_11_05";
        deliver.Talks[1] = "SN_TALK_QNO_EU_CONS_11_04";
        Missions.Add(deliver);
        TalkMenuTitles[0] = "SN_NPC_EU_UNION1_QS";
        TalkMenuTitles[1] = "SN_NPC_EU_SPECIAL_QS";
        TalkProgress = "SN_TALK_QNO_EU_CONS_11_01";
        TalkAccept = "SN_TALK_QNO_EU_CONS_11_02";
        TalkNoReward = "SN_TALK_QNO_EU_CONS_11_03";
        TalkFail = "SN_TALK_QNO_EU_CONS_11_07";
        TalkCannot = "SN_TALK_QNO_EU_CONS_11_04";
        TalkReward = "SN_TALK_QNO_EU_CONS_11_04";
        ChatDeliver = "SN_TALK_QNO_EU_CONS_11_06";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }
}
