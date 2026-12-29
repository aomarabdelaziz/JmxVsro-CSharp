using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Items.Enchant;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Engine;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Europe;

/// <summary>
/// CQNO_EU_WITCH_1 (QNO_EU_WITCH_1.cpp, C138; object g_QNO_EU_WITCH_1 0xD45A50, dynamic
/// initializer sub_8BFA20, template Q001): after QNO_EU_GENERAL_5 (level 14, party level 25) at
/// NPC_EU_WITCH: using ITEM_QNO_EU_WITCH_1_02 (dropped by MOB_AM_WOLF, kind 1) turns, one time in
/// two, one ITEM_QNO_EU_GENERAL_5_01 into one ITEM_QNO_EU_WITCH_1_01 (60 needed, kind 10); the NPC
/// takes 60 _GENERAL_5_01 (kind 4).
/// </summary>
public sealed class QNO_EU_WITCH_1() : BasicQuest("QNO_EU_WITCH_1")
{
    private const string WitchItem = "ITEM_QNO_EU_WITCH_1_01";
    private const string WitchUseItem = "ITEM_QNO_EU_WITCH_1_02";
    private const string General5Item = "ITEM_QNO_EU_GENERAL_5_01";

    /// <summary>
    /// vf55 (0x8BFA90): the stores in the binary's order: the change mission (kind 10: 60 _WITCH_1_01
    /// from _GENERAL_5_01), the NPC mission (kind 4, bit 1: 60 _GENERAL_5_01 at NPC_EU_WITCH), the
    /// gather mission (kind 1, bit 2: MOB_AM_WOLF drops _WITCH_1_02 at 50, item need 5000, not all
    /// taken), the texts and the reward (slot 95 with 1): 1 when it loaded.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("QNO_EU_WITCH_1::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_EU_GENERAL_5");
        cond.Flags |= 1;
        cond.PartyLevel = 25;
        cond.MinLevel = 14;
        npcList.Flags |= 1;
        npcList.Count = 1;
        npcList.Npcs[0] = "NPC_EU_WITCH";
        Npcs2.Add("NPC_EU_WITCH");
        RewardChoices = 3;
        QuestMission10 change = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            Contents = "SN_CON_QNO_EU_WITCH_1",
            Item2CodeName = General5Item,
            Item2Count = 60,
            ItemCodeName = WitchItem,
        };
        Missions.Add(change);
        QuestMission4 bring = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 1,
            Contents = "SN_CON_QNO_EU_WITCH_1",
            NpcCodeName = "NPC_EU_WITCH",
            Dw6D = 0,
        };
        bring.Dw19[0] = 1;
        bring.Items[0] = General5Item;
        bring.Dw19[1] = 60;
        Missions.Add(bring);
        QuestMission1 gather = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 2,
            NpcCodeName = "NPC_EU_WITCH",
            Contents = "SN_CON_QNO_EU_WITCH_1",
            MonsterCount = 1,
            ItemNeed = 5000,
            ItemCodeName = WitchUseItem,
            TakeAll = 0,
        };
        gather.DropRatios[0] = 50.0f;
        gather.Monsters[0] = "MOB_AM_WOLF";
        Missions.Add(gather);
        TalkMenuTitle = "SN_NPC_EU_WITCH_QS";
        TalkProgress = "SN_TALK_QNO_EU_WITCH_1_01";
        TalkAccept = "SN_TALK_QNO_EU_WITCH_1_02";
        TalkNoReward = "SN_TALK_QNO_EU_WITCH_1_03";
        TalkCannot = "SN_TALK_QNO_EU_WITCH_1_04";
        TalkFail = "SN_TALK_QNO_EU_WITCH_1_05";
        TalkReward = "SN_TALK_QNO_EU_WITCH_1_07";
        ChatComplete = "SN_TALK_QNO_EU_WITCH_1_08";
        return LoadReward(game, ID, 1) != 0 ? 1 : 0;
    }

    /// <summary>
    /// sub_8BFE40 (CQNO_EU_WITCH_1::ExchangeItem): with quest data (no status test): no free slot
    /// "_10" and 0; 60 _WITCH_1_01 or more: 0. Else one _GENERAL_5_01 of its first stack deleted as
    /// a test (DelItem_EXT with 1), one _WITCH_1_01 given, then the _GENERAL_5_01 deleted (the same
    /// slot); slot 69 (0, 0) and 1. A failed test or deletion asserts (0); a failed give returns 0.
    /// </summary>
    public int ExchangeItem(Game game, PlayerCharacter pc)
    {
        if (pc.GetQuestData(ID) == null)
            return 0;
        if (!HelpersEUR.HasEmptySlot(pc))
        {
            pc.SendQuestEventMessage("SN_TALK_QNO_EU_WITCH_1_10");
            return 0;
        }
        if (unchecked((uint)QuestScriptUtil.InquireItem(game, pc, WitchItem, 2, -1)) >= 60)
            return 0;
        int nSlot = QuestScriptUtil.InquireItem(game, pc, General5Item, 0, -1);
        if (QuestScriptUtil.DeleteItem(game, pc, nSlot, 1, 1) != 1)
        {
            Diagnostics.AssertFail("CQNO_EU_WITCH_1::ExchangeItem: the test deletion failed");
            return 0;
        }
        if (HelpersEUR.AddQuestItem(game, pc, WitchItem, 1) != 1)
            return 0;
        if (QuestScriptUtil.DeleteItem(game, pc, nSlot, 1, 0) != 1)
        {
            Diagnostics.AssertFail("CQNO_EU_WITCH_1::ExchangeItem: the deletion failed");
            return 0;
        }
        CheckComplete(game, pc, 0, 0, null, 0);
        return 1;
    }

    /// <summary>
    /// vf01 (0x8BFF70; the player, the item). Another item than _WITCH_1_02, no quest data or a status
    /// other than 7 / 1: false. No free slot: "_10" and false. Else an even rand() exchanges
    /// (<see cref="ExchangeItem"/>, its result not used), an odd one says "_09"; true.
    /// </summary>
    public override bool CheckRaise(Game game, PlayerCharacter pc, InventoryItem item)
    {
        if (QuestServer.CompareText(WitchUseItem, CodeNameOf(item) ?? string.Empty) != 0 || pc.GetQuestData(ID) == null ||
            (pc.GetQuestStatus(ID) != 7 && pc.GetQuestStatus(ID) != 1))
            return false;
        if (!HelpersEUR.HasEmptySlot(pc))
        {
            pc.SendQuestEventMessage("SN_TALK_QNO_EU_WITCH_1_10");
            return false;
        }
        if (game.Quests.Server.Rand() % 2 == 0)
            ExchangeItem(game, pc);
        else
            pc.SendQuestEventMessage("SN_TALK_QNO_EU_WITCH_1_09");
        return true;
    }
}
