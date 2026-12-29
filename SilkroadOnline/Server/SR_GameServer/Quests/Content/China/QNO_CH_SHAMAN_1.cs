using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.China;

/// <summary>
/// CQNO_CH_SHAMAN_1 (QNO_CH_SHAMAN_1.h/.cpp; the global g_QNO_CH_SHAMAN_1, dynamic initializer
/// sub_894930): level 1 (party level 8) at NPC_CH_SHAMAN: 30 ITEM_QNO_CH_SHAMAN_1 from MOB_CH_YEOHA
/// / _CLON (drop ratio 70 each; kind 1). The talk is CBasicQuest's.
/// </summary>
public sealed class QNO_CH_SHAMAN_1() : BasicQuest("QNO_CH_SHAMAN_1")
{
    /// <summary>
    /// vf55 (0x8949A0; C141): the stores in the binary's order (the fail text is
    /// SN_TALK_QNO_CH_POTION_3_05, as in the original), then the reward (slot 95 with 0): 1 when it
    /// loaded.
    /// </summary>
    /// <remarks>Without the set-up blocks (made by slot 17) the set-up asserts and fails (0).</remarks>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("CQNO_CH_SHAMAN_1::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        cond.Flags |= 1;
        cond.PartyLevel = 8;
        cond.MinLevel = 1;
        npcList.Flags |= 1;
        npcList.Count = 1;
        npcList.Npcs[0] = "NPC_CH_SHAMAN";
        Npcs2.Add("NPC_CH_SHAMAN");
        RewardChoices = 1;
        QuestMission1 gather = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            NpcCodeName = "NPC_CH_SHAMAN",
            Contents = "SN_CON_QNO_CH_SHAMAN_1",
            MonsterCount = 2,
            ItemNeed = 30,
            ItemCodeName = "ITEM_QNO_CH_SHAMAN_1",
        };
        gather.DropRatios[0] = 70.0f;
        gather.DropRatios[1] = 70.0f;
        gather.Monsters[0] = "MOB_CH_YEOHA";
        gather.Monsters[1] = "MOB_CH_YEOHA_CLON";
        Missions.Add(gather);
        TalkMenuTitle = "SN_NPC_CH_SHAMAN_QS";
        TalkProgress = "SN_TALK_QNO_CH_SHAMAN_1_01";
        TalkAccept = "SN_TALK_QNO_CH_SHAMAN_1_02";
        TalkNoReward = "SN_TALK_QNO_CH_SHAMAN_1_03";
        TalkCannot = "SN_TALK_QNO_CH_SHAMAN_1_04";
        TalkReward = "SN_TALK_QNO_CH_SHAMAN_1_05";
        ChatComplete = "SN_TALK_QNO_CH_SHAMAN_1_06";
        TalkFail = "SN_TALK_QNO_CH_POTION_3_05";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }
}
