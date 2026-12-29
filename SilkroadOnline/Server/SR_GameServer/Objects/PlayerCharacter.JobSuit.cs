using JmxVsro.BSNet;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Objects;

// The job suit of a player: the checks of putting it on and off (CGItemEquip slots 301 / 302,
// CanEnterJobMode), the delayed change (SendJobSuitChange, the state byte 0x13 job,
// ApplyJobEquipMove) and the job mode counter +2178 (GObjPC.cpp, GObjPC_2.cpp,
// GObjPC_StorageManipulator.cpp).
public sealed partial class PlayerCharacter
{
    /// <summary>MSG_JOB_SUIT_CHANGE: the change of a job suit starts (0x3041 {game ID, 2, 2, 0x0A}).</summary>
    public const ushort MsgJobSuitChange = 0x3041;
    /// <summary>The change of the state byte 0x13 ends early (0x3042 {game ID, the job's target}).</summary>
    public const ushort MsgState13End = 0x3042;
    /// <summary>The job mode counter ends (0x30CF {game ID, job state}).</summary>
    public const ushort MsgJobModeEnd = 0x30CF;
    /// <summary>The seconds of the state byte 0x13 job (SetStateByte13).</summary>
    public const float State13Seconds = 10.0f;
    /// <summary>The seconds of the job mode counter after a job suit is put on (m_dw2178 = 0x0A).</summary>
    public const int JobModeSeconds = 0x0A;

    // +2178 m_dw2178: the seconds of the job mode counter (set by a job suit put on).
    private int _jobModeCountdown;
    // +2040 m_StorageUpdate: the job slot move that waits for the state byte 0x13 job.
    private StorageUpdate? _pendingJobEquipMove;

    /// <summary>
    /// CGObjPC::CheckTrijobEquip (sub_4EB2D0): the world context controller's slot 6 with the kind
    /// byte (<see cref="CanEnterJobModeDefault"/> in the normal worlds).
    /// </summary>
    public bool CanEnterJobMode(byte byJob, out ushort wError) => Controller.CanEnterJobMode(this, byJob, out wError);

    /// <summary>+2178: the seconds left of the job mode counter.</summary>
    public int JobModeCountdown => _jobModeCountdown;

    /// <summary>+2040: the job slot move waiting for its change (null without one).</summary>
    public StorageUpdate? PendingJobEquipMove => _pendingJobEquipMove;

    /// <summary>
    /// CGObjPC::CanEnterJobMode (GObjPC_2.cpp:2096) of the default world controller (CheckTrijobEquip,
    /// sub_?; CWorldContextController::ForwardCanEnterJobMode): job 4 gives 1 but refuses; another job
    /// than the trijob's 0x189E, no nickname 0x189F, a battle field region 0x18A2, a party or party
    /// matching 0x18A0; else 1.
    /// </summary>
    /// <remarks>The arena, flag and siege world controllers refuse with 0x18A2 instead (<see cref="CanEnterJobMode"/>).</remarks>
    public bool CanEnterJobModeDefault(byte byJob, out ushort wError)
    {
        if (byJob == 4)
        {
            wError = 1;
            return false;
        }
        if (TrijobJobType != byJob)
        {
            wError = 0x189E;
            return false;
        }
        if (NickName.Length == 0)
        {
            wError = 0x189F;
            return false;
        }
        if ((Region?.Ref?.IsBattleField ?? 0) != 0)
        {
            wError = 0x18A2;
            return false;
        }
        if (PartyID != 0 || PartyMatchingID != 0)
        {
            wError = 0x18A0;
            return false;
        }
        wError = 1;
        return true;
    }

    /// <summary>CGObjPC::CheckTrijobEquip (GObjPC.cpp:7228): the world's CanEnterJobMode answer.</summary>
    public ushort CheckTrijobEquip(byte byKind)
    {
        CanEnterJobMode(byKind, out ushort wResult);
        return wResult;
    }

    /// <summary>
    /// The job suit part of CGItemEquip::CheckUnequip (vf301, 0x497510): stall state 7 0x18CD,
    /// riding 0x18CA, in combat (state byte 0x0D) 0x1848, a cart 0x185A, the job mode counter
    /// 0x1847, a party or party matching 0x18A0, a battle field region 0x18A2; else 1.
    /// </summary>
    public ushort CheckJobSuitUnequip()
    {
        if (StallState == 7)
            return 0x18CD;
        if (IsRiding)
            return 0x18CA;
        if (_state[PlayerStateByte.State0D] != 0)
            return 0x1848;
        if (CosMgr.HasCart)
            return 0x185A;
        if (_jobModeCountdown > 0)
            return 0x1847;
        if (PartyID != 0 || PartyMatchingID != 0)
            return 0x18A0;
        if ((Region?.Ref?.IsBattleField ?? 0) != 0)
            return 0x18A2;
        return 1;
    }

    /// <summary>
    /// The job suit part of CGItemEquip::CheckEquip (vf302, 0x497630): stall state 7 0x18CD, riding
    /// 0x18CA, a job state other than 4 0x1847, a free battle team 0x18A3, the trijob of the suit
    /// (trader 1, type 2 2, else 3; <see cref="CheckTrijobEquip"/>), the gender 0x1816, the country
    /// (3 for all) 0x182F, the level 0x1810, the trijob level of the second requirement 0x18A3.
    /// </summary>
    public ushort CheckJobSuitEquip(InventoryItem item)
    {
        if (StallState == 7)
            return 0x18CD;
        if (IsRiding)
            return 0x18CA;
        if (GetJobState() != 4)
            return 0x1847;
        if (IsInFreeBattleTeam)
            return 0x18A3;
        byte byKind = item.IsTraderSuit ? (byte)1 : (byte)(item.IsJobSuitType2 ? 2 : 3);
        ushort wResult = CheckTrijobEquip(byKind);
        if (wResult != 1)
            return wResult;
        if (item.RefItem is { } refItem && refItem.ReqGender != ((Ref as RefObjChar)?.CharGender ?? 0) && refItem.ReqGender != 2)
            return 0x1816;
        byte byCountry = item.Record.RefObj?.Country ?? 0;
        if (byCountry != (Ref?.Country ?? 0) && byCountry != 3)
            return 0x182F;
        if (item.GetReqLevel(0) > Level)
            return 0x1810;
        RefObjReqLevel req = item.Record.RefObj?.ReqLevel[1] ?? default;
        byte byTrijobLevel = req.Type >= 0 ? req.Level : (byte)0;
        if (byTrijobLevel > (Trijob?.Level ?? 0))
            return 0x18A3;
        return 1;
    }

    /// <summary>
    /// SendJobSuitChange (GObjPC_StorageManipulator.cpp:140): the state byte 0x13 becomes 1 (its
    /// job of 10 s), the move waits (+2040) and the region gets 0x3041 {game ID, 2, 2, 0x0A}; 0x189B
    /// keeps the storage answer back.
    /// </summary>
    /// <remarks>The port keeps a copy of the move's fields (operation, move type, slots, count, target, players).</remarks>
    public ushort SendJobSuitChange(StorageUpdate update)
    {
        SetStateByte13(1);
        _pendingJobEquipMove = new StorageUpdate
        {
            Operation = update.Operation,
            Move = update.Move,
            By02 = update.By02,
            SrcSlot = update.SrcSlot,
            Slot = update.Slot,
            Count = update.Count,
            By08 = update.By08,
            Dw0C = update.Dw0C,
            PC = update.PC,
            PC2 = update.PC2,
        };
        Msg msg = new(MsgJobSuitChange);
        msg.WriteUInt32(GameID).WriteByte(2).WriteByte(0x02).WriteByte(0x0A);
        SendToBlock(msg);
        return StorageError.Silent;
    }

    /// <summary>
    /// CGObjChar::SetStateByte13 (GObjPC.cpp:2991) with a value: the byte, with a job of type 14 for
    /// 10 s that applies the waiting job slot move and clears it (an equal value: nothing).
    /// </summary>
    public void SetStateByte13(byte byValue)
    {
        if (byValue == 0)
        {
            ClearStateByte13();
            return;
        }
        if (byValue == _state[PlayerStateByte.State13])
            return;
        AddStateChange(StateChangeKind.State13, 0, State13Seconds);
        _state[PlayerStateByte.State13] = byValue;
    }

    /// <summary>
    /// CGObjChar::SetStateByte13 (GObjPC.cpp:2991) with 0: the waiting move goes; a type 14 job with
    /// time left goes and the region gets 0x3042 {game ID, its target}; the byte becomes 0.
    /// </summary>
    public void ClearStateByte13()
    {
        if (_state[PlayerStateByte.State13] == 0)
            return;
        _pendingJobEquipMove = null;
        int nIndex = _stateChanges.FindIndex(c => c.Kind == StateChangeKind.State13);
        if (nIndex >= 0 && _stateChanges[nIndex].Timer > 0f)
        {
            byte byTarget = unchecked((byte)_stateChanges[nIndex].Target);
            _stateChanges.RemoveAt(nIndex);
            Msg msg = new(MsgState13End);
            msg.WriteUInt32(GameID).WriteByte(byTarget);
            SendToBlock(msg);
        }
        _state[PlayerStateByte.State13] = 0;
    }

    /// <summary>
    /// CGObjChar::ApplyJobEquipMove (GObjPC.cpp:10384; the end of the type 14 job): the waiting move
    /// of a job item between the equipment slots and the inventory. Off: the unequip check (a job
    /// suit sends the trijob state 0x40) and the first empty slot when the target is taken (0x1807
    /// without one); on: the equip check and an empty target (2). The move goes to the database;
    /// every failure answers 0xB034 (bad slots 0x1806, no item 2, no job item 0x1806).
    /// </summary>
    /// <remarks>A type 14 job of target 2 (StartState13Job) sets the free battle team instead (<see cref="UpdateStateChanges"/>).</remarks>
    private void ApplyJobEquipMove(Game? game)
    {
        if (_pendingJobEquipMove is not { } update)
        {
            SendError(MsgStorageUpdate, StorageError.BadSlot);
            return;
        }
        ItemStorage inventory = Inventory;
        if (update.SrcSlot == update.Slot || update.SrcSlot >= inventory.Size || update.Slot >= inventory.Size)
        {
            SendError(MsgStorageUpdate, StorageError.BadSlot);
            return;
        }
        if (inventory[update.SrcSlot] is not { } item)
        {
            SendError(MsgStorageUpdate, 2);
            return;
        }
        if (!item.IsJobEquip)
        {
            SendError(MsgStorageUpdate, StorageError.BadSlot);
            return;
        }

        if (update.SrcSlot < EquipSlots)
        {
            if (update.Slot >= EquipSlots && update.Slot < Commands.StorageCommands.EndInventorySlot)
            {
                if (!item.CheckUnequip(out ushort wResult, this))
                {
                    if (wResult != 1)
                        SendError(MsgStorageUpdate, wResult);
                    return;
                }
                if (item.IsJobSuit && game != null)
                    SendTrijobState(0x40, game.Services.RefData);
                if (inventory[update.Slot] != null)
                {
                    byte bySlot = inventory.FindFirstEmptySlot(EquipSlots);
                    if (bySlot == 0xFF)
                    {
                        SendError(MsgStorageUpdate, StorageError.Full);
                        return;
                    }
                    update.Slot = bySlot;
                    update.Move = StorageUpdate.MoveType.Move;
                }
            }
        }
        else if (update.SrcSlot < Commands.StorageCommands.EndInventorySlot && update.Slot < EquipSlots)
        {
            DateTime now = game?.LocalNow() ?? DateTime.Now;
            if (!item.CheckEquip(now, out ushort wResult, this))
            {
                if (wResult != 1)
                    SendError(MsgStorageUpdate, wResult);
                return;
            }
            if (inventory[update.Slot] != null)
            {
                SendError(MsgStorageUpdate, 2);
                return;
            }
        }

        update.Move = StorageUpdate.MoveType.Move;
        if (!inventory.MoveItem(update.SrcSlot, update.Slot))
        {
            SendError(MsgStorageUpdate, 2);
            return;
        }
        ushort wPost = game?.PostStorageUpdate(this, update) ?? StorageError.PostFailed;
        if (wPost != 1)
            SendError(MsgStorageUpdate, wPost);
    }

    /// <summary>
    /// The job state of the job suit put on (the job part of CGObjPC::OnEquipMoved, GObjPC.cpp:6785):
    /// the job mode counter starts (10 s) and the job state follows the suit (trader 1, type 2 2,
    /// else 3).
    /// </summary>
    private void OnJobSuitPutOn(InventoryItem item)
    {
        _jobModeCountdown = JobModeSeconds;
        byte byJob;
        if (item.IsTraderSuit)
            byJob = 1;
        else if (item.IsJobSuitType2)
            byJob = 2;
        else
            byJob = 3;
        SetJobState(byJob);
    }

    /// <summary>
    /// CGObjPC::ClearState2178 (sub_4E1EF0; OnAttacked and the tick): a running job mode counter
    /// ends and the region gets 0x30CF {game ID, job state}.
    /// </summary>
    public void ClearJobModeCountdown()
    {
        if (_jobModeCountdown == 0)
            return;
        _jobModeCountdown = 0;
        Msg msg = new(MsgJobModeEnd);
        msg.WriteUInt32(GameID).WriteByte(GetJobState());
        SendToBlock(msg);
    }

    // The +2178 part of CGObjPC::vf415 (GObjPC_2.cpp:2206): the counter counts down; its last
    // second ends it.
    private void TickJobModeCountdown()
    {
        int nCount = _jobModeCountdown;
        if (nCount == 0)
            return;
        _jobModeCountdown = nCount - 1;
        if (nCount == 1)
        {
            // ClearState2178 sees the counter at 0 already: nothing is sent, as in the original.
            ClearJobModeCountdown();
        }
    }
}
