using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Content.Templates;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Taklamakan;

/// <summary>
/// CQNO_TQ_BAEKRYOUNG_10 (QNO_TQ_BAEKRYOUNG_10.cpp, C133; object g_QNO_TQ_BAEKRYOUNG_10 0xD54000,
/// dynamic initializer sub_8E3BE0, template Q001): after QNO_TQ_BAEKRYOUNG_9 (level 88, party level
/// 98) at NPC_CH_GENARAL_SP; a dialog mission at NPC_CH_SINMU; an instance quest
/// (INS_QNO_TQ_BAEKRYEONG_10, 45 s). The handlers of the RTTI namespace QNO_TQ_BAEKRYEOUNG_10
/// (sic; the code name looked up is QNO_TQ_BAEKRYOUNG_10) are <see cref="HandlerNs"/>.
/// </summary>
public sealed class QNO_TQ_BAEKRYOUNG_10() : BasicQuest("QNO_TQ_BAEKRYOUNG_10"), IQuestCreateInstance
{
    private static readonly string[] AnswersReward = ["SN_TALK_QNO_TQ_BAEKRYEONG_10_10"];
    private static readonly string[] AnswersNoReward = ["SN_TALK_QNO_TQ_BAEKRYEONG_10_03"];
    private static readonly string[] AnswersPage20 = ["SN_TALK_QNO_TQ_BAEKRYEONG_10_12"];

    /// <summary>
    /// The namespace QNO_TQ_BAEKRYEOUNG_10 (g_dwQuestID 0xC82734, g_InstanceWorld 0xC676BC):
    /// OnSetupQuest QUEST_ON_SETUP_INSTANCE_NAMED (0x8E38F0), OnEnterWorld
    /// QUEST_ON_ENTER_WORLD_SCRIPT without an extra handler (0x8E3470), OnLeaveWorld
    /// QUEST_ON_LEAVE_WORLD_STEP (0x8E33C0, Q024), OnInstanceInvitaionAnswered Q003 (0x8E3070),
    /// OnUpdate <see cref="OnUpdate"/> (0x8E30D0), OnEventZoneEntered COnEventZoneEntered.
    /// </summary>
    internal sealed class HandlerNs() : QuestNamespace("QNO_TQ_BAEKRYEOUNG_10", "QNO_TQ_BAEKRYOUNG_10")
    {
        /// <inheritdoc/>
        public override GameEventHandler? NewOnEnterWorld(Game game) => OnEnterWorldScriptHandler.Script(game, this, false);

        /// <inheritdoc/>
        public override GameEventHandler? NewOnLeaveWorld(Game game) => new OnLeaveWorldStepHandler(game, this);

        /// <inheritdoc/>
        public override GameEventHandler? NewOnInstanceInvitaionAnswered(Game game) => new OnInstanceInvitationAnsweredHandler(game, this);

        /// <inheritdoc/>
        public override GameEventHandler? NewOnUpdate(Game game) => new OnUpdate(game, this);
    }

    /// <summary>
    /// QNO_TQ_BAEKRYEOUNG_10::OnUpdate::Handle (0x8E30D0, C138; the layer handler of event 19):
    /// {player}: 2 without one, in another world or before the layer set-up. The ticks since
    /// _LastTime go to _ElapsedTime. Step 0: the player enters the script mode (slot 196:
    /// "QNO_TQ_BAEKRYOUNG_10", 39) and _Step 1. Step 1: while the body mode is 2 nothing (0); else
    /// after 39 s step 2. Step 2: every user's quest data gets m_bStarted 2 and the mission mask
    /// 0, is saved and the user leaves (no quest data: an assert, the user leaves and 2); the world
    /// is closed (slot 30). Then the end check: a user with no achievement count of the quest ends
    /// it (0) while its status is 1, else it leaves; when none ended it the world is closed and the
    /// handler unlinks itself. 0.
    /// </summary>
    /// <remarks>In the binary _Step 1 is an 8-byte value with an unwritten high DWORD (0 here).</remarks>
    internal sealed class OnUpdate(Game game, QuestNamespace ns) : QuestNsHandler(game, ns)
    {
        /// <inheritdoc/>
        public override int Handle(GameEventArg arg)
        {
            if (arg.ReadObject() is not PlayerCharacter pc)
                return 2;
            if (pc.WorldID != Ns.InstanceWorldID)
                return 2;
            if (GetLayer(pc, "Initialized") == 0)
                return 2;
            uint dwQuestID = Ns.QuestID;
            uint dwElapsed = unchecked(GetLayer(pc, "ElapsedTime") + Server.GetTick() - GetLayer(pc, "LastTime"));
            SetLayer(pc, "ElapsedTime", dwElapsed);
            SetLayer(pc, "LastTime", Server.GetTick());
            uint dwStep = GetLayer(pc, "Step");
            if (dwStep == 0)
            {
                pc.EnterScriptMode("QNO_TQ_BAEKRYOUNG_10", 39);
                SetLayer64(pc, "Step", 1);
            }
            else if (dwStep == 1)
            {
                if (pc.BodyMode == 2)
                    return 0;
                if (dwElapsed >= 39000)
                    SetLayer(pc, "Step", 2);
            }
            else if (dwStep == 2)
            {
                foreach (PlayerCharacter user in Users(pc))
                {
                    if (user.GetQuestData(dwQuestID) is not { } entry)
                    {
                        Diagnostics.AssertFail("QNO_TQ_BAEKRYEOUNG_10::OnUpdate: no quest data");
                        user.LeaveWorldReq(Game);
                        return 2;
                    }
                    BasicQuestData data = new(entry.Data);
                    data.Started = 2;
                    data.MissionMask = 0;
                    user.SaveQuestNow(Game, dwQuestID);
                    user.LeaveWorldReq(Game);
                }
                CloseInstanceWorld(pc);
            }
            foreach (PlayerCharacter user in Users(pc))
            {
                byte byStatus = user.GetQuestStatus(dwQuestID);
                if (user.GetQuestAchievementCount(dwQuestID) != 0)
                    continue;
                if (byStatus == 1)
                    return 0;
                user.LeaveWorldReq(Game);
            }
            CloseInstanceWorld(pc);
            Unlink();
            return 0;
        }
    }

    /// <summary>The handlers of the namespace.</summary>
    internal HandlerNs Ns { get; } = new();

    /// <summary>
    /// vf55 (0x8E3C50; C133: CQNO_TQ_BAEKRYOUNG_13's set-up with a dialog mission at NPC_CH_SINMU):
    /// the stores in the binary's order; without the instance world (or one not of type 1) 0
    /// before the handler and the mission.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
            return HelpersTQB.NoSetupBlocks(this);
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_TQ_BAEKRYOUNG_9");
        cond.Flags |= 1;
        cond.PartyLevel = 98;
        cond.MinLevel = 88;
        cond.TimerKind = 2;
        npcList.Flags |= 1;
        npcList.Count = 2;
        npcList.Npcs[0] = "NPC_CH_GENARAL_SP";
        npcList.Npcs[1] = "NPC_CH_SINMU";
        By56C = 1;
        if (HelpersTQB.FindInstanceWorld(game, "INS_QNO_TQ_BAEKRYEONG_10", true) is not { } world)
            return 0;
        HelpersTQB.RegisterInstance(game, this, Ns, world, new OnSetupInstanceHandler(game, Ns));
        MissionNpcs.Add("NPC_CH_SINMU");
        Npcs2.Add("NPC_CH_GENARAL_SP");
        RewardChoices = 1;
        QuestMission6 dialog = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            NpcCodeName = "NPC_CH_SINMU",
            Contents = "SN_CON_QNO_TQ_BAEKRYOUNG_10_01",
        };
        Missions.Add(dialog);
        TalkMenuTitles[0] = "SN_NPC_CH_GENARAL_SP_QS";
        TalkMenuTitles[1] = "SN_NPC_CH_SINMU_QS";
        TalkProgress = "SN_TALK_QNO_TQ_BAEKRYEONG_10_01";
        TalkAccept = "SN_TALK_QNO_TQ_BAEKRYEONG_10_02";
        TalkNoReward = "SN_TALK_QNO_TQ_BAEKRYEONG_10_04";
        TalkReward = "SN_TALK_QNO_TQ_BAEKRYEONG_10_09";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }

    /// <summary>
    /// vf22 (0x8E4000; the NPC, the player last). Every page uses handler 0 (NPC_CH_GENARAL_SP).
    /// Kind 0: status 4 page 1 (the progress text, answers 1 / 2); running with a reward the
    /// reward text with the answer "_10" (page 20), without one "_15" with the answer "_03" (page
    /// 0); status 2 the reward window (page 3). Kind 1: the spots. Kind 2, status 4: page 1
    /// accepts (answer 5: the quest started and the accept text; another answer the "no reward"
    /// text), page 2 closes. Kind 2 otherwise: page 0 (answer 5: the menu closed, the position
    /// saved as the last teleport position and the instance entered (slot 104); else closed), page
    /// 2 closes (no spots, 0), page 3 pays, page 20 shows "_11" with the answer "_12" (page 30),
    /// page 30 the reward window "_13" (page 3); then the menu closed, COMMON_END after a pay, and
    /// the spots.
    /// </summary>
    public override int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (Ready == 0 || other is not PlayerCharacter pc)
            return 0;
        QuestMenuContext menu = pc.Menu;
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
                if (HasReward(game, pc) != 0)
                {
                    menu.Page = 20;
                    return QuestScriptUtil.ShowMenu(pc, ID, TalkReward, AnswersReward, 1, handler);
                }
                menu.Page = 0;
                return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_TQ_BAEKRYEONG_10_15", AnswersNoReward, 1, handler);
            }
            byte byStatus = pc.GetQuestStatus(ID);
            if (byStatus != 2)
                return byStatus;
            menu.Page = 3;
            return pc.ShowRewardWindow(ID, 4, TalkReward ?? string.Empty, handler);
        }
        if (nKind == 1)
            return UpdateSpots(game, pc, obj);
        if (nKind != 2)
            return nKind - 2;
        if (pc.GetQuestStatus(ID) == 4)
        {
            if (menu.Page != 1)
            {
                if (menu.Page != 2)
                    return unchecked((int)(menu.Page - 2));
                pc.TerminateMenu(game);
                return UpdateSpots(game, pc, obj);
            }
            uint dwResponse = menu.Response;
            menu.Page = 2;
            if (dwResponse != 5)
                return QuestScriptUtil.ShowMenu(pc, this, TalkNoReward, 0, 1, handler);
            int nPrepared = pc.PrepareQuestData(game, ID);
            if (nPrepared != 1)
                return nPrepared;
            StartQuest(game, pc);
            return QuestScriptUtil.ShowMenu(pc, this, TalkAccept, 0, 1, handler);
        }
        bool bPaid = false;
        switch (menu.Page)
        {
            case 0:
            {
                uint dwResponse = menu.Response;
                menu.Page = 2;
                pc.TerminateMenu(game);
                if (dwResponse == 5)
                {
                    pc.SaveCurPosAsLastTelPosition(game.Worlds);
                    EnterInstance(game, pc);
                }
                break;
            }
            case 2:
                pc.TerminateMenu(game);
                return 0;
            case 3:
                bPaid = HelpersTQB.PayPage3(game, this, pc, obj);
                break;
            case 20:
                menu.Page = 30;
                return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_TQ_BAEKRYEONG_10_11", AnswersPage20, 1, handler);
            case 30:
                menu.Page = 3;
                return pc.ShowRewardWindow(ID, 4, "SN_TALK_QNO_TQ_BAEKRYEONG_10_13", handler);
        }
        return HelpersTQB.EndTalk(game, this, pc, obj, bPaid);
    }

    /// <summary>vf103 (0x8E4480, group Q044): QuestScript::CreateInstanceUnchecked, 45 s.</summary>
    public int CreateInstance(Game game, PlayerCharacter pc) =>
        QuestScriptUtil.CreateInstanceUnchecked(game, this, pc, 45000) ? 1 : 0;

    /// <summary>Slot 104 (sub_902360, folded; QNO_CH_HWAN_2_1.cpp): QuestScript::RaiseInstance.</summary>
    public int EnterInstance(Game game, PlayerCharacter pc) => QuestScriptUtil.RaiseInstance(game, this, pc);

    /// <summary>Slot 29 (sub_8FA980, folded; QNO_EU_HWAN_1_1.cpp): QuestScript::ResetDialogQuest without an item.</summary>
    public override int OnEvent08(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? QuestScriptUtil.ResetDialogQuest(game, this, pc, null) : 0;

    /// <summary>Slot 43 (sub_8E3FB0, folded; this .obj): QuestScript::KeepEvent26Value.</summary>
    public override int OnEvent26(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? QuestScriptUtil.KeepEvent26Value(game, this, pc, other) : 0;
}
