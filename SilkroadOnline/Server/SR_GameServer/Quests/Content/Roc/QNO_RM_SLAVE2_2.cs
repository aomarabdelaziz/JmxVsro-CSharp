using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Player;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;

namespace JmxVsro.GameServer.Quests.Content.Roc;

/// <summary>
/// CQNO_RM_SLAVE2_2 (QNO_RM_SLAVE2_2.cpp; object g_QNO_RM_SLAVE2_2 0xD39570, dynamic initializer
/// sub_8A4D20, template Q001; C134): after QNO_RM_SLAVE1_4 (level 75, party level 85; event 5
/// resets the quest block) at NPC_RM_SLAVE2; ten MOB_QT_01_WINGTRIBE killed (kind 2), paid at
/// NPC_RM_SLAVE1. The event 24 timer (TimerKind 2) spawns the monster near the player in a
/// battle-field region every 60 ticks (slot 38). Own slots 103 / 104.
/// </summary>
public sealed class QNO_RM_SLAVE2_2() : BasicQuest("QNO_RM_SLAVE2_2"), IQuestTwoNpcTalk
{
    private const string Slave22Mob = "MOB_QT_01_WINGTRIBE";

    /// <summary>vf55 (0x8A4D90): the stores in the binary's order; 1 when the reward loaded.</summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("CQNO_RM_SLAVE2_2::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_RM_SLAVE1_4");
        cond.ResetBlock = 1;
        cond.Flags |= 1;
        cond.PartyLevel = 85;
        cond.MinLevel = 75;
        cond.TimerKind = 2;
        npcList.Flags |= 1;
        npcList.Count = 2;
        npcList.Npcs[0] = "NPC_RM_SLAVE2";
        npcList.Npcs[1] = "NPC_RM_SLAVE1";
        Npcs2.Add("NPC_RM_SLAVE1");
        RewardChoices = 1;
        QuestMission2 kill = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            Contents = "SN_CON_QNO_RM_SLAVE2_2",
            MonsterCount = 1,
            Dw149 = 10,
        };
        kill.Monsters[0] = Slave22Mob;
        Missions.Add(kill);
        TalkMenuTitles[0] = "SN_NPC_RM_SLAVE2_QS";
        TalkMenuTitles[1] = "SN_NPC_RM_SLAVE1_QS";
        TalkProgress = "SN_TALK_QNO_RM_SLAVE2_2_01";
        TalkAccept = "SN_TALK_QNO_RM_SLAVE2_2_02";
        TalkNoReward = "SN_TALK_QNO_RM_SLAVE2_2_03";
        TalkCannot = "SN_TALK_QNO_RM_SLAVE2_2_04";
        ChatDeliver = "SN_TALK_QNO_RM_SLAVE2_2_08";
        ChatComplete = "SN_TALK_QNO_RM_SLAVE2_2_09";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }

    /// <summary>Slot 22 (sub_8E6440, folded; the body in QNO_TQ_BAEKRYOUNG_16.cpp's .obj): QuestScript::TwoNPCTalk (slots 103 / 104).</summary>
    public override int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        other is PlayerCharacter pc ? QuestScriptUtil.TwoNPCTalk(game, this, obj, nEvent, nKind, pc) : 0;

    /// <summary>
    /// Slot 38 (vf38 0x8A5000, event 24; the player first). Status 1: the tick counter
    /// (RemainTime) 60, status 7 (1, 1), saved. Status 7 / 8: in a battle-field region (no region:
    /// the end) with the counter at 0 and the player not dead (life state 2) a MOB_QT_01_WINGTRIBE
    /// is spawned (kind 1) at the player's place in the player's world with a random angle (0 .. 2
    /// pi, truncated to a WORD) and radius (0 .. 20), and the counter set to 60 (a missing monster
    /// row: the end). Then the counter counted down (not below 0) and saved.
    /// </summary>
    /// <remarks>
    /// The binary returns void: the last call's result here (0 on the early ends). The region is the
    /// player's current region (the original looks up the region of GetPosInfo's position in the
    /// reference regions: the same row). The original does not test the quest data (a NULL write);
    /// 0 here without it, or without a player.
    /// </remarks>
    public override int OnEvent24(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (obj is not PlayerCharacter pc || pc.GetQuestData(ID) is not { } entry)
            return 0;
        BasicQuestData data = new(entry.Data);
        if (pc.GetQuestStatus(ID) == 1)
        {
            data.RemainTime = 60;
            pc.UpdateQuestStatus(game, ID, 7, true, true);
            pc.SaveQuestNow(game, ID);
        }
        if (pc.GetQuestStatus(ID) != 7 && pc.GetQuestStatus(ID) != 8)
            return 0;
        if (pc.Region?.Ref is not { } region)
            return 0;
        if (region.IsBattleField != 0 && data.RemainTime == 0 && pc.LifeState != 2)
        {
            NavPlace place = QuestScriptUtil.ClearPlace();
            GetObjPlace(game, pc, ref place);
            float fUnit = HelpersRM.RandUnit(game);
            float fAngle = (float)(fUnit * (Math.PI * 2) + 0.0);
            fUnit = HelpersRM.RandUnit(game);
            float fRadius = (float)(fUnit * 20.0 + 0.0);
            if (game.RefData.FindRefObjByCodeName(Slave22Mob) is not { } refMob)
                return 0;
            uint dwAI = game.Quests.Server.GetAIOfCodeName(Slave22Mob, 0);
            uint dwAngle = unchecked((ushort)(int)fAngle);
            game.Quests.Server.SpawnMonster(HelpersRM.WorldInstanceOf(pc), 1, refMob.ID, dwAI, place, dwAngle, fRadius, null, 0);
            data.RemainTime = 60;
        }
        if (data.RemainTime != 0)
            --data.RemainTime;
        return pc.SaveQuestNow(game, ID) ? 1 : 0;
    }

    /// <summary>
    /// Slot 103 (vf103 0x8A5340): the talk of NPC_RM_SLAVE2 (handler 0; the achievement count is
    /// asked and not read). Kind 0: status 4 the progress page 1 (ACCEPT / DENY); running: the first
    /// talk only marks the data started (menu closed, spots), later "_04" (page 0); status 2 the
    /// text "_05" with REWARD (page 3). Kind 1: the spots. Kind 2 (status 4 only; else page 0
    /// closes): page 1 with the answer 5 (page 0) starts the quest and shows "_02", then the deliver
    /// chat (also when the start failed); another answer "_03" (page 2); page 2 closes.
    /// </summary>
    /// <remarks>The binary returns void: the last call's result (0 on the tests). Without quest data the running branch answers 0 (the original reads NULL).</remarks>
    public int OnFirstNPCTalk(Game game, GameObject? npc, int nEvent, int nKind, PlayerCharacter pc)
    {
        if (Ready == 0)
            return 0;
        QuestMenuContext menu = pc.Menu;
        QuestEntry? entry = pc.GetQuestData(ID);
        pc.GetQuestAchievementCount(ID);
        QuestEventRegistration? handler = NpcHandlers01[0];
        if (nKind == 0)
        {
            if (pc.GetQuestStatus(ID) == 4)
            {
                menu.Page = 1;
                return QuestScriptUtil.ShowMenu(pc, this, "SN_TALK_QNO_RM_SLAVE2_2_01", 1, 2, handler);
            }
            if (QuestScriptUtil.IsInProgress(pc, ID))
            {
                if (entry == null)
                    return 0;
                BasicQuestData data = new(entry.Data);
                if (data.Started == 1)
                {
                    menu.Page = 0;
                    return QuestScriptUtil.ShowMenu(pc, this, "SN_TALK_QNO_RM_SLAVE2_2_04", 0, 1, handler);
                }
                data.Started = 1;
                pc.TerminateMenu(game);
                return UpdateSpots(game, pc, npc);
            }
            if (pc.GetQuestStatus(ID) != 2)
                return 0;
            menu.Page = 3;
            return QuestScriptUtil.ShowMenu(pc, this, "SN_TALK_QNO_RM_SLAVE2_2_05", 5, 1, handler);
        }
        if (nKind == 1)
            return UpdateSpots(game, pc, npc);
        if (nKind != 2)
            return 0;
        if (pc.GetQuestStatus(ID) != 4)
        {
            if (menu.Page != 0)
                return 0;
            pc.TerminateMenu(game);
            return UpdateSpots(game, pc, npc);
        }
        if (menu.Page != 1)
        {
            if (menu.Page != 2)
                return 0;
            pc.TerminateMenu(game);
            return UpdateSpots(game, pc, npc);
        }
        if (menu.Response != 5)
        {
            menu.Page = 2;
            return QuestScriptUtil.ShowMenu(pc, this, "SN_TALK_QNO_RM_SLAVE2_2_03", 0, 1, handler);
        }
        menu.Page = 0;
        if (pc.PrepareQuestData(game, ID) == 1)
        {
            StartQuest(game, pc);
            QuestScriptUtil.ShowMenu(pc, this, "SN_TALK_QNO_RM_SLAVE2_2_02", 0, 1, handler);
        }
        return pc.SendQuestEventMessage(ChatDeliver) ? 1 : 0;
    }

    /// <summary>
    /// Slot 104 (vf104 0x8A55A0): the talk of NPC_RM_SLAVE1 (handler 1; the achievement count is
    /// asked and not read). Kind 0: status 8 with the data started and a reward: the reward window
    /// "_06" (page 3) when CanPayQuest passes, else "_05" (page 0); status 2 the reward window; any
    /// other status the text "_07" with REWARD (page 0). Kind 2, status 8: page 0 closes (the
    /// spots), page 3 pays (pay step 1, saved, slot 65 with 1); then the menu closed, COMMON_END
    /// after a pay (Dw48C). Kind 1 / 2: the spots last.
    /// </summary>
    /// <remarks>The binary returns void: the last call's result (0 on the tests). Status 8 without quest data answers 0 (the original reads NULL).</remarks>
    public int OnSecondNPCTalk(Game game, GameObject? npc, int nEvent, int nKind, PlayerCharacter pc)
    {
        if (Ready == 0)
            return 0;
        QuestMenuContext menu = pc.Menu;
        QuestEntry? entry = pc.GetQuestData(ID);
        pc.GetQuestAchievementCount(ID);
        QuestEventRegistration? handler = NpcHandlers01[1];
        if (nKind == 0)
        {
            if (pc.GetQuestStatus(ID) == 8)
            {
                if (entry == null || new BasicQuestData(entry.Data).Started != 1 || HasReward(game, pc) == 0)
                    return 0;
                if (CanPayQuest(game, pc) == 0)
                {
                    menu.Page = 0;
                    return QuestScriptUtil.ShowMenu(pc, this, "SN_TALK_QNO_RM_SLAVE2_2_05", 0, 1, handler);
                }
            }
            else if (pc.GetQuestStatus(ID) != 2)
            {
                menu.Page = 0;
                return QuestScriptUtil.ShowMenu(pc, this, "SN_TALK_QNO_RM_SLAVE2_2_07", 5, 1, handler);
            }
            menu.Page = 3;
            return pc.ShowRewardWindow(ID, 4, "SN_TALK_QNO_RM_SLAVE2_2_06", handler);
        }
        if (nKind == 2)
        {
            if (pc.GetQuestStatus(ID) == 8)
            {
                bool bPaid = false;
                if (menu.Page == 0)
                {
                    pc.TerminateMenu(game);
                    UpdateSpots(game, pc, npc);
                }
                else if (menu.Page == 3)
                {
                    if (pc.GetQuestData(ID) is { } payEntry)
                    {
                        new BasicQuestData(payEntry.Data).PayStep = 1;
                        pc.SaveQuestNow(game, ID);
                        if (PayQuest(game, pc, npc, 1) != 0)
                            bPaid = true;
                        else
                            game.Quests.Server.Log(0x2000000, $"fail pay quest : {CodeName}[{ID}] -> {pc.Name}");
                    }
                    else
                    {
                        game.Quests.Server.Log(0x2000000, $"fail pay quest. because don`t have QuestData : {CodeName}[{ID}] - >{pc.Name}");
                    }
                }
                pc.TerminateMenu(game);
                if (bPaid && Dw48C != 0)
                    pc.SendQuestEventMessage("SN_TALK_COMMON_END");
            }
            else
            {
                pc.TerminateMenu(game);
            }
        }
        else if (nKind != 1)
        {
            return 0;
        }
        return UpdateSpots(game, pc, npc);
    }
}
