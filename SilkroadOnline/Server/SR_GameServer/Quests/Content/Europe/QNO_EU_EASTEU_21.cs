using System.Numerics;
using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Content.Templates;
using JmxVsro.GameServer.Quests.Engine;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;

namespace JmxVsro.GameServer.Quests.Content.Europe;

/// <summary>
/// CQNO_EU_EASTEU_21 (QNO_EU_EASTEU_21.cpp, C131; object g_QNO_EU_EASTEU_21 0xD42918, dynamic
/// initializer sub_8B4DD0, template Q001): after QNO_EU_EASTEU_20 (level 9, party level 20) at
/// NPC_EU_WITCH; a party instance quest (INS_QNO_EU_EASTEU_21, 21 minutes; the shared party's
/// leader raises ITEM_QNO_EU_EASTEU_21_01 at the gate). One kill of MOB_QT_01_KERBEROS (kind 2) and
/// the key _01 brought back (kind 4); the tomb talk. The handlers of the RTTI namespace
/// QNO_EU_EASTEU_21 are those of <see cref="HandlerNs"/>.
/// </summary>
public sealed class QNO_EU_EASTEU_21() : BasicQuest("QNO_EU_EASTEU_21"), IQuestCreateInstance
{
    private const string Key = "ITEM_QNO_EU_EASTEU_21_01";
    private const string Kerberos = "MOB_QT_01_KERBEROS";

    /// <summary>
    /// s_East21Texts: the talk of the tomb quest shape: the key item is the only item (no use / done
    /// item); the accept gives no items (the mission accept); the pay deletes the key.
    /// </summary>
    private static readonly TombQuestTexts East21Texts = new(
        Key, Key, Key, "SN_TALK_QNO_EU_EASTEU_21_11", "SN_TALK_QNO_EU_EASTEU_21_17",
        "SN_TALK_QNO_EU_EASTEU_21_18", null, null, true, true);

    /// <summary>
    /// The RTTI namespace QNO_EU_EASTEU_21 (0xC82708 g_dwQuestID, 0xC676A4 g_InstanceWorld {1, 1},
    /// set by the setup) and its handlers: OnAfterActivated (0x8B3160, Q007),
    /// OnInstanceInvitaionAnswered (0x8B3040, Q011 party), OnLeaveWorld (0x8B4400, Q022 timer),
    /// OnSetupQuest (0x8B4AE0, QUEST_ON_SETUP_INSTANCE), OnEnterWorld (0x8B44F0,
    /// QUEST_ON_ENTER_WORLD_INSTANCE), OnPartyStatusChanged (sub_8BBB40, folded;
    /// QUEST_PARTY_LEAVE_REQ), OnDead (0x8B3280; QUEST_ON_DEAD_TELEPORT with MOB_QT_01_KERBEROS,
    /// "_15", 1, 0, 0) and OnUpdate (0x8B3910, C138 QUEST_ON_UPDATE_INSTANCE: the state 0 talk "_14"
    /// of "KERBEROS", talks _21 / _16 / _17 / _19, the user bodies QUEST_USER_STATE_LEAVE_TIME /
    /// QUEST_USER_LEAVE_STATE).
    /// </summary>
    private sealed class HandlerNs() : QuestNamespace("QNO_EU_EASTEU_21")
    {
        /// <inheritdoc/>
        public override GameEventHandler? NewOnAfterActivated(Game game) => new OnAfterActivatedHandler(game, this);

        /// <inheritdoc/>
        public override GameEventHandler? NewOnInstanceInvitaionAnswered(Game game) => new OnInstanceInvitationAnsweredPartyHandler(game, this);

        /// <inheritdoc/>
        public override GameEventHandler? NewOnLeaveWorld(Game game) => new OnLeaveWorldTimerHandler(game, this);

        /// <inheritdoc/>
        public override GameEventHandler? NewOnEnterWorld(Game game) => new OnEnterWorldInstanceHandler(game, this, false);

        /// <inheritdoc/>
        public override GameEventHandler? NewOnPartyStatusChanged(Game game) =>
            new OnPartyStatusChangedHandler(game, this, QuestPartyLeave.Request);

        /// <inheritdoc/>
        public override GameEventHandler? NewOnDead(Game game) =>
            new OnDeadTeleportHandler(game, this, Kerberos, "SN_TALK_QNO_EU_EASTEU_21_15", 1, false, false);

        /// <inheritdoc/>
        public override GameEventHandler? NewOnUpdate(Game game) =>
            new OnUpdateInstanceHandler(game, this, Kerberos, "KERBEROS", QuestInstanceState0.Talk, "SN_TALK_QNO_EU_EASTEU_21_14", null, null, true,
                                        "SN_TALK_QNO_EU_EASTEU_21_21", "SN_TALK_QNO_EU_EASTEU_21_16", "SN_TALK_QNO_EU_EASTEU_21_17",
                                        "SN_TALK_QNO_EU_EASTEU_21_19", QuestInstanceUserLeave.StateLeaveTime, QuestInstanceUserLeave.LeaveState);
    }

    private readonly HandlerNs _ns = new();

    /// <summary>
    /// vf55 (0x8B4E40): the stores in the binary's order; without the instance world (or one that is
    /// not of type 1) 0 before the handler and the missions; else m_570 {the world ID, 1},
    /// OnSetupQuest added before event 17, the namespace's instance world {the world ID, 1}, the kill
    /// and NPC missions, the texts and the reward (slot 95 with 1): 1 when it loaded.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("QNO_EU_EASTEU_21::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_EU_EASTEU_20");
        cond.Flags |= 1;
        cond.PartyLevel = 20;
        cond.MinLevel = 9;
        cond.Flags |= 0x10000;
        DivideType = 1;
        RetryAfterDrop = 1;
        cond.TimerKind = 2;
        npcList.Flags |= 1;
        npcList.Count = 1;
        npcList.Npcs[0] = "NPC_EU_WITCH";
        By56C = 1;
        if (game.RefData.FindGameWorldByCodeName("INS_QNO_EU_EASTEU_21") is not { } world || world.Type != 1)
            return 0;
        Value570 = unchecked((ushort)world.ID);
        Value570Set = 1;
        game.Worlds.GlobalEventHandlers.AddBeforeHandler(17, new OnSetupInstanceHandler(game, _ns), HandlerLinks);
        _ns.InstanceWorldID = unchecked((ushort)world.ID);
        _ns.InstanceRegionID = 1;
        Npcs2.Add("NPC_EU_WITCH");
        RewardChoices = 2;
        QuestMission2 kill = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            Contents = "SN_CON_QNO_EU_EASTEU_21",
            MonsterCount = 1,
            Dw149 = 1,
        };
        kill.Monsters[0] = Kerberos;
        Missions.Add(kill);
        QuestMission4 bring = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 1,
            Contents = "SN_CON_QNO_EU_EASTEU_21",
            NpcCodeName = "NPC_EU_WITCH",
            Dw6D = 0,
        };
        bring.Dw19[0] = 1;
        bring.Items[0] = Key;
        bring.Dw19[1] = 1;
        Missions.Add(bring);
        TalkMenuTitle = "SN_NPC_EU_WITCH_QS";
        TalkProgress = "SN_TALK_QNO_EU_EASTEU_21_01";
        TalkAccept = "SN_TALK_QNO_EU_EASTEU_21_02";
        TalkNoReward = "SN_TALK_QNO_EU_EASTEU_21_03";
        TalkCannot = "SN_TALK_QNO_EU_EASTEU_21_04";
        TalkFail = "SN_TALK_QNO_EU_EASTEU_21_05";
        TalkReward = "SN_TALK_QNO_EU_EASTEU_21_06";
        ChatDeliver = "SN_TALK_QNO_EU_EASTEU_21_07";
        ChatComplete = "SN_TALK_QNO_EU_EASTEU_21_18";
        TalkParty = "SN_TALK_QNO_EU_EASTEU_21_20";
        return LoadReward(game, ID, 1) != 0 ? 1 : 0;
    }

    /// <summary>
    /// vf24 (0x8B5220; the player, event, kind, the monster; group with CQNO_TQ_GENERALORDER_4's
    /// 0x8D5150): with quest data the result info cleared; in a valid party (slot 90) the kill
    /// missions (kind 2): a counted kill marks the missions (m_byMissionMask 100, saved), completes
    /// the quest (slot 69), updates the result of mission kind 4 and removes _01. 0 without quest
    /// data or party, else 1.
    /// </summary>
    /// <remarks>The original returns the handler vector's address (the loop's end test) after the loop.</remarks>
    public override int OnEvent04(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (obj is not PlayerCharacter pc || pc.GetQuestData(ID) is not { } entry)
            return 0;
        pc.SetEventResultInfo(ID, 0, 0);
        if (CheckParty(game, pc) == 0)
            return 0;
        for (int nMission = 0; nMission < MissionHandlerList.Count; ++nMission)
        {
            QuestMission mission = Missions[nMission];
            if (mission.Kind != QuestMissionKind.KillMonster)
                continue;
            if (MissionHandlerList[nMission].OnEvent(game, mission, pc, nEvent, nKind, other) == 0)
                continue;
            new BasicQuestData(entry.Data).MissionMask = 100;
            pc.SaveQuestNow(game, ID);
            CheckComplete(game, pc, 0, 1, null, 0);
            UpdateMissionResult(game, pc, 4, mission.Index, 1);
            QuestTemplates.RemoveItems(game, pc, Key);
        }
        return 1;
    }

    /// <summary>vf22 (0x8B53D0): QuestScript::TombTalk with the mission accept and the key deleted by the pay.</summary>
    public override int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        other is PlayerCharacter pc ? QuestScriptUtil.TombTalk(game, this, obj, nKind, pc, East21Texts) : 0;

    /// <summary>
    /// vf103 (0x8B5A70, group Q042 with CQNO_EU_IVY_3 / CQNO_CA_GORIA_7): QuestScript::
    /// CreatePartyInstance, 21 minutes, "_22" when full; a member without an earlier run needs _01.
    /// The binary returns a char (1 / 0 here).
    /// </summary>
    public int CreateInstance(Game game, PlayerCharacter pc) =>
        QuestScriptUtil.CreatePartyInstance(game, this, pc, 1260000, "SN_TALK_QNO_EU_EASTEU_21_22", Key, false) ? 1 : 0;

    /// <summary>
    /// vf01 (0x8B5D40; the player, the item): _01 used with quest data, in progress, not teleporting,
    /// in the default world (1): within 600 of the gate (region 24902, 886 / 854 / 8; else "_10"), in
    /// a shared party (else "_08"), the party leader (else "_09") opens the instance (slot 103, its
    /// result not read; no party information: nothing). Always false.
    /// </summary>
    public override bool CheckRaise(Game game, PlayerCharacter pc, InventoryItem item)
    {
        if (QuestServer.CompareText(Key, CodeNameOf(item) ?? string.Empty) != 0)
            return false;
        if (pc.GetQuestData(ID) == null || !QuestScriptUtil.IsInProgress(pc, ID) || pc.TeleportState != 0)
            return false;
        if (pc.WorldID != 1)
            return false;
        NavPlace placePlayer = QuestScriptUtil.ClearPlace();
        GetObjPlace(game, pc, ref placePlayer);
        NavPlace placeGate = new(new RegionId(24902), new Vector3(886.0f, 854.0f, 8.0f));
        if (!QuestServer.IsInRange(placePlayer, placeGate, 600))
        {
            pc.SendQuestEventMessage("SN_TALK_QNO_EU_EASTEU_21_10");
            return false;
        }
        if (IsInSharedParty(game, pc) == 0)
        {
            pc.SendQuestEventMessage("SN_TALK_QNO_EU_EASTEU_21_08");
            return false;
        }
        if (pc.GetPartyType(out _, out uint dwMasterJID))
        {
            if (dwMasterJID != pc.JID)
            {
                pc.SendQuestEventMessage("SN_TALK_QNO_EU_EASTEU_21_09");
                return false;
            }
            CreateInstance(game, pc);
        }
        return false;
    }

    /// <summary>Slot 23 (sub_8B5F90, folded with CQNO_TQ_ORNAMENT_4 / CQNO_EU_IVY_3 / ...): QuestScript::StampDayThenEvent05.</summary>
    public override int OnEvent05(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        QuestScriptUtil.StampDayThenEvent05(game, this, obj, nEvent, nKind, other, base.OnEvent05);

    /// <summary>Slot 43 (sub_8E3FB0, folded; QNO_TQ_BAEKRYOUNG_10.cpp): QuestScript::KeepEvent26Value.</summary>
    public override int OnEvent26(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? QuestScriptUtil.KeepEvent26Value(game, this, pc, other) : 0;
}
