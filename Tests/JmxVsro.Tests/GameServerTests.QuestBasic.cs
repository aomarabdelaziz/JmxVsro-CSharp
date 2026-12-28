using System.Reflection;
using JmxVsro.GameServer;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Player;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Content.Events;
using JmxVsro.GameServer.Quests.Content.Templates;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.Tests;

// CBasicQuest, the mission kinds (CMissionBase) and the content templates (Phase 8, wave 1 qbasic).
internal static partial class GameServerTests
{
    public static void QuestBasicMissions()
    {
        using DiagScope diag = new();
        (Game game, PlayerCharacter player, _, _, _) = QuestPlayer();
        QuestEntry entry = player.Quests.Find(1001)!;
        BasicQuestData data = new(entry.Data);
        data.RewardKey = 0;
        data.MissionMask = 0;

        // kind 11: done when the mask is 100; the bit of the mission once (2), then 0
        QuestMission11 time = new() { QuestID = 1001, Index = 2 };
        Check(MissionHandlers.TimeCheck.CheckMission(game, time, player, 0, false) == 1, "time check: not done before the mask is 100");
        data.MissionMask = 100;
        Check(MissionHandlers.TimeCheck.CheckMission(game, time, player, 0, false) == 2 && data.RewardKey == 4, "time check: done, the bit of index 2 set");
        Check(MissionHandlers.TimeCheck.CheckMission(game, time, player, 0, false) == 0, "time check: done before gives 0");
        time.ShowContents = 0;
        data.RewardKey = 0;
        Check(MissionHandlers.TimeCheck.CheckMission(game, time, player, 0, false) == 0 && data.RewardKey == 0, "time check: no flag, no bit");

        // kind 2: the kill counter By14D (W0A for 1) against Dw149
        data.RewardKey = 0;
        data.W0A = 2;
        QuestMission2 kill = new() { QuestID = 1001, Index = 0, By14D = 1, Dw149 = 3, Dw14E = 0, MonsterCount = 1 };
        kill.Monsters[0] = player.Ref!.CodeName128;
        Check(MissionHandlers.KillMonster.CheckMission(game, kill, player, 0, false) == 1, "kill: 2 of 3 is not done");
        Check(MissionHandlers.KillMonster.OnEvent(game, kill, player, 4, 0, player) == 1 && data.W0A == 3 && data.By08 == 1,
              "kill: event 4 counts the target (the count reached: By08 1)");
        Check(player.Quests.GetQuestStatus(1001) == 7, "kill: status 1 becomes 7");
        Check(MissionHandlers.KillMonster.OnEvent(game, kill, player, 4, 0, player) == 1 && data.W0A == 3, "kill: no count past the need");
        Check(MissionHandlers.KillMonster.CheckMission(game, kill, player, 0, false) == 2 && data.RewardKey == 1, "kill: 3 of 3 is done");
        kill.Monsters[0] = "MOB_NOPE";
        Check(MissionHandlers.KillMonster.OnEvent(game, kill, player, 4, 0, player) == 0, "kill: another monster is not counted");
        kill.By14D = 5;
        Check(MissionHandlers.KillMonster.CheckMission(game, kill, player, 0, false) == 0 && diag.Asserts.Any(a => a.Contains("MissionKillsMissing")),
              "kill: an unknown counter is asserted and counts as reached");
        Check(MissionHandlers.KillMonster.UpdateContents(game, kill, player, 0, false, 0) == 1, "kill: no contents without Dw14E (1, the data)");

        // kind 8: the catch steps in W0A
        QuestMission8 cat = new() { QuestID = 1001, Index = 1 };
        data.RewardKey = 2;
        data.W0A = 5;
        Check(MissionHandlers.CatchMonster.CheckMission(game, cat, player, 0, false) == 1 && data.RewardKey == 0, "catch: step 5 clears the bit");
        data.W0A = 10;
        Check(MissionHandlers.CatchMonster.CheckMission(game, cat, player, 0, false) == 2 && data.RewardKey == 2, "catch: step 10 sets the bit (2)");
        Check(MissionHandlers.CatchMonster.CheckMission(game, cat, player, 0, false) == 0, "catch: step 10 with the bit: 0");
        data.W0A = 7;
        Check(MissionHandlers.CatchMonster.CheckMission(game, cat, player, 0, false) == 1, "catch: other steps: 1");

        // kind 6: the talk not held while the bit of the mask is set, nArg 1 never done
        QuestMission6 dialog = new() { QuestID = 1001, Index = 3 };
        data.RewardKey = 0;
        data.MissionMask = 8;
        Check(MissionHandlers.Dialog.CheckMission(game, dialog, player, 0, false) == 1, "dialog: the bit of the mask set: not done");
        data.MissionMask = 0;
        Check(MissionHandlers.Dialog.CheckMission(game, dialog, player, 1, false) == 1, "dialog: nArg 1: not done");
        Check(MissionHandlers.Dialog.CheckMission(game, dialog, player, 0, false) == 2 && data.RewardKey == 8, "dialog: done");

        // kind 9: the achievement count of another quest
        string other = game.RefData.FindQuest(1001)!.CodeName;
        QuestMission9 clear = new() { QuestID = 1001, Index = 4, Count = 3, QuestCodeName = other };
        Check(MissionHandlers.DifferentQuestClear.CheckMission(game, clear, player, 0, false) == 1, "quest clear: 2 of 3 is not done");
        clear.Count = 2;
        Check(MissionHandlers.DifferentQuestClear.CheckMission(game, clear, player, 0, false) == 2 && (data.RewardKey & 0x10) != 0, "quest clear: 2 of 2 is done");

        // kind 12: the target checks
        QuestMission12 pk = new() { QuestID = 1001, MinLevel = 1, JobStateCount = 1 };
        pk.JobStates[0] = player.GetJobState();
        Check(!MissionKillPlayer.IsTarget(game, pk, player), "kill player: a region off the list is no target");
        pk.Regions.Add(player.Place.Region.Value);
        Check(MissionKillPlayer.IsTarget(game, pk, player), "kill player: the level, job and region fit");
        pk.MinLevel = 255;
        Check(!MissionKillPlayer.IsTarget(game, pk, player), "kill player: below the minimum level");
        pk.MinLevel = 1;
        pk.JobStateCount = 0;
        Check(!MissionKillPlayer.IsTarget(game, pk, player), "kill player: no job states: no target");

        // no quest data: asserted, 1
        QuestMission11 none = new() { QuestID = 4321 };
        Check(MissionHandlers.TimeCheck.CheckMission(game, none, player, 0, false) == 1 && MissionHandlers.TimeCheck.UpdateContents(game, none, player, 0, false, 0) == 0,
              "no quest data: not done, no contents");
    }

    public static void QuestBasicTemplates()
    {
        using DiagScope diag = new();
        (Game game, PlayerCharacter player, _, _, _) = QuestPlayer();
        const int nQuestID = 1100;
        game.RefData.AddQuest(new RefQuest { Service = 1, ID = nQuestID, CodeName = "QEV_ALL_BASIC_12" });
        FieldInfo rewards = typeof(ReferenceData).GetField("_questRewards", BindingFlags.NonPublic | BindingFlags.Instance)!;
        ((SortedDictionary<uint, RefQuestReward>)rewards.GetValue(game.RefData)!)[nQuestID] = new RefQuestReward { QuestID = nQuestID };
        game.Quests.IndexCodeNames();

        QEV_ALL_BASIC_12 quest = new();
        quest.Initialize(game);
        Check(quest.ID == nQuestID && quest.AchievementLimit == 1 && quest.Condition is { MinLevel: 60, PartyLevel: 60 }, "QEV_ALL_BASIC_SETUP: the level and the limit");
        Check(quest.NpcList is { Count: 6 } list && list.Npcs[0] == "NONE" && list.Npcs[5] == "NPC_KT_POTION"
              && quest.MissionNpcs.SequenceEqual(["NPC_EU_POTION", "NPC_CA_POTION", "NPC_CH_POTION", "NPC_WC_POTION", "NPC_KT_POTION"]),
              "QEV_ALL_BASIC_SETUP: the merchants");
        Check(quest.Missions.Single() is QuestMission6 { UsesNpcList: 1, PayFlag: 1, NpcCodeName: "NPC_EU_POTION", Contents: "SN_CON_QEV_ALL_BASIC_12" } m
              && m.NpcCodeNames[2] == "NPC_WC_POTION" && m.Talks[0] == "SN_TALK_QEV_ALL_BASIC_12_01",
              "QEV_ALL_BASIC_SETUP: the dialog mission");
        Check(quest.TalkMenuTitles[0] == "SN_NPC_KT_POTION_QS" && quest.TalkMenuTitles[3] == "SN_NPC_CH_POTION_QS" && quest.TalkFail == "SN_TALK_QEV_ALL_BASIC_12_02"
              && quest.ChatDeliver == "SN_TALK_QEV_ALL_BASIC_12_03" && quest.TalkProgress == "NONE" && quest.Rewards.Count == 1,
              "QEV_ALL_BASIC_SETUP: the texts and the reward");

        // QEV_AllBasicTalkMenu: not ready 0; the talk item of a running quest
        quest.Ready = 0;
        Check(QuestTemplates.AllBasicTalkMenu(game, quest, player) == 0, "talk menu: a quest that is not ready: 0");

        // QUEST_SETUP_GATHER_AT_NPC needs the set-up blocks of slot 17
        TemplateProbe probe = new();
        Check(QuestTemplates.SetupGatherAtNpc(game, probe, "QNO_PROBE", "ITEM_X", "NPC_X", "MOB_X", 10) == 0
              && diag.Asserts.Any(a => a.Contains("QUEST_SETUP_GATHER_AT_NPC")), "gather at NPC: no set-up blocks: asserted, 0");
    }

    private sealed class TemplateProbe() : BasicQuest("QNO_TEMPLATE_PROBE")
    {
        public override int SetupConfig(Game game) => 1;
    }
}
