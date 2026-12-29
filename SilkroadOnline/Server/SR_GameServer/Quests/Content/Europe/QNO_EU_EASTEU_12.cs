using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Europe;

/// <summary>
/// CQNO_EU_EASTEU_12 (QNO_EU_EASTEU_12.cpp; object g_QNO_EU_EASTEU_12 0xD402D0, dynamic initializer sub_8AED10, template
/// Q001): a dialog quest (from NPC_EU_WITCH to NPC_EU_ADVENTURER). Only SetupConfig is its own.
/// </summary>
public sealed class QNO_EU_EASTEU_12() : BasicQuest("QNO_EU_EASTEU_12")
{
    /// <summary>
    /// vf55 (0x8AED80; C141): the stores in the binary's order, then the reward (slot 95 with 0): 1 when
    /// it loaded.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("QNO_EU_EASTEU_12::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        cond.Flags |= 1;
        cond.PartyLevel = 16;
        cond.MinLevel = 6;
        npcList.Flags |= 1;
        npcList.Count = 2;
        npcList.Npcs[0] = "NPC_EU_WITCH";
        npcList.Npcs[1] = "NPC_EU_ADVENTURER";
        MissionNpcs.Add("NPC_EU_ADVENTURER");
        Npcs2.Add("NPC_EU_WITCH");
        RewardChoices = 1;
        QuestMission6 dialog = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            NpcCodeName = "NPC_EU_ADVENTURER",
            Contents = "SN_CON_QNO_EU_EASTEU_12",
            PayFlag = 1,
        };
        dialog.Talks[0] = "SN_TALK_QNO_EU_EASTEU_12_05";
        Missions.Add(dialog);
        TalkMenuTitles[0] = "SN_NPC_EU_WITCH_QS";
        TalkMenuTitles[1] = "SN_NPC_EU_ADVENTURER_QS";
        TalkProgress = "SN_TALK_QNO_EU_EASTEU_12_01";
        TalkAccept = "SN_TALK_QNO_EU_EASTEU_12_02";
        TalkNoReward = "SN_TALK_QNO_EU_EASTEU_12_03";
        TalkCannot = "SN_TALK_QNO_EU_EASTEU_12_04";
        ChatDeliver = "SN_TALK_QNO_EU_EASTEU_12_06";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }
}
