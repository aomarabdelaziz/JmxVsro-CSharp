using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;

namespace JmxVsro.GameServer.Quests.Content.Templates;

// The small handler shapes of QuestTemplates.h: the instance invitation, the catch-item handlers
// (C137 / C139), the leave world, after activated and party status shapes, the OnSetupQuest
// shapes and the OnEnterWorld shapes. Each class is named for its macro; the NS of the macro is
// the QuestNamespace the handler is made with.

/// <summary>
/// Q003 (QUEST_ON_INSTANCE_INVITATION_ANSWERED, 13 copies): OnInstanceInvitaionAnswered::Handle:
/// the arguments {object, world / layer} (the world 1 when the argument has none); 2 when the
/// world is not the quest's instance world, else 0.
/// </summary>
public sealed class OnInstanceInvitationAnsweredHandler(Game game, QuestNamespace ns) : QuestNsHandler(game, ns)
{
    /// <inheritdoc/>
    public override int Handle(GameEventArg arg)
    {
        arg.ReadObject();
        uint dwPos = arg.ReadUInt32(0x00010001);
        return (ushort)dwPos != Ns.InstanceWorldID ? 2 : 0;
    }
}

/// <summary>
/// Q011 (QUEST_ON_INSTANCE_INVITATION_ANSWERED_PARTY, 6 copies): OnInstanceInvitaionAnswered::Handle
/// of the party instance quests: {player, world / layer}: 2 when the world is not the quest's
/// instance world; 0 when the player is in a shared party (slot 76, bits 1 and 2), else
/// UIIT_MSG_QUEST_INS_CONDITION and 3.
/// </summary>
public sealed class OnInstanceInvitationAnsweredPartyHandler(Game game, QuestNamespace ns) : QuestNsHandler(game, ns)
{
    /// <inheritdoc/>
    public override int Handle(GameEventArg arg)
    {
        PlayerCharacter? pc = arg.ReadObject() as PlayerCharacter;
        uint dwPos = arg.ReadUInt32(0x00010001);
        if ((ushort)dwPos != Ns.InstanceWorldID)
            return 2;
        if (pc == null)
            return 2;
        if (InSharedParty(pc))
            return 0;
        pc.SendQuestEventMessage("UIIT_MSG_QUEST_INS_CONDITION");
        return 3;
    }
}

/// <summary>
/// C137 QUEST_ON_SETUP_PRE_USE_ITEM (OnSetupQuest::Handle, event 17; the catch-item quests
/// QNO_EU_EASTEU_14_1, QNO_EU_GENERAL_1, QNO_EU_IVY_1 and, C139, QNO_CH_HWAN_1_4_1 /
/// QNO_EU_HWAN_1_4_1): {player, quest ID}: the quest's ID looked up once (with NS::g_pQuestServer,
/// <see cref="QuestNamespace.Server"/>); another quest: 2. Else the namespace's OnPreUseItem
/// (kind 0, event 12, no list) is added to the player's handlers. 0.
/// </summary>
/// <remarks>The player's handler table always exists here (the original asserts without one and goes on with NULL).</remarks>
public sealed class OnSetupPreUseItemHandler(Game game, QuestNamespace ns) : QuestNsHandler(game, ns)
{
    /// <inheritdoc/>
    public override int Handle(GameEventArg arg)
    {
        GameObject? player = arg.ReadObject() as GameObject;
        uint dwQuestID = arg.ReadUInt32();
        if (Ns.LookUpQuestID(Ns.Server) != dwQuestID)
            return 2;
        if (player == null)
            return 2;
        if (Ns.NewOnPreUseItem(Game) is { } handler)
            player.EventHandlers.AddHandler(GameEvents.KindBefore, GameEvents.UseItem, handler);
        return 0;
    }
}

/// <summary>
/// C137 QUEST_ON_ABORT_PRE_USE_ITEM (two items) and C139 QUEST_ON_ABORT_PRE_USE_ITEM3 (Q097, three
/// items): OnAbortQuest::Handle (event 18): {player, quest ID}: the quest's ID looked up once (with
/// NS::g_pQuestServer); another quest: 2. Else the event 12 handler leaves this handler's list
/// (CEventHandlerLinks::UnlinkEvent12) and every stack of each item is removed (in order). 0.
/// </summary>
/// <param name="game">The game.</param>
/// <param name="ns">The quest's namespace.</param>
/// <param name="items">Item1, Item2 (and Item3).</param>
public sealed class OnAbortPreUseItemHandler(Game game, QuestNamespace ns, params string[] items) : QuestNsHandler(game, ns)
{
    /// <inheritdoc/>
    public override int Handle(GameEventArg arg)
    {
        PlayerCharacter? pc = arg.ReadObject() as PlayerCharacter;
        uint dwQuestID = arg.ReadUInt32();
        if (Ns.LookUpQuestID(Ns.Server) != dwQuestID)
            return 2;
        if (pc == null)
            return 2;
        List?.UnlinkEvent12();
        foreach (string item in items)
            QuestTemplates.RemoveItems(Game, pc, item);
        return 0;
    }
}

/// <summary>
/// C137 QUEST_ON_PRE_USE_ITEM (OnPreUseItem::Handle, event 12): {player, item}: 2 before the
/// quest's ID is known. Only the item <c>item</c> of a player with quest data (else 0): without a
/// free slot <c>noSlotText</c>, with a <c>held</c> already <c>heldText</c>: 3; else 2.
/// </summary>
public sealed class OnPreUseItemHandler(Game game, QuestNamespace ns, string item, string noSlotText, string held,
                                        string heldText) : QuestNsHandler(game, ns)
{
    /// <inheritdoc/>
    public override int Handle(GameEventArg arg)
    {
        if (Ns.QuestID == 0)
            return 2;
        PlayerCharacter? pc = arg.ReadObject() as PlayerCharacter;
        object? itemObj = arg.ReadObject();
        if (QuestServerCompare(item, itemObj) != 0)
            return 0;
        if (pc == null || pc.GetQuestData(Ns.QuestID) == null)
            return 0;
        if (pc.FindEmptySlotNum(0, out _) == 0)
        {
            pc.SendQuestEventMessage(noSlotText);
            return 3;
        }
        if (pc.InquireSameItem(Game, 0, held, 2, -1, true) != 0)
        {
            pc.SendQuestEventMessage(heldText);
            return 3;
        }
        return 2;
    }

    /// <summary>NS::g_pQuestServer-&gt;CompareText(Item, pItem-&gt;GetCodeName()).</summary>
    internal static int QuestServerCompare(string item, object? itemObj) =>
        Engine.QuestServer.CompareText(item, Basic.BasicQuest.CodeNameOf(itemObj) ?? string.Empty);
}

/// <summary>
/// C139 QUEST_ON_PRE_USE_ITEM_SLOT (Q096, OnPreUseItem::Handle of QNO_CH_HWAN_1_4_1 /
/// QNO_EU_HWAN_1_4_1): {player, item}: 2 before the quest's ID is known. Only the item
/// <c>item</c> of a player with quest data (else 0): without a free slot <c>noSlotText</c> and 3;
/// else 3 when the player already holds a <c>held</c>, 2 when not.
/// </summary>
public sealed class OnPreUseItemSlotHandler(Game game, QuestNamespace ns, string item, string noSlotText, string held)
    : QuestNsHandler(game, ns)
{
    /// <inheritdoc/>
    public override int Handle(GameEventArg arg)
    {
        if (Ns.QuestID == 0)
            return 2;
        PlayerCharacter? pc = arg.ReadObject() as PlayerCharacter;
        object? itemObj = arg.ReadObject();
        if (OnPreUseItemHandler.QuestServerCompare(item, itemObj) != 0)
            return 0;
        if (pc == null || pc.GetQuestData(Ns.QuestID) == null)
            return 0;
        if (pc.FindEmptySlotNum(0, out _) == 0)
        {
            pc.SendQuestEventMessage(noSlotText);
            return 3;
        }
        return (pc.InquireSameItem(Game, 0, held, 2, -1, true) != 0 ? 1 : 0) + 2;
    }
}

/// <summary>
/// Q008 (QUEST_ON_LEAVE_WORLD, 8 copies, the Hwan instance quests): OnLeaveWorld::Handle:
/// {player}: 2 when the player is not in the quest's instance world (no unlink) or when
/// &lt;quest&gt;_Step is above 4 (unlinked); otherwise the player's quest data of g_dwQuestID gets
/// m_bStarted 0 and is saved, and the handler unlinks itself; 0.
/// </summary>
public sealed class OnLeaveWorldHandler(Game game, QuestNamespace ns) : QuestNsHandler(game, ns)
{
    /// <inheritdoc/>
    public override int Handle(GameEventArg arg)
    {
        if (arg.ReadObject() is not PlayerCharacter pc)
            return 2;
        if (!Ns.InInstanceWorld(pc))
            return 2;
        if (GetLayer(pc, "Step") > 4)
        {
            Unlink();
            return 2;
        }
        if (pc.GetQuestData(Ns.QuestID) is { } entry)
        {
            new Basic.BasicQuestData(entry.Data).Started = 0;
            pc.SaveQuestNow(Game, Ns.QuestID);
        }
        Unlink();
        return 0;
    }
}

/// <summary>
/// The OnLeaveWorld shapes of the instance quests that end with QUEST_LEAVE_WORLD_STEP_TAIL.
/// </summary>
public abstract class LeaveWorldStepHandlerBase(Game game, QuestNamespace ns) : QuestNsHandler(game, ns)
{
    /// <summary>
    /// QUEST_LEAVE_WORLD_STEP_TAIL (the common tail of Q022 / Q024): &lt;quest&gt;_Step 3: the
    /// handler unlinks itself, 0; above 3: unlinked, 2; up to 2: the player's quest data of
    /// g_dwQuestID gets m_bStarted 0 and is saved, unlinked, 2.
    /// </summary>
    protected int StepTail(PlayerCharacter pc)
    {
        uint dwStep = GetLayer(pc, "Step");
        if (dwStep > 2)
        {
            Unlink();
            return dwStep == 3 ? 0 : 2;
        }
        if (pc.GetQuestData(Ns.QuestID) is { } entry)
        {
            new Basic.BasicQuestData(entry.Data).Started = 0;
            pc.SaveQuestNow(Game, Ns.QuestID);
        }
        Unlink();
        return 2;
    }
}

/// <summary>
/// Q022 (QUEST_ON_LEAVE_WORLD_TIMER, 4 copies: QNO_RM_OLDWOMAN_6 / QNO_EU_EASTEU_21 / QNO_EU_IVY_3 /
/// QNO_CA_GORIA_7): OnLeaveWorld::Handle (the 0x28-byte handler with m_pTimer): {player}: 2 when the
/// player is not in the quest's instance world; else the handler <see cref="Timer"/> is removed
/// from the handlers (CEventHandlers::RemoveHandler with bUnlink 1), the character state 13
/// cleared (slot 171 with 0), the time limit of g_dwQuestID reset (slot 113 with 0, 0, 0), then the
/// tail of the step.
/// </summary>
/// <remarks>Without the timer (never set) the removal is skipped (the original passes NULL).</remarks>
public sealed class OnLeaveWorldTimerHandler(Game game, QuestNamespace ns) : LeaveWorldStepHandlerBase(game, ns), IQuestTimerHolder
{
    /// <inheritdoc/>
    public GameEventHandler? Timer { get; set; }

    /// <inheritdoc/>
    public override int Handle(GameEventArg arg)
    {
        if (arg.ReadObject() is not PlayerCharacter pc)
            return 2;
        if (!Ns.InInstanceWorld(pc))
            return 2;
        if (Timer != null)
            Handlers?.RemoveHandler(Timer, true);
        pc.SetCharacterState(13, 0);
        pc.UpdateQuestTimeLimit(Game, Ns.QuestID, 0, 0, 0);
        return StepTail(pc);
    }
}

/// <summary>
/// C138 QUEST_ON_LEAVE_WORLD_TIMER_TQ (QNO_TQ_GENERALORDER_4 / ORNAMENT_4 / STONEBOARD_4,
/// 0x8D42A0 / 0x8D9190 / 0x8DDB70): OnLeaveWorld::Handle as Q022 without the time limit call and
/// without the quest data reset: <see cref="Timer"/> removed, state 13 cleared, then step 3: 0,
/// else 2 (the handler unlinks itself either way).
/// </summary>
public sealed class OnLeaveWorldTimerTqHandler(Game game, QuestNamespace ns) : QuestNsHandler(game, ns), IQuestTimerHolder
{
    /// <inheritdoc/>
    public GameEventHandler? Timer { get; set; }

    /// <inheritdoc/>
    public override int Handle(GameEventArg arg)
    {
        if (arg.ReadObject() is not PlayerCharacter pc)
            return 2;
        if (!Ns.InInstanceWorld(pc))
            return 2;
        if (Timer != null)
            Handlers?.RemoveHandler(Timer, true);
        pc.SetCharacterState(13, 0);
        uint dwStep = GetLayer(pc, "Step");
        Unlink();
        return dwStep == 3 ? 0 : 2;
    }
}

/// <summary>
/// Q024 (QUEST_ON_LEAVE_WORLD_STEP, 4 copies, the Baekryoung instance quests 10 / 13 / 15 / 16):
/// OnLeaveWorld::Handle: {player}: 2 when the player is not in the quest's instance world, else
/// the tail of the step.
/// </summary>
public sealed class OnLeaveWorldStepHandler(Game game, QuestNamespace ns) : LeaveWorldStepHandlerBase(game, ns)
{
    /// <inheritdoc/>
    public override int Handle(GameEventArg arg)
    {
        if (arg.ReadObject() is not PlayerCharacter pc)
            return 2;
        if (!Ns.InInstanceWorld(pc))
            return 2;
        return StepTail(pc);
    }
}

/// <summary>
/// Q007 (QUEST_ON_AFTER_ACTIVATED, 8 copies): OnAfterActivated::Handle: {player}: a player without
/// a shared party (slot 76; bits 1 and 2) gets UIIT_MSG_QUEST_INS_CONDITION and is sent to the
/// default world (slot 190 with 0); so is one whose &lt;quest&gt;_Step is set while
/// &lt;quest&gt;_UniqueSpawned is 0 (both can happen). The handler unlinks itself; 0.
/// </summary>
public sealed class OnAfterActivatedHandler(Game game, QuestNamespace ns) : QuestNsHandler(game, ns)
{
    /// <inheritdoc/>
    public override int Handle(GameEventArg arg)
    {
        if (arg.ReadObject() is not PlayerCharacter pc)
            return 2;
        if (!InSharedParty(pc))
        {
            pc.SendQuestEventMessage("UIIT_MSG_QUEST_INS_CONDITION");
            pc.BanToDefaultWorld(Game, 0);
        }
        if (GetLayer(pc, "Step") != 0 && GetLayer(pc, "UniqueSpawned") == 0)
        {
            pc.SendQuestEventMessage("UIIT_MSG_QUEST_INS_CONDITION");
            pc.BanToDefaultWorld(Game, 0);
        }
        Unlink();
        return 0;
    }
}

/// <summary>The Leave argument of QUEST_ON_PARTY_STATUS_CHANGED.</summary>
public enum QuestPartyLeave
{
    /// <summary>QUEST_PARTY_LEAVE_BAN: pPlayer-&gt;BanToDefaultWorld(0) (slot 190; sub_8D7270).</summary>
    Ban,
    /// <summary>QUEST_PARTY_LEAVE_REQ: pPlayer-&gt;LeaveWorldReq() (slot 183; sub_8BBB40).</summary>
    Request,
}

/// <summary>
/// QUEST_ON_PARTY_STATUS_CHANGED (OnPartyStatusChanged::Handle, event 22; the bodies sub_8D7270 /
/// sub_8BBB40): {player, the party status BYTE, a JID}: status 1, or 3 with the player's own JID:
/// UIIT_MSG_QUEST_INS_CONDITION, then <paramref name="leave"/> (the player is sent out of the
/// world) and the handler unlinks itself. 0.
/// </summary>
public sealed class OnPartyStatusChangedHandler(Game game, QuestNamespace ns, QuestPartyLeave leave) : QuestNsHandler(game, ns)
{
    /// <inheritdoc/>
    public override int Handle(GameEventArg arg)
    {
        PlayerCharacter? pc = arg.ReadObject() as PlayerCharacter;
        byte byStatus = arg.ReadByte();
        uint dwJID = arg.ReadUInt32();
        if (pc == null)
            return 0;
        if (byStatus != 1 && (byStatus != 3 || dwJID != pc.JID))
            return 0;
        pc.SendQuestEventMessage("UIIT_MSG_QUEST_INS_CONDITION");
        if (leave == QuestPartyLeave.Ban)
            pc.BanToDefaultWorld(Game, 0);
        else
            pc.LeaveWorldReq(Game);
        Unlink();
        return 0;
    }
}

/// <summary>
/// C137 / C138 QUEST_ON_SETUP_INSTANCE (and _NAMED, _NO_INVITATION; QUEST_ON_SETUP_INSTANCE_BODY):
/// OnSetupQuest::Handle (event 17) of the party instance quests: {player, quest ID}: the quest's
/// ID looked up once (<see cref="QuestNamespace.QuestCodeName"/>, the NAMED code name); another
/// quest or a player without quest data: 2. Else the player's handlers get the namespace's
/// OnEnterWorld (kind 0, event 3) and, with <paramref name="bAddInvitation"/> (not
/// QUEST_ON_SETUP_INSTANCE_NO_INVITATION, QNO_CA_GORIA_7), its OnInstanceInvitaionAnswered (kind 1,
/// event 24). 0.
/// </summary>
public sealed class OnSetupInstanceHandler(Game game, QuestNamespace ns, bool bAddInvitation = true) : QuestNsHandler(game, ns)
{
    /// <inheritdoc/>
    public override int Handle(GameEventArg arg)
    {
        GameObject? player = arg.ReadObject() as GameObject;
        uint dwQuestID = arg.ReadUInt32();
        uint dwID = Ns.LookUpQuestID(Server);
        if (dwID != dwQuestID)
            return 2;
        if (player is not PlayerCharacter pc || pc.GetQuestData(dwID) == null)
            return 2;
        EventHandlers handlers = pc.EventHandlers;
        if (Ns.NewOnEnterWorld(Game) is { } enter)
            handlers.AddHandler(GameEvents.KindBefore, GameEvents.EnterWorld, enter);
        if (bAddInvitation && Ns.NewOnInstanceInvitaionAnswered(Game) is { } invitation)
            handlers.AddHandler(GameEvents.KindNotify, 24, invitation);
        return 0;
    }
}

/// <summary>
/// C140 QUEST_ON_SETUP_INSTANCE_STATUS (OnSetupQuest::Handle of QNO_TQ_BAEKRYEOUNG_14 0x8E8110 /
/// _16 0x8EB610): QUEST_ON_SETUP_INSTANCE_NAMED with a status test: a player without quest data or
/// with a status other than 1 / 7 / 8 (slot 101, asked up to three times): 2.
/// </summary>
public sealed class OnSetupInstanceStatusHandler(Game game, QuestNamespace ns) : QuestNsHandler(game, ns)
{
    /// <inheritdoc/>
    public override int Handle(GameEventArg arg)
    {
        GameObject? player = arg.ReadObject() as GameObject;
        uint dwQuestID = arg.ReadUInt32();
        uint dwID = Ns.LookUpQuestID(Server);
        if (dwID != dwQuestID)
            return 2;
        if (player is not PlayerCharacter pc || pc.GetQuestData(dwID) == null ||
            (pc.GetQuestStatus(Ns.QuestID) != 1 && pc.GetQuestStatus(Ns.QuestID) != 7 && pc.GetQuestStatus(Ns.QuestID) != 8))
            return 2;
        EventHandlers handlers = pc.EventHandlers;
        if (Ns.NewOnEnterWorld(Game) is { } enter)
            handlers.AddHandler(GameEvents.KindBefore, GameEvents.EnterWorld, enter);
        if (Ns.NewOnInstanceInvitaionAnswered(Game) is { } invitation)
            handlers.AddHandler(GameEvents.KindNotify, 24, invitation);
        return 0;
    }
}

/// <summary>
/// C139 QUEST_ON_SETUP_INSTANCE_TIME (0x8F72B0 / 0x8FEB30 / 0x904860) and C140
/// QUEST_ON_SETUP_INSTANCE_TIME_WORLD (<paramref name="bWorldTest"/>; 0x8F2130 / 0x8F9DE0 /
/// 0x901600): OnSetupQuest::Handle (event 17) of the Hwan script instance quests: {player, quest
/// ID}: the quest's ID looked up once (#NS); another quest, a player without quest data: 2. Else
/// the player's handlers get the namespace's OnEnterWorld (kind 0, event 3) and
/// OnInstanceInvitaionAnswered (kind 1, event 24); with the world test a player outside the
/// quest's instance world: 2 (the handlers stay); then a started quest (m_bStarted 2) gets its time
/// limit back (slot 113 with the remaining seconds as minutes and seconds). 0.
/// </summary>
public sealed class OnSetupInstanceTimeHandler(Game game, QuestNamespace ns, bool bWorldTest) : QuestNsHandler(game, ns)
{
    /// <inheritdoc/>
    public override int Handle(GameEventArg arg)
    {
        GameObject? player = arg.ReadObject() as GameObject;
        uint dwQuestID = arg.ReadUInt32();
        uint dwID = Ns.LookUpQuestID(Server);
        if (dwID != dwQuestID)
            return 2;
        if (player is not PlayerCharacter pc || pc.GetQuestData(dwID) is not { } entry)
            return 2;
        EventHandlers handlers = pc.EventHandlers;
        if (Ns.NewOnEnterWorld(Game) is { } enter)
            handlers.AddHandler(GameEvents.KindBefore, GameEvents.EnterWorld, enter);
        if (Ns.NewOnInstanceInvitaionAnswered(Game) is { } invitation)
            handlers.AddHandler(GameEvents.KindNotify, 24, invitation);
        if (bWorldTest && !Ns.InInstanceWorld(pc))
            return 2;
        Basic.BasicQuestData data = new(entry.Data);
        if (data.Started == 2)
            pc.UpdateQuestTimeLimit(Game, Ns.QuestID, (uint)(data.RemainTime / 60), (uint)(data.RemainTime % 60), 0);
        return 0;
    }
}

/// <summary>
/// QUEST_ON_ENTER_WORLD_SCRIPT_BODY (OnEnterWorld::Handle, event 3) and its uses:
/// C138 QUEST_ON_ENTER_WORLD_SCRIPT (QNO_TQ_BAEKRYEOUNG_10 0x8E3470 / _13 0x8E5820, BAEKRYOUNG_15;
/// the place saved, an optional OnAfterActivated), QUEST_ON_ENTER_WORLD_SCRIPT_B14 (0x8E7C60: no
/// save, three more layer values), C139 QUEST_ON_ENTER_WORLD_HWAN (0x8F6E40 / 0x8FE6C0 / 0x9043F0:
/// no save, nothing more) and C140 QUEST_ON_ENTER_WORLD_SOLDIER (0x8F1C80 / 0x8F9930 / 0x901150:
/// no save, _bsNextSpawnObjTime, _SOLDIER and _SOLDIER_&lt;Second&gt; 0). {player}: 2 when the player
/// is not in the quest's instance world. Else (SavePos) the place is saved as the last teleport
/// position (slot 153); the first player of the layer (&lt;quest&gt;_Initialized 0) sets _Step and
/// _ElapsedTime 0, _LastTime the tick (and the extra values 0), marks the layer and gives the
/// layer's handlers the namespace's OnUpdate (kind 0, event 19). Then this handler's table gets
/// an OnLeaveWorld (kind 0, event 4), (ExtraHandler) an OnAfterActivated (kind 1, event 23) and
/// an OnEventZoneEntered (kind 1, event 25); the handler unlinks itself. 0 after the layer set-up,
/// else 2.
/// </summary>
/// <remarks>
/// In the binary the layer values are 8-byte values with unwritten high DWORDs; 0 here. Use the
/// factory members (<see cref="Script"/>, <see cref="B14"/>, <see cref="Hwan"/>,
/// <see cref="Soldier"/>) for the macros.
/// </remarks>
public sealed class OnEnterWorldScriptHandler : QuestNsHandler
{
    private readonly bool _bSavePos;
    private readonly string[] _extraInit;
    private readonly bool _bAfterActivated;

    /// <param name="game">The game.</param>
    /// <param name="ns">The quest's namespace.</param>
    /// <param name="bSavePos">SavePos: SaveCurPosAsLastTelPosition (QUEST_ON_ENTER_WORLD_SCRIPT).</param>
    /// <param name="extraInit">ExtraInit: the layer value names (after the &lt;NS&gt;_) set 0 after _LastTime.</param>
    /// <param name="bAfterActivated">ExtraHandler: AddHandler(1, 23, new NS::OnAfterActivated).</param>
    public OnEnterWorldScriptHandler(Game game, QuestNamespace ns, bool bSavePos, string[] extraInit, bool bAfterActivated)
        : base(game, ns)
    {
        _bSavePos = bSavePos;
        _extraInit = extraInit;
        _bAfterActivated = bAfterActivated;
    }

    /// <summary>QUEST_ON_ENTER_WORLD_SCRIPT(NS, ExtraHandler): the place saved; <paramref name="bAfterActivated"/> for the OnAfterActivated extra handler.</summary>
    public static OnEnterWorldScriptHandler Script(Game game, QuestNamespace ns, bool bAfterActivated) =>
        new(game, ns, true, [], bAfterActivated);

    /// <summary>QUEST_ON_ENTER_WORLD_SCRIPT_B14(NS): no save; _NextSwepTime, _EventTimeStatus and _NextEventTime 0.</summary>
    public static OnEnterWorldScriptHandler B14(Game game, QuestNamespace ns) =>
        new(game, ns, false, ["NextSwepTime", "EventTimeStatus", "NextEventTime"], false);

    /// <summary>QUEST_ON_ENTER_WORLD_HWAN(NS): no save, nothing more.</summary>
    public static OnEnterWorldScriptHandler Hwan(Game game, QuestNamespace ns) => new(game, ns, false, [], false);

    /// <summary>QUEST_ON_ENTER_WORLD_SOLDIER(NS, Second): no save; _bsNextSpawnObjTime, _SOLDIER and _SOLDIER_&lt;second&gt; 0.</summary>
    public static OnEnterWorldScriptHandler Soldier(Game game, QuestNamespace ns, string second) =>
        new(game, ns, false, ["bsNextSpawnObjTime", "SOLDIER", "SOLDIER_" + second], false);

    /// <inheritdoc/>
    public override int Handle(GameEventArg arg)
    {
        int nResult = 2;
        if (arg.ReadObject() is not PlayerCharacter pc)
            return 2;
        if (!Ns.InInstanceWorld(pc))
            return 2;
        if (_bSavePos)
            pc.SaveCurPosAsLastTelPosition(Game.Worlds);
        if (GetLayer(pc, "Initialized") == 0)
        {
            SetLayer64(pc, "Step", 0);
            SetLayer64(pc, "ElapsedTime", 0);
            SetLayer64(pc, "LastTime", Server.GetTick());
            foreach (string name in _extraInit)
                SetLayer64(pc, name, 0);
            SetLayer(pc, "Initialized", 1);
            if (pc.WorldLayerEventHandlers is { } layer && Ns.NewOnUpdate(Game) is { } update)
                layer.AddHandler(GameEvents.KindBefore, GameEvents.LayerUpdate, update);
            nResult = 0;
        }
        EventHandlers? handlers = Handlers;
        if (handlers != null)
        {
            if (Ns.NewOnLeaveWorld(Game) is { } leave)
                handlers.AddHandler(GameEvents.KindBefore, GameEvents.LeaveWorld, leave);
            if (_bAfterActivated && Ns.NewOnAfterActivated(Game) is { } activated)
                handlers.AddHandler(GameEvents.KindNotify, GameEvents.EnterGame, activated);
            if (Ns.NewOnEventZoneEntered(Game) is { } zone)
                handlers.AddHandler(GameEvents.KindNotify, 25, zone);
        }
        Unlink();
        return nResult;
    }
}

/// <summary>
/// QUEST_ON_ENTER_WORLD_INSTANCE (OnEnterWorld::Handle, event 3; 0x8A2750 / 0x8B44F0 / 0x8BD250)
/// and C138 QUEST_ON_ENTER_WORLD_INSTANCE_TQ (<paramref name="bTq"/>; 0x8D4340 / 0x8D9230 /
/// 0x8DDC10): {player}: 2 when the player is not in the quest's instance world. Else the place is
/// saved as the last teleport position (slot 153); the first player of the layer
/// (&lt;quest&gt;_Initialized 0) sets _Step, _UniqueSpawned, _ElapsedTime 0 and _LastTime the tick
/// (TQ: also _MobKillTime, _TimeStage and _CinematicTime 0), marks the layer initialised and gives
/// the layer's handlers the namespace's OnUpdate (kind 0, event 19). _EVENT_TIMER is fetched and
/// not used; step 1 with the unique spawned sets the character state 13. Then this handler's
/// table gets an OnLeaveWorld (kind 0, event 4) that holds a new OnPartyStatusChanged (kind 1,
/// event 22), an OnAfterActivated (kind 1, event 23) and (TQ) an OnEventZoneEntered (kind 1, event
/// 25); the handler unlinks itself. 0 after the layer set-up, else 2.
/// </summary>
/// <remarks>The layer values' unwritten high DWORDs of the binary are 0 here.</remarks>
public sealed class OnEnterWorldInstanceHandler(Game game, QuestNamespace ns, bool bTq) : QuestNsHandler(game, ns)
{
    /// <inheritdoc/>
    public override int Handle(GameEventArg arg)
    {
        int nResult = 2;
        if (arg.ReadObject() is not PlayerCharacter pc)
            return 2;
        if (!Ns.InInstanceWorld(pc))
            return 2;
        pc.SaveCurPosAsLastTelPosition(Game.Worlds);
        if (GetLayer(pc, "Initialized") == 0)
        {
            SetLayer64(pc, "Step", 0);
            SetLayer64(pc, "UniqueSpawned", 0);
            SetLayer64(pc, "ElapsedTime", 0);
            SetLayer64(pc, "LastTime", Server.GetTick());
            if (bTq)
            {
                SetLayer64(pc, "MobKillTime", 0);
                SetLayer64(pc, "TimeStage", 0);
                SetLayer64(pc, "CinematicTime", 0);
            }
            SetLayer(pc, "Initialized", 1);
            if (pc.WorldLayerEventHandlers is { } layer && Ns.NewOnUpdate(Game) is { } update)
                layer.AddHandler(GameEvents.KindBefore, GameEvents.LayerUpdate, update);
            nResult = 0;
        }
        if (GetLayer(pc, "Step") == 1 && GetLayer(pc, "UniqueSpawned") == 1)
            pc.SetCharacterState(13, 1);
        GameEventHandler? party = Ns.NewOnPartyStatusChanged(Game);
        GameEventHandler? leave = Ns.NewOnLeaveWorld(Game);
        if (leave is IQuestTimerHolder holder)
            holder.Timer = party;
        EventHandlers? handlers = Handlers;
        if (handlers != null)
        {
            if (leave != null)
                handlers.AddHandler(GameEvents.KindBefore, GameEvents.LeaveWorld, leave);
            if (party != null)
                handlers.AddHandler(GameEvents.KindNotify, GameEvents.PartyMember, party);
            if (Ns.NewOnAfterActivated(Game) is { } activated)
                handlers.AddHandler(GameEvents.KindNotify, GameEvents.EnterGame, activated);
            if (bTq && Ns.NewOnEventZoneEntered(Game) is { } zone)
                handlers.AddHandler(GameEvents.KindNotify, 25, zone);
        }
        Unlink();
        return nResult;
    }
}
