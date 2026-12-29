using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Alexandria;

/// <summary>
/// CQNO_CA_WAREHOUSE_4 (QNO_CA_WAREHOUSE_4.cpp; object g_QNO_CA_WAREHOUSE_4 0xD4A6E0, dynamic
/// initializer sub_8CAB00, template Q001): after QNO_CA_WAREHOUSE_3 at NPC_CA_WAREHOUSE, 14
/// ITEM_QNO_CA_WAREHOUSE_4_01 from MOB_CA_HUNLANCER_CLON. Only SetupConfig is its own.
/// </summary>
public sealed class QNO_CA_WAREHOUSE_4() : BasicQuest("QNO_CA_WAREHOUSE_4")
{
    /// <summary>
    /// vf55 (0x8CAB70; C141): the stores in the binary's order (the pre-quest count 1, party level
    /// 36, minimum level 25, the counted accept text, one gather mission), then the reward: 1 when
    /// it loaded.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("QNO_CA_WAREHOUSE_4::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 3;
        PreQuests.Add("QNO_CA_WAREHOUSE_3");
        PreQuestCounts[0] = 1;
        cond.Flags |= 1;
        cond.PartyLevel = 36;
        cond.MinLevel = 25;
        npcList.Flags |= 1;
        npcList.Count = 1;
        cond.AcceptTextCounted = 1;
        npcList.Npcs[0] = "NPC_CA_WAREHOUSE";
        Npcs2.Add("NPC_CA_WAREHOUSE");
        RewardChoices = 1;
        QuestMission1 gather = new()
        {
            Server = game.Quests.Server,
            MonsterCount = 1,
            QuestID = ID,
            Index = 0,
            NpcCodeName = "NPC_CA_WAREHOUSE",
            Contents = "SN_CON_QNO_CA_WAREHOUSE_4",
            ItemNeed = 14,
            ItemCodeName = "ITEM_QNO_CA_WAREHOUSE_4_01",
        };
        gather.DropRatios[0] = 10.0f;
        gather.Monsters[0] = "MOB_CA_HUNLANCER_CLON";
        Missions.Add(gather);
        TalkMenuTitle = "SN_NPC_CA_WAREHOUSE_QS";
        TalkProgress = "SN_TALK_QNO_CA_WAREHOUSE_4_01";
        TalkStarted = "SN_TALK_QNO_CA_WAREHOUSE_4_02";
        TalkAccept = "SN_TALK_QNO_CA_WAREHOUSE_4_03";
        TalkNoReward = "SN_TALK_QNO_CA_WAREHOUSE_4_04";
        TalkCannot = "SN_TALK_QNO_CA_WAREHOUSE_4_05";
        TalkReward = "SN_TALK_QNO_CA_WAREHOUSE_4_06";
        ChatComplete = "SN_TALK_QNO_CA_WAREHOUSE_4_07";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }
}
