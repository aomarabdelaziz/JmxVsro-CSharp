using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Europe;

/// <summary>
/// CQNO_EU_EASTEU_15 (QNO_EU_EASTEU_15.cpp; object g_QNO_EU_EASTEU_15 0xD41338, dynamic initializer sub_8B0880, template
/// Q001): a dialog quest (from NPC_EU_WITCH to NPC_EU_GENERAL). Only SetupConfig is its own.
/// </summary>
public sealed class QNO_EU_EASTEU_15() : BasicQuest("QNO_EU_EASTEU_15")
{
    /// <summary>
    /// vf55 (0x8B08F0; C141): the stores in the binary's order, then the reward (slot 95 with 0): 1 when
    /// it loaded.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("QNO_EU_EASTEU_15::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        cond.Flags |= 1;
        cond.PartyLevel = 17;
        cond.MinLevel = 7;
        npcList.Flags |= 1;
        npcList.Count = 2;
        npcList.Npcs[0] = "NPC_EU_WITCH";
        npcList.Npcs[1] = "NPC_EU_GENERAL";
        MissionNpcs.Add("NPC_EU_GENERAL");
        Npcs2.Add("NPC_EU_WITCH");
        RewardChoices = 1;
        QuestMission6 dialog = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            NpcCodeName = "NPC_EU_GENERAL",
            Contents = "SN_CON_QNO_EU_EASTEU_15",
            PayFlag = 1,
        };
        dialog.Talks[0] = "SN_TALK_QNO_EU_EASTEU_15_05";
        Missions.Add(dialog);
        TalkMenuTitles[0] = "SN_NPC_EU_WITCH_QS";
        TalkMenuTitles[1] = "SN_NPC_EU_GENERAL_QS";
        TalkProgress = "SN_TALK_QNO_EU_EASTEU_15_01";
        TalkAccept = "SN_TALK_QNO_EU_EASTEU_15_02";
        TalkNoReward = "SN_TALK_QNO_EU_EASTEU_15_03";
        TalkCannot = "SN_TALK_QNO_EU_EASTEU_15_04";
        TalkReward = "SN_TALK_QNO_EU_EASTEU_15_05";
        ChatDeliver = "SN_TALK_QNO_EU_EASTEU_15_06";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }
}
