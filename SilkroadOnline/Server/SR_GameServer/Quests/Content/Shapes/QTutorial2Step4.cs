using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Shapes;

/// <summary>sQTutorial2Step4Text (QTutorial2Step4.h): the texts of a step 4 quest (the CH_4 values in the docs).</summary>
/// <param name="PreQuest">"QTUTORIAL2_CH_3".</param>
/// <param name="NextQuest">"QTUTORIAL2_CH_5".</param>
/// <param name="Npc">"NPC_CH_SOLDIER_SO1" (EU: "NPC_EU_ADVICE3").</param>
/// <param name="Npc2">"NPC_CH_ACCESSORY" (EU: "NPC_EU_ADVICE3").</param>
/// <param name="Contents">"SN_CON_QTUTORIAL2_CH_4_1".</param>
/// <param name="Monster">"MOB_CH_MANGNYANG" (EU: "MOB_EU_MOVOI_CLON").</param>
/// <param name="Title">"SN_NPC_CH_SOLDIER_SO1_QS".</param>
/// <param name="Talks">[n]: "SN_TALK_QTUTORIAL2_CH_4_&lt;n&gt;" (11 entries, 01 .. 10).</param>
/// <param name="NextTalks">[n]: "SN_TALK_QTUTORIAL2_CH_5_0&lt;n&gt;" (3 entries, 01, 02).</param>
/// <param name="Country">The start condition's country (CH 0, EU 1).</param>
public sealed record QTutorial2Step4Text(
    string PreQuest, string NextQuest, string Npc, string Npc2, string Contents, string Monster, string Title,
    string?[] Talks, string?[] NextTalks, byte Country);

/// <summary>
/// CQTutorial2Step4&lt;TQuest&gt; (QTutorial2Step4.h / .inl, C134): the tutorial step 4 quests
/// CQTUTORIAL2_CH_4 and CQTUTORIAL2_EU_4: 20 monsters for the soldier NPC (kill mission); the
/// accept gives 20 HP / MP potions; the reward is 800 exp, 20 HP / MP potions 02 and the shoulder
/// piece of the quest (<see cref="GiveShoulder"/>); the paid talk leads to the step 5. Overrides
/// 22, 55, 66 and 67.
/// </summary>
/// <remarks>
/// The addresses (CH_4 / EU_4): 22 0x880EC0 / 0x8871D0, 55 0x880900 / 0x886C10, 66 sub_87F2C0
/// (folded), 67 0x880BF0 / 0x886F00 (QTutorial2::GiveReward).
/// </remarks>
public abstract class QTutorial2Step4 : TutorialQuest
{
    /// <summary>The quest of the code name with its texts.</summary>
    protected QTutorial2Step4(string codeName, QTutorial2Step4Text text) : base(codeName)
    {
        Text = text;
    }

    /// <summary>The texts of the quest (TQuest::s_Text).</summary>
    public QTutorial2Step4Text Text { get; }

    /// <summary>
    /// TQuest::GiveShoulder (CH_4 sub_880E00, EU_4 sub_887110; template Q035): the shoulder piece of
    /// the player's gender and armour type given; true when the WORD result is 1.
    /// </summary>
    protected abstract bool GiveShoulder(Game game, ref ushort wResult, PlayerCharacter pc);

    /// <summary>
    /// Slot 55 (vf55; CH_4 0x880900, EU_4 0x886C10): the previous step, country, level 1, the
    /// soldier NPC, the kill mission (20 monsters), the talk texts and the reward (800 exp, slot 0:
    /// 20 ITEM_ETC_HP_POTION_02, slot 1: 20 ITEM_ETC_MP_POTION_02). 1; 0 (asserted) without the
    /// set-up blocks.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("CQTutorial2Step4::SetupConfig: no set-up blocks " + CodeName);
            return 0;
        }
        QTutorial2Step4Text t = Text;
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
        Npcs2.Add(t.Npc2);
        RewardChoices = 1;
        QuestMission2 kill = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            Contents = t.Contents,
            MonsterCount = 1,
        };
        kill.Monsters[0] = t.Monster;
        kill.Dw149 = 20;
        Missions.Add(kill);
        TalkMenuTitle = t.Title;
        TalkProgress = t.Talks[1];
        TalkAccept = t.Talks[2];
        TalkNoReward = t.Talks[3];
        TalkCannot = t.Talks[7];
        TalkFail = t.Talks[9];
        TalkReward = t.Talks[4];
        ChatComplete = t.Talks[6];
        ChatDeliver = t.Talks[5];
        RewardIndexCount = 0;
        QuestReward reward = new() { Exp = 800 };
        reward.SlotKinds[0] = 1;
        reward.SlotItemCodeNames[0, 0] = "ITEM_ETC_HP_POTION_02";
        reward.SlotCounts[0] = 20;
        reward.SlotKinds[1] = 1;
        reward.SlotItemCodeNames[1, 0] = "ITEM_ETC_MP_POTION_02";
        reward.SlotCounts[1] = 20;
        AddReward(reward);
        return 1;
    }

    /// <summary>
    /// Slot 22 (vf22; the NPC, the event, the answer kind, the player): CBasicQuest::OnEvent01
    /// without the script function. The accept needs two free slots (else talk [8]) and gives 20
    /// ITEM_ETC_HP_POTION_01 / MP_POTION_01; the accepted page (status 4, page 3) prepares the next
    /// step and raises its event 5 (its talk [2], page 4); a paid quest shows the next step's talk
    /// [1] (page 3); the reward page needs an equipped armour (else talk [10]). 0 when the missions
    /// keep the talk; else the last call's result (0 where the original ends on a test).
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
                        if (pc.FindEmptySlotNum(0, out _) < 2)
                            return ShowQuestMenu(pc, Text.Talks[8], 0, 1, handler);
                        pc.AddItemExt(game, 0, "ITEM_ETC_HP_POTION_01", 20, out _, 0, 0, 0, 0, true);
                        pc.AddItemExt(game, 0, "ITEM_ETC_MP_POTION_01", 20, out _, 0, 0, 0, 0, true);
                        int nPrepared = pc.Quests.PrepareQuestData(game, ID);
                        if (nPrepared != 1)
                            return nPrepared;
                        StartQuest(game, pc);
                        return ShowQuestMenu(pc, TalkAccept, 0, 1, handler);
                    }
                    case 3:
                        GiveNextQuest(game, pc, Text.NextQuest);
                        menu.Page = 4;
                        return ShowQuestMenu(pc, Text.NextTalks[2], 0, 1, handler);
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
            return ShowRewardPage(game, pc, handler, Text.Talks[10]);
        if (byStatus != 2)
            return 0;
        menu.Page = 3;
        return ShowQuestMenu(pc, TalkReward, 5, 1, handler);
    }

    /// <summary>Slot 66 (sub_87F2C0): QTutorial2::CanPayReward.</summary>
    public override int CanPayQuest(Game game, PlayerCharacter pc) => QTutorial2.CanPayReward(game, this, pc);

    /// <summary>Slot 67: QTutorial2::GiveReward with the shoulder piece.</summary>
    public override int GiveReward(Game game, PlayerCharacter pc, GameObject? npc) =>
        QTutorial2.GiveReward(game, this, pc, npc, GiveShoulder);
}
