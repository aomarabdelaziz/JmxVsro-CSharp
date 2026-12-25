using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.GameServer.Items.Enchant;

/// <summary>
/// The answers of the alchemy requests and the steps the one-second tick runs
/// (Enchant_Reinforce.cpp ExecuteMakeStuff, Enchant_SocketStoneInserter.cpp
/// ExecuteSocketInsert, GObjPC_2.cpp SendMakeStuffAbort).
/// </summary>
public static class MakeStuffSteps
{
    /// <summary>MSG_REINFORCE_ACK.</summary>
    public const ushort MsgReinforceAck = 0xB150;
    /// <summary>MSG_STONE_ENCHANT_ACK.</summary>
    public const ushort MsgStoneEnchantAck = 0xB151;
    /// <summary>MSG_SOCKET_ACK.</summary>
    public const ushort MsgSocketAck = 0xB16A;
    /// <summary>MSG_AVATAR_ENCHANT.</summary>
    public const ushort MsgAvatarEnchant = 0x34A8;
    /// <summary>MSG_BLESS_AVATAR.</summary>
    public const ushort MsgBlessAvatar = 0x34AA;
    /// <summary>The abort answer of a make-stuff job of kind 1 / 2.</summary>
    public const ushort MsgMakeStuffAbort = 0x3156;

    /// <summary>The capacity of the item data of an answer (g_PCDataStream).</summary>
    private const int ItemStreamCapacity = 0x1000;

    private static int s_continueNoticeShown;

    /// <summary>
    /// The enchant object of a make-stuff kind (sub_506740 / sub_507CF0); null for kind 6 and any
    /// other.
    /// </summary>
    public static Enchant? CreateEnchant(Game game, PlayerCharacter player, byte byKind) => byKind switch
    {
        MakeStuffKind.Reinforce => new EnchantReinforce(game, player),
        MakeStuffKind.MagicStone => new EnchantMagicStone(game, player),
        MakeStuffKind.AttrStone => new EnchantAttrStone(game, player),
        MakeStuffKind.Avatar => new EnchantAvatarItem(game, player),
        MakeStuffKind.UpperReinforce => new EnchantUpperReinforce(game, player),
        _ => null,
    };

    /// <summary>
    /// SendMakeStuffError: the answer {2, error} of a failed make-stuff request by its kind (3, 6,
    /// 8: 0xB150; 4, 5: 0xB151; 7: 0x34A8); nothing for another kind.
    /// </summary>
    public static void SendMakeStuffError(PlayerCharacter player, byte byKind, ushort wResult)
    {
        switch (byKind)
        {
            case 3:
            case 6:
            case 8:
                player.SendError(MsgReinforceAck, wResult);
                break;
            case 4:
            case 5:
                player.SendError(MsgStoneEnchantAck, wResult);
                break;
            case 7:
                player.SendError(MsgAvatarEnchant, wResult);
                break;
        }
    }

    /// <summary>
    /// SendMakeStuffAbort (GObjPC_2.cpp:363): the answer of a job a dead player loses: the opcode
    /// of the kind with {1, 1} (kind 9 {1, 1, 9}); kinds 1 / 2 send an empty 0x3156; any other kind
    /// asserts.
    /// </summary>
    public static void SendMakeStuffAbort(PlayerCharacter player, byte byKind)
    {
        Msg? msg;
        switch (byKind)
        {
            case 1:
            case 2:
                msg = player.AllocClientMsg(MsgMakeStuffAbort);
                break;
            case 3:
            case 8:
            case 6:
                msg = player.AllocClientMsg(MsgReinforceAck);
                msg?.WriteByte(1).WriteByte(1);
                break;
            case 4:
            case 5:
                msg = player.AllocClientMsg(MsgStoneEnchantAck);
                msg?.WriteByte(1).WriteByte(1);
                break;
            case 7:
                msg = player.AllocClientMsg(MsgAvatarEnchant);
                msg?.WriteByte(1).WriteByte(1);
                break;
            case 9:
                msg = player.AllocClientMsg(MsgSocketAck);
                msg?.WriteByte(1).WriteByte(1).WriteByte(9);
                break;
            default:
                Diagnostics.AssertFail("SendMakeStuffAbort: kind " + byKind);
                return;
        }
        if (msg != null)
            player.SendClientMsg(msg);
    }

    /// <summary>CMakeStuff::CheckTarget: no job equipment; a devil spirit only with Params[1] 1.</summary>
    public static ushort CheckTarget(InventoryItem item)
    {
        if (!item.IsEquip || item.IsJobEquip)
            return EnchantError.NotEquip;
        if (!item.IsDevilSpirit)
            return 1;
        if (item.RefItem is { } reference && reference.Params[1].Param == 1)
            return 1;
        return EnchantError.DevilSpirit;
    }

    /// <summary>The item data of an answer (CGItem::WriteToStream mode 1 into g_PCDataStream).</summary>
    internal static void WriteItem(Msg msg, InventoryItem item)
    {
        ByteStream stream = new(ItemStreamCapacity);
        item.Write(stream, 1);
        msg.WriteBytes(stream.Data);
    }

    /// <summary>
    /// CGObjPC::ExecuteMakeStuff (sub_506740, Enchant_Reinforce.cpp:408): the enchant object of the
    /// kind runs; on success the answer {1, 2, success, the target slot, the item (or the destroyed
    /// byte and, when kept, the item)}, the materials are consumed and the last step ends the job;
    /// otherwise state 0, the error answer and a reset. Flag 0x40 answers 0x5428.
    /// </summary>
    public static void ExecuteMakeStuff(Game? game, PlayerCharacter player)
    {
        MakeStuffState state = player.MakeStuff;
        ushort wResult;
        Enchant? enchant = null;
        switch (state.Kind)
        {
            case MakeStuffKind.Reinforce:
            case MakeStuffKind.MagicStone:
            case MakeStuffKind.AttrStone:
            case MakeStuffKind.Avatar:
            case MakeStuffKind.UpperReinforce:
                if (game != null)
                    enchant = CreateEnchant(game, player, state.Kind);
                break;
            case 6:
                break;
            default:
                Diagnostics.AssertFail("CGObjPC::ExecuteMakeStuff: kind " + state.Kind);
                break;
        }
        if (enchant == null)
        {
            wResult = 2;
        }
        else
        {
            uint dwFlags = 0;
            wResult = enchant.Execute(ref dwFlags);
            if (wResult == 1 && (dwFlags & 0x40) != 0)
                wResult = EnchantError.DbJob;
            if (wResult == 1 && (dwFlags & 0x40) == 0)
            {
                byte byDestroyed = (byte)((dwFlags & 0x10) != 0 ? 1 : 0);
                byte bySuccess = (byte)(dwFlags & 1);
                ushort wOpcode = state.Kind switch
                {
                    MakeStuffKind.Reinforce or MakeStuffKind.UpperReinforce => MsgReinforceAck,
                    MakeStuffKind.MagicStone or MakeStuffKind.AttrStone => MsgStoneEnchantAck,
                    _ => MsgAvatarEnchant,
                };
                Msg? msg = player.AllocClientMsg(wOpcode);
                MakeStuffEntry target = enchant.GetEntries()[0];
                if (msg != null)
                {
                    msg.WriteByte(1).WriteByte(2).WriteByte(bySuccess);
                    msg.WriteByte((byte)target.Slot);
                    if (bySuccess == 1)
                    {
                        WriteItem(msg, target.Item!);
                    }
                    else
                    {
                        msg.WriteByte(byDestroyed);
                        if (byDestroyed == 0)
                            WriteItem(msg, target.Item!);
                    }
                }
                enchant.ConsumeItems(byDestroyed != 0);
                bool bLast = ++state.StepsDone == state.Steps;
                state.Ticks = 0;
                if (bLast)
                {
                    state.Reset();
                    player.SetMakeStuffState(0);
                }
                if (msg != null)
                    player.SendClientMsg(msg);
                return;
            }
        }
        player.SetMakeStuffState(0);
        SendMakeStuffError(player, state.Kind, wResult);
        state.Reset();
    }

    /// <summary>
    /// CGObjPC::ExecuteSocketInsert (sub_5076A0): the socket stone inserter of the job's socket
    /// runs; on success {1, 2, the target slot, the item}, the stone is consumed and the last step
    /// ends the job; otherwise state 0, {2, 2, error} and a reset.
    /// </summary>
    public static void ExecuteSocketInsert(Game? game, PlayerCharacter player)
    {
        MakeStuffState state = player.MakeStuff;
        ushort wResult = 2;
        if (state.Kind != MakeStuffKind.SocketInsert)
        {
            Diagnostics.AssertFail("CGObjPC::ExecuteSocketInsert: kind " + state.Kind);
        }
        else if (game != null)
        {
            EnchantSocketStoneInserter enchant = new(game, player, state.Socket);
            uint dwFlags = 0;
            wResult = enchant.Execute(ref dwFlags);
            if (wResult == 1)
            {
                Msg? msg = player.AllocClientMsg(MsgSocketAck);
                MakeStuffEntry target = enchant.GetEntries()[0];
                if (msg != null)
                {
                    msg.WriteByte(1).WriteByte(2);
                    msg.WriteByte((byte)target.Slot);
                    WriteItem(msg, target.Item!);
                }
                enchant.ConsumeItems(false);
                bool bLast = ++state.StepsDone == state.Steps;
                state.Ticks = 0;
                if (bLast)
                {
                    state.Reset();
                    player.SetMakeStuffState(0);
                }
                if (msg != null)
                    player.SendClientMsg(msg);
                return;
            }
        }
        player.SetMakeStuffState(0);
        Msg? answer = player.AllocClientMsg(MsgSocketAck);
        if (state.Kind == MakeStuffKind.SocketInsert)
            answer?.WriteByte(2).WriteByte(2).WriteUInt16(wResult);
        else
            Diagnostics.AssertFail("CGObjPC::ExecuteSocketInsert: answer kind " + state.Kind);
        if (answer != null)
            player.SendClientMsg(answer);
        state.Reset();
    }

    /// <summary>
    /// CGObjPC::ContinueMakeStuff (sub_50A460, MakeStuff.cpp): the step of the make-stuff kinds 1 /
    /// 2. The make-stuff request 0x7155 that starts them is not ported yet, so no job of these
    /// kinds exists; the step is only noted once.
    /// </summary>
    public static void ContinueMakeStuff(PlayerCharacter player)
    {
        _ = player;
        if (Interlocked.Exchange(ref s_continueNoticeShown, 1) == 0)
            Diagnostics.Log(LogFlags.Notify, "Not ported yet: CGObjPC::ContinueMakeStuff (make-stuff kinds 1 / 2)");
    }
}
