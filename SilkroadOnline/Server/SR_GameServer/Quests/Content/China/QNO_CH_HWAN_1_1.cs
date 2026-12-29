using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Content.Taklamakan;
using JmxVsro.GameServer.Quests.Content.Templates;

namespace JmxVsro.GameServer.Quests.Content.China;

/// <summary>
/// CQNO_CH_HWAN_1_1 (QNO_TQ_BAEKRYOUNG_16.cpp, C132; object g_QNO_CH_HWAN_1_1, dynamic initializer
/// sub_8F2470, template Q001): level 95 (party level 95), Chinese characters (country 0) at
/// NPC_CH_GENARAL: the soldier MOB_QT_CH_SOLDIER_01_1 killed in the job instance INS_QNO_CH_HWAN_1_1
/// (12 minutes; timer kind 1). Its script handlers are the namespace QNO_CH_HWAN_1_1.
/// </summary>
public sealed class QNO_CH_HWAN_1_1() : BasicQuest("QNO_CH_HWAN_1_1"), IQuestCreateInstance, IQuestEnterInstance
{
    /// <summary>The handlers of the RTTI namespace QNO_CH_HWAN_1_1 (its globals 0xC676D0 / 0xC8274C).</summary>
    public HandlerNs Ns { get; } = new();

    /// <summary>
    /// The namespace QNO_CH_HWAN_1_1 (QNO_TQ_BAEKRYOUNG_16.h): OnInstanceInvitaionAnswered (0x8F0F60,
    /// Q003), OnDeadForSoldier_1_1 (0x8F0FC0, Q025 with MOB_QT_CH_SOLDIER_01_1; both soldiers of
    /// the update), OnSetupQuest (0x8F2130, QUEST_ON_SETUP_INSTANCE_TIME_WORLD), OnEnterWorld
    /// (0x8F1C80, QUEST_ON_ENTER_WORLD_SOLDIER with "ARCHER"), OnUpdate (0x8F1130,
    /// QUEST_ON_UPDATE_HWAN_SOLDIER), OnLeaveWorld (0x8F1BD0, Q008) and OnEventZoneEntered
    /// (ReturnConst_3).
    /// </summary>
    public sealed class HandlerNs() : QuestNamespace("QNO_CH_HWAN_1_1")
    {
        /// <inheritdoc/>
        public override GameEventHandler? NewOnInstanceInvitaionAnswered(Game game) => new OnInstanceInvitationAnsweredHandler(game, this);

        /// <inheritdoc/>
        public override GameEventHandler? NewOnDeadForSoldier(Game game, int nSoldier) =>
            new OnDeadForSoldierHandler(game, this, "MOB_QT_CH_SOLDIER_01_1");

        /// <inheritdoc/>
        public override GameEventHandler? NewOnEnterWorld(Game game) => OnEnterWorldScriptHandler.Soldier(game, this, "ARCHER");

        /// <inheritdoc/>
        public override GameEventHandler? NewOnUpdate(Game game) =>
            new OnUpdateHwanSoldierHandler(game, this,
                new QuestSoldierPlace("MOB_QT_CH_SOLDIER_01_1", 22966, 893.0f, 52.0f, 1087.0f),
                new QuestSoldierPlace("MOB_QT_CH_SOLDIER_01_2", 22966, 893.0f, 52.0f, 1087.0f),
                false, 30000, "SN_TALK_QNO_CH_HWAN_1_1_11", "SN_TALK_QNO_CH_HWAN_1_1_09", "SN_TALK_QNO_CH_HWAN_1_1_08",
                true, true);

        /// <inheritdoc/>
        public override GameEventHandler? NewOnLeaveWorld(Game game) => new OnLeaveWorldHandler(game, this);
    }

    /// <summary>
    /// vf55 (0x8F24E0). The stores in the binary's order; without the instance world (any type)
    /// 0 before the handler and the mission: its ID to +0x570 and the namespace's instance world,
    /// the OnSetupQuest handler (global event 17), one kill mission (MOB_QT_CH_SOLDIER_01_1, +109 1,
    /// +10D[0] 1, +149 1), the texts; 1 when the reward loaded.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
            return HelpersTQA.NoSetupBlocks(CodeName);
        cond.Flags |= 2;
        AchievementLimit = 1;
        cond.Flags |= 1;
        cond.PartyLevel = 95;
        cond.MinLevel = 95;
        cond.TimerKind = 1;
        cond.Flags |= 0x100;
        cond.Country = 0;
        npcList.Flags |= 1;
        npcList.Count = 1;
        npcList.Npcs[0] = "NPC_CH_GENARAL";
        By56C = 1;
        if (HelpersTQA.FindGameWorld(game, "INS_QNO_CH_HWAN_1_1") is not { } world)
            return 0;
        Value570 = unchecked((ushort)world.ID);
        Value570Set = 1;
        game.Worlds.GlobalEventHandlers.AddBeforeHandler(17, new OnSetupInstanceTimeHandler(game, Ns, true), HandlerLinks);
        Ns.InstanceWorldID = unchecked((ushort)world.ID);
        Ns.InstanceRegionID = 1;
        Npcs2.Add("NPC_CH_GENARAL");
        RewardChoices = 1;
        QuestMission2 kill = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Contents = "SN_CON_QNO_CH_HWAN_1_1",
            MonsterCount = 1,
            Dw109 = 1,
            Dw149 = 1,
            Index = 0,
        };
        kill.Monsters[0] = "MOB_QT_CH_SOLDIER_01_1";
        kill.B10D[0] = 1;
        Missions.Add(kill);
        TalkMenuTitle = "SN_NPC_CH_GENARAL_QS";
        TalkProgress = "SN_TALK_QNO_CH_HWAN_1_1_01";
        TalkAccept = "SN_TALK_QNO_CH_HWAN_1_1_02";
        TalkNoReward = "SN_TALK_QNO_CH_HWAN_1_1_03";
        TalkCannot = "SN_TALK_QNO_CH_HWAN_1_1_04";
        TalkReward = "SN_TALK_QNO_CH_HWAN_1_1_07";
        ChatComplete = "SN_TALK_QNO_CH_HWAN_1_1_09";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }

    /// <summary>Slot 22 (vf22 0x8F27E0, group Q088): QuestScript::HwanItemTalk without an item, the cannot answer "_05". Without a player: 0.</summary>
    public override int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        other is PlayerCharacter pc
            ? QuestScriptUtil.HwanItemTalk(game, this, obj, nKind, pc, null, 0, "SN_TALK_QNO_CH_HWAN_1_1_05")
            : 0;

    /// <summary>Slot 103 (vf103 0x8F2BA0, group Q026): QuestScript::CreateJobInstance, 12 minutes, "_10" (the BOOL as 1 / 0).</summary>
    public int CreateInstance(Game game, PlayerCharacter pc) =>
        QuestScriptUtil.CreateJobInstance(game, this, pc, 720000, "SN_TALK_QNO_CH_HWAN_1_1_10") ? 1 : 0;

    /// <summary>Slot 104 (sub_902360, folded; QNO_CH_HWAN_2_1.cpp): QuestScript::RaiseInstance (slot 103).</summary>
    public int EnterInstance(Game game, PlayerCharacter pc) => QuestScriptUtil.RaiseInstance(game, this, pc);

    /// <summary>Slot 29 (sub_8FA980, folded; QNO_EU_HWAN_1_1.cpp): QuestScript::ResetDialogQuest without an item.</summary>
    public override int OnEvent08(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? QuestScriptUtil.ResetDialogQuest(game, this, pc, null) : 0;

    /// <summary>Slot 32 (sub_90B300, folded; QNO_EU_HWAN_2_5.cpp): QuestScript::CountDownInWorld.</summary>
    public override int OnEvent14(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? QuestScriptUtil.CountDownInWorld(game, this, pc) : 0;

    /// <summary>Slot 42 (sub_908350, folded; QNO_EU_HWAN_2_1.cpp): QuestScript::ResendInstanceTime.</summary>
    public override int OnEvent30(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? QuestScriptUtil.ResendInstanceTime(game, this, pc) : 0;

    /// <summary>Slot 43 (sub_8E3FB0, folded; QNO_TQ_BAEKRYOUNG_10.cpp): QuestScript::KeepEvent26Value.</summary>
    public override int OnEvent26(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? QuestScriptUtil.KeepEvent26Value(game, this, pc, other) : 0;
}
