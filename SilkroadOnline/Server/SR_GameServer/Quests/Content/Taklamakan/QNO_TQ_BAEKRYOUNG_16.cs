using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Content.Templates;
using JmxVsro.GameServer.Util;
using JmxVsro.GameServer.World;
using JmxVsro.NavMesh;
using System.Numerics;

namespace JmxVsro.GameServer.Quests.Content.Taklamakan;

/// <summary>
/// CQNO_TQ_BAEKRYOUNG_16 (QNO_TQ_BAEKRYOUNG_16.cpp, C133 porter; object g_QNO_TQ_BAEKRYOUNG_16,
/// dynamic initializer sub_8EB940, template Q001): after QNO_TQ_BAEKRYOUNG_15 (level 89, party level
/// 99) at NPC_CH_MOONSHADOW: the moon shadow (NPC_CH_QT_MOONSHADOW_COS, kind 8) escorted to the gate
/// of the instance INS_QNO_TQ_BAEKRYEONG_16_1 (35 minutes; timer kind 1), then a scripted scene.
/// Its script handlers are the namespace QNO_TQ_BAEKRYEOUNG_16 (sic).
/// </summary>
public sealed class QNO_TQ_BAEKRYOUNG_16() : BasicQuest("QNO_TQ_BAEKRYOUNG_16"), IQuestCreateInstance, IQuestEnterInstance
{
    private const string MoonShadowCos = "NPC_CH_QT_MOONSHADOW_COS";

    /// <summary>The handlers of the RTTI namespace QNO_TQ_BAEKRYEOUNG_16 (its globals 0xC676CC / 0xC82744).</summary>
    public HandlerNs Ns { get; } = new();

    /// <summary>
    /// The namespace QNO_TQ_BAEKRYEOUNG_16 (QNO_TQ_BAEKRYOUNG_16.h): OnInstanceInvitaionAnswered
    /// (0x8EA5B0, Q003), OnLeaveWorld (0x8EB0B0, Q024), OnSetupQuest (0x8EB610,
    /// QUEST_ON_SETUP_INSTANCE_STATUS with "QNO_TQ_BAEKRYOUNG_16"), OnEnterWorld (0x8EB160,
    /// QUEST_ON_ENTER_WORLD_SCRIPT_B14), OnUpdate (0x8EA610) and OnEventZoneEntered (ReturnConst_3).
    /// </summary>
    public sealed class HandlerNs() : QuestNamespace("QNO_TQ_BAEKRYEOUNG_16", "QNO_TQ_BAEKRYOUNG_16")
    {
        /// <inheritdoc/>
        public override GameEventHandler? NewOnInstanceInvitaionAnswered(Game game) => new OnInstanceInvitationAnsweredHandler(game, this);

        /// <inheritdoc/>
        public override GameEventHandler? NewOnLeaveWorld(Game game) => new OnLeaveWorldStepHandler(game, this);

        /// <inheritdoc/>
        public override GameEventHandler? NewOnEnterWorld(Game game) => OnEnterWorldScriptHandler.B14(game, this);

        /// <inheritdoc/>
        public override GameEventHandler? NewOnUpdate(Game game) => new OnUpdate(game, this);
    }

    /// <summary>
    /// QNO_TQ_BAEKRYEOUNG_16::OnUpdate::vf01 (0x8EA610; the shape of _14's 0x8E6E00 in another
    /// order). {player}: 2 without one, in another world or before the layer set-up. The ticks
    /// since _LastTime go to _ElapsedTime. The layer values: _Step, _ElapsedTime, _LastTime,
    /// _NextSwepTime (the snakeman sweep, later the end of the script), _EventTimeStatus and
    /// _NextEventTime.
    /// Step 0: NPC_CH_QT_MOONSHADOW_COS (kind 2, angle 0, radius 5, the player its owner) spawned at
    /// the player; a spawn the player cannot take as its COS (slot 121 with 0) or a failed spawn: 2.
    /// Else the COS says "_09", the quest data (when there) gets m_bStarted 2 and the remaining time
    /// 30, the time limit 30 (slot 113), the sweep time 60 s past now, _NextEventTime 20 min on, the
    /// player gets "_40", _EventTimeStatus goes on and step 1. The COS is not kept.
    /// Step 1: the player within 500 of the gate (region 0x8003, 141 / -18 / -2584; IsInRange):
    /// step 2. Else at _NextEventTime by _EventTimeStatus: 1 / 2 the player gets "_38" / "_39", 5
    /// min on; 3 every user clears the state 13 and leaves (the user gets "_42" and RaiseEvent
    /// quest, 8), the status goes on, the world is closed and the handler unlinks itself (0); 5
    /// does nothing; other states assert. Then at the sweep time two MOB_QT_TQ_SNAKEMAN are
    /// spawned near the player (a random angle in radians truncated to a WORD, radius 90 .. 100;
    /// not made active); no reference row: 9999; the sweep time 60 s on.
    /// Step 2: the player enters the script mode (slot 196: "QNO_TQ_BAEKRYOUNG_16", 200; the result
    /// is not used), _Step 3, the sweep time 200 s on (the end of the script).
    /// Step 3: while the body mode (slot 64) is 2 nothing (0, no end check); else at the sweep time
    /// step 4.
    /// Step 4: without quest data an assert, the player leaves, 2. Else the reward key 1, status 8,
    /// the pay step 1, saved; every user clears the state 13 and moves (slot 222, mode 2) to world /
    /// layer 1 / 1, region 25001 (860, 0, 1112); the world is closed and the handler unlinks itself;
    /// 0 (no end check; the quest stays at status 8 for the second NPC).
    /// Then the end check: a user with no achievement count ends it (0) while its status is 1, else
    /// it leaves and gets "_42"; when none ended it the world is closed and the handler unlinks
    /// itself. 0.
    /// </summary>
    /// <remarks>
    /// In the binary _Step 3 is an 8-byte value with an unwritten high DWORD (0 here). A missing
    /// reference row of the COS is a failed spawn (2), as in _14. The COS talk is QUEST_MOB_TALK
    /// (not ported, noted).
    /// </remarks>
    private sealed class OnUpdate(Game game, QuestNamespace ns) : QuestNsHandler(game, ns)
    {
        private const string Snakeman = "MOB_QT_TQ_SNAKEMAN";

        /// <inheritdoc/>
        public override int Handle(GameEventArg arg)
        {
            if (arg.ReadObject() is not PlayerCharacter pc)
                return 2;
            if (!Ns.InInstanceWorld(pc))
                return 2;
            if (GetLayer(pc, "Initialized") == 0)
                return 2;
            uint dwStep = GetLayer(pc, "Step");
            uint dwElapsed = GetLayer(pc, "ElapsedTime") + (Server.GetTick() - GetLayer(pc, "LastTime"));
            SetLayer(pc, "ElapsedTime", dwElapsed);
            SetLayer(pc, "LastTime", Server.GetTick());
            if (dwStep == 0)
            {
                NavPlace place = default;
                place.Region = pc.Place.Region;
                place.Position = pc.Place.Position;
                var refObj = Game.RefData.FindRefObjByCodeName(MoonShadowCos);
                uint dwAI = Server.GetAIOfCodeName(MoonShadowCos, 0);
                if (refObj == null)
                    return 2;
                NpcObject? cos = Server.SpawnMonster(GameWorldManager.MakeKey(pc.WorldID, pc.LayerID), 2, refObj.ID, dwAI, place,
                                                     0, 5.0f, pc, 0);
                if (cos == null || !pc.SpawnCatchCosForCatchQuest(cos))
                    return 2;
                MobTalk(cos, "SN_TALK_QNO_TQ_BAEKRYEONG_16_09");
                if (pc.GetQuestData(Ns.QuestID) is { } entry)
                {
                    BasicQuestData data = new(entry.Data);
                    data.Started = 2;
                    data.RemainTime = 30;
                }
                pc.UpdateQuestTimeLimit(Game, Ns.QuestID, 0, 30, 0);
                SetLayer(pc, "NextSwepTime", dwElapsed + 60000);
                SetLayer(pc, "NextEventTime", dwElapsed + 1200000);
                pc.SendQuestEventMessage("SN_TALK_QNO_TQ_BAEKRYEONG_16_40");
                SetLayer(pc, "EventTimeStatus", GetLayer(pc, "EventTimeStatus") + 1);
                SetLayer(pc, "Step", 1);
            }
            else if (dwStep == 1)
            {
                NavPlace place = default;
                place.Region = pc.Place.Region;
                place.Position = pc.Place.Position;
                NavPlace gate = new(new RegionId(0x8003), new Vector3(141.0f, -18.0f, -2584.0f));
                if (Engine.QuestServer.IsInRange(place, gate, 500))
                {
                    SetLayer(pc, "Step", 2);
                    return EndCheck(pc);
                }
                if (GetLayer(pc, "NextEventTime") <= dwElapsed)
                {
                    switch (GetLayer(pc, "EventTimeStatus"))
                    {
                        case 1:
                            SetLayer(pc, "NextEventTime", dwElapsed + 300000);
                            pc.SendQuestEventMessage("SN_TALK_QNO_TQ_BAEKRYEONG_16_38");
                            SetLayer(pc, "EventTimeStatus", GetLayer(pc, "EventTimeStatus") + 1);
                            break;
                        case 2:
                            SetLayer(pc, "NextEventTime", dwElapsed + 300000);
                            pc.SendQuestEventMessage("SN_TALK_QNO_TQ_BAEKRYEONG_16_39");
                            SetLayer(pc, "EventTimeStatus", GetLayer(pc, "EventTimeStatus") + 1);
                            break;
                        case 3:
                            foreach (PlayerCharacter user in Users(pc))
                            {
                                user.SetCharacterState(13, 0);
                                user.LeaveWorldReq(Game);
                                user.SendQuestEventMessage("SN_TALK_QNO_TQ_BAEKRYEONG_16_42");
                                user.RaiseEvent(Ns.QuestID, 8, 0, null);
                            }
                            SetLayer(pc, "EventTimeStatus", GetLayer(pc, "EventTimeStatus") + 1);
                            CloseInstanceWorld(pc);
                            Unlink();
                            return 0;
                        case 5:
                            break;
                        default:
                            Diagnostics.AssertFail("QNO_TQ_BAEKRYEOUNG_16::OnUpdate: EventTimeStatus");
                            break;
                    }
                }
                if (GetLayer(pc, "NextSwepTime") <= dwElapsed)
                {
                    for (int nMob = 0; nMob < 2; ++nMob)
                    {
                        NavPlace placeNear = default;
                        placeNear.Region = pc.Place.Region;
                        placeNear.Position = pc.Place.Position;
                        float fAngle = (float)(RandUnit() * (2.0 * Math.PI) + 0.0);
                        float fRadius = (float)(RandUnit() * 10.0 + 90.0);
                        if (Game.RefData.FindRefObjByCodeName(Snakeman) is not { } mobRef)
                            return 9999;
                        uint dwMobAI = Server.GetAIOfCodeName(Snakeman, 0);
                        Server.SpawnMonster(GameWorldManager.MakeKey(pc.WorldID, pc.LayerID), 1, mobRef.ID, dwMobAI, placeNear,
                                            (ushort)(int)fAngle, fRadius, null, 0);
                    }
                    SetLayer(pc, "NextSwepTime", dwElapsed + 60000);
                }
            }
            else if (dwStep == 2)
            {
                pc.EnterScriptMode("QNO_TQ_BAEKRYOUNG_16", 200);
                SetLayer64(pc, "Step", 3);
                SetLayer(pc, "NextSwepTime", dwElapsed + 200000);
            }
            else if (dwStep == 3)
            {
                if (pc.BodyMode == 2)
                    return 0;
                if (dwElapsed >= GetLayer(pc, "NextSwepTime"))
                    SetLayer(pc, "Step", 4);
            }
            else if (dwStep == 4)
            {
                if (pc.GetQuestData(Ns.QuestID) is not { } entry)
                {
                    Diagnostics.AssertFail("QNO_TQ_BAEKRYEOUNG_16::OnUpdate: no quest data");
                    pc.LeaveWorldReq(Game);
                    return 2;
                }
                new BasicQuestData(entry.Data).RewardKey = 1;
                pc.UpdateQuestStatus(Game, Ns.QuestID, 8, true, true);
                new BasicQuestData(entry.Data).PayStep = 1;
                pc.SaveQuestNow(Game, Ns.QuestID);
                foreach (PlayerCharacter user in Users(pc))
                {
                    user.SetCharacterState(13, 0);
                    Game.MovePlayer(user, 1, 1, 25001, new Vector3(860.0f, 0.0f, 1112.0f), 2);
                }
                CloseInstanceWorld(pc);
                Unlink();
                return 0;
            }
            return EndCheck(pc);
        }

        /// <summary>The end check (the EndCheck label): see the class summary.</summary>
        private int EndCheck(PlayerCharacter pc)
        {
            foreach (PlayerCharacter user in Users(pc))
            {
                byte byStatus = user.GetQuestStatus(Ns.QuestID);
                if (user.GetQuestAchievementCount(Ns.QuestID) != 0)
                    continue;
                if (byStatus == 1)
                    return 0;
                user.LeaveWorldReq(Game);
                user.SendQuestEventMessage("SN_TALK_QNO_TQ_BAEKRYEONG_16_42");
            }
            CloseInstanceWorld(pc);
            Unlink();
            return 0;
        }
    }

    /// <summary>
    /// vf55 (0x8EB9B0). The stores in the binary's order (CQNO_TQ_BAEKRYOUNG_14's set-up with its own
    /// texts; the NPC count is 1 with two NPC names, as the binary); the instance world (type 1) is
    /// needed (else 0); 1 when the reward loaded and the catch monster NPC_CH_QT_MOONSHADOW_COS was
    /// set (15).
    /// </summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
            return HelpersTQA.NoSetupBlocks(CodeName);
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_TQ_BAEKRYOUNG_15");
        cond.Flags |= 1;
        cond.PartyLevel = 99;
        cond.MinLevel = 89;
        npcList.Flags |= 1;
        npcList.Count = 1;
        cond.TimerKind = 1;
        npcList.Npcs[0] = "NPC_CH_MOONSHADOW";
        npcList.Npcs[1] = "NPC_CH_GENARAL_SP";
        By56C = 1;
        if (HelpersTQA.FindGameWorld(game, "INS_QNO_TQ_BAEKRYEONG_16_1") is not { Type: 1 } world)
            return 0;
        Value570 = unchecked((ushort)world.ID);
        Value570Set = 1;
        game.Worlds.GlobalEventHandlers.AddBeforeHandler(17, new OnSetupInstanceStatusHandler(game, Ns), HandlerLinks);
        Ns.InstanceWorldID = unchecked((ushort)world.ID);
        Ns.InstanceRegionID = 1;
        Npcs2.Add("NPC_CH_MOONSHADOW");
        RewardChoices = 1;
        QuestMission8 pCatch = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            NpcCodeName = "NPC_CH_MOONSHADOW",
            Contents = "SN_CON_QNO_TQ_BAEKRYOUNG_16_01",
            Dw6D = 30,
        };
        Missions.Add(pCatch);
        TalkMenuTitles[0] = "SN_NPC_CH_MOONSHADOW_QS";
        TalkMenuTitles[1] = "SN_NPC_CH_GENARAL_SP_QS";
        TalkMenuTitle = "SN_TALK_QNO_TQ_BAEKRYEONG_16_01";
        TalkFail = "SN_TALK_QNO_TQ_BAEKRYEONG_16_20";
        TalkReward = "SN_TALK_QNO_TQ_BAEKRYEONG_16_19";
        return LoadReward(game, ID, 0) != 0 && SetCatchMonster(game, MoonShadowCos, 15) != 0 ? 1 : 0;
    }

    /// <summary>Slot 22 (vf22 0x8EBE30; CQNO_TQ_BAEKRYOUNG_14's 0x8E8890 with "_16_41"): QuestScript::InstanceRewardTalk. Without a player: 0.</summary>
    public override int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        other is PlayerCharacter pc ? QuestScriptUtil.InstanceRewardTalk(game, this, obj, nKind, pc, "SN_TALK_QNO_TQ_BAEKRYEONG_16_41") : 0;

    /// <summary>Slot 23 (vf23 0x8EC220; checked in the asm: slot 61 again after the base): QuestScript::RestartThenEvent05.</summary>
    public override int OnEvent05(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        QuestScriptUtil.RestartThenEvent05(game, this, obj, nEvent, nKind, other, true, base.OnEvent05);

    /// <summary>Slot 28 (vf28 0x8EC200, event 7; group Q087): "_09" to the object (its result; 0 for another object).</summary>
    public override int OnEvent07(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc && pc.SendQuestEventMessage("SN_TALK_QNO_TQ_BAEKRYEONG_16_09") ? 1 : 0;

    /// <summary>Slot 29 (vf29 0x8EC120; CQNO_TQ_BAEKRYOUNG_14's 0x8E8B80 with QNO_TQ_BAEKRYOUNG_15): QuestScript::ResetInstancePair.</summary>
    public override int OnEvent08(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? QuestScriptUtil.ResetInstancePair(game, this, pc, "QNO_TQ_BAEKRYOUNG_15") : 0;

    /// <summary>Slot 32 (sub_8EC2B0, folded with CQNO_TQ_BAEKRYOUNG_14): QuestScript::InstanceCatchTick.</summary>
    public override int OnEvent14(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? QuestScriptUtil.InstanceCatchTick(game, this, pc) : 0;

    /// <summary>Slot 39 (sub_8EC3E0): QuestScript::InstanceCatchLost with NPC_CH_QT_MOONSHADOW_COS.</summary>
    public override int OnEvent25(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? QuestScriptUtil.InstanceCatchLost(game, this, pc, other as GameObject, MoonShadowCos) : 0;

    /// <summary>Slot 42 (sub_8EC4C0, folded with CQNO_TQ_BAEKRYOUNG_14): QuestScript::InstanceCatchRespawn.</summary>
    public override int OnEvent30(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? QuestScriptUtil.InstanceCatchRespawn(game, this, pc) : 0;

    /// <summary>Slot 43 (sub_8E3FB0, folded; QNO_TQ_BAEKRYOUNG_10.cpp): QuestScript::KeepEvent26Value.</summary>
    public override int OnEvent26(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? QuestScriptUtil.KeepEvent26Value(game, this, pc, other) : 0;

    /// <summary>Slot 103 (vf103 0x8EBCD0, group Q044): QuestScript::CreateInstanceUnchecked, 35 minutes (the BOOL as 1 / 0).</summary>
    public int CreateInstance(Game game, PlayerCharacter pc) =>
        QuestScriptUtil.CreateInstanceUnchecked(game, this, pc, 2100000) ? 1 : 0;

    /// <summary>Slot 104 (sub_8EBDB0, folded with CQNO_TQ_BAEKRYOUNG_14): QuestScript::RaiseInstance without the world test.</summary>
    public int EnterInstance(Game game, PlayerCharacter pc) => QuestScriptUtil.RaiseInstance(game, this, pc, false);
}
