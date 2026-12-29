using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Engine;
using JmxVsro.GameServer.Util;
using JmxVsro.GameServer.World;
using JmxVsro.NavMesh;

namespace JmxVsro.GameServer.Quests.Content.Taklamakan;

/// <summary>
/// CQNO_TQ_FINDTHIEF_2 (QNO_TQ_FINDTHIEF_2.cpp, C127; object g_QNO_TQ_FINDTHIEF_2 0xD4F370, dynamic
/// initializer sub_8D0C40): the catch quest after QNO_TQ_FINDTHIEF_1 (level 75, party level 85) at
/// NPC_CH_DOCTOR: the item ITEM_QNO_TQ_FINDTHIEF_2_01 used on a selected MOB_QT_TQ_THIEF_01 catches
/// it as the COS MOB_QT_TQ_THIEF_01_COS (20 seconds); the item can be fetched from the NPC once a
/// game day (m_w0C). Slots 23 and 42 are in QNO_TQ_BAEKRYOUNG_4.cpp by address.
/// </summary>
public sealed class QNO_TQ_FINDTHIEF_2() : BasicQuest("QNO_TQ_FINDTHIEF_2")
{
    /// <summary>s_pszThief2Item: the catch item.</summary>
    private const string Thief2Item = "ITEM_QNO_TQ_FINDTHIEF_2_01";

    /// <summary>s_pszThief2Mob: the monster caught.</summary>
    private const string Thief2Mob = "MOB_QT_TQ_THIEF_01";

    /// <summary>s_pszThief2COS: the caught COS.</summary>
    private const string Thief2Cos = "MOB_QT_TQ_THIEF_01_COS";

    /// <summary>THIEF2_CATCH_SECONDS: the seconds of the catch (m_byRemainTime).</summary>
    private const byte Thief2CatchSeconds = 20;

    /// <summary>The single answer of the fetch page 20.</summary>
    private static readonly string[] FetchAnswer = ["SN_TALK_QNO_TQ_FINDTHIEF_2_06"];

    /// <summary>
    /// vf55 (0x8D0CB0). The stores in the binary's order. The talk menu title is the witch's
    /// ("SN_NPC_EU_WITCH_QS", as the binary). The reward (slot 95 with 0; 0 stops), then the catch
    /// monster (the COS, 15): 1 when set.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
            return HelpersTQB.NoSetupBlocks(this);
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_TQ_FINDTHIEF_1");
        cond.Flags |= 1;
        cond.PartyLevel = 85;
        cond.MinLevel = 75;
        cond.ResetBlock = 0;
        BlockOperation = 0;
        npcList.Flags |= 1;
        npcList.Count = 1;
        cond.TimerKind = 1;
        npcList.Npcs[0] = "NPC_CH_DOCTOR";
        Npcs2.Add("NPC_CH_DOCTOR");
        RewardChoices = 1;
        QuestMission8 pMission = new() { Server = game.Quests.Server };
        pMission.Dw19[0] = 1;
        pMission.QuestID = ID;
        pMission.Index = 0;
        pMission.NpcCodeName = "NPC_CH_DOCTOR";
        pMission.Contents = "SN_CON_QNO_TQ_FINDTHIEF_2_01";
        pMission.Dw19[1] = 5;
        pMission.Items[0] = Thief2Item;
        pMission.Dw6D = 50;
        Missions.Add(pMission);
        TalkMenuTitle = "SN_NPC_EU_WITCH_QS";
        TalkProgress = "SN_TALK_QNO_TQ_FINDTHIEF_2_01";
        TalkAccept = "SN_TALK_QNO_TQ_FINDTHIEF_2_02";
        TalkNoReward = "SN_TALK_QNO_TQ_FINDTHIEF_2_03";
        TalkFail = "SN_TALK_QNO_TQ_FINDTHIEF_2_09";
        TalkCannot = "SN_TALK_QNO_TQ_FINDTHIEF_2_04";
        TalkReward = "SN_TALK_QNO_TQ_FINDTHIEF_2_10";
        ChatComplete = "SN_TALK_QNO_TQ_FINDTHIEF_2_11";
        int nResult = LoadReward(game, ID, 0);
        if (nResult == 0)
            return nResult;
        return SetCatchMonster(game, Thief2Cos, 15) != 0 ? 1 : 0;
    }

    /// <summary>vf32 (0x8D0F60, event 14; the CQNO_EU_EASTEU_5 shape): QuestScript::CatchTimerTick ("_12" / "_16" / "_17", the time limit cleared).</summary>
    public override int OnEvent14(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc
            ? QuestScriptUtil.CatchTimerTick(game, this, pc, "SN_TALK_QNO_TQ_FINDTHIEF_2_12", "SN_TALK_QNO_TQ_FINDTHIEF_2_16",
                                             "SN_TALK_QNO_TQ_FINDTHIEF_2_17", true)
            : 0;

    /// <summary>vf39 (0x8D1120, event 25): QuestScript::CatchOnEvent25 (the hand-in text "_13", the lost text "_14", the time cleared when lost).</summary>
    public override int OnEvent25(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc
            ? QuestScriptUtil.CatchOnEvent25(game, this, pc, other as GameObject, Thief2Cos, "SN_TALK_QNO_TQ_FINDTHIEF_2_13",
                                             "SN_TALK_QNO_TQ_FINDTHIEF_2_14", true)
            : 0;

    /// <summary>
    /// vf22 (0x8D12E0): <see cref="HelpersTQB.CatchFetchTalk"/> with the free slot needed for the
    /// reward window ("_08" fetched today, the fetch page "_05" with "_06", "_07" after a fetch).
    /// </summary>
    public override int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        other is PlayerCharacter pc
            ? HelpersTQB.CatchFetchTalk(game, this, obj, nKind, pc, Thief2Item, true, "SN_TALK_QNO_TQ_FINDTHIEF_2_08",
                                        "SN_TALK_QNO_TQ_FINDTHIEF_2_05", FetchAnswer, "SN_TALK_QNO_TQ_FINDTHIEF_2_07")
            : 0;

    /// <summary>Slot 23 (sub_8E15E0, QNO_TQ_BAEKRYOUNG_4.cpp by address): QuestScript::SaveThenEvent05.</summary>
    public override int OnEvent05(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        QuestScriptUtil.SaveThenEvent05(game, this, obj, nEvent, nKind, other, base.OnEvent05);

    /// <summary>Slot 42 (sub_8E1450, QNO_TQ_BAEKRYOUNG_4.cpp by address): <see cref="SharedTQB.RespawnCatchCOS"/>.</summary>
    public override int OnEvent30(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? SharedTQB.RespawnCatchCOS(game, this, pc) : 0;

    /// <summary>
    /// vf01 (0x8D19A0; the player, the item used): CQNO_EU_EASTEU_5's body with the countdown test
    /// (MissionMask, "_19") first and the held-COS test ("_18") after the catchable test ("_20").
    /// The item ITEM_QNO_TQ_FINDTHIEF_2_01 with quest data and the reference monster (missing:
    /// assert, 0); no selected target UIIT_SKILL_USE_FAIL_NONESELECTETARGET; beyond 300
    /// UIIT_MSG_QUEST_ERR_TOO_FAR_FROM_CATCH_MONSTER. Status 7 or 1: rand() % 101 below 50 (below
    /// 50 - 3 x the level difference when the catch monster is below the player); a hit traps the
    /// target, spawns the COS at the trap place and gives 20 seconds (W0A 10, saved, the time limit
    /// 0 / 20, slot 69); a miss sends "_15". Then SendQuestCatchMobResult (1 hit / 2 miss): true.
    /// </summary>
    /// <remarks>
    /// The catch monster's m_byArg is not passed (the C# SpawnCatchCosForCatchQuest takes the COS
    /// only); the "too far" message's extra arguments (0, 1) are not taken by the C# slot. A target
    /// that is not a monster answers the trap with 0.
    /// </remarks>
    public override bool CheckRaise(Game game, PlayerCharacter pc, InventoryItem item)
    {
        if (QuestServer.CompareText(Thief2Item, CodeNameOf(item) ?? string.Empty) != 0)
            return false;
        if (pc.GetQuestData(ID) is not { } entry)
            return false;
        if (game.RefData.FindRefObjByCodeName(Thief2Mob) == null)
        {
            Diagnostics.AssertFail("CQNO_TQ_FINDTHIEF_2::CheckRaise: no " + Thief2Mob);
            return false;
        }
        if (new BasicQuestData(entry.Data).MissionMask != 0)
        {
            pc.SendQuestEventMessage("SN_TALK_QNO_TQ_FINDTHIEF_2_19");
            return false;
        }
        if (pc.Relations.FirstTarget is not { } target)
        {
            pc.SendQuestEventMessage("UIIT_SKILL_USE_FAIL_NONESELECTETARGET");
            return false;
        }
        NavPlace placePlayer = QuestScriptUtil.ClearPlace();
        NavPlace placeTarget = QuestScriptUtil.ClearPlace();
        GetObjPlace(game, pc, ref placePlayer);
        GetObjPlace(game, target, ref placeTarget);
        if (!QuestServer.IsInRange(placePlayer, placeTarget, 300))
        {
            pc.SendQuestEventMessage("UIIT_MSG_QUEST_ERR_TOO_FAR_FROM_CATCH_MONSTER");
            return false;
        }
        if (!pc.IsCatchMob(Thief2Mob))
        {
            pc.SendQuestEventMessage("SN_TALK_QNO_TQ_FINDTHIEF_2_20");
            return false;
        }
        if (pc.SearchHaveCatchMob(CatchMonster?.RefObjID ?? 0))
        {
            pc.SendQuestEventMessage("SN_TALK_QNO_TQ_FINDTHIEF_2_18");
            return false;
        }
        if (pc.GetQuestStatus(ID) != 7 && pc.GetQuestStatus(ID) != 1)
            return false;
        int nRoll = game.Quests.Server.Rand() % 101;
        int nLevelDiff = (CatchMonster?.Level ?? 0) - pc.Level;
        bool bHit = nLevelDiff < 0 ? nRoll < 50 - 3 * nLevelDiff : nRoll < 50;
        byte byResult;
        if (bHit)
        {
            byResult = 1;
            if (pc.Relations.FirstTarget is not { } trapped)
                return false;
            if (trapped is not MonsterObject mob || mob.REH_OnTrapped(0, out NavPlace place, out _) != 1)
                return false;
            QuestCatchMonster? pCatch = CatchMonster;
            NpcObject? cos = game.Quests.Server.SpawnMonster(GameWorldManager.MakeKey(pc.WorldID, pc.LayerID), 2,
                                                              unchecked((int)(pCatch?.RefObjID ?? 0)), pCatch?.AI ?? 0,
                                                              place, 0, 0.0f, pc, 0);
            if (cos == null)
                return false;
            if (!pc.SpawnCatchCosForCatchQuest(cos))
                return false;
            BasicQuestData data = new(entry.Data);
            data.RemainTime = Thief2CatchSeconds;
            data.W0A = 10;
            pc.SaveQuestNow(game, ID);
            pc.UpdateQuestTimeLimit(game, ID, 0, Thief2CatchSeconds, 0);
            CheckComplete(game, pc, 0, 0, null, 0);
        }
        else
        {
            pc.SendQuestEventMessage("SN_TALK_QNO_TQ_FINDTHIEF_2_15");
            byResult = 2;
        }
        pc.SendQuestCatchMobResult(ID, byResult);
        return true;
    }
}
