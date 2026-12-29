using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Content.Templates;
using JmxVsro.GameServer.Quests.Scripting;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Taklamakan;

/// <summary>
/// CQNO_TQ_BAEKRYOUNG_13 (QNO_TQ_BAEKRYOUNG_16.cpp, C133 porter; object g_QNO_TQ_BAEKRYOUNG_13
/// 0xD55068, dynamic initializer sub_8E60A0, template Q001): after QNO_TQ_BAEKRYOUNG_12 (level 89,
/// party level 99) at NPC_CH_GENARAL_SP, the second NPC NPC_CH_QT_FLAMEMASTER in the instance
/// INS_QNO_TQ_BAEKRYEONG_13 (one minute); the accept gives ITEM_QNO_TQ_BAEKRYEONG_13_01, the item
/// delivered to the flame master (kind 3) and paid there. The event 24 timer (timer kind 2). Own
/// slots 103 .. 106. Its script handlers are the namespace QNO_TQ_BAEKRYEOUNG_13 (sic).
/// </summary>
public sealed class QNO_TQ_BAEKRYOUNG_13() : BasicQuest("QNO_TQ_BAEKRYOUNG_13"),
    IQuestTwoNpcTalk, IQuestCreateInstance, IQuestEnterInstance
{
    private const string Baek13Item = "ITEM_QNO_TQ_BAEKRYEONG_13_01";
    private static readonly string[] AnswerProgress = ["SN_TALK_QNO_TQ_BAEKRYEONG_13_03"];
    private static readonly string[] AnswerAccept = ["SN_TALK_QNO_TQ_BAEKRYEONG_13_03", "SN_TALK_COMMON_DENY"];

    /// <summary>The handlers of the RTTI namespace QNO_TQ_BAEKRYEOUNG_13 (its globals 0xC676C0 / 0xC82738).</summary>
    public HandlerNs Ns { get; } = new();

    /// <summary>
    /// The namespace QNO_TQ_BAEKRYEOUNG_13 (QNO_TQ_BAEKRYOUNG_16.h): OnInstanceInvitaionAnswered
    /// (0x8E5140, Q003), OnLeaveWorld (0x8E5770, Q024), OnEnterWorld (0x8E5820,
    /// QUEST_ON_ENTER_WORLD_SCRIPT with OnAfterActivated), OnUpdate (0x8E51A0), OnSetupQuest
    /// (0x8E5DB0, QUEST_ON_SETUP_INSTANCE_NAMED: the code name QNO_TQ_BAEKRYOUNG_13), the folded
    /// OnAfterActivated / OnScriptStarted / OnBodyModeChanged (ReturnConst_0_4 0x537ED0) and
    /// OnEventZoneEntered (ReturnConst_3).
    /// </summary>
    public sealed class HandlerNs() : QuestNamespace("QNO_TQ_BAEKRYEOUNG_13", "QNO_TQ_BAEKRYOUNG_13")
    {
        /// <inheritdoc/>
        public override GameEventHandler? NewOnInstanceInvitaionAnswered(Game game) => new OnInstanceInvitationAnsweredHandler(game, this);

        /// <inheritdoc/>
        public override GameEventHandler? NewOnLeaveWorld(Game game) => new OnLeaveWorldStepHandler(game, this);

        /// <inheritdoc/>
        public override GameEventHandler? NewOnEnterWorld(Game game) => OnEnterWorldScriptHandler.Script(game, this, true);

        /// <inheritdoc/>
        public override GameEventHandler? NewOnUpdate(Game game) => new OnUpdate(game, this);

        /// <inheritdoc/>
        public override GameEventHandler? NewOnAfterActivated(Game game) => new COnInstanceInvitaionAnswered(game.Quests);
    }

    /// <summary>
    /// QNO_TQ_BAEKRYEOUNG_13::OnUpdate::vf01 (0x8E51A0; C139 porter). {player}: 2 without one, in
    /// another world or before the layer set-up. The ticks since _LastTime go to _ElapsedTime. Step
    /// 0: the player enters the script mode (slot 196: "QNO_TQ_BAEKRYOUNG_13", 30); when it did, this
    /// handler's table gets an OnScriptStarted (kind 1, event 26) and an OnBodyModeChanged (kind 1,
    /// event 27); _Step 1. Step 1: after 30 s step 2. Step 2: while the body mode (slot 64) is 2
    /// nothing (0, no end check); else the player's quest is closed (CloseScriptInstanceQuest;
    /// without quest data nothing), QNO_TQ_BAEKRYOUNG_14 is offered (PrepareQuestData 1: RaiseEvent
    /// 14, 5, 0, the player) and step 3. Then the end check: a user with no achievement count ends
    /// it (0) while its status is 1 or 8, else it leaves; when none ended it the handler unlinks
    /// itself (the world is not closed). 0.
    /// </summary>
    /// <remarks>The 8-byte _Step 1 gets the high DWORD 0 (unwritten in the binary).</remarks>
    private sealed class OnUpdate(Game game, QuestNamespace ns) : QuestNsHandler(game, ns)
    {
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
                if (pc.EnterScriptMode("QNO_TQ_BAEKRYOUNG_13", 30) != 0 && Handlers is { } handlers)
                {
                    handlers.AddHandler(GameEvents.KindNotify, GameEvents.ScriptMode, new COnInstanceInvitaionAnswered(Game.Quests));
                    handlers.AddHandler(GameEvents.KindNotify, GameEvents.LifeMode, new COnInstanceInvitaionAnswered(Game.Quests));
                }
                SetLayer64(pc, "Step", 1);
            }
            else if (dwStep == 1)
            {
                if (dwElapsed >= 30000)
                    SetLayer(pc, "Step", 2);
            }
            else if (dwStep == 2)
            {
                if (pc.BodyMode == 2)
                    return 0;
                if (pc.GetQuestData(Ns.QuestID) is { } entry)
                {
                    HelpersTQA.CloseScriptInstanceQuest(Game, pc, entry, Ns.QuestID);
                    uint dwNext = Server.GetQuestIDByCodeName("QNO_TQ_BAEKRYOUNG_14");
                    if (pc.PrepareQuestData(Game, dwNext) == 1)
                        pc.RaiseEvent(dwNext, 5, 0, pc);
                }
                SetLayer(pc, "Step", 3);
            }
            foreach (PlayerCharacter user in Users(pc))
            {
                byte byStatus = user.GetQuestStatus(Ns.QuestID);
                if (user.GetQuestAchievementCount(Ns.QuestID) != 0)
                    continue;
                if (byStatus == 1 || byStatus == 8)
                    return 0;
                user.LeaveWorldReq(Game);
            }
            Unlink();
            return 0;
        }
    }

    /// <summary>
    /// vf55 (0x8E6110). The stores in the binary's order; the instance world (type 1) is needed
    /// (else 0 before the handler and the mission): its ID to +0x570 and the namespace's instance
    /// world, the OnSetupQuest handler (global event 17), one deliver mission at the flame master,
    /// the texts, the reward: 1 when it loaded.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
            return HelpersTQA.NoSetupBlocks(CodeName);
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_TQ_BAEKRYOUNG_12");
        cond.Flags |= 1;
        cond.PartyLevel = 99;
        cond.MinLevel = 89;
        cond.TimerKind = 2;
        npcList.Flags |= 1;
        npcList.Count = 2;
        npcList.Npcs[0] = "NPC_CH_GENARAL_SP";
        npcList.Npcs[1] = "NPC_CH_QT_FLAMEMASTER";
        By56C = 1;
        if (HelpersTQA.FindGameWorld(game, "INS_QNO_TQ_BAEKRYEONG_13") is not { Type: 1 } world)
            return 0;
        Value570 = unchecked((ushort)world.ID);
        Value570Set = 1;
        game.Worlds.GlobalEventHandlers.AddBeforeHandler(17, new OnSetupInstanceHandler(game, Ns), HandlerLinks);
        Ns.InstanceWorldID = unchecked((ushort)world.ID);
        Ns.InstanceRegionID = 1;
        Npcs2.Add("NPC_CH_QT_FLAMEMASTER");
        RewardChoices = 1;
        QuestMission3 deliver = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            NpcCodeName = "NPC_CH_QT_FLAMEMASTER",
            Contents = "SN_CON_QNO_TQ_BAEKRYOUNG_13_01",
            DeliverCount = 1,
            PayFlag = 1,
        };
        deliver.DeliverItemCounts[0] = 1;
        deliver.DeliverItems[0] = Baek13Item;
        deliver.Talks[0] = "SN_TALK_QNO_TQ_BAEKRYEONG_13_08";
        Missions.Add(deliver);
        TalkMenuTitles[0] = "SN_NPC_CH_GENARAL_SP_QS";
        TalkMenuTitles[1] = "SN_NPC_CH_QT_FLAMEMASTER_QS";
        TalkProgress = "SN_TALK_QNO_TQ_BAEKRYEONG_13_01";
        TalkAccept = "SN_TALK_QNO_TQ_BAEKRYEONG_13_02";
        TalkNoReward = "SN_TALK_QNO_TQ_BAEKRYEONG_13_04";
        TalkFail = "SN_TALK_QNO_TQ_BAEKRYEONG_13_12";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }

    /// <summary>Slot 22 (sub_8E6440, folded with five other quests): QuestScript::TwoNPCTalk (slots 103 / 104). Without a player: 0.</summary>
    public override int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        other is PlayerCharacter pc ? QuestScriptUtil.TwoNPCTalk(game, this, obj, nEvent, nKind, pc) : 0;

    /// <summary>Slot 28 (vf28 0x8E6C40, event 7; group Q087): "_09" to the object (its result; 0 for another object).</summary>
    public override int OnEvent07(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc && pc.SendQuestEventMessage("SN_TALK_QNO_TQ_BAEKRYEONG_13_09") ? 1 : 0;

    /// <summary>Slot 29 (sub_8FA980, folded; QNO_EU_HWAN_1_1.cpp): QuestScript::ResetDialogQuest without an item.</summary>
    public override int OnEvent08(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? QuestScriptUtil.ResetDialogQuest(game, this, pc, null) : 0;

    /// <summary>Slot 43 (sub_8E3FB0, folded; QNO_TQ_BAEKRYOUNG_10.cpp): QuestScript::KeepEvent26Value.</summary>
    public override int OnEvent26(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? QuestScriptUtil.KeepEvent26Value(game, this, pc, other) : 0;

    /// <summary>
    /// Slot 103 (vf103 0x8E64C0): the talk of NPC_CH_GENARAL_SP (handler 0). Kind 0: status 4 the
    /// progress page with accept / deny (page 1); running: "SN_TALK_QNO_TQ_BAEKRYEONG_10_15" (sic,
    /// quest 10's text) with the answer "_03" (page 0; HasReward is asked and not read); status 2 the
    /// accept text with "_03" / deny (page 0). Kind 1: the spots. Kind 2, status 4: page 1 accept
    /// (response 5) gives _01 with a free slot (else the fail text; a failed AddItem_EXT is logged
    /// and ends) and starts the quest (the accept text), another answer the no-reward text; page 2
    /// closes and the spots. Kind 2 otherwise: page 0 with the answer 5 deletes one _01 (its slot; a
    /// failure asserts, is logged and ends), marks the teleport position and enters the instance
    /// (slot 106); page 2 only closes the menu; then closed and the spots. Early exits keep the last
    /// result or the kind / page subtraction.
    /// </summary>
    public int OnFirstNPCTalk(Game game, GameObject? npc, int nEvent, int nKind, PlayerCharacter pc)
    {
        if (Ready == 0)
            return 0;
        QuestMenuContext menu = pc.Menu;
        pc.GetQuestData(ID);
        QuestEventRegistration? handler = NpcHandlers01[0];
        if (nKind == 0)
        {
            if (pc.GetQuestStatus(ID) == 4)
            {
                menu.Page = 1;
                return QuestScriptUtil.ShowMenu(pc, this, TalkProgress, 1, 2, handler);
            }
            if (QuestScriptUtil.IsInProgress(pc, ID))
            {
                HasReward(game, pc);
                menu.Page = 0;
                return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_TQ_BAEKRYEONG_10_15", AnswerProgress, 1, handler);
            }
            byte byStatus = pc.GetQuestStatus(ID);
            if (byStatus != 2)
                return byStatus;
            menu.Page = 0;
            return QuestScriptUtil.ShowMenu(pc, ID, TalkAccept, AnswerAccept, 2, handler);
        }
        if (nKind == 1)
            return UpdateSpots(game, pc, npc);
        if (nKind != 2)
            return nKind - 2;
        uint dwPage = menu.Page;
        if (pc.GetQuestStatus(ID) == 4)
        {
            if (dwPage == 1)
            {
                uint dwResponse = menu.Response;
                menu.Page = 2;
                if (dwResponse != 5)
                    return QuestScriptUtil.ShowMenu(pc, this, TalkNoReward, 0, 1, handler);
                if (pc.FindEmptySlotNum(0, out _) == 0)
                    return QuestScriptUtil.ShowMenu(pc, this, TalkFail, 0, 1, handler);
                pc.AddItemExt(game, 0, Baek13Item, 1, out ushort wResult, 0, 0, 0, 0, true);
                if (wResult != 1)
                    return HelpersTQA.LogAddItemFailed(game, pc);
                int nResult = pc.PrepareQuestData(game, ID);
                if (nResult != 1)
                    return nResult;
                StartQuest(game, pc);
                return QuestScriptUtil.ShowMenu(pc, this, TalkAccept, 0, 1, handler);
            }
            if (dwPage != 2)
                return unchecked((int)(dwPage - 2));
            pc.TerminateMenu(game);
            return UpdateSpots(game, pc, npc);
        }
        if (dwPage == 0)
        {
            uint dwResponse = menu.Response;
            menu.Page = 2;
            if (dwResponse == 5)
            {
                pc.TerminateMenu(game);
                int nSlot = QuestScriptUtil.InquireItem(game, pc, Baek13Item, 0, 0);
                if (QuestScriptUtil.DeleteItem(game, pc, nSlot, 1, 0) != 1)
                {
                    Diagnostics.AssertFail("CQNO_TQ_BAEKRYOUNG_13::OnFirstNPCTalk: DelItem_EXT");
                    return game.Quests.Server.Log(0x2000000, $"fail Delete Item : {CodeName}[{unchecked((int)ID)}] -> {pc.Name}");
                }
                pc.SaveCurPosAsLastTelPosition(game.Worlds);
                EnterInstance(game, pc);
            }
            else
            {
                pc.TerminateMenu(game);
            }
        }
        else if (dwPage == 2)
        {
            pc.TerminateMenu(game);
            return 0;
        }
        pc.TerminateMenu(game);
        return UpdateSpots(game, pc, npc);
    }

    /// <summary>
    /// Slot 104 (vf104 0x8E6900): the talk of NPC_CH_QT_FLAMEMASTER. Kind 0: running with a reward
    /// the pay step 1 and the reward window "_08" (handler 0, page 3). Kind 2 (any page and status):
    /// the pay step 1, saved, slot 65 with 1; paid: "_09", else logged (or "don`t have QuestData"
    /// without quest data). Early exits keep the status or the kind subtraction.
    /// </summary>
    /// <remarks>Kind 0 without quest data (the original writes through NULL): 0.</remarks>
    public int OnSecondNPCTalk(Game game, GameObject? npc, int nEvent, int nKind, PlayerCharacter pc)
    {
        if (Ready == 0)
            return 0;
        QuestMenuContext menu = pc.Menu;
        if (nKind == 0)
        {
            if (pc.GetQuestStatus(ID) != 1 && pc.GetQuestStatus(ID) != 7)
            {
                byte byStatus = pc.GetQuestStatus(ID);
                if (byStatus != 8)
                    return byStatus;
            }
            if (HasReward(game, pc) == 0)
                return 0;
            if (pc.GetQuestData(ID) is not { } entry)
                return 0;
            new BasicQuestData(entry.Data).PayStep = 1;
            pc.SaveQuestNow(game, ID);
            int nResult = pc.ShowRewardWindow(ID, 4, "SN_TALK_QNO_TQ_BAEKRYEONG_13_08", NpcHandlers01[0]);
            menu.Page = 3;
            return nResult;
        }
        if (nKind != 2)
            return nKind - 2;
        if (pc.GetQuestData(ID) is not { } pay)
            return HelpersTQA.LogNoQuestData(game, this, pc);
        new BasicQuestData(pay.Data).PayStep = 1;
        pc.SaveQuestNow(game, ID);
        if (PayQuest(game, pc, npc, 1) == 0)
            return HelpersTQA.LogPayFailed(game, this, pc);
        return pc.SendQuestEventMessage("SN_TALK_QNO_TQ_BAEKRYEONG_13_09") ? 1 : 0;
    }

    /// <summary>Slot 105 (vf105 0x8E6AD0, group Q044): QuestScript::CreateInstanceUnchecked, one minute (the binary's BOOL as 1 / 0).</summary>
    public int CreateInstance(Game game, PlayerCharacter pc) =>
        QuestScriptUtil.CreateInstanceUnchecked(game, this, pc, 60000) ? 1 : 0;

    /// <summary>Slot 106 (vf106 0x8E6BB0, group Q086 with sub_902360): QuestScript::RaiseInstance (slot 105).</summary>
    public int EnterInstance(Game game, PlayerCharacter pc) => QuestScriptUtil.RaiseInstance(game, this, pc);
}
