using JmxVsro.GameServer.Quests.Basic;

namespace JmxVsro.GameServer.Quests.Content.Taklamakan;

/// <summary>
/// CQNO_TQ_STONEBOARD_2 (QNO_TQ_STONEBOARD_4.cpp; object g_QNO_TQ_STONEBOARD_2 0xD519B8, dynamic initializer sub_8DB530, template Q001): after QNO_TQ_STONEBOARD_1 (level 80, party level 90) at NPC_CH_GENARAL_SW; four gather missions (ITEM_QNO_TQ_STONEBOARD_2_01 .. 04 of MOB_TQ_ROYALSOLDIER). Only its set-up is its own.
/// </summary>
public sealed class QNO_TQ_STONEBOARD_2() : BasicQuest("QNO_TQ_STONEBOARD_2")
{
    /// <summary>vf55 (0x8DB5A0; C141). The stores in the binary's order.</summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
            return HelpersTQB.NoSetupBlocks(this);
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_TQ_STONEBOARD_1");
        cond.Flags |= 1;
        cond.PartyLevel = 90;
        cond.MinLevel = 80;
        npcList.Flags |= 1;
        npcList.Count = 1;
        npcList.Npcs[0] = "NPC_CH_GENARAL_SW";
        Npcs2.Add("NPC_CH_GENARAL_SW");
        RewardChoices = 4;
        QuestMission1 pGather = new() { Server = game.Quests.Server };
        pGather.DropRatios[0] = 1.0f;
        pGather.QuestID = ID;
        pGather.Index = 0;
        pGather.NpcCodeName = "NPC_CH_GENARAL_SW";
        pGather.Contents = "SN_CON_QNO_TQ_STONEBOARD_2_01";
        pGather.MonsterCount = 1;
        pGather.Monsters[0] = "MOB_TQ_ROYALSOLDIER";
        pGather.ItemNeed = 1;
        pGather.ItemCodeName = "ITEM_QNO_TQ_STONEBOARD_2_01";
        Missions.Add(pGather);
        pGather = new() { Server = game.Quests.Server };
        pGather.DropRatios[0] = 1.0f;
        pGather.QuestID = ID;
        pGather.Index = 1;
        pGather.NpcCodeName = "NPC_CH_GENARAL_SW";
        pGather.Contents = "SN_CON_QNO_TQ_STONEBOARD_2_02";
        pGather.MonsterCount = 1;
        pGather.Monsters[0] = "MOB_TQ_ROYALSOLDIER";
        pGather.ItemNeed = 1;
        pGather.ItemCodeName = "ITEM_QNO_TQ_STONEBOARD_2_02";
        Missions.Add(pGather);
        pGather = new() { Server = game.Quests.Server };
        pGather.DropRatios[0] = 1.0f;
        pGather.QuestID = ID;
        pGather.Index = 2;
        pGather.NpcCodeName = "NPC_CH_GENARAL_SW";
        pGather.Contents = "SN_CON_QNO_TQ_STONEBOARD_2_03";
        pGather.MonsterCount = 1;
        pGather.Monsters[0] = "MOB_TQ_ROYALSOLDIER";
        pGather.ItemNeed = 1;
        pGather.ItemCodeName = "ITEM_QNO_TQ_STONEBOARD_2_03";
        Missions.Add(pGather);
        pGather = new() { Server = game.Quests.Server };
        pGather.DropRatios[0] = 1.0f;
        pGather.QuestID = ID;
        pGather.Index = 3;
        pGather.NpcCodeName = "NPC_CH_GENARAL_SW";
        pGather.Contents = "SN_CON_QNO_TQ_STONEBOARD_2_04";
        pGather.MonsterCount = 1;
        pGather.Monsters[0] = "MOB_TQ_ROYALSOLDIER";
        pGather.ItemNeed = 1;
        pGather.ItemCodeName = "ITEM_QNO_TQ_STONEBOARD_2_04";
        Missions.Add(pGather);
        TalkMenuTitle = "SN_NPC_CH_SMITH_QS";
        TalkProgress = "SN_TALK_QNO_TQ_STONEBOARD_2_01";
        TalkAccept = "SN_TALK_QNO_TQ_STONEBOARD_2_02";
        TalkNoReward = "SN_TALK_QNO_TQ_STONEBOARD_2_03";
        TalkCannot = "SN_TALK_QNO_TQ_STONEBOARD_2_04";
        TalkReward = "SN_TALK_QNO_TQ_STONEBOARD_2_05";
        ChatComplete = "SN_TALK_QNO_TQ_STONEBOARD_2_06";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }
}
