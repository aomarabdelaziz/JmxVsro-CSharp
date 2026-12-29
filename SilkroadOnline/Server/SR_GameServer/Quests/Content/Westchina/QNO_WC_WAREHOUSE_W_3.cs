using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Westchina;

/// <summary>
/// CQNO_WC_WAREHOUSE_W_3 (QNO_WC_WAREHOUSE_W_3.h/.cpp; the global g_QNO_WC_WAREHOUSE_W_3 0xD34620,
/// dynamic initializer sub_896D60, template Q001; C137): QNO_WC_WAREHOUSE_W_2 once more after two
/// runs of it (level 18, party level 29): 130 ITEM_QNO_WC_WAREHOUSE_W_2_02 from the item use of
/// _01 (kind 10), _01 dropped by MOB_WC_EARTHKING / _CLON (50 %, kind 1). The talk is
/// CBasicQuest's.
/// </summary>
public sealed class QNO_WC_WAREHOUSE_W_3() : BasicQuest("QNO_WC_WAREHOUSE_W_3")
{
    private const string Item01 = "ITEM_QNO_WC_WAREHOUSE_W_2_01";
    private const string Item02 = "ITEM_QNO_WC_WAREHOUSE_W_2_02";

    /// <summary>
    /// vf55 (0x896DD0; diffed with CQNO_WC_WAREHOUSE_W_2's 0x895420): the quest lists flag, the
    /// achievement limit 1, the pre-quest QNO_WC_WAREHOUSE_W_2 twice (count 2), level 18 (party
    /// level 29), the NPC NPC_WC_WAREHOUSE_W (list, m_vecNPC2), two reward choices, the change
    /// mission (130 x _02 from _01, index 0) and the gather mission (_01 from MOB_WC_EARTHKING /
    /// _CLON at 50 %, 10000 needed, TakeAll 0, index 1), the talk menu title and texts, then the
    /// reward (slot 95 with 1): 1 when it loaded.
    /// </summary>
    /// <remarks>Without the set-up blocks (made by slot 17) the set-up asserts and fails (0).</remarks>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("CQNO_WC_WAREHOUSE_W_3::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_WC_WAREHOUSE_W_2");
        PreQuestCounts[0] = 2;
        cond.Flags |= 1;
        cond.PartyLevel = 29;
        cond.MinLevel = 18;
        npcList.Flags |= 1;
        npcList.Count = 1;
        npcList.Npcs[0] = "NPC_WC_WAREHOUSE_W";
        Npcs2.Add("NPC_WC_WAREHOUSE_W");
        RewardChoices = 2;
        QuestMission10 change = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            Contents = "SN_CON_QNO_WC_WAREHOUSE_W_2_02",
            Item2CodeName = Item01,
            Item2Count = 130,
            ItemCodeName = Item02,
        };
        Missions.Add(change);
        QuestMission1 gather = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 1,
            NpcCodeName = "NPC_WC_WAREHOUSE_W",
            Contents = "SN_CON_QNO_WC_WAREHOUSE_W_2_02",
            MonsterCount = 2,
            ItemNeed = 10000,
            ItemCodeName = Item01,
            TakeAll = 0,
        };
        gather.DropRatios[0] = 50.0f;
        gather.DropRatios[1] = 50.0f;
        gather.Monsters[0] = "MOB_WC_EARTHKING";
        gather.Monsters[1] = "MOB_WC_EARTHKING_CLON";
        Missions.Add(gather);
        TalkMenuTitle = "SN_NPC_WC_WAREHOUSE_W_QS";
        TalkProgress = "SN_TALK_QNO_WC_WAREHOUSE_W_3_01";
        TalkAccept = "SN_TALK_QNO_WC_WAREHOUSE_W_3_02";
        TalkNoReward = "SN_TALK_QNO_WC_WAREHOUSE_W_3_03";
        TalkCannot = "SN_TALK_QNO_WC_WAREHOUSE_W_3_04";
        TalkFail = "SN_TALK_QNO_WC_WAREHOUSE_W_3_05";
        TalkReward = "SN_TALK_QNO_WC_WAREHOUSE_W_3_06";
        ChatComplete = "SN_TALK_QNO_WC_WAREHOUSE_W_3_07";
        return LoadReward(game, ID, 1) != 0 ? 1 : 0;
    }

    /// <summary>
    /// vf01 (0x8970F0; diffed with CQNO_WC_WAREHOUSE_W_2's 0x895BC0: the limit 130): only the use of
    /// ITEM_QNO_WC_WAREHOUSE_W_2_01 (CompareText), with quest data and status 7 / 8. Below 130 x _02:
    /// by rand() % 2 one _02 (given with status 7: slot 69, true) or one _03 (given with status 7:
    /// true); else false.
    /// </summary>
    public override bool CheckRaise(Game game, PlayerCharacter pc, InventoryItem item) =>
        QNO_WC_WAREHOUSE_W_2.CheckRaiseChange(game, this, pc, item, 130);
}
