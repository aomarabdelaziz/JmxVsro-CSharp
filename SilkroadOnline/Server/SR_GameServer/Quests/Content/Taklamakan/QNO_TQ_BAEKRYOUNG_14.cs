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
/// CQNO_TQ_BAEKRYOUNG_14 (QNO_TQ_BAEKRYOUNG_16.cpp, C141; object g_QNO_TQ_BAEKRYOUNG_14, dynamic
/// initializer sub_8E8440, template Q001): after QNO_TQ_BAEKRYOUNG_13 (level 89, party level 99) at
/// NPC_CH_GENARAL_SP: the flame master (NPC_CH_QT_FLAMEMASTER_COS, kind 8) escorted to a gate of
/// the instance INS_QNO_TQ_BAEKRYEONG_14 (32 minutes; timer kind 1). Its script handlers are the
/// namespace QNO_TQ_BAEKRYEOUNG_14 (sic).
/// </summary>
public sealed class QNO_TQ_BAEKRYOUNG_14() : BasicQuest("QNO_TQ_BAEKRYOUNG_14"), IQuestCreateInstance, IQuestEnterInstance
{
    private const string FlameMasterCos = "NPC_CH_QT_FLAMEMASTER_COS";

    /// <summary>The handlers of the RTTI namespace QNO_TQ_BAEKRYEOUNG_14 (its globals 0xC676C4 / 0xC8273C).</summary>
    public HandlerNs Ns { get; } = new();

    /// <summary>
    /// The namespace QNO_TQ_BAEKRYEOUNG_14 (QNO_TQ_BAEKRYOUNG_16.h): OnInstanceInvitaionAnswered
    /// (0x8E6DA0, Q003), OnSetupQuest (0x8E8110, QUEST_ON_SETUP_INSTANCE_STATUS with
    /// "QNO_TQ_BAEKRYOUNG_14"), OnEnterWorld (0x8E7C60, QUEST_ON_ENTER_WORLD_SCRIPT_B14),
    /// OnLeaveWorld (0x8E7BC0), OnUpdate (0x8E6E00) and OnEventZoneEntered (ReturnConst_3).
    /// </summary>
    public sealed class HandlerNs() : QuestNamespace("QNO_TQ_BAEKRYEOUNG_14", "QNO_TQ_BAEKRYOUNG_14")
    {
        /// <inheritdoc/>
        public override GameEventHandler? NewOnInstanceInvitaionAnswered(Game game) => new OnInstanceInvitationAnsweredHandler(game, this);

        /// <inheritdoc/>
        public override GameEventHandler? NewOnEnterWorld(Game game) => OnEnterWorldScriptHandler.B14(game, this);

        /// <inheritdoc/>
        public override GameEventHandler? NewOnLeaveWorld(Game game) => new OnLeaveWorld(game, this);

        /// <inheritdoc/>
        public override GameEventHandler? NewOnUpdate(Game game) => new OnUpdate(game, this);
    }

    /// <summary>
    /// QNO_TQ_BAEKRYEOUNG_14::OnLeaveWorld::vf01 (0x8E7BC0; C138). {player}: 2 when the player is not
    /// in the quest's instance world; else the handler unlinks itself: 0 at steps 0 .. 6, else 2.
    /// </summary>
    /// <remarks>Without a player (the original dereferences NULL): 2. The +24 DWORD of the handler is unused.</remarks>
    private sealed class OnLeaveWorld(Game game, QuestNamespace ns) : QuestNsHandler(game, ns)
    {
        /// <inheritdoc/>
        public override int Handle(GameEventArg arg)
        {
            if (arg.ReadObject() is not PlayerCharacter pc)
                return 2;
            if (!Ns.InInstanceWorld(pc))
                return 2;
            uint dwStep = GetLayer(pc, "Step");
            Unlink();
            return dwStep <= 6 ? 0 : 2;
        }
    }

    /// <summary>
    /// QNO_TQ_BAEKRYEOUNG_14::OnUpdate::vf01 (0x8E6E00; C139 porter, from the asm). {player}: 2
    /// without one, in another world or before the layer set-up. The ticks since _LastTime go to
    /// _ElapsedTime. The layer values: _Step, _ElapsedTime, _LastTime, _NextSwepTime (the thief
    /// sweep), _EventTimeStatus, _NextEventTime and QNO_TQ_BAEKRYOUNG_14_COS (spelt BAEKRYOUNG: the
    /// escorted flame master).
    /// Step 0: the player enters the script mode (slot 196: "QNO_TQ_BAEKRYOUNG_14", 81), the sweep
    /// time is 81 s on, _Step 1. Step 1: at the sweep time step 2.
    /// Step 2: while the body mode (slot 64) is 2 nothing (0, no end check); else
    /// NPC_CH_QT_FLAMEMASTER_COS (kind 2, angle 0, radius 5, the player its owner) spawned at the
    /// player; a spawn the player cannot take as its COS (slot 121 with 0) or a failed spawn: 2.
    /// Else the COS is kept, the quest data (when there) gets m_bStarted 2 and the remaining time
    /// 30, the time limit 30 (slot 113), the sweep time 60 s past now, _NextEventTime 20 min on, the
    /// player gets "_18", _EventTimeStatus goes on and step 3.
    /// Step 3: the player within 100 of one of the four gates (region 0x8005; IsInRange, slot 20):
    /// _EventTimeStatus 5, _NextEventTime 0, step 4. Else at _NextEventTime by _EventTimeStatus: 1 /
    /// 2 the player gets "_16" / "_17", 5 min on; 3 every user clears the state 13 and leaves (the
    /// user gets "_19" and RaiseEvent quest, 8), the status goes on, the world is closed (slot 30)
    /// and the handler unlinks itself (0); 5 nothing; another an assert. Then at the sweep time two
    /// MOB_QT_TQ_THIEF_02 are spawned near the player (a random angle in radians truncated to a
    /// WORD, radius 90 .. 100) and made active (slot 125); no reference row: 9999; the sweep time
    /// 60 s on.
    /// Step 4 at _NextEventTime (a missing COS asserts): by _EventTimeStatus the COS says "_09" (5:
    /// the player gets the state 13 first), "_14", "_15" (5 s each) and "_10" (10 s); 9: the state
    /// 13 cleared, step 5, the player's quest closed (CloseScriptInstanceQuest; without quest data
    /// 2), every user clears the state 13 and leaves, the world is closed, the status goes on and
    /// the handler unlinks itself; another status an assert.
    /// Then the end check: a user with no achievement count ends it (0) while its status is 1, else
    /// it leaves; when none ended it the world is closed and the handler unlinks itself. 0.
    /// </summary>
    /// <remarks>
    /// In the binary _Step 1 and the COS are 8-byte values with unwritten high DWORDs (0 here); the
    /// COS layer value keeps the COS's game ID (the original its address). A failed thief spawn is
    /// skipped; a missing reference row of the COS is a failed spawn (2). The COS talks are
    /// QUEST_MOB_TALK (not ported, noted).
    /// </remarks>
    private sealed class OnUpdate(Game game, QuestNamespace ns) : QuestNsHandler(game, ns)
    {
        private const string CosLayer = "QNO_TQ_BAEKRYOUNG_14_COS";
        private const string Thief = "MOB_QT_TQ_THIEF_02";

        /// <summary>The four gates of step 3 (region 0x8005), in the binary's test order.</summary>
        private static readonly Vector3[] Gates =
        [
            new(15685.0f, 549.0f, -19136.0f),
            new(-15539.0f, 549.0f, 19983.0f),
            new(-19279.0f, 584.0f, -15979.0f),
            new(19343.0f, 549.0f, 15631.0f),
        ];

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
                pc.EnterScriptMode("QNO_TQ_BAEKRYOUNG_14", 81);
                SetLayer(pc, "NextSwepTime", dwElapsed + 81000);
                SetLayer64(pc, "Step", 1);
            }
            else if (dwStep == 1)
            {
                if (dwElapsed >= GetLayer(pc, "NextSwepTime"))
                    SetLayer(pc, "Step", 2);
            }
            else if (dwStep == 2)
            {
                if (pc.BodyMode == 2)
                    return 0;
                NavPlace place = default;
                place.Region = pc.Place.Region;
                place.Position = pc.Place.Position;
                var refObj = Game.RefData.FindRefObjByCodeName(FlameMasterCos);
                uint dwAI = Server.GetAIOfCodeName(FlameMasterCos, 0);
                if (refObj == null)
                    return 2;
                NpcObject? cos = Server.SpawnMonster(GameWorldManager.MakeKey(pc.WorldID, pc.LayerID), 2, refObj.ID, dwAI, place,
                                                     0, 5.0f, pc, 0);
                if (cos == null || !pc.SpawnCatchCosForCatchQuest(cos))
                    return 2;
                pc.SetWorldLayerData(CosLayer, cos.GameID);
                if (pc.GetQuestData(Ns.QuestID) is { } entry)
                {
                    BasicQuestData data = new(entry.Data);
                    data.Started = 2;
                    data.RemainTime = 30;
                }
                pc.UpdateQuestTimeLimit(Game, Ns.QuestID, 0, 30, 0);
                SetLayer(pc, "NextSwepTime", dwElapsed + 60000);
                SetLayer(pc, "NextEventTime", dwElapsed + 1200000);
                pc.SendQuestEventMessage("SN_TALK_QNO_TQ_BAEKRYEONG_14_18");
                SetLayer(pc, "EventTimeStatus", GetLayer(pc, "EventTimeStatus") + 1);
                SetLayer(pc, "Step", 3);
            }
            else if (dwStep == 3)
            {
                NavPlace place = default;
                place.Region = pc.Place.Region;
                place.Position = pc.Place.Position;
                bool bAtGate = false;
                for (int i = 0; i < Gates.Length; ++i)
                {
                    NavPlace gate = new(new RegionId(0x8005), Gates[i]);
                    if (QuestServerIsInRange(place, gate))
                    {
                        SetLayer(pc, "EventTimeStatus", 5);
                        SetLayer(pc, "NextEventTime", 0);
                        SetLayer(pc, "Step", 4);
                        bAtGate = true;
                        break;
                    }
                }
                if (!bAtGate)
                {
                    if (GetLayer(pc, "NextEventTime") <= dwElapsed)
                    {
                        switch (GetLayer(pc, "EventTimeStatus"))
                        {
                            case 1:
                                SetLayer(pc, "NextEventTime", dwElapsed + 300000);
                                pc.SendQuestEventMessage("SN_TALK_QNO_TQ_BAEKRYEONG_14_16");
                                SetLayer(pc, "EventTimeStatus", GetLayer(pc, "EventTimeStatus") + 1);
                                break;
                            case 2:
                                SetLayer(pc, "NextEventTime", dwElapsed + 300000);
                                pc.SendQuestEventMessage("SN_TALK_QNO_TQ_BAEKRYEONG_14_17");
                                SetLayer(pc, "EventTimeStatus", GetLayer(pc, "EventTimeStatus") + 1);
                                break;
                            case 3:
                                foreach (PlayerCharacter user in Users(pc))
                                {
                                    user.SetCharacterState(13, 0);
                                    user.LeaveWorldReq(Game);
                                    user.SendQuestEventMessage("SN_TALK_QNO_TQ_BAEKRYEONG_14_19");
                                    user.RaiseEvent(Ns.QuestID, 8, 0, null);
                                }
                                SetLayer(pc, "EventTimeStatus", GetLayer(pc, "EventTimeStatus") + 1);
                                CloseInstanceWorld(pc);
                                Unlink();
                                return 0;
                            case 5:
                                break;
                            default:
                                Diagnostics.AssertFail("QNO_TQ_BAEKRYEOUNG_14::OnUpdate: EventTimeStatus");
                                break;
                        }
                    }
                    if (GetLayer(pc, "NextSwepTime") <= dwElapsed)
                    {
                        for (int nThief = 0; nThief < 2; ++nThief)
                        {
                            float fAngle = (float)(RandUnit() * (2.0 * Math.PI) + 0.0);
                            float fRadius = (float)(RandUnit() * 10.0 + 90.0);
                            if (Game.RefData.FindRefObjByCodeName(Thief) is not { } thiefRef)
                                return 9999;
                            uint dwThiefAI = Server.GetAIOfCodeName(Thief, 0);
                            NpcObject? thief = Server.SpawnMonster(GameWorldManager.MakeKey(pc.WorldID, pc.LayerID), 1, thiefRef.ID,
                                                                   dwThiefAI, place, (ushort)(int)fAngle, fRadius, null, 0);
                            thief?.SetChangeObjActiveState();
                        }
                        SetLayer(pc, "NextSwepTime", dwElapsed + 60000);
                    }
                }
            }
            else if (dwStep == 4)
            {
                uint dwCos = pc.GetWorldLayerDataLow(CosLayer);
                if (dwCos == 0)
                    Diagnostics.AssertFail("QNO_TQ_BAEKRYEOUNG_14::OnUpdate: no COS");
                GameObject? cos = dwCos != 0 ? Game.FindObject(dwCos) : null;
                if (GetLayer(pc, "NextEventTime") <= dwElapsed)
                {
                    switch (GetLayer(pc, "EventTimeStatus"))
                    {
                        case 5:
                            pc.SetCharacterState(13, 1);
                            SetLayer(pc, "NextEventTime", dwElapsed + 5000);
                            MobTalk(cos, "SN_TALK_QNO_TQ_BAEKRYEONG_14_09");
                            SetLayer(pc, "EventTimeStatus", GetLayer(pc, "EventTimeStatus") + 1);
                            break;
                        case 6:
                            SetLayer(pc, "NextEventTime", dwElapsed + 5000);
                            MobTalk(cos, "SN_TALK_QNO_TQ_BAEKRYEONG_14_14");
                            SetLayer(pc, "EventTimeStatus", GetLayer(pc, "EventTimeStatus") + 1);
                            break;
                        case 7:
                            SetLayer(pc, "NextEventTime", dwElapsed + 5000);
                            MobTalk(cos, "SN_TALK_QNO_TQ_BAEKRYEONG_14_15");
                            SetLayer(pc, "EventTimeStatus", GetLayer(pc, "EventTimeStatus") + 1);
                            break;
                        case 8:
                            SetLayer(pc, "NextEventTime", dwElapsed + 10000);
                            MobTalk(cos, "SN_TALK_QNO_TQ_BAEKRYEONG_14_10");
                            SetLayer(pc, "EventTimeStatus", GetLayer(pc, "EventTimeStatus") + 1);
                            break;
                        case 9:
                        {
                            pc.SetCharacterState(13, 0);
                            SetLayer(pc, "Step", 5);
                            if (pc.GetQuestData(Ns.QuestID) is not { } entry)
                                return 2;
                            HelpersTQA.CloseScriptInstanceQuest(Game, pc, entry, Ns.QuestID);
                            foreach (PlayerCharacter user in Users(pc))
                            {
                                user.SetCharacterState(13, 0);
                                user.LeaveWorldReq(Game);
                            }
                            CloseInstanceWorld(pc);
                            SetLayer(pc, "EventTimeStatus", GetLayer(pc, "EventTimeStatus") + 1);
                            Unlink();
                            break;
                        }
                        default:
                            Diagnostics.AssertFail("QNO_TQ_BAEKRYEOUNG_14::OnUpdate: EventTimeStatus");
                            break;
                    }
                }
            }
            foreach (PlayerCharacter user in Users(pc))
            {
                byte byStatus = user.GetQuestStatus(Ns.QuestID);
                if (user.GetQuestAchievementCount(Ns.QuestID) != 0)
                    continue;
                if (byStatus == 1)
                    return 0;
                user.LeaveWorldReq(Game);
            }
            CloseInstanceWorld(pc);
            Unlink();
            return 0;
        }

        /// <summary>g_pEventGameServer-&gt;IsInRange(&amp;place, &amp;gate, 100) == 1.</summary>
        private static bool QuestServerIsInRange(in NavPlace place, in NavPlace gate) =>
            Engine.QuestServer.IsInRange(place, gate, 100);
    }

    /// <summary>
    /// vf55 (0x8E84B0). The stores in the binary's order (CQNO_TQ_BAEKRYOUNG_16's shape with one NPC
    /// and no title list); the instance world (type 1) is needed (else 0), the OnSetupQuest handler
    /// (global event 17), one catch mission at NPC_CH_GENARAL_SP (+6D 30), the texts; 1 when the
    /// reward loaded and the catch monster NPC_CH_QT_FLAMEMASTER_COS was set (15).
    /// </summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
            return HelpersTQA.NoSetupBlocks(CodeName);
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_TQ_BAEKRYOUNG_13");
        cond.Flags |= 1;
        cond.PartyLevel = 99;
        cond.MinLevel = 89;
        npcList.Flags |= 1;
        npcList.Count = 1;
        cond.TimerKind = 1;
        npcList.Npcs[0] = "NPC_CH_GENARAL_SP";
        By56C = 1;
        if (HelpersTQA.FindGameWorld(game, "INS_QNO_TQ_BAEKRYEONG_14") is not { Type: 1 } world)
            return 0;
        Value570 = unchecked((ushort)world.ID);
        Value570Set = 1;
        game.Worlds.GlobalEventHandlers.AddBeforeHandler(17, new OnSetupInstanceStatusHandler(game, Ns), HandlerLinks);
        Ns.InstanceWorldID = unchecked((ushort)world.ID);
        Ns.InstanceRegionID = 1;
        Npcs2.Add("NPC_CH_GENARAL_SP");
        RewardChoices = 1;
        QuestMission8 pCatch = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            NpcCodeName = "NPC_CH_GENARAL_SP",
            Contents = "SN_CON_QNO_TQ_BAEKRYOUNG_14_01",
            Dw6D = 30,
        };
        Missions.Add(pCatch);
        TalkMenuTitle = "SN_NPC_CH_GENARAL_SP_QS";
        TalkFail = "SN_TALK_QNO_TQ_BAEKRYEONG_14_20";
        TalkReward = "SN_TALK_QNO_TQ_BAEKRYEONG_14_19";
        return LoadReward(game, ID, 0) != 0 && SetCatchMonster(game, FlameMasterCos, 15) != 0 ? 1 : 0;
    }

    /// <summary>Slot 103 (vf103 0x8E87B0, group Q044): QuestScript::CreateInstanceUnchecked, 32 minutes (the BOOL as 1 / 0).</summary>
    public int CreateInstance(Game game, PlayerCharacter pc) =>
        QuestScriptUtil.CreateInstanceUnchecked(game, this, pc, 1920000) ? 1 : 0;

    /// <summary>Slot 22 (vf22 0x8E8890; CQNO_TQ_BAEKRYOUNG_16's 0x8EBE30 with "_14_20"): QuestScript::InstanceRewardTalk. Without a player: 0.</summary>
    public override int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        other is PlayerCharacter pc ? QuestScriptUtil.InstanceRewardTalk(game, this, obj, nKind, pc, "SN_TALK_QNO_TQ_BAEKRYEONG_14_20") : 0;

    /// <summary>Slot 29 (vf29 0x8E8B80; CQNO_TQ_BAEKRYOUNG_16's 0x8EC120 with QNO_TQ_BAEKRYOUNG_13): QuestScript::ResetInstancePair.</summary>
    public override int OnEvent08(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? QuestScriptUtil.ResetInstancePair(game, this, pc, "QNO_TQ_BAEKRYOUNG_13") : 0;

    /// <summary>Slot 28 (vf28 0x8E8C60, event 7; group Q087): "_09" to the object (its result; 0 for another object).</summary>
    public override int OnEvent07(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc && pc.SendQuestEventMessage("SN_TALK_QNO_TQ_BAEKRYEONG_14_09") ? 1 : 0;

    /// <summary>Slot 23 (vf23 0x8E8C80): QuestScript::RestartThenEvent05, not started again after the base (BAEKRYOUNG_16 is).</summary>
    public override int OnEvent05(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        QuestScriptUtil.RestartThenEvent05(game, this, obj, nEvent, nKind, other, false, base.OnEvent05);

    /// <summary>Slot 32 (sub_8EC2B0, folded with CQNO_TQ_BAEKRYOUNG_16): QuestScript::InstanceCatchTick.</summary>
    public override int OnEvent14(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? QuestScriptUtil.InstanceCatchTick(game, this, pc) : 0;

    /// <summary>Slot 39 (sub_8EC3E0, folded with CQNO_TQ_BAEKRYOUNG_16; its own COS here): QuestScript::InstanceCatchLost.</summary>
    public override int OnEvent25(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? QuestScriptUtil.InstanceCatchLost(game, this, pc, other as GameObject, FlameMasterCos) : 0;

    /// <summary>Slot 42 (sub_8EC4C0, folded with CQNO_TQ_BAEKRYOUNG_16): QuestScript::InstanceCatchRespawn.</summary>
    public override int OnEvent30(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? QuestScriptUtil.InstanceCatchRespawn(game, this, pc) : 0;

    /// <summary>Slot 43 (sub_8E3FB0, folded; QNO_TQ_BAEKRYOUNG_10.cpp): QuestScript::KeepEvent26Value.</summary>
    public override int OnEvent26(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? QuestScriptUtil.KeepEvent26Value(game, this, pc, other) : 0;

    /// <summary>Slot 104 (sub_8EBDB0, folded with CQNO_TQ_BAEKRYOUNG_16): QuestScript::RaiseInstance without the world test.</summary>
    public int EnterInstance(Game game, PlayerCharacter pc) => QuestScriptUtil.RaiseInstance(game, this, pc, false);
}
