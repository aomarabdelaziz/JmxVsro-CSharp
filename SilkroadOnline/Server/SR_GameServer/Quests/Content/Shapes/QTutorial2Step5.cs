using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Shapes;

/// <summary>sQTutorial2Step5Text (QTutorial2Step5.h): the texts of a step 5 quest (the CH_5 values in the docs).</summary>
/// <param name="PreQuest">"QTUTORIAL2_CH_4".</param>
/// <param name="NextQuest">"QTUTORIAL2_CH_6".</param>
/// <param name="Npc">"NPC_CH_SOLDIER_SO1" (also the NPC2 entry).</param>
/// <param name="Contents">"SN_CON_QTUTORIAL2_CH_5".</param>
/// <param name="Monster">"MOB_CH_GYO_CLON".</param>
/// <param name="Title">"SN_NPC_CH_SOLDIER_SO1_QS".</param>
/// <param name="Talks">[n]: "SN_TALK_QTUTORIAL2_CH_5_0&lt;n&gt;" (9 entries, 01 .. 08).</param>
/// <param name="NextTalks">[n]: "SN_TALK_QTUTORIAL2_CH_6_0&lt;n&gt;" (10 entries, 01, 02, 07, 09).</param>
/// <param name="Country">The start condition's country (CH 0, EU 1).</param>
public sealed record QTutorial2Step5Text(
    string PreQuest, string NextQuest, string Npc, string Contents, string Monster, string Title,
    string?[] Talks, string?[] NextTalks, byte Country);

/// <summary>
/// CQTutorial2Step5&lt;TQuest&gt; (QTutorial2Step5.h / .inl, C134 / C136): the tutorial step 5 quests
/// CQTUTORIAL2_CH_5 and CQTUTORIAL2_EU_5: one monster for the soldier NPC (kill mission, counted
/// in body mode 1); the accepted reward page gives the weapon of the equipped weapon type
/// (<see cref="GiveWeapon"/>) and starts the step 6. Overrides 22, 24 and 55.
/// </summary>
/// <remarks>
/// The addresses: CH_5 22 0x881B00, 55 0x881690; EU_5 22 0x887C00, 55 0x8879A0; 24 sub_8818F0
/// (folded).
/// </remarks>
public abstract class QTutorial2Step5 : TutorialQuest
{
    /// <summary>The quest of the code name with its texts.</summary>
    protected QTutorial2Step5(string codeName, QTutorial2Step5Text text) : base(codeName)
    {
        Text = text;
    }

    /// <summary>The texts of the quest (TQuest::s_Text).</summary>
    public QTutorial2Step5Text Text { get; }

    /// <summary>
    /// TQuest::GiveWeapon (CH_5 QTutorial2_GiveWeapon sub_8821A0, EU_5 QTutorial2_GiveEuWeapon
    /// sub_88A730): the weapon of the equipped weapon type given; AddItem_EXT's result.
    /// </summary>
    protected abstract int GiveWeapon(Game game, PlayerCharacter pc);

    /// <summary>
    /// Slot 55 (vf55; CH_5 0x881690, EU_5 0x8879A0): the previous step, country, level 1, the
    /// soldier NPC, the kill mission (1 monster), the talk texts, then the reward from the tables
    /// (slot 95 with 0): 1 when it loaded. 0 (asserted) without the set-up blocks.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("CQTutorial2Step5::SetupConfig: no set-up blocks " + CodeName);
            return 0;
        }
        QTutorial2Step5Text t = Text;
        cond.Flags |= QuestCondition.FlagQuestLists;
        AchievementLimit = 1;
        PreQuests.Add(t.PreQuest);
        cond.Flags |= QuestCondition.FlagCountry;
        cond.Country = t.Country;
        cond.Flags |= QuestCondition.FlagMinLevel;
        cond.PartyLevel = 1;
        cond.MinLevel = 1;
        RetryAfterDrop = 1;
        npcList.Flags |= 1;
        npcList.Count = 1;
        npcList.Npcs[0] = t.Npc;
        Npcs2.Add(t.Npc);
        RewardChoices = 1;
        QuestMission2 kill = new()
        {
            Server = game.Quests.Server,
            MonsterCount = 1,
            Dw149 = 1,
            QuestID = ID,
            Index = 0,
            Contents = t.Contents,
        };
        kill.Monsters[0] = t.Monster;
        Missions.Add(kill);
        TalkMenuTitle = t.Title;
        TalkProgress = t.Talks[1];
        TalkAccept = t.Talks[2];
        TalkNoReward = t.Talks[3];
        TalkCannot = t.Talks[7];
        TalkFail = t.Talks[8];
        TalkReward = t.Talks[4];
        ChatComplete = t.Talks[6];
        ChatDeliver = t.Talks[5];
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }

    /// <summary>
    /// Slot 24 (sub_8818F0; event 4, the player, the monster last): CBasicQuest::OnEvent04 with the
    /// body mode test after the party test: a mode other than 1 is returned (nothing counted).
    /// Else 1 (the original returns the handler vector).
    /// </summary>
    public override int OnEvent04(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (obj is not PlayerCharacter pc)
            return 0;
        pc.Quests.SetEventResultInfo(ID, 0, 0);
        if (CheckParty(game, pc) == 0)
            return 0;
        byte byMode = pc.BodyMode;
        if (byMode != 1)
            return byMode;
        bool bGathered = false;
        for (int i = 0; i < MissionHandlerList.Count && i < Missions.Count; ++i)
        {
            QuestMission mission = Missions[i];
            if (mission.Kind == QuestMissionKind.KillMonster &&
                MissionHandlerList[i].OnEvent(game, mission, pc, nEvent, nKind, other) != 0)
            {
                CheckComplete(game, pc, 0, 1, null, 0);
                UpdateMissionResult(game, pc, 4, mission.Index, 1);
            }
            if (mission.Kind == QuestMissionKind.GatherFromMonster && !bGathered &&
                MissionHandlerList[i].OnEvent(game, mission, pc, nEvent, nKind, other) != 0)
            {
                CheckComplete(game, pc, 0, 1, null, 0);
                bGathered = true;
            }
        }
        return 1;
    }

    /// <summary>
    /// Slot 22 (vf22; the NPC, the event, the answer kind, the player): as the step 4's talk without
    /// the potions on the accept and without the armour test. The accepted page (status 4, page 3):
    /// no free slot: the next step's talk [7]; no weapon (GetEquipedWeaponType's type 0): its talk
    /// [9]; else the weapon, the next step prepared (event 5) and its talk [2]; page 4 after each.
    /// 0 when the missions keep the talk; else the last call's result (0 where the original ends on
    /// a test).
    /// </summary>
    public override int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (Ready == 0 || other is not PlayerCharacter pc || Condition is not { } condition)
            return 0;
        QuestEventRegistration? handler = NpcHandlerAt(FindNPCIndex(obj));
        QuestMenuContext menu = pc.Menu;
        if (OnMissionTalk(game, obj, nEvent, nKind, pc) == 0)
            return 0;
        if (nKind == 1)
            return UpdateSpots(game, pc, obj);
        if (nKind == 2)
        {
            if (pc.Quests.GetQuestStatus(ID) == 4)
            {
                switch (menu.Page)
                {
                    case 1:
                    {
                        uint dwResponse = menu.Response;
                        menu.Page = 2;
                        if (dwResponse != 5)
                            return ShowQuestMenu(pc, TalkNoReward, 0, 1, handler);
                        int nPrepared = pc.Quests.PrepareQuestData(game, ID);
                        if (nPrepared != 1)
                            return nPrepared;
                        StartQuest(game, pc);
                        return ShowQuestMenu(pc, TalkAccept, 0, 1, handler);
                    }
                    case 3:
                    {
                        int nResult;
                        if (pc.FindEmptySlotNum(0, out _) < 1)
                        {
                            nResult = ShowQuestMenu(pc, Text.NextTalks[7], 0, 1, handler);
                        }
                        else
                        {
                            pc.GetEquipedWeaponType(out _, out uint dwType);
                            if (dwType == 0)
                            {
                                nResult = ShowQuestMenu(pc, Text.NextTalks[9], 0, 1, handler);
                                menu.Page = 4;
                                return nResult;
                            }
                            GiveWeapon(game, pc);
                            GiveNextQuest(game, pc, Text.NextQuest);
                            nResult = ShowQuestMenu(pc, Text.NextTalks[2], 0, 1, handler);
                        }
                        menu.Page = 4;
                        return nResult;
                    }
                    case 2:
                    case 4:
                        pc.TerminateMenu(game);
                        return UpdateSpots(game, pc, obj);
                    default:
                        return 0;
                }
            }
            return ShowPaidNextTalkPage(game, pc, obj, handler, Text.NextTalks[1]);
        }
        if (nKind != 0)
            return 0;
        byte byStatus = pc.Quests.GetQuestStatus(ID);
        if (byStatus == 4)
            return ShowOfferPage(game, pc, condition, handler);
        if (byStatus is 1 or 7 or 8)
            return ShowRewardPage(game, pc, handler, null);
        if (byStatus != 2)
            return 0;
        menu.Page = 3;
        return ShowQuestMenu(pc, TalkReward, 5, 1, handler);
    }
}
