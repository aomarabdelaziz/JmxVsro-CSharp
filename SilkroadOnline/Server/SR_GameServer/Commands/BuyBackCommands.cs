using JmxVsro.GameServer.Objects;

namespace JmxVsro.GameServer.Commands;

/// <summary>The buy back request of a player (GObjPC_MsgHandler.cpp:3450 CGObjPC::OnBuyBackReq).</summary>
public static class BuyBackCommands
{
    /// <summary>MSG_BUY_BACK_REQ.</summary>
    public const ushort MsgBuyBackReq = 0x7168;
    /// <summary>MSG_BUY_BACK_ACK.</summary>
    public const ushort MsgBuyBackAck = 0xB168;

    /// <summary>Registers 0x7168 in the player table.</summary>
    public static void Register(PlayerCommandTable table) => table.RegisterPlayer(MsgBuyBackReq, OnBuyBackReq);

    /// <summary>
    /// CGObjPC::OnBuyBackReq (0x5118A0): the trade NPC of the DWORD ID
    /// (<see cref="PlayerCharacter.FindTradeNPC"/>; an error skips the rest of the message), then
    /// the buy back list handles the rest (<see cref="Items.BuyBackList.BuyBack"/>); an error is
    /// answered 0xB168 {2, error}.
    /// </summary>
    public static void OnBuyBackReq(Game game, PlayerCharacter player, Msg msg)
    {
        uint dwTargetID = msg.ReadUInt32();
        ushort wResult = player.FindTradeNPC(game, dwTargetID);
        if (wResult != 1)
        {
            msg.SkipRemaining();
            player.SendError(MsgBuyBackAck, wResult);
            return;
        }
        wResult = player.BuyBackList.BuyBack(game, player, msg);
        if (wResult != 1)
            player.SendError(MsgBuyBackAck, wResult);
    }
}
