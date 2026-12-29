using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Europe;

/// <summary>
/// CQNO_EU_CONS_6 (QNO_EU_CONS_6.cpp; object g_QNO_EU_CONS_6 0xD3C6A8, dynamic initializer
/// sub_8A9220): a dialog quest (from NPC_EU_SPECIAL to NPC_EU_UNION1). Only SetupConfig is its own.
/// </summary>
public sealed class QNO_EU_CONS_6() : BasicQuest("QNO_EU_CONS_6")
{
    /// <summary>
    /// vf55 (0x8A9290; C141): the stores in the binary's order (party level 7, minimum level 1, the
    /// two NPCs, one dialog mission at NPC_EU_UNION1 with the pay flag), then the reward: 1 when it
    /// loaded.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("QNO_EU_CONS_6::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        cond.Flags |= 1;
        cond.PartyLevel = 7;
        cond.MinLevel = 1;
        npcList.Flags |= 1;
        npcList.Count = 2;
        npcList.Npcs[0] = "NPC_EU_SPECIAL";
        npcList.Npcs[1] = "NPC_EU_UNION1";
        MissionNpcs.Add("NPC_EU_UNION1");
        Npcs2.Add("NPC_EU_SPECIAL");
        RewardChoices = 1;
        QuestMission6 dialog = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            NpcCodeName = "NPC_EU_UNION1",
            Contents = "SN_CON_QNO_EU_CONS_6",
            PayFlag = 1,
        };
        dialog.Talks[0] = "SN_TALK_QNO_EU_CONS_6_05";
        Missions.Add(dialog);
        TalkMenuTitles[0] = "SN_NPC_EU_SPECIAL_QS";
        TalkMenuTitles[1] = "SN_NPC_EU_UNION1_QS";
        TalkProgress = "SN_TALK_QNO_EU_CONS_6_01";
        TalkAccept = "SN_TALK_QNO_EU_CONS_6_02";
        TalkNoReward = "SN_TALK_QNO_EU_CONS_6_03";
        TalkCannot = "SN_TALK_QNO_EU_CONS_6_04";
        ChatDeliver = "SN_TALK_QNO_EU_CONS_6_06";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }
}
