using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Protocol;

namespace JmxVsro.GameServer.Commands;

/// <summary>
/// The open market requests of a player (GObjPC_MsgHandler.cpp:2083 .. 2137, 6826): each goes to
/// the open market manager with the game ID of the player.
/// </summary>
public static class OpenMarketCommands
{
    /// <summary>Registers the handlers of this file in the player's table.</summary>
    public static void Register(PlayerCommandTable table)
    {
        table.RegisterPlayer(OpenMarketOpcodes.GoodsDetailReq, (game, pc, msg) => game.OpenMarket.OnGoodsDetailRequest(pc.GameID, msg));
        table.RegisterPlayer(OpenMarketOpcodes.SearchEndReq, OnSearchEndRequest);
        table.RegisterPlayer(OpenMarketOpcodes.PutonReq, (game, pc, msg) => game.OpenMarket.OnPutonGoodsRequest(pc.GameID, msg));
        table.RegisterPlayer(OpenMarketOpcodes.PutoutReq, (game, pc, msg) => game.OpenMarket.OnPutoutGoodsRequest(pc.GameID, msg));
        table.RegisterPlayer(OpenMarketOpcodes.PurchaseReq, (game, pc, msg) => game.OpenMarket.OnPurchaseGoodsRequest(pc.GameID, msg));
        table.RegisterPlayer(OpenMarketOpcodes.ReceiptReq, (game, pc, msg) => game.OpenMarket.OnReceiptRequest(pc.GameID, msg));
        table.RegisterPlayer(OpenMarketOpcodes.SearchReq, (game, pc, msg) => game.OpenMarket.OnSearchRequest(pc.GameID, msg));
        table.RegisterPlayer(OpenMarketOpcodes.SelectReq, (game, pc, msg) => game.OpenMarket.OnSelectGoodsRequest(pc.GameID, msg));
    }

    /// <summary>
    /// CGObjPC::OnOpenMarketSearchEndReq (0x7507): the open market mode ends
    /// (EndOpenMarketSearch) and the answer {1} goes back.
    /// </summary>
    public static void OnSearchEndRequest(Game game, PlayerCharacter player, Msg msg)
    {
        game.EndOpenMarketSearch(player);
        ExchangeCommands.SendOk(player, OpenMarketOpcodes.SearchEndAck);
    }
}
