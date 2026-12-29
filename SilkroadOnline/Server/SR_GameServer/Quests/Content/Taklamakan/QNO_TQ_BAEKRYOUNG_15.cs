using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Content.Templates;
using JmxVsro.GameServer.Quests.Scripting;

namespace JmxVsro.GameServer.Quests.Content.Taklamakan;

/// <summary>
/// CQNO_TQ_BAEKRYOUNG_15 (QNO_TQ_BAEKRYOUNG_16.cpp, C135; object g_QNO_TQ_BAEKRYOUNG_15, dynamic
/// initializer sub_8E9B40, template Q001): after QNO_TQ_BAEKRYOUNG_14 (level 88, party level 98)
/// at NPC_CH_GENARAL_SP: a scripted scene in the instance INS_QNO_TQ_BAEKRYEONG_15 (5 minutes) and a
/// dialog mission (kind 6) at NPC_CH_SINMU. The event 24 timer (timer kind 2). Its script handlers
/// are the namespace QNO_TQ_BAEKRYOUNG_15.
/// </summary>
public sealed class QNO_TQ_BAEKRYOUNG_15() : BasicQuest("QNO_TQ_BAEKRYOUNG_15"), IQuestCreateInstance, IQuestEnterInstance
{
    private static readonly string[] AnswerProgress = ["SN_TALK_QNO_TQ_BAEKRYEONG_15_03"];
    private static readonly string[] Answer11 = ["SN_TALK_QNO_TQ_BAEKRYEONG_15_12"];

    /// <summary>The handlers of the RTTI namespace QNO_TQ_BAEKRYOUNG_15 (its globals 0xC676C8 / 0xC82740).</summary>
    public HandlerNs Ns { get; } = new();

    /// <summary>
    /// The namespace QNO_TQ_BAEKRYOUNG_15 (QNO_TQ_BAEKRYOUNG_16.h): OnInstanceInvitaionAnswered
    /// (0x8E8E40, Q003), OnLeaveWorld (0x8E9210, Q024), OnSetupQuest (0x8E9850,
    /// QUEST_ON_SETUP_INSTANCE), OnEnterWorld (0x8E92C0, QUEST_ON_ENTER_WORLD_SCRIPT with
    /// OnAfterActivated), OnUpdate (0x8E8EA0), the folded OnAfterActivated
    /// (COnInstanceInvitaionAnswered) and OnEventZoneEntered (ReturnConst_3).
    /// </summary>
    public sealed class HandlerNs() : QuestNamespace("QNO_TQ_BAEKRYOUNG_15")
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
    /// QNO_TQ_BAEKRYOUNG_15::OnUpdate::vf01 (0x8E8EA0). {player}: 2 without one, in another world
    /// or before the layer set-up. The ticks since _LastTime go to _ElapsedTime. Step 0: the player
    /// enters the script mode (slot 196: "QNO_TQ_BAEKRYOUNG_15", 202; the result is not used),
    /// _Step 1. Step 1: while the body mode (slot 64) is 2 nothing (0, no end check); else at 202 s
    /// step 2. Step 2: the player's quest closed (CloseScriptInstanceQuest; without quest data
    /// nothing), QNO_TQ_BAEKRYOUNG_16 offered (PrepareQuestData 1: RaiseEvent 16, 5, 0, the player)
    /// and step 3. Then the end check: a user with no achievement count ends it (0) while its
    /// status is 1, else it leaves; when none ended it the handler unlinks itself (the world is not
    /// closed). 0.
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
                pc.EnterScriptMode("QNO_TQ_BAEKRYOUNG_15", 202);
                SetLayer64(pc, "Step", 1);
            }
            else if (dwStep == 1)
            {
                if (pc.BodyMode == 2)
                    return 0;
                if (dwElapsed >= 202000)
                    SetLayer(pc, "Step", 2);
            }
            else if (dwStep == 2)
            {
                if (pc.GetQuestData(Ns.QuestID) is { } entry)
                {
                    HelpersTQA.CloseScriptInstanceQuest(Game, pc, entry, Ns.QuestID);
                    uint dwNext = Server.GetQuestIDByCodeName("QNO_TQ_BAEKRYOUNG_16");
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
                if (byStatus == 1)
                    return 0;
                user.LeaveWorldReq(Game);
            }
            Unlink();
            return 0;
        }
    }

    /// <summary>
    /// vf55 (0x8E9BB0). The stores in the binary's order: the instance world
    /// INS_QNO_TQ_BAEKRYEONG_15 (type 1; else the set-up ends with 0) to +0x570 and the namespace's
    /// instance world, the OnSetupQuest handler (global event 17), one dialog mission (kind 6) at
    /// NPC_CH_SINMU and the texts; 1 when the reward loaded.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
            return HelpersTQA.NoSetupBlocks(CodeName);
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_TQ_BAEKRYOUNG_14");
        cond.Flags |= 1;
        cond.PartyLevel = 98;
        cond.MinLevel = 88;
        cond.TimerKind = 2;
        npcList.Flags |= 1;
        npcList.Count = 2;
        npcList.Npcs[0] = "NPC_CH_GENARAL_SP";
        npcList.Npcs[1] = "NPC_CH_SINMU";
        By56C = 1;
        if (HelpersTQA.FindGameWorld(game, "INS_QNO_TQ_BAEKRYEONG_15") is not { Type: 1 } world)
            return 0;
        Value570 = unchecked((ushort)world.ID);
        Value570Set = 1;
        game.Worlds.GlobalEventHandlers.AddBeforeHandler(17, new OnSetupInstanceHandler(game, Ns), HandlerLinks);
        Ns.InstanceWorldID = unchecked((ushort)world.ID);
        Ns.InstanceRegionID = 1;
        MissionNpcs.Add("NPC_CH_SINMU");
        Npcs2.Add("NPC_CH_GENARAL_SP");
        RewardChoices = 1;
        QuestMission6 dialog = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            NpcCodeName = "NPC_CH_SINMU",
            Contents = "SN_CON_QNO_TQ_BAEKRYOUNG_15_01",
        };
        Missions.Add(dialog);
        TalkMenuTitles[0] = "SN_NPC_CH_GENARAL_SP_QS";
        TalkMenuTitles[1] = "SN_NPC_CH_SINMU_QS";
        TalkProgress = "SN_TALK_QNO_TQ_BAEKRYEONG_15_01";
        TalkAccept = "SN_TALK_QNO_TQ_BAEKRYEONG_15_02";
        TalkNoReward = "SN_TALK_QNO_TQ_BAEKRYEONG_15_16";
        TalkReward = "SN_TALK_QNO_TQ_BAEKRYEONG_15_09";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }

    /// <summary>
    /// Slot 22 (vf22 0x8E9F20; from the asm). Handler 0; the quest data is asked and not read. Kind
    /// 0: status 4 the progress page 1 (two answers); running "_36" with the answer "_03" (page 0;
    /// HasReward is asked and both branches show the same); status 2 the reward text with REWARD
    /// (page 3). Kind 1: the spots. Kind 2, status 4: page 1 (page 2) with the answer 5 prepares
    /// the quest data and starts the quest with the accept text, another answer the no-reward text;
    /// page 2 closes and updates the spots. Kind 2 otherwise, by page: 0 (page 2) closes the menu,
    /// saves the position as the last teleport position and raises the instance (slot 104); 2 only
    /// closes; 3 pays (step 1, slot 65 with 1; the logs as in the item quests); 20 "_11" with "_12"
    /// (page 30); 30 the reward window "_13" (page 3); 0, 3 and the other pages then close the
    /// menu, send COMMON_END after a pay (m_dw48C) and update the spots.
    /// </summary>
    /// <remarks>Without a player: 0.</remarks>
    public override int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (Ready == 0)
            return 0;
        if (other is not PlayerCharacter pc)
            return 0;
        QuestMenuContext menu = pc.Menu;
        pc.GetQuestData(ID);
        if (nKind == 0)
        {
            if (pc.GetQuestStatus(ID) == 4)
            {
                menu.Page = 1;
                return QuestScriptUtil.ShowMenu(pc, this, TalkProgress, 1, 2, NpcHandlers01[0]);
            }
            if (pc.GetQuestStatus(ID) == 1 || pc.GetQuestStatus(ID) == 7 || pc.GetQuestStatus(ID) == 8)
            {
                HasReward(game, pc);
                menu.Page = 0;
                return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_TQ_BAEKRYEONG_15_36", AnswerProgress, 1, NpcHandlers01[0]);
            }
            byte byStatus = pc.GetQuestStatus(ID);
            if (byStatus != 2)
                return byStatus;
            menu.Page = 3;
            return QuestScriptUtil.ShowMenu(pc, this, TalkReward, 5, 1, NpcHandlers01[0]);
        }
        if (nKind == 1)
            return UpdateSpots(game, pc, obj);
        if (nKind != 2)
            return nKind - 2;
        if (pc.GetQuestStatus(ID) == 4)
        {
            if (menu.Page == 1)
            {
                int nAnswer = unchecked((int)menu.Response) - 5;
                menu.Page = 2;
                if (nAnswer != 0)
                    return QuestScriptUtil.ShowMenu(pc, this, TalkNoReward, 0, 1, NpcHandlers01[0]);
                int nResult = pc.PrepareQuestData(game, ID);
                if (nResult != 1)
                    return nResult;
                StartQuest(game, pc);
                return QuestScriptUtil.ShowMenu(pc, this, TalkAccept, 0, 1, NpcHandlers01[0]);
            }
            if (menu.Page != 2)
                return unchecked((int)(menu.Page - 2));
            pc.TerminateMenu(game);
            return UpdateSpots(game, pc, obj);
        }
        bool bPaid = false;
        switch (menu.Page)
        {
            case 0:
                menu.Page = 2;
                pc.TerminateMenu(game);
                pc.SaveCurPosAsLastTelPosition(game.Worlds);
                EnterInstance(game, pc);
                break;
            case 2:
                pc.TerminateMenu(game);
                return 0;
            case 3:
                if (pc.GetQuestData(ID) is { } entry)
                {
                    new BasicQuestData(entry.Data).PayStep = 1;
                    pc.SaveQuestNow(game, ID);
                    if (PayQuest(game, pc, obj, 1) != 0)
                        bPaid = true;
                    else
                        HelpersTQA.LogPayFailed(game, this, pc);
                }
                else
                {
                    HelpersTQA.LogNoQuestData(game, this, pc);
                }
                break;
            case 20:
                menu.Page = 30;
                return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_TQ_BAEKRYEONG_15_11", Answer11, 1, NpcHandlers01[0]);
            case 30:
                menu.Page = 3;
                return pc.ShowRewardWindow(ID, 4, "SN_TALK_QNO_TQ_BAEKRYEONG_15_13", NpcHandlers01[0]);
        }
        pc.TerminateMenu(game);
        if (bPaid && Dw48C != 0)
            pc.SendQuestEventMessage("SN_TALK_COMMON_END");
        return UpdateSpots(game, pc, obj);
    }

    /// <summary>Slot 29 (sub_8FA980, folded; QNO_EU_HWAN_1_1.cpp): QuestScript::ResetDialogQuest without an item.</summary>
    public override int OnEvent08(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? QuestScriptUtil.ResetDialogQuest(game, this, pc, null) : 0;

    /// <summary>Slot 43 (sub_8E3FB0, folded; QNO_TQ_BAEKRYOUNG_10.cpp): QuestScript::KeepEvent26Value.</summary>
    public override int OnEvent26(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? QuestScriptUtil.KeepEvent26Value(game, this, pc, other) : 0;

    /// <summary>Slot 103 (vf103 0x8EA390, group Q044): QuestScript::CreateInstanceUnchecked, 5 minutes (the BOOL as 1 / 0).</summary>
    public int CreateInstance(Game game, PlayerCharacter pc) =>
        QuestScriptUtil.CreateInstanceUnchecked(game, this, pc, 300000) ? 1 : 0;

    /// <summary>Slot 104 (sub_902360, folded; QNO_CH_HWAN_2_1.cpp): QuestScript::RaiseInstance (slot 103).</summary>
    public int EnterInstance(Game game, PlayerCharacter pc) => QuestScriptUtil.RaiseInstance(game, this, pc);
}
