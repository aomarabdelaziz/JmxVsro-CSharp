using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Items.Enchant;
using JmxVsro.GameServer.Login;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Protocol;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.GameServer.Trade.OpenMarket;

/// <summary>The answers of the open market jobs and the goods lists of the answers.</summary>
public sealed partial class OpenMarketManager
{
    /// <summary>COpenMarketMgr::OnQueryDone (sub_47B2C0): the answer of a job.</summary>
    public void OnQueryDone(OpenMarketJob job, bool bSucceeded)
    {
        if (bSucceeded)
            AsyncQuerySucceeded(job);
        else
            AsyncQueryFailed(job);
    }

    /// <summary>
    /// The item object of a goods (sub_485E70 with the first item record and the binding options of
    /// the goods): null when the reference object is unknown. The record list must not be empty.
    /// </summary>
    private InventoryItem? CreateGoodsItem(OpenMarketGoods goods)
    {
        InventoryItem? item = InventoryItem.Create(goods.Items[0], game.Services.RefData);
        item?.TakeBindingOptions(goods.BindingOptions);
        return item;
    }

    /// <summary>
    /// CGItemCOSSummoner::SetEngagedCOS (slot 326, 0x493440): the item holds the COS (its Data is the
    /// COS ID); a silk pet tells the owner its rent seconds (0x3040 mask 0x80 of the item's slot).
    /// </summary>
    private void SetEngagedCos(PlayerCharacter pc, CosSummonerItem item, byte bySlot, InstanceCOS cos)
    {
        item.Record.Data = cos.ID;
        if (cos.RefObj == null)
            Diagnostics.AssertFail("CGItemCOSSummoner::SetEngagedCOS: no reference object");
        else if (CosSummonerItem.IsSilkPet(cos.RefObj.TypeID))
        {
            long nSeconds = CosSummonerItem.RemainingRentSeconds(cos, game.LocalNow());
            InventoryOps.SendItemChange(pc, bySlot, 0x80, 0, unchecked((uint)nSeconds));
        }
        item.Cos = new CosData(cos);
    }

    /// <summary>
    /// CGItemCOSSummoner::SetEngagedCOSforOpenMarket (slot 327, 0x493590): as slot 326 without the
    /// owner update; a silk pet is refused (logged, the item keeps no COS).
    /// </summary>
    private static void SetEngagedCosForMarket(CosSummonerItem item, InstanceCOS cos)
    {
        if (cos.RefObj == null)
            Diagnostics.AssertFail("CGItemCOSSummoner::SetEngagedCOSforOpenMarket: no reference object");
        if (cos.RefObj != null && CosSummonerItem.IsSilkPet(cos.RefObj.TypeID))
        {
            Diagnostics.Log(LogFlags.Warning, "##CGItemCOSSummoner::SetEngagedCOSforOpenMarket 433## Can not handle silk pet in OpenMarket");
            return;
        }
        item.Record.Data = cos.ID;
        item.Cos = new CosData(cos);
    }

    /// <summary>
    /// COpenMarketMgr::AsyncQuerySucceeded (sub_47B300): the answer of the operation to the player of
    /// the job (nothing when he left, logged).
    /// </summary>
    private void AsyncQuerySucceeded(OpenMarketJob job)
    {
        PlayerCharacter? pc = game.FindPlayerByCharID(job.CharID);
        if (pc == null)
        {
            Diagnostics.Log(LogFlags.FatalToFile, $"##COpenMarketMgr::AsyncQuerySucceeded 2237## Requester is offline. [CharID: {job.CharID}]");
            return;
        }
        List<OpenMarketGoods> goodsList = job.Goods;
        ItemStorage inventory = pc.Inventory;
        switch (job.Kind)
        {
            case OpenMarketOperation.Insert:
                SendGoodsAnswer(pc, OpenMarketOpcodes.PutonAck, goodsList);
                break;

            case OpenMarketOperation.Receipt:
                SendGoodsAnswer(pc, OpenMarketOpcodes.ReceiptAck, goodsList);
                foreach (OpenMarketGoods goods in goodsList)
                {
                    if (!pc.OpenMarket.RemoveGoods(goods.PersnalID))
                        Diagnostics.AssertFail("COpenMarketMgr::AsyncQuerySucceeded: receipt goods");
                }
                break;

            case OpenMarketOperation.CancelExpired:
            case OpenMarketOperation.CancelOne:
            {
                // CountEmptySlot (13, -1) is called and its value not used.
                if (pc.AllocClientMsg(OpenMarketOpcodes.PutoutAck) is not { } msg)
                    return;
                msg.WriteByte(1);
                foreach (OpenMarketGoods goods in goodsList)
                {
                    if (!PlaceGoodsItem(pc, goods, out _))
                        return;
                }
                WriteGoodsList(msg, OpenMarketOpcodes.PutoutAck, goodsList, pc);
                pc.SendClientMsg(msg);
                break;
            }

            case OpenMarketOperation.Search:
                if (!game.Services.Queries.HasTable(ServerCommon.Db.ShardTableSlot.OpenMarket))
                {
                    Diagnostics.Log(LogFlags.Warning, "LOADTARGET__OPEN_MARKET_SELECT Get table failed (2505)");
                    return;
                }
                foreach (InstanceOpenMarket record in job.Records)
                {
                    if (!AddSearchResult(job.CharID, record))
                    {
                        job.Records.Clear();
                        Diagnostics.Log(LogFlags.Warning, "LOADTARGET_OPENMARKET_SELECT Create openmarket search info failed");
                        return;
                    }
                }
                job.Records.Clear();
                SendSearchPage(pc, unchecked((byte)job.SearchArg));
                break;

            case OpenMarketOperation.Purchase:
            {
                if (pc.AllocClientMsg(OpenMarketOpcodes.PurchaseAck) is not { } msg)
                    return;
                msg.WriteByte(1);
                if (goodsList.Count == 0 || goodsList[0].Items.Count == 0)
                {
                    game.DisconnectPlayer(pc, 4);
                    return;
                }
                OpenMarketGoods goods = goodsList[0];
                if (!PlaceGoodsItem(pc, goods, out InventoryItem? item))
                    return;
                if (item is CosSummonerItem summoner && goods.Cos.Count != 0)
                {
                    goods.Cos[0].ResolveRefObj(game.Services.RefData);
                    SetEngagedCos(pc, summoner, goods.Slot, goods.Cos[0]);
                    goods.Cos.Clear();
                }
                WriteGoodsList(msg, OpenMarketOpcodes.PurchaseAck, goodsList, pc);
                pc.SendClientMsg(msg);
                game.Services.Log.LogOpenMarketGoods(0xA6, pc, goods);
                // The sold notice of the seller goes through the shard manager.
                Msg notice = new(OpenMarketOpcodes.SoldItemNotice);
                notice.WriteInt32(goods.JID);
                WriteGoodsList(notice, OpenMarketOpcodes.SoldItemNotice, goodsList, null);
                game.ShardManagerSender(notice);
                game.Services.Log.LogOpenMarketGoods(0xA5, pc, goods);
                EraseContextGoods(pc.CharID, goods.CharName16, goods.PersnalID);
                break;
            }

            case OpenMarketOperation.Select:
            {
                if (!game.Services.Queries.HasTable(ServerCommon.Db.ShardTableSlot.OpenMarket))
                {
                    Diagnostics.Log(LogFlags.Warning, "LOADTARGET__OPEN_MARKET_SELECT Get table failed (2536)");
                    return;
                }
                if (pc.AllocClientMsg(OpenMarketOpcodes.SelectAck) is not { } msg)
                    return;
                msg.WriteByte(1);
                if (job.Records.Count == 0)
                {
                    msg.WriteByte(0);
                    pc.SendClientMsg(msg);
                    return;
                }
                OpenMarketAgent agent = pc.OpenMarket;
                foreach (InstanceOpenMarket record in job.Records)
                    agent.AddGoods(pc, record);
                job.Records.Clear();
                UpdateOpenMarketGoods(0, pc.JID);
                WriteGoodsList(msg, OpenMarketOpcodes.SelectAck, agent.Goods, null);
                pc.SendClientMsg(msg);
                break;
            }

            case OpenMarketOperation.SelectItems:
            {
                if (pc.AllocClientMsg(OpenMarketOpcodes.GoodsDetailAck) is not { } msg)
                    return;
                msg.WriteByte(1).WriteByte(job.SelectArg);
                WriteGoodsList(msg, OpenMarketOpcodes.GoodsDetailAck, goodsList, pc);
                pc.SendClientMsg(msg);
                break;
            }

            case OpenMarketOperation.Update:
            {
                if (pc.AllocClientMsg(OpenMarketOpcodes.GoodsChanged) is { } msg)
                {
                    WriteGoodsList(msg, OpenMarketOpcodes.GoodsChanged, goodsList, null);
                    pc.SendClientMsg(msg);
                }
                foreach (OpenMarketGoods goods in goodsList)
                {
                    if (goods.Status == OpenMarketStatus.None)
                    {
                        game.Services.Log.LogOpenMarketGoods(0xA8, pc, goods);
                        pc.OpenMarket.RemoveGoods(goods.PersnalID);
                    }
                    else if (goods.UseCash == 0 && goods.Status != OpenMarketStatus.Expired)
                    {
                        Diagnostics.Log(LogFlags.Fatal,
                            $"##COpenMarketMgr::AsyncQuerySucceeded 2655## QUERY_OPENMARKET_UPDATE is not logging in logDB. [Status: {goods.Status}]");
                    }
                }
                break;
            }

            default:
                Diagnostics.AssertFail("COpenMarketMgr::AsyncQuerySucceeded: kind " + job.Kind);
                break;
        }
    }

    // The item of the goods into its inventory slot (cancel, purchase): the item made from the
    // records; a missing reference object or a taken slot disconnects the player (false).
    private bool PlaceGoodsItem(PlayerCharacter pc, OpenMarketGoods goods, out InventoryItem? item)
    {
        item = goods.Items.Count != 0 ? CreateGoodsItem(goods) : null;
        if (item == null)
        {
            game.DisconnectPlayer(pc, 4);
            return false;
        }
        goods.Items.Clear();
        if (pc.Inventory[goods.Slot] != null || !pc.Inventory.SetItem(goods.Slot, item))
        {
            game.DisconnectPlayer(pc, 4);
            return false;
        }
        return true;
    }

    // The answer {1, the goods list} of the opcode.
    private void SendGoodsAnswer(PlayerCharacter pc, ushort wOpcode, List<OpenMarketGoods> list)
    {
        if (pc.AllocClientMsg(wOpcode) is not { } msg)
            return;
        msg.WriteByte(1);
        WriteGoodsList(msg, wOpcode, list, null);
        pc.SendClientMsg(msg);
    }

    /// <summary>
    /// COpenMarketMgr::AsyncQueryFailed (sub_47BC90): the storage operations disconnect the player;
    /// the selects and the search answer 2; a purchase the procedure refused (-1 sold out, -2 expired,
    /// -3 gone) gives the goods of the search results that status and answers 0x701A, any other
    /// result is logged and disconnects.
    /// </summary>
    private void AsyncQueryFailed(OpenMarketJob job)
    {
        PlayerCharacter? pc = game.FindPlayerByCharID(job.CharID);
        if (pc == null)
        {
            Diagnostics.Log(LogFlags.FatalToFile, $"##COpenMarketMgr::AsyncQueryFailed 2676## Requester is offline. [CharID: {job.CharID}]");
            return;
        }
        switch (job.Kind)
        {
            case OpenMarketOperation.Insert:
            case OpenMarketOperation.Receipt:
            case OpenMarketOperation.CancelExpired:
            case OpenMarketOperation.CancelOne:
            case OpenMarketOperation.Update:
                game.DisconnectPlayer(pc, 4);
                break;
            case OpenMarketOperation.Search:
                pc.SendError(OpenMarketOpcodes.SearchAck, OpenMarketError.Internal);
                break;
            case OpenMarketOperation.Select:
                pc.SendError(OpenMarketOpcodes.SelectAck, OpenMarketError.Internal);
                break;
            case OpenMarketOperation.SelectItems:
                pc.SendError(OpenMarketOpcodes.GoodsDetailAck, OpenMarketError.Internal);
                break;
            case OpenMarketOperation.Purchase:
            {
                int nResult = unchecked((int)job.Result);
                if (nResult is not (-1 or -2 or -3))
                {
                    Diagnostics.Log(LogFlags.Warning,
                        $"##COpenMarketMgr::AsyncQueryFailed 2768## 무슨일인데 여기서 뻗냐?? AQ OP ({(int)OpenMarketOperation.Purchase}) : SP RESULT({nResult})");
                    game.DisconnectPlayer(pc, 4);
                    break;
                }
                foreach (OpenMarketGoods goods in job.Goods)
                {
                    OpenMarketGoods? entry = FindContextGoods(pc.CharID, goods.CharName16, goods.PersnalID);
                    if (entry == null)
                        Diagnostics.AssertFail("COpenMarketMgr::AsyncQueryFailed: goods");
                    else
                        entry.Status = nResult switch { -3 => OpenMarketStatus.None, -2 => OpenMarketStatus.Expired, _ => OpenMarketStatus.Sold };
                    pc.SendError(OpenMarketOpcodes.PurchaseAck, OpenMarketError.NotOnSale);
                }
                break;
            }
            default:
                Diagnostics.AssertFail("COpenMarketMgr::AsyncQueryFailed: kind " + job.Kind);
                break;
        }
    }

    /// <summary>
    /// COpenMarketMgr::WriteGoodsList (sub_47A660): the goods of the list into the answer with the
    /// opcode (0x350D, 0x3510, 0xB508, 0xB50B, 0xB50E: the count and the goods; 0xB509: the count,
    /// the goods and their items; 0xB50A: the goods and items; 0xB506: the seller's name, PersnalID
    /// and the item of the first goods made from its records). A missing item disconnects the
    /// player; another opcode asserts.
    /// </summary>
    public void WriteGoodsList(Msg msg, ushort wOpcode, List<OpenMarketGoods> list, PlayerCharacter? pc)
    {
        switch (wOpcode)
        {
            case OpenMarketOpcodes.GoodsChanged:
            case OpenMarketOpcodes.SoldItemNotice:
            case OpenMarketOpcodes.PutonAck:
            case OpenMarketOpcodes.ReceiptAck:
            case OpenMarketOpcodes.SelectAck:
                msg.WriteByte(unchecked((byte)list.Count));
                foreach (OpenMarketGoods goods in list)
                    goods.WriteTo(wOpcode, msg);
                break;

            case OpenMarketOpcodes.PutoutAck:
            case OpenMarketOpcodes.PurchaseAck:
                if (wOpcode == OpenMarketOpcodes.PutoutAck)
                    msg.WriteByte(unchecked((byte)list.Count));
                foreach (OpenMarketGoods goods in list)
                {
                    goods.WriteTo(wOpcode, msg);
                    InventoryItem? item = pc?.Inventory[goods.Slot];
                    if (item == null)
                    {
                        if (pc != null)
                            game.DisconnectPlayer(pc, 4);
                        return;
                    }
                    TradeManager.WriteItem(msg, item);
                }
                break;

            case OpenMarketOpcodes.GoodsDetailAck:
            {
                if (pc == null)
                    return;
                if (list.Count == 0 || list[0].Items.Count == 0)
                {
                    game.DisconnectPlayer(pc, 4);
                    return;
                }
                OpenMarketGoods goods = list[0];
                InventoryItem? item = CreateGoodsItem(goods);
                if (item == null)
                {
                    game.DisconnectPlayer(pc, 4);
                    return;
                }
                if (item is CosSummonerItem summoner && goods.Cos.Count != 0)
                {
                    InstanceCOS cos = goods.Cos[0];
                    cos.ResolveRefObj(game.Services.RefData);
                    SetEngagedCosForMarket(summoner, cos);
                    goods.Cos.Clear();
                }
                goods.Items.Clear();
                goods.BindingOptions.Clear();
                msg.WriteString(goods.CharName16).WriteInt32(goods.PersnalID);
                ByteStream stream = new(0x1000);
                item.Write(stream, 4);
                msg.WriteBytes(stream.Data);
                // CGame::RemoveObject: the item made for the answer is not kept.
                break;
            }

            default:
                Diagnostics.AssertFail("COpenMarketMgr::WriteGoodsList: opcode " + wOpcode);
                break;
        }
    }
}
