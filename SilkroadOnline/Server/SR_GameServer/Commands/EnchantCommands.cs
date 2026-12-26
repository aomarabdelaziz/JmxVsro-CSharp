using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Items.Enchant;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Commands;

/// <summary>
/// The alchemy requests of a player (Enchant_SocketStoneInserter.cpp): the reinforcement 0x7150,
/// the stones 0x7151, the sockets 0x716A, the avatar enchantment 0x74A7 and the avatar bless
/// 0x74A9. The reinforcement, stone and avatar requests and the socket insert only prepare the
/// job; the one-second tick runs it at its third tick (<see cref="MakeStuffSteps"/>).
/// </summary>
public static class EnchantCommands
{
    /// <summary>The reinforce request (CGObjPC::OnReinforceReq).</summary>
    public const ushort MsgReinforceReq = 0x7150;
    /// <summary>The stone enchant request (CGObjPC::OnStoneEnchantReq).</summary>
    public const ushort MsgStoneEnchantReq = 0x7151;
    /// <summary>The socket request (CGObjPC::OnSocketReq).</summary>
    public const ushort MsgSocketReq = 0x716A;
    /// <summary>The avatar enchant request (CGObjPC::OnAvatarEnchantReq).</summary>
    public const ushort MsgAvatarEnchantReq = 0x74A7;
    /// <summary>The avatar bless request (CGObjPC::OnBlessAvatarItemReq).</summary>
    public const ushort MsgBlessAvatarItemReq = 0x74A9;

    /// <summary>Registers the requests in the player's table.</summary>
    public static void Register(PlayerCommandTable table)
    {
        table.RegisterPlayer(MsgReinforceReq, OnReinforceReq);
        table.RegisterPlayer(MsgStoneEnchantReq, OnStoneEnchantReq);
        table.RegisterPlayer(MsgSocketReq, OnSocketReq);
        table.RegisterPlayer(MsgAvatarEnchantReq, OnAvatarEnchantReq);
        table.RegisterPlayer(MsgBlessAvatarItemReq, OnBlessAvatarItemReq);
    }

    // IsInventorySlot: 13 .. 111.
    private static bool IsInventorySlot(byte bySlot) => (byte)(bySlot - 13) <= 0x62;

    /// <summary>CGObjPC::OnReinforceReq: {2, kind, count, slots} prepares the job; any other first byte cancels.</summary>
    public static void OnReinforceReq(Game game, PlayerCharacter player, Msg msg)
    {
        if (msg.ReadByte() == 2)
        {
            byte byKind = msg.ReadByte();
            PrepareMakeStuff(game, player, byKind, msg);
            return;
        }
        CancelMakeStuff(player, MakeStuffSteps.MsgReinforceAck);
    }

    /// <summary>CGObjPC::OnStoneEnchantReq: {2, kind, count, slots} prepares the job; any other first byte cancels.</summary>
    public static void OnStoneEnchantReq(Game game, PlayerCharacter player, Msg msg)
    {
        if (msg.ReadByte() == 2)
        {
            byte byKind = msg.ReadByte();
            PrepareMakeStuff(game, player, byKind, msg);
            return;
        }
        CancelMakeStuff(player, MakeStuffSteps.MsgStoneEnchantAck);
    }

    /// <summary>CGObjPC::OnAvatarEnchantReq: {2, count, slots} prepares a job of kind 7; any other first byte cancels.</summary>
    public static void OnAvatarEnchantReq(Game game, PlayerCharacter player, Msg msg)
    {
        if (msg.ReadByte() == 2)
        {
            PrepareMakeStuff(game, player, MakeStuffKind.Avatar, msg);
            return;
        }
        CancelMakeStuff(player, MakeStuffSteps.MsgAvatarEnchant);
    }

    /// <summary>
    /// CGObjPC::OnSocketReq: {op, kind, ..}: op 1 cancels a job not yet due ({1, op, kind}), 2
    /// prepares a socket insert, 3 / 4 make / erase a socket at once; any other op asserts.
    /// </summary>
    public static void OnSocketReq(Game game, PlayerCharacter player, Msg msg)
    {
        byte byOp = msg.ReadByte();
        byte byKind = msg.ReadByte();
        switch (byOp)
        {
            case 1:
            {
                MakeStuffState state = player.MakeStuff;
                if (state.Active != 0 && state.Ticks != 3)
                {
                    state.Reset();
                    player.SetMakeStuffState(0);
                    if (player.AllocClientMsg(MakeStuffSteps.MsgSocketAck) is { } answer)
                    {
                        answer.WriteByte(1).WriteByte(byOp).WriteByte(byKind);
                        player.SendClientMsg(answer);
                    }
                }
                break;
            }
            case 2:
                PrepareSocketInsert(game, player, byKind, msg);
                break;
            case 3:
            case 4:
                SocketMakeOrErase(game, player, byKind, msg);
                break;
            default:
                Diagnostics.AssertFail("CGObjPC::OnSocketReq: op " + byOp);
                break;
        }
    }

    /// <summary>
    /// CancelMakeStuff (sub_506E20 / sub_506EE0 / sub_507910): a job that is not due yet is
    /// dropped (state 0, the answer {1, 1}).
    /// </summary>
    private static void CancelMakeStuff(PlayerCharacter player, ushort wOpcode)
    {
        MakeStuffState state = player.MakeStuff;
        if (state.Active == 0 || state.Ticks == 3)
            return;
        state.Reset();
        player.SetMakeStuffState(0);
        if (player.AllocClientMsg(wOpcode) is { } msg)
        {
            msg.WriteByte(1).WriteByte(1);
            player.SendClientMsg(msg);
        }
    }

    /// <summary>
    /// CGObjPC::PrepareMakeStuff: {count, slots}: no enchant object for the kind skips the
    /// request; state 2; each slot (13 .. 111) must hold an item, the first one a target
    /// (CMakeStuff::CheckTarget), and go into its entry. When all are in, the job (one step) waits
    /// for the tick; otherwise state 0, the error answer of the kind and a reset.
    /// </summary>
    private static void PrepareMakeStuff(Game game, PlayerCharacter player, byte byKind, Msg msg)
    {
        byte byCount = msg.ReadByte();
        Enchant? enchant = MakeStuffSteps.CreateEnchant(game, player, byKind);
        if (enchant == null)
        {
            msg.SkipRemaining();
            return;
        }
        player.SetMakeStuffState(2);
        ushort wResult;
        if (byCount == 0)
        {
            wResult = EnchantError.NoCount;
        }
        else
        {
            int nDone = 0;
            for (;;)
            {
                byte bySlot = msg.ReadByte();
                if (bySlot < 13 || bySlot >= 0x70)
                {
                    wResult = EnchantError.InvalidSlot;
                    break;
                }
                InventoryItem? item = player.Inventory[bySlot];
                if (item == null)
                {
                    wResult = 3;
                    break;
                }
                if (nDone == 0)
                {
                    wResult = MakeStuffSteps.CheckTarget(item);
                    if (wResult != 1)
                        break;
                }
                wResult = enchant.InsertItem(bySlot, item);
                if (wResult != 1)
                    break;
                if (++nDone >= byCount)
                {
                    MakeStuffState state = player.MakeStuff;
                    state.Active = 1;
                    state.Steps = 1;
                    state.Kind = byKind;
                    state.Ticks = 0;
                    state.StepsDone = 0;
                    player.MakeStuffGame = game;
                    return;
                }
            }
        }
        msg.SkipRemaining();
        player.SetMakeStuffState(0);
        MakeStuffSteps.SendMakeStuffError(player, byKind, wResult);
        player.MakeStuff.Reset();
    }

    /// <summary>
    /// CGObjPC::PrepareSocketInsert: {target slot, stone slot, socket} of kind 9: state 2; both
    /// slots (13 .. 111) must hold items that go into their entries; then the job (one step) waits
    /// for the tick. Otherwise state 0, {2, 2, error} and a reset.
    /// </summary>
    private static void PrepareSocketInsert(Game game, PlayerCharacter player, byte byKind, Msg msg)
    {
        MakeStuffState state = player.MakeStuff;
        ushort wResult = 2;
        byte byTarget = msg.ReadByte();
        byte byStone = msg.ReadByte();
        byte bySocket = msg.ReadByte();
        if (byKind == MakeStuffKind.SocketInsert)
        {
            EnchantSocketStoneInserter enchant = new(game, player, bySocket);
            player.SetMakeStuffState(2);
            if (!IsInventorySlot(byTarget) || !IsInventorySlot(byStone))
            {
                wResult = SocketEnchantError.InvalidSlot;
            }
            else
            {
                InventoryItem? item = player.Inventory[byTarget];
                if (item == null)
                {
                    wResult = 3;
                }
                else if ((wResult = enchant.InsertItem(byTarget, item)) == 1)
                {
                    InventoryItem? stone = player.Inventory[byStone];
                    if (stone == null)
                    {
                        wResult = 3;
                    }
                    else if ((wResult = enchant.InsertItem(byStone, stone)) == 1)
                    {
                        state.Socket = bySocket;
                        state.Kind = MakeStuffKind.SocketInsert;
                        state.Active = 1;
                        state.Ticks = 0;
                        state.StepsDone = 0;
                        state.Steps = 1;
                        player.MakeStuffGame = game;
                        return;
                    }
                }
            }
        }
        else
        {
            Diagnostics.AssertFail("CGObjPC::PrepareSocketInsert: kind " + byKind);
            msg.SkipRemaining();
        }
        msg.SkipRemaining();
        player.SetMakeStuffState(0);
        Msg? answer = player.AllocClientMsg(MakeStuffSteps.MsgSocketAck);
        if (byKind == MakeStuffKind.SocketInsert)
            answer?.WriteByte(2).WriteByte(2).WriteUInt16(wResult);
        else
            Diagnostics.AssertFail("CGObjPC::PrepareSocketInsert: answer kind " + byKind);
        if (answer != null)
            player.SendClientMsg(answer);
        state.Reset();
    }

    /// <summary>
    /// CGObjPC::SocketMakeOrErase: {slot, socket} of kind 8 (make) or 10 (erase): the target
    /// (13 .. 111, CMakeStuff::CheckTarget) into the object's entry, the first socket maker /
    /// eraser of the inventory, then the operation at once; on success {1, op, the target slot,
    /// the item} and the stone is consumed; otherwise {2, op, error}. Any other kind asserts (an
    /// empty answer).
    /// </summary>
    private static void SocketMakeOrErase(Game game, PlayerCharacter player, byte byKind, Msg msg)
    {
        ushort wResult = 2;
        SocketEnchant? enchant = null;
        byte bySlot = msg.ReadByte();
        byte bySocket = msg.ReadByte();
        if (byKind == MakeStuffKind.SocketMake)
        {
            enchant = new EnchantSocketMaker(game, player, bySocket);
        }
        else if (byKind == MakeStuffKind.SocketErase)
        {
            enchant = new EnchantSocketStoneEraser(game, player, bySocket);
        }
        else
        {
            Diagnostics.AssertFail("CGObjPC::SocketMakeOrErase: kind " + byKind);
            msg.SkipRemaining();
        }
        if (enchant != null)
        {
            InventoryItem? item;
            if (!IsInventorySlot(bySlot))
                wResult = SocketEnchantError.InvalidSlot;
            else if ((item = player.Inventory[bySlot]) == null)
                wResult = 3;
            else if ((wResult = MakeStuffSteps.CheckTarget(item)) == 1 && (wResult = enchant.InsertItem(bySlot, item)) == 1)
            {
                wResult = enchant switch
                {
                    EnchantSocketMaker maker => maker.FindStone(),
                    EnchantSocketStoneEraser eraser => eraser.FindStone(),
                    _ => 2,
                };
                if (wResult == 1)
                {
                    uint dwFlags = 0;
                    wResult = enchant.Execute(ref dwFlags);
                    if (wResult == 1)
                    {
                        Msg? answer = player.AllocClientMsg(MakeStuffSteps.MsgSocketAck);
                        if (answer != null)
                        {
                            answer.WriteByte(1).WriteByte(byKind == MakeStuffKind.SocketMake ? (byte)3 : (byte)4);
                            answer.WriteByte((byte)enchant.OwnEntries[0].Slot);
                            MakeStuffSteps.WriteItem(answer, enchant.OwnEntries[0].Item!);
                        }
                        enchant.ConsumeItems(false);
                        if (answer != null)
                            player.SendClientMsg(answer);
                        return;
                    }
                }
            }
        }
        else if (byKind == MakeStuffKind.SocketMake || byKind == MakeStuffKind.SocketErase)
        {
            msg.SkipRemaining();
        }
        msg.SkipRemaining();
        Msg? failure = player.AllocClientMsg(MakeStuffSteps.MsgSocketAck);
        byte byOp;
        if (byKind == MakeStuffKind.SocketMake)
        {
            byOp = 3;
        }
        else if (byKind == MakeStuffKind.SocketErase)
        {
            byOp = 4;
        }
        else
        {
            Diagnostics.AssertFail("CGObjPC::SocketMakeOrErase: answer kind " + byKind);
            if (failure != null)
                player.SendClientMsg(failure);
            return;
        }
        if (failure != null)
        {
            failure.WriteByte(2).WriteByte(byOp).WriteUInt16(wResult);
            player.SendClientMsg(failure);
        }
    }

    /// <summary>
    /// CGObjPC::OnBlessAvatarItemReq: {slot, text}: the slot (13 .. 111, else 9) must hold an
    /// avatar item (3 / 8); the bless runs at once: {1, success, slot, the item when it succeeded},
    /// otherwise {2, error}.
    /// </summary>
    public static void OnBlessAvatarItemReq(Game game, PlayerCharacter player, Msg msg)
    {
        byte bySlot = msg.ReadByte();
        string strText = msg.ReadString();
        ushort wResult;
        if (!IsInventorySlot(bySlot))
        {
            wResult = BlessAvatarError.InvalidSlot;
        }
        else
        {
            InventoryItem? item = player.Inventory[bySlot];
            if (item == null)
            {
                wResult = BlessAvatarError.NoItem;
            }
            else if (!item.IsAvatarItem)
            {
                wResult = BlessAvatarError.NotAvatar;
            }
            else
            {
                BlessAvatarItem bless = new(game, player);
                wResult = bless.Init(bySlot, item, strText);
                if (wResult == 1)
                {
                    uint dwFlags = 0;
                    wResult = bless.Execute(ref dwFlags);
                    if (wResult == 1)
                    {
                        byte bySuccess = (byte)(dwFlags & 1);
                        if (player.AllocClientMsg(MakeStuffSteps.MsgBlessAvatar) is { } answer)
                        {
                            answer.WriteByte(1).WriteByte(bySuccess);
                            answer.WriteByte(bySlot);
                            if (bySuccess == 1)
                                MakeStuffSteps.WriteItem(answer, item);
                            player.SendClientMsg(answer);
                        }
                        return;
                    }
                }
            }
        }
        player.SendError(MakeStuffSteps.MsgBlessAvatar, wResult);
    }
}
