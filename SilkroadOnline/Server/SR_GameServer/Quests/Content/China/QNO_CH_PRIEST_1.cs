using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.China;

/// <summary>
/// CQNO_CH_PRIEST_1 (QNO_CH_PRIEST_1.h/.cpp; the global g_QNO_CH_PRIEST_1, dynamic initializer
/// sub_894520): level 1 (party level 7) at NPC_CH_PRIEST: eight gather missions (one item each,
/// ITEM_QNO_CH_PRIEST_1_01 .. _08 from MOB_CH_TOMBSTONE / _CLON, drop ratio 3 each; 125 gold and
/// 100 experience per item). The talk is CBasicQuest's.
/// </summary>
public sealed class QNO_CH_PRIEST_1() : BasicQuest("QNO_CH_PRIEST_1")
{
    private static readonly string[] s_contents =
    [
        "SN_CON_QNO_CH_PRIEST_1_01", "SN_CON_QNO_CH_PRIEST_1_02", "SN_CON_QNO_CH_PRIEST_1_03",
        "SN_CON_QNO_CH_PRIEST_1_04", "SN_CON_QNO_CH_PRIEST_1_05", "SN_CON_QNO_CH_PRIEST_1_06",
        "SN_CON_QNO_CH_PRIEST_1_07", "SN_CON_QNO_CH_PRIEST_1_08",
    ];

    private static readonly string[] s_items =
    [
        "ITEM_QNO_CH_PRIEST_1_01", "ITEM_QNO_CH_PRIEST_1_02", "ITEM_QNO_CH_PRIEST_1_03",
        "ITEM_QNO_CH_PRIEST_1_04", "ITEM_QNO_CH_PRIEST_1_05", "ITEM_QNO_CH_PRIEST_1_06",
        "ITEM_QNO_CH_PRIEST_1_07", "ITEM_QNO_CH_PRIEST_1_08",
    ];

    /// <summary>
    /// vf55 (0x894590; C141): the stores in the binary's order; the eight gather missions are built in
    /// a loop over m_dw484 (a switch of eight cases sets the contents, the item and the NPC); one kill
    /// per event (m_bOneKillPerEvent 2). Then the reward (slot 95 with 0): 1 when it loaded.
    /// </summary>
    /// <remarks>Without the set-up blocks (made by slot 17) the set-up asserts and fails (0).</remarks>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("CQNO_CH_PRIEST_1::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        cond.Flags |= 1;
        cond.PartyLevel = 7;
        cond.MinLevel = 1;
        npcList.Flags |= 1;
        npcList.Count = 1;
        npcList.Npcs[0] = "NPC_CH_PRIEST";
        Npcs2.Add("NPC_CH_PRIEST");
        OneKillPerEvent = 2;
        RewardChoices = 8;
        int i = 0;
        do
        {
            QuestMission1 gather = new()
            {
                Server = game.Quests.Server,
                QuestID = ID,
                Index = (byte)i,
            };
            if ((uint)i <= 7)
            {
                gather.Contents = s_contents[i];
                gather.ItemCodeName = s_items[i];
                gather.NpcCodeName = "NPC_CH_PRIEST";
            }
            gather.MonsterCount = 2;
            gather.DropRatios[0] = 3.0f;
            gather.Monsters[0] = "MOB_CH_TOMBSTONE";
            gather.DropRatios[1] = 3.0f;
            gather.Monsters[1] = "MOB_CH_TOMBSTONE_CLON";
            gather.PayKind = 1;
            gather.ItemNeed = 1;
            gather.GoldPerItem = 125;
            gather.ExpPerItem = 100;
            Missions.Add(gather);
            ++i;
        }
        while (i < (int)RewardChoices);
        TalkMenuTitle = "SN_NPC_CH_PRIEST_QS";
        TalkProgress = "SN_TALK_QNO_CH_PRIEST_1_01";
        TalkAccept = "SN_TALK_QNO_CH_PRIEST_1_02";
        TalkNoReward = "SN_TALK_QNO_CH_PRIEST_1_03";
        TalkCannot = "SN_TALK_QNO_CH_PRIEST_1_04";
        TalkReward = "SN_TALK_QNO_CH_PRIEST_1_07";
        TalkFail = "SN_TALK_QNO_CH_PRIEST_1_05";
        TalkGiveAgain = "SN_TALK_QNO_CH_PRIEST_1_06";
        ChatComplete = "SN_TALK_QNO_CH_PRIEST_1_08";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }
}
