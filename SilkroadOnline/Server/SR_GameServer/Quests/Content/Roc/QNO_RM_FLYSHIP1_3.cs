using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Engine;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;

namespace JmxVsro.GameServer.Quests.Content.Roc;

/// <summary>
/// CQNO_RM_FLYSHIP1_3 (QNO_RM_FLYSHIP1_3.cpp; vftable 0xB2FD14, object g_QNO_RM_FLYSHIP1_3 0xD36438,
/// dynamic initializer sub_89C4A0, template Q001; C125): the catch quest after QNO_RM_FLYSHIP1_2
/// (level 72, party level 82) at NPC_RM_FLYSHIP1: using ITEM_QNO_RM_FLYSHIP1_3_01 on a
/// MOB_QT_01_ANTELOPE_CLON (slot 1; a level-dependent chance) catches it as the COS
/// MOB_QT_01_ANTELOPE_CLON_COS (the catch monster of slot 91), which must be brought to the NPC
/// within 50 seconds (the timer, slot 32). The quest data: RemainTime the seconds left, W0A 10
/// while the COS is caught, 5 after a loss.
/// </summary>
public sealed class QNO_RM_FLYSHIP1_3() : BasicQuest("QNO_RM_FLYSHIP1_3")
{
    private const string FlyshipItem = "ITEM_QNO_RM_FLYSHIP1_3_01";
    private const string FlyshipMob = "MOB_QT_01_ANTELOPE_CLON";
    private const string FlyshipCos = "MOB_QT_01_ANTELOPE_CLON_COS";

    /// <summary>FLYSHIP_CATCH_SECONDS: the seconds of the catch (RemainTime).</summary>
    private const byte FlyshipCatchSeconds = 50;

    private uint CatchRefObjID => CatchMonster?.RefObjID ?? 0;

    private string LogTail(PlayerCharacter pc) => $"{CodeName}[{ID}] - >{pc.Name}";

    /// <summary>
    /// vf55 (0x89C510): the stores in the binary's order (one catch mission, kind 8), the reward,
    /// then the catch monster (slot 91 with 30): 1 when both succeed.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("CQNO_RM_FLYSHIP1_3::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_RM_FLYSHIP1_2");
        cond.Flags |= 1;
        cond.PartyLevel = 82;
        cond.MinLevel = 72;
        npcList.Flags |= 1;
        npcList.Count = 1;
        cond.TimerKind = 1;
        npcList.Npcs[0] = "NPC_RM_FLYSHIP1";
        Npcs2.Add("NPC_RM_FLYSHIP1");
        RewardChoices = 1;
        QuestMission8 mission = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            NpcCodeName = "NPC_RM_FLYSHIP1",
            Contents = "SN_CON_QNO_RM_FLYSHIP1_3",
            Dw6D = 50,
        };
        mission.Dw19[0] = 1;
        mission.Dw19[1] = 5;
        mission.Items[0] = FlyshipItem;
        Missions.Add(mission);
        TalkMenuTitle = "SN_NPC_RM_FLYSHIP1_QS";
        TalkProgress = "SN_TALK_QNO_RM_FLYSHIP1_3_01";
        TalkAccept = "SN_TALK_QNO_RM_FLYSHIP1_3_02";
        TalkNoReward = "SN_TALK_QNO_RM_FLYSHIP1_3_03";
        TalkFail = "SN_TALK_QNO_RM_FLYSHIP1_3_06";
        TalkCannot = "SN_TALK_QNO_RM_FLYSHIP1_3_04";
        TalkReward = "SN_TALK_QNO_RM_FLYSHIP1_3_08";
        ChatComplete = "SN_TALK_QNO_RM_FLYSHIP1_3_19";
        if (LoadReward(game, ID, 0) == 0)
            return 0;
        return SetCatchMonster(game, FlyshipCos, 30) != 0 ? 1 : 0;
    }

    /// <summary>
    /// Slot 3 (vf03 0x89C7B0): in progress (1 / 7 / 8): the time left resent (minutes, seconds),
    /// then slot 58 (ResumeQuest). The status when not in progress; 0 without quest data.
    /// </summary>
    public override int OnAccepted(Game game, PlayerCharacter pc)
    {
        if (pc.GetQuestStatus(ID) != 1 && pc.GetQuestStatus(ID) != 7)
        {
            byte byStatus = pc.GetQuestStatus(ID);
            if (byStatus != 8)
                return byStatus;
        }
        if (pc.GetQuestData(ID) is not { } entry)
            return 0;
        BasicQuestData data = new(entry.Data);
        if (data.RemainTime != 0)
            pc.UpdateQuestTimeLimit(game, ID, (uint)(data.RemainTime / 60), (uint)(data.RemainTime % 60), 0);
        return ResumeQuest(game, pc);
    }

    /// <summary>
    /// Slot 32 (vf32 0x89C850; event 14, the second timer): the time counts down; at 0 "_10", the
    /// COS deleted (a missing one logged), W0A 5, the reward key 0, status 1 (1, 1), the time limit
    /// cleared (-1) and slot 69; at 10 the time limit (0, 10) and "_14"; at 5 "_15". The low byte
    /// of SaveQuestNow's result; 0 without quest data or time left.
    /// </summary>
    public override int OnEvent14(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (obj is not PlayerCharacter pc || pc.GetQuestData(ID) is not { } entry)
            return 0;
        BasicQuestData data = new(entry.Data);
        if (data.RemainTime == 0)
            return 0;
        byte byLeft = --data.RemainTime;
        if (byLeft == 0)
        {
            pc.SendQuestEventMessage("SN_TALK_QNO_RM_FLYSHIP1_3_10");
            if (!pc.SearchHaveCatchMob(CatchRefObjID))
                game.Quests.Server.Log(0x2000000, "fail pay quest. because don`t have Catch Mob : " + LogTail(pc));
            pc.DeleteCatchCos(game, CatchRefObjID);
            data.W0A = 5;
            data.RewardKey = 0;
            pc.UpdateQuestStatus(game, ID, 1, true, true);
            pc.UpdateQuestTimeLimit(game, ID, uint.MaxValue, 0, 0);
            CheckComplete(game, pc, 0, 0, null, 0);
        }
        else if (byLeft == 10)
        {
            pc.UpdateQuestTimeLimit(game, ID, 0, 10, 0);
            pc.SendQuestEventMessage("SN_TALK_QNO_RM_FLYSHIP1_3_14");
        }
        else if (byLeft == 5)
        {
            pc.SendQuestEventMessage("SN_TALK_QNO_RM_FLYSHIP1_3_15");
        }
        return pc.SaveQuestNow(game, ID) ? 1 : 0;
    }

    /// <summary>
    /// Slot 39 (vf39 0x89C9C0; event 25: the player, the other object): killed by a player while
    /// holding the COS ("_17"), or the COS itself killed ("_12"): the COS deleted, W0A 5, the reward
    /// key and the time 0, status 1 (1, 1), the time limit cleared, saved, slot 69 and the text.
    /// The checks' results otherwise (0 without quest data).
    /// </summary>
    public override int OnEvent25(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (obj is not PlayerCharacter pc || pc.GetQuestData(ID) is not { } entry)
            return 0;
        if (other is not GameObject otherObj)
            return 0;
        string text;
        if (otherObj.IsPlayer)
        {
            if (!pc.SearchHaveCatchMob(CatchRefObjID))
                return 0;
            text = "SN_TALK_QNO_RM_FLYSHIP1_3_17";
        }
        else
        {
            if (!otherObj.IsCos)
                return 0;
            int nResult = QuestServer.CompareText(BasicQuest.CodeNameOf(otherObj) ?? string.Empty, FlyshipCos);
            if (nResult != 0)
                return nResult;
            text = "SN_TALK_QNO_RM_FLYSHIP1_3_12";
        }
        pc.DeleteCatchCos(game, CatchRefObjID);
        BasicQuestData data = new(entry.Data);
        data.W0A = 5;
        data.RewardKey = 0;
        data.RemainTime = 0;
        pc.UpdateQuestStatus(game, ID, 1, true, true);
        pc.UpdateQuestTimeLimit(game, ID, uint.MaxValue, 0, 0);
        pc.SaveQuestNow(game, ID);
        CheckComplete(game, pc, 0, 0, null, 0);
        return pc.SendQuestEventMessage(text) ? 1 : 0;
    }

    /// <summary>
    /// Slot 22 (vf22 0x89CB80): the talk of NPC_RM_FLYSHIP1 (handler 0): CBasicQuest::OnEvent01's
    /// pages without the script function; the reward page needs the caught COS, which the pay
    /// takes. Kind 0: status 4 the progress page 1; running without a reward: holding the item the
    /// cannot text (page 0), else "_05" (page 10, the item given again by kind 2); with a reward the
    /// pay step 1 saved, then "_07" (page 0) when it cannot be paid, else the reward window (page
    /// 3); status 2 the reward window. Kind 2, status 4: the accept (the mission items first);
    /// else page 0 / 2 close, page 3 pays (the COS needed; then deleted), page 10 gives the item
    /// again; the menu closed, COMMON_END after a pay, the spots.
    /// </summary>
    /// <remarks>
    /// Not ready or another kind: 0 (the leftover eax). Running without quest data: 0 (the original
    /// writes through NULL). Without a player: 0.
    /// </remarks>
    public override int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (Ready == 0 || other is not PlayerCharacter pc)
            return 0;
        QuestMenuContext menu = pc.Menu;
        QuestEventRegistration? handler = NpcHandlers01[0];
        if (nKind == 1)
            return UpdateSpots(game, pc, obj);
        if (nKind == 0)
        {
            if (pc.GetQuestStatus(ID) == 4)
            {
                menu.Page = 1;
                return QuestScriptUtil.ShowMenu(pc, this, TalkProgress, 1, 2, handler);
            }
            if (QuestScriptUtil.IsInProgress(pc, ID))
            {
                if (HasReward(game, pc) == 0)
                {
                    if (QuestScriptUtil.InquireItem(game, pc, FlyshipItem, 2, -1) != 0)
                    {
                        menu.Page = 0;
                        return QuestScriptUtil.ShowMenu(pc, this, TalkCannot, 0, 1, handler);
                    }
                    menu.Page = 10;
                    return QuestScriptUtil.ShowMenu(pc, this, "SN_TALK_QNO_RM_FLYSHIP1_3_05", 0, 1, handler);
                }
                if (pc.GetQuestData(ID) is not { } entry)
                    return 0;
                new BasicQuestData(entry.Data).PayStep = 1;
                pc.SaveQuestNow(game, ID);
                if (CanPayQuest(game, pc) == 0)
                {
                    menu.Page = 0;
                    return QuestScriptUtil.ShowMenu(pc, this, "SN_TALK_QNO_RM_FLYSHIP1_3_07", 0, 1, handler);
                }
                int nResult = pc.ShowRewardWindow(ID, 4, TalkReward ?? string.Empty, handler);
                menu.Page = 3;
                return nResult;
            }
            if (pc.GetQuestStatus(ID) != 2)
                return 0;
            menu.Page = 3;
            return pc.ShowRewardWindow(ID, 4, TalkReward ?? string.Empty, handler);
        }
        if (nKind != 2)
            return 0;
        if (pc.GetQuestStatus(ID) == 4)
        {
            if (menu.Page != 1)
            {
                if (menu.Page != 2)
                    return 0;
                pc.TerminateMenu(game);
                return UpdateSpots(game, pc, obj);
            }
            uint dwResponse = menu.Response;
            menu.Page = 2;
            if (dwResponse != 5)
                return QuestScriptUtil.ShowMenu(pc, this, TalkNoReward, 0, 1, handler);
            byte byKinds = GetMissionKinds(pc);
            if ((byKinds & 8) != 0 && GiveMissionItems(game, pc, handler, byKinds) == 2)
                return 0;
            if (pc.PrepareQuestData(game, ID) != 1)
                return 0;
            StartQuest(game, pc);
            return QuestScriptUtil.ShowMenu(pc, this, TalkAccept, 0, 1, handler);
        }
        bool bPaid = false;
        switch (menu.Page)
        {
            case 0:
                pc.TerminateMenu(game);
                UpdateSpots(game, pc, obj);
                break;
            case 2:
                pc.TerminateMenu(game);
                UpdateSpots(game, pc, obj);
                break;
            case 3:
            {
                if (pc.GetQuestData(ID) is not { } payEntry)
                {
                    game.Quests.Server.Log(0x2000000, "fail pay quest. because don`t have QuestData : " + LogTail(pc));
                    break;
                }
                if (!pc.SearchHaveCatchMob(CatchRefObjID))
                {
                    // the menu stays
                    game.Quests.Server.Log(0x2000000, "fail pay quest. because don`t have Catch Mob : " + LogTail(pc));
                    return 0;
                }
                new BasicQuestData(payEntry.Data).PayStep = 1;
                pc.SaveQuestNow(game, ID);
                if (PayQuest(game, pc, obj, 1) != 0)
                {
                    pc.DeleteCatchCos(game, CatchRefObjID);
                    bPaid = true;
                }
                else
                {
                    game.Quests.Server.Log(0x2000000, $"fail pay quest : {CodeName}[{ID}] -> {pc.Name}");
                }
                break;
            }
            case 10:
                if (GiveMissionItems(game, pc, handler, 8) == 2)
                {
                    menu.Page = 0;
                }
                else
                {
                    pc.TerminateMenu(game);
                    UpdateSpots(game, pc, obj);
                }
                break;
        }
        pc.TerminateMenu(game);
        if (bPaid && Dw48C != 0)
            pc.SendQuestEventMessage("SN_TALK_COMMON_END");
        return UpdateSpots(game, pc, obj);
    }

    /// <summary>
    /// Slot 1 (vf01 0x89D0E0; the player, the item used): the catch item used with quest data: a
    /// held COS or a running time "_13"; status 7 / 1 only; a missing monster row asserts; a target
    /// that is no MOB_QT_01_ANTELOPE_CLON "_18". The chance is 50 % less 3 % per level the monster
    /// is above the player; a hit traps the selected target, spawns the COS at the trapped place,
    /// starts the 50 seconds (W0A 10, saved, the time limit (0, 50), slot 69) and sends "_09", a miss
    /// "_16"; then the catch result (1 / 2). True after a try.
    /// </summary>
    /// <remarks>
    /// The catch monster's m_byArg is not passed to SpawnCatchCosForCatchQuest (the C# slot takes
    /// the COS only). A target that is not a monster cannot be trapped (CGObjChar's slot 184
    /// answers 0): false.
    /// </remarks>
    public override bool CheckRaise(Game game, PlayerCharacter pc, InventoryItem item)
    {
        if (QuestServer.CompareText(FlyshipItem, BasicQuest.CodeNameOf(item) ?? string.Empty) != 0)
            return false;
        if (pc.GetQuestData(ID) is not { } entry)
            return false;
        if (pc.SearchHaveCatchMob(CatchRefObjID) || new BasicQuestData(entry.Data).RemainTime != 0)
        {
            pc.SendQuestEventMessage("SN_TALK_QNO_RM_FLYSHIP1_3_13");
            return false;
        }
        if (pc.GetQuestStatus(ID) != 7 && pc.GetQuestStatus(ID) != 1)
            return false;
        if (game.RefData.FindRefObjByCodeName(FlyshipMob) == null)
        {
            Diagnostics.AssertFail("CQNO_RM_FLYSHIP1_3::CheckRaise: no " + FlyshipMob);
            return false;
        }
        if (!pc.IsCatchMob(FlyshipMob))
        {
            pc.SendQuestEventMessage("SN_TALK_QNO_RM_FLYSHIP1_3_18");
            return false;
        }
        int nRoll = game.Quests.Server.Rand() % 101;
        int nLevelDiff = (CatchMonster?.Level ?? 0) - pc.Level;
        bool bHit = nLevelDiff > 0 ? nRoll < 50 - 3 * nLevelDiff : nRoll < 50;
        byte byResult;
        if (bHit)
        {
            byResult = 1;
            if (pc.Relations.FirstTarget is not { } target)
                return false;
            if (target is not MonsterObject mob || mob.REH_OnTrapped(0, out NavPlace place, out _) != 1)
                return false;
            QuestCatchMonster? pCatch = CatchMonster;
            NpcObject? cos = game.Quests.Server.SpawnMonster(HelpersRM.WorldInstanceOf(pc), 2, unchecked((int)(pCatch?.RefObjID ?? 0)),
                                                              pCatch?.AI ?? 0, place, 0, 0.0f, pc, 0);
            if (cos == null)
                return false;
            if (!pc.SpawnCatchCosForCatchQuest(cos))
                return false;
            BasicQuestData data = new(entry.Data);
            data.RemainTime = FlyshipCatchSeconds;
            data.W0A = 10;
            pc.SaveQuestNow(game, ID);
            pc.UpdateQuestTimeLimit(game, ID, 0, FlyshipCatchSeconds, 0);
            CheckComplete(game, pc, 0, 0, null, 0);
            pc.SendQuestEventMessage("SN_TALK_QNO_RM_FLYSHIP1_3_09");
        }
        else
        {
            pc.SendQuestEventMessage("SN_TALK_QNO_RM_FLYSHIP1_3_16");
            byResult = 2;
        }
        pc.SendQuestCatchMobResult(ID, byResult);
        return true;
    }

    /// <summary>
    /// Slot 42 (vf42 0x89D410; event 30): while caught (W0A 10) without the COS (still there: an
    /// assert), it is spawned again at the player (radius 5) and handed to the player. The status
    /// when not in progress; the spawn results.
    /// </summary>
    /// <remarks>The original returns the quest data's address when W0A is not 10 (1 here) and the assert's eax (0 here).</remarks>
    public override int OnEvent30(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (obj is not PlayerCharacter pc)
            return 0;
        if (pc.GetQuestStatus(ID) != 1 && pc.GetQuestStatus(ID) != 7)
        {
            byte byStatus = pc.GetQuestStatus(ID);
            if (byStatus != 8)
                return byStatus;
        }
        if (pc.GetQuestData(ID) is not { } entry)
            return 0;
        if (new BasicQuestData(entry.Data).W0A != 10)
            return 1;
        if (pc.SearchHaveCatchMob(CatchRefObjID))
        {
            Diagnostics.AssertFail("CQNO_RM_FLYSHIP1_3::OnEvent30: the COS is there");
            return 0;
        }
        NavPlace place = QuestScriptUtil.ClearPlace();
        GetObjPlace(game, pc, ref place);
        NpcObject? cos = game.Quests.Server.SpawnMonster(HelpersRM.WorldInstanceOf(pc), 2, unchecked((int)CatchRefObjID),
                                                          CatchMonster?.AI ?? 0, place, 0, 5.0f, pc, 0);
        if (cos == null)
            return 0;
        return pc.SpawnCatchCosForCatchQuest(cos) ? 1 : 0;
    }
}
