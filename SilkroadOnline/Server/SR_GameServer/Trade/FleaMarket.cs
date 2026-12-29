using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Protocol;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Trade;

/// <summary>FMARKET_SLOT (0x20 bytes): one item a stall offers.</summary>
public sealed class FMarketSlot
{
    /// <summary>+00 the ID64 of the item.</summary>
    public long Serial;
    /// <summary>+08 the inventory slot, 0xFF when the slot is empty.</summary>
    public byte InvSlot = 0xFF;
    /// <summary>+0A the count.</summary>
    public ushort Count;
    /// <summary>+10 the price, 0 .. 9,999,999,999.</summary>
    public long Price;
    /// <summary>+18 the item.</summary>
    public InventoryItem? Item;
    /// <summary>+1C the DWORD of the request (never 0 for a used slot).</summary>
    public uint Dw1C;

    /// <summary>FMARKET_SLOT::Reset (sub_4717B0).</summary>
    public void Reset()
    {
        Serial = 0;
        InvSlot = 0xFF;
        Count = 0;
        Price = 0;
        Item = null;
        Dw1C = 0;
    }

    /// <summary>
    /// FMARKET_SLOT::Set (sub_4719C0): the item of the inventory slot with the count, price and
    /// DWORD of the request. 1; otherwise the slot is reset and the error returned (0x3C55 returns
    /// without the reset).
    /// </summary>
    public ushort Set(PlayerCharacter owner, byte byInvSlot, FMarketInfo info, Msg msg, long nNow)
    {
        ushort wResult;
        InventoryItem? item = owner.Inventory[byInvSlot];
        if (item == null)
        {
            wResult = 0x3C06;
        }
        else if (info.IsSlotListed(byInvSlot))
        {
            wResult = 0x3C13;
        }
        else if (item.IsContainerSummoner && item.IsSummonerCosOut)
        {
            wResult = 0x3C3A;
        }
        else if (item.IsDevilSpirit && item.IsAvatarPeriodValid(nNow))
        {
            return 0x3C55;
        }
        else if (!item.CanTrade || item.IsSpecialty)
        {
            wResult = 0x3C2D;
        }
        else
        {
            Item = item;
            InvSlot = byInvSlot;
            Serial = item.ID64;
            Count = msg.ReadUInt16();
            if (Count != item.StockCount || Count > item.MaxStack || Count > item.StockCount)
            {
                wResult = 0x3C07;
            }
            else
            {
                Price = (long)msg.ReadUInt64();
                if (Price < 0 || Price > FleaMarket.MaxPrice)
                {
                    wResult = 0x3C08;
                }
                else
                {
                    Dw1C = msg.ReadUInt32();
                    if (Dw1C != 0)
                        return 1;
                    wResult = 0x3C3C;
                }
            }
        }
        Reset();
        return wResult;
    }
}

/// <summary>FMARKET_INFO (0x190 bytes, CFleaMarket + 0x10): the data of a stall.</summary>
public sealed class FMarketInfo
{
    /// <summary>SLOT_COUNT: the slots of a stall.</summary>
    public const int SlotCount = 10;

    /// <summary>+000 the title shown above the stall.</summary>
    public string Title = string.Empty;
    /// <summary>+01C the message.</summary>
    public string Message = string.Empty;
    /// <summary>+038 the stall sells (no changes while set).</summary>
    public byte Open;
    /// <summary>+039 0 .. 2 (change request 4).</summary>
    public byte By39;
    /// <summary>+03A.</summary>
    public byte By3A;
    /// <summary>+040 the slots.</summary>
    public FMarketSlot[] Slots { get; } = [.. Enumerable.Range(0, SlotCount).Select(_ => new FMarketSlot())];
    /// <summary>+180 the owner first, then the visitors.</summary>
    public List<PlayerCharacter> Participants { get; } = [];

    /// <summary>FMARKET_INFO::Reset (sub_471B70).</summary>
    public void Reset()
    {
        Open = 0;
        By39 = 0;
        Title = string.Empty;
        Message = string.Empty;
        Participants.Clear();
        By3A = 0;
        foreach (FMarketSlot slot in Slots)
            slot.Reset();
    }

    /// <summary>
    /// FMARKET_INFO::Open (sub_471D90): the title of the request (1 .. 64 bytes, 0x3C09 otherwise);
    /// a player whose chat is blocked gets his name and a random suffix instead. The owner becomes
    /// the first participant. 1.
    /// </summary>
    public ushort OpenInfo(Msg msg, PlayerCharacter owner, IReadOnlyList<string> suffixes, Random random)
    {
        Title = msg.ReadString();
        int nLength = Ansi.Encoding.GetByteCount(Title);
        if (nLength == 0 || nLength > 0x40)
            return 0x3C09;
        if (owner.NotifyIfBlocked(0))
            Title = owner.Name + suffixes[random.Next() % suffixes.Count];
        if (Participants.Count != 0)
            Diagnostics.AssertFail("FMARKET_INFO::Open: participants");
        Participants.Add(owner);
        return 1;
    }

    /// <summary>FMARKET_INFO::IsSlotListed (sub_471E80): a used slot offers the inventory slot.</summary>
    public bool IsSlotListed(byte byInvSlot)
    {
        foreach (FMarketSlot slot in Slots)
        {
            if (slot.Item != null && slot.InvSlot == byInvSlot)
                return true;
        }
        return false;
    }

    /// <summary>FMARKET_INFO::FindFreeSlot: the first empty slot, 0xFF without one.</summary>
    public byte FindFreeSlot()
    {
        for (int i = 0; i < SlotCount; ++i)
        {
            if (Slots[i].Item == null)
                return (byte)i;
        }
        return 0xFF;
    }

    /// <summary>
    /// FMARKET_INFO::Write (sub_471EB0): the message, the two BYTEs, the slots and the IDs of the
    /// visitors but <paramref name="exclude"/> (the count is the participants less two).
    /// </summary>
    public void Write(Msg msg, PlayerCharacter? exclude)
    {
        msg.WriteString(Message).WriteByte(Open).WriteByte(By39);
        WriteSlots(msg);
        byte byCount = (byte)Participants.Count;
        if (byCount < 2)
            Diagnostics.AssertFail("FMARKET_INFO::Write: participants");
        msg.WriteByte(unchecked((byte)(byCount - 2)));
        for (int i = 1; i < byCount; ++i)
        {
            PlayerCharacter pc = Participants[i];
            if (pc != exclude)
                msg.WriteUInt32(pc.GameID);
        }
    }

    /// <summary>
    /// FMARKET_INFO::WriteSlots (sub_471F90): per used slot the index, the item (mode 1), the
    /// inventory slot, the count and the price; then 0xFF.
    /// </summary>
    public void WriteSlots(Msg msg)
    {
        for (int i = 0; i < SlotCount; ++i)
        {
            FMarketSlot slot = Slots[i];
            if (slot.Item == null)
                continue;
            msg.WriteByte((byte)i);
            TradeManager.WriteItem(msg, slot.Item);
            msg.WriteByte(slot.InvSlot).WriteUInt16(slot.Count).WriteUInt64(unchecked((ulong)slot.Price));
        }
        msg.WriteByte(0xFF);
    }

    /// <summary>
    /// FMARKET_INFO::RelinkItems (sub_4721B0): every slot takes the item of its inventory slot
    /// again when the serial still matches, null otherwise.
    /// </summary>
    public void RelinkItems(PlayerCharacter owner)
    {
        foreach (FMarketSlot slot in Slots)
        {
            InventoryItem? item = owner.Inventory[slot.InvSlot];
            slot.Item = item != null && item.ID64 == slot.Serial ? item : null;
        }
    }
}

/// <summary>
/// CFleaMarket (FleaMarket.cpp, 0x238 bytes): the stall of a player, its visitors and the sale
/// that runs.
/// </summary>
public sealed class FleaMarket(Game game)
{
    /// <summary>FMARKET_MAX_PRICE: the highest price of a stall item (9,999,999,999).</summary>
    public const long MaxPrice = 0x2540BE3FFL;
    /// <summary>The most participants (CanEnter).</summary>
    public const int MaxParticipants = 8;

    private const string SourceFile = @"D:\WORK2005\Source\SilkroadOnline\Server\SR_GameServer\FleaMarket.cpp";

    /// <summary>+008 the game ID of the owner.</summary>
    public uint OwnerID { get; private set; }
    /// <summary>+00C the owner.</summary>
    public PlayerCharacter? Owner { get; private set; }
    /// <summary>+010 the stall data.</summary>
    public FMarketInfo Info { get; } = new();
    /// <summary>+1A0 the running sale (step 5).</summary>
    public TradeInfo Trade { get; } = new();

    // The InteractionAbuser.log line of a check of SellFMarketItem.
    private static void LogAbuser(int nLine, PlayerCharacter pc) =>
        Log.AppendTimestampedLine("InteractionAbuser.log", $"CFleaMarket::SellFMarketItem, {SourceFile}, {nLine}, {pc.Name}");

    // 0x30B7 {kind, ID} of a visitor who entered (2) or left (1) to one participant.
    private static void SendParticipantNotice(PlayerCharacter to, byte byKind, PlayerCharacter pc)
    {
        if (to.AllocClientMsg(TradeOpcodes.FMarketParticipants) is not { } msg)
            return;
        msg.WriteByte(byKind).WriteUInt32(pc.GameID);
        to.SendClientMsg(msg);
    }

    /// <summary>Clear (inlined in Open, Close and the manager): the owner, the data and the sale.</summary>
    public void Clear()
    {
        OwnerID = 0;
        Owner = null;
        Info.Reset();
        Trade.Reset();
    }

    /// <summary>
    /// CFleaMarket::Open (sub_4723C0): the stall of the owner and the 0x30B8 notice {owner ID,
    /// title, avatar parameter} around him. 1 or the error of FMARKET_INFO::Open.
    /// </summary>
    public ushort Open(PlayerCharacter owner, Msg msg)
    {
        Clear();
        if (Owner != null)
            Diagnostics.AssertFail("CFleaMarket::Open: owner");
        Owner = owner;
        ushort wResult = Info.OpenInfo(msg, owner, game.Stalls.TitleSuffixes, game.Stalls.Random);
        if (wResult != 1)
            return wResult;
        OwnerID = owner.GameID;
        Msg notice = new(TradeOpcodes.FMarketOpened);
        uint dwValue = owner.GetAvatarNoticeParam();
        notice.WriteUInt32(owner.GameID).WriteString(Info.Title).WriteUInt32(dwValue);
        owner.SendToBlock(notice);
        return 1;
    }

    /// <summary>CFleaMarket::RemoveParticipant (sub_472490): a visitor leaves; the others get 0x30B7 {1, ID}.</summary>
    public void RemoveParticipant(PlayerCharacter pc)
    {
        if (!Info.Participants.Remove(pc))
            return;
        foreach (PlayerCharacter other in Info.Participants)
            SendParticipantNotice(other, 1, pc);
    }

    /// <summary>CFleaMarket::AddParticipant (sub_4725D0): a visitor enters (5 when he is in); the others get 0x30B7 {2, ID} first. 1.</summary>
    public ushort AddParticipant(PlayerCharacter pc)
    {
        if (Info.Participants.Contains(pc))
            return 5;
        foreach (PlayerCharacter other in Info.Participants)
            SendParticipantNotice(other, 2, pc);
        Info.Participants.Add(pc);
        return 1;
    }

    /// <summary>
    /// SellFMarketItem (0x472700): the buyer buys the item of the slot: the checks, the sale of
    /// context 1 (the buyer side 0 pays, the owner side 1 gets the price), the move in memory
    /// (DealIt), the item log rows 0x4B / 0x4D and the database job. 1 when the job is posted.
    /// </summary>
    public ushort SellFMarketItem(byte byIndex, PlayerCharacter buyer)
    {
        if (Owner is not { } owner)
            return 2;
        if (owner == buyer)
            return 5;
        if (!owner.IsFMarketOwner || buyer.StallState != 2)
        {
            LogAbuser(408, owner);
            game.DisconnectPlayer(owner, 4);
            LogAbuser(415, buyer);
            game.DisconnectPlayer(buyer, 4);
            return 2;
        }
        if (Info.Open == 0)
            return 0x3C2E;
        if (owner.AsyncQueryPending || Trade.Step == 5)
            return 2;

        if (!Info.Participants.Contains(buyer))
            return FMarketError.NotIn;
        if (byIndex >= FMarketInfo.SlotCount)
            return 0x3C10;
        FMarketSlot slot = Info.Slots[byIndex];
        if (slot.Item == null || slot.InvSlot == 0xFF)
            return 0x3C10;
        ushort wCount = slot.Item.StockCount;
        if (buyer.Record.RemainGold < slot.Price)
            return 0x3C11;
        if (buyer.Inventory.CountEmptySlot(PlayerCharacter.FirstBagSlot, -1) == 0)
            return 0x3C12;
        if (Trade.Step == 5 || Trade.ContextID != 0)
            return 0x3C2E;

        game.Services.Saver?.Backup(owner, 0x80);
        game.Services.Saver?.Backup(buyer, 0x80);
        owner.StopActions(game.SkillEngine);
        buyer.StopActions(game.SkillEngine);
        Trade.Reset();
        Trade.ContextID = OwnerID;
        Trade.SlotIndex = byIndex;
        Trade.Step = 5;
        Trade.Context = TradeContext.FMarketSell;
        TradeSide buyerSide = Trade.Sides[0];
        TradeSide seller = Trade.Sides[1];
        buyerSide.ID = buyer.GameID;
        buyerSide.Name = buyer.Name;
        buyerSide.CharID = buyer.CharID;
        seller.ID = owner.GameID;
        seller.Name = owner.Name;
        seller.CharID = owner.CharID;
        if (buyer.Record.RemainGold < slot.Price)
            Diagnostics.AssertFail("CFleaMarket::SellFMarketItem: gold");
        seller.Gold = slot.Price;
        buyerSide.Gold = -slot.Price;

        TradeItem entry = new() { Slot = slot.InvSlot, DBID = slot.Serial };
        entry.DestSlot = buyer.Inventory.FindFirstEmptySlot(PlayerCharacter.FirstBagSlot);
        Trade.AddItem(owner.GameID, entry, out _);
        if (Trade.SlotIndex >= FMarketInfo.SlotCount)
            Diagnostics.AssertFail("CFleaMarket::SellFMarketItem: slot index");

        if (!TradeManager.DealIt(game, Trade))
        {
            LogAbuser(549, owner);
            game.DisconnectPlayer(owner, 4);
            LogAbuser(556, buyer);
            game.DisconnectPlayer(buyer, 4);
            return 2;
        }

        game.Services.Log.LogItem(owner, buyer, 0x4B, entry.Slot, byIndex, wCount, slot.Price, slot.Item, null, 0);
        game.Services.Log.LogItem(buyer, owner, 0x4D, byIndex, entry.DestSlot, wCount, slot.Price, slot.Item, null, 0);
        slot.Reset();

        ItemExchangeJob job = new(game);
        if (job.Init(Trade))
        {
            if (game.PostExchangeJob(job))
                return 1;
            Diagnostics.Log(LogFlags.Fatal,
                $"SellFMarketItem(): failed to post AQ_ItemXChanger. both of participants will be logout! [CharDBIDs: {Trade.Sides[0].CharID}, {Trade.Sides[1].CharID}]");
        }
        else
        {
            Diagnostics.Log(LogFlags.Fatal,
                $"SellFMarketItem(): Failed To Initialize AQ_ItemXChanger. This stall session will be terminated abnormaly! [CharDBIDs: {Trade.Sides[0].CharID}, {Trade.Sides[1].CharID}]");
            job.ReturnToPool();
        }
        game.DisconnectPlayer(owner, 4);
        game.DisconnectPlayer(buyer, 4);
        // The sale's context ID as it is now: the owner's disconnect closed the stall and cleared it.
        game.Stalls.Close(Trade.ContextID, FMarketError.CloseSoldOut);
        return FMarketError.CloseSoldOut;
    }

    /// <summary>
    /// CFleaMarket::Close (sub_472CF0): every participant leaves the stall, the owner's +0x21D4 is
    /// cleared, 0x30B9 {owner ID, reason} goes around the owner; the players of a running sale
    /// (or of the reasons 0x3C2F / 0x3C48) are disconnected (logged).
    /// </summary>
    public void Close(ushort wReason)
    {
        foreach (PlayerCharacter pc in Info.Participants.ToArray())
            pc.SetFMarket(null, pc.StallState == FMarketError.StateOwner);
        PlayerCharacter owner = Owner!;
        owner.SetField21D4(0);

        Msg notice = new(TradeOpcodes.FMarketClosed);
        notice.WriteUInt32(owner.GameID).WriteUInt16(wReason);
        owner.SendToBlock(notice);

        if (Trade.Step == 5 || wReason == FMarketError.CloseSoldOut || wReason == FMarketError.CloseBoughtFailed)
        {
            for (int i = 0; i < 2; ++i)
            {
                if (game.FindPlayerByGameID(Trade.Sides[i].ID) is { } pc)
                    game.DisconnectPlayer(pc, 4);
            }
            Diagnostics.Log(LogFlags.Notify, $"FMarket: Close FMarket is requested.. Logout all associated users [reason: {wReason}]");
        }
        Clear();
    }

    /// <summary>
    /// CFleaMarket::OnChangeRequest (sub_472E20): the change requests of the owner (1 price, 2
    /// add, 3 remove, 4 / 5 the BYTEs, 6 message, 7 title) into the answer. 1, 5 or the error.
    /// </summary>
    public ushort OnChangeRequest(Msg req, Msg ans)
    {
        byte byOp = req.ReadByte();
        if (byOp != 5 && byOp != 4 && byOp != 6 && Info.Open != 0)
            return 0x3C2B;
        if (Owner!.AsyncQueryPending || Trade.Step == 5)
            return 5;

        switch (byOp)
        {
            case 1:     // the price of a slot
            {
                byte byIndex = req.ReadByte();
                if (byIndex >= FMarketInfo.SlotCount)
                    return 0x3C10;
                FMarketSlot slot = Info.Slots[byIndex];
                if (slot.Item == null)
                    return 0x3C10;
                ushort wCount = req.ReadUInt16();
                if (wCount != slot.Item.StockCount)
                    return 0x3C07;
                long nPrice = (long)req.ReadUInt64();
                if ((ulong)nPrice > (ulong)MaxPrice)
                    return 0x3C08;
                if (wCount > slot.Item.MaxStack || wCount > slot.Item.StockCount)
                    return 0x3C07;
                long nOldPrice = slot.Price;
                slot.Price = nPrice;
                req.ReadUInt16();
                ans.WriteByte(1).WriteByte(byOp).WriteByte(byIndex).WriteUInt16(wCount).WriteUInt64(unchecked((ulong)nPrice)).WriteUInt16(0);
                game.Services.Log.LogItem(Owner, null, 0x4A, 0xFF, byIndex, 0, nPrice, null, null, nOldPrice);
                return 1;
            }

            case 2:     // an item into a slot (the first free one when the slot is used)
            {
                byte byIndex = req.ReadByte();
                if (byIndex >= FMarketInfo.SlotCount)
                    return 0x3C10;
                if (Info.Slots[byIndex].Item != null)
                {
                    byIndex = Info.FindFreeSlot();
                    if (byIndex == 0xFF)
                        return 0x3C30;
                }
                FMarketSlot slot = Info.Slots[byIndex];
                if (slot.Item != null)
                {
                    Diagnostics.AssertFail("CFleaMarket::OnChangeRequest: slot used");
                    return 0x3C10;
                }
                byte byInvSlot = req.ReadByte();
                if (byInvSlot < PlayerCharacter.FirstBagSlot)
                    return 0x3C06;
                ushort wResult = slot.Set(Owner, byInvSlot, Info, req, game.UnixNow());
                if (wResult != 1)
                    return wResult;
                req.ReadUInt16();
                ans.WriteByte(1).WriteByte(byOp).WriteUInt16(0);
                Info.WriteSlots(ans);
                game.Services.Log.LogItem(Owner, null, 0x48, byInvSlot, byIndex, slot.Count, slot.Price, null, null, 0);
                return 1;
            }

            case 3:     // the item of a slot out
            {
                byte byIndex = req.ReadByte();
                if (byIndex >= FMarketInfo.SlotCount)
                    return 0x3C10;
                FMarketSlot slot = Info.Slots[byIndex];
                if (slot.Item == null)
                    return 0x3C10;
                uint dwRefID = unchecked((uint)slot.Item.Record.RefItemID);
                game.Services.Log.LogItem(Owner, null, 0x49, byIndex, slot.InvSlot, 0, dwRefID, null, null, 0);
                req.ReadUInt16();
                ans.WriteByte(1).WriteByte(byOp).WriteUInt16(0);
                slot.Reset();
                Info.WriteSlots(ans);
                return 1;
            }

            case 4:
            {
                byte byValue = req.ReadByte();
                if (byValue >= 3)
                    return 0x3C2B;
                Info.By39 = byValue;
                ans.WriteByte(1).WriteByte(byOp).WriteByte(byValue);
                return 1;
            }

            case 5:     // open / close the sale
            {
                byte byOpen = req.ReadByte();
                if (byOpen >= 2)
                    return 0x3C31;
                req.ReadUInt16();
                ans.WriteByte(1).WriteByte(byOp).WriteByte(byOpen).WriteUInt16(0);
                Info.Open = byOpen;
                return 1;
            }

            case 6:     // the message (up to 64 bytes, may be empty)
            {
                string message = req.ReadString();
                if (Ansi.Encoding.GetByteCount(message) > 0x40)
                    return 0x3C0A;
                Info.Message = message;
                ans.WriteByte(1).WriteByte(byOp).WriteString(message);
                return 1;
            }

            case 7:     // the title (1 .. 64 bytes), 0x30BB around the owner
            {
                string title = req.ReadString();
                int nLength = Ansi.Encoding.GetByteCount(title);
                if (nLength == 0 || nLength > 0x40)
                    return 0x3C09;
                Info.Title = title;
                Msg notice = new(TradeOpcodes.FMarketTitle);
                notice.WriteUInt32(Owner.GameID).WriteString(title);
                Owner.SendToBlock(notice);
                ans.WriteByte(1).WriteByte(byOp);
                return 1;
            }

            default:
                return 5;
        }
    }

    /// <summary>CFleaMarket::CanEnter (sub_4734E0): 0x3C18 with 8 participants, 0x3C19 when the player is one, 1 otherwise.</summary>
    public ushort CanEnter(PlayerCharacter pc)
    {
        if (Info.Participants.Count == MaxParticipants)
            return 0x3C18;
        return Info.Participants.Contains(pc) ? (ushort)0x3C19 : (ushort)1;
    }

    /// <summary>CFleaMarket::WriteInfo (sub_473560): the owner ID and the stall data.</summary>
    public void WriteInfo(Msg msg, PlayerCharacter? exclude)
    {
        msg.WriteUInt32(Owner!.GameID);
        Info.Write(msg, exclude);
    }

    /// <summary>
    /// CFleaMarket::OnSold (sub_4735A0, the AQ_ItemXChanger of a sale completed): the buyer gets
    /// 0xB0B4 {1, slot}; each sold quest / event item (now in the buyer's inventory) raises the
    /// quest event 0x21 of the buyer and the seller; the participants 0x30B7 {3, slot, buyer name,
    /// slots}; the sale ends.
    /// </summary>
    public void OnSold()
    {
        if (Trade.Step != 5)
            Diagnostics.AssertFail("CFleaMarket::OnSold: step");
        PlayerCharacter? buyer = game.FindPlayerByGameID(Trade.Sides[0].ID);
        if (buyer != null && buyer.AllocClientMsg(TradeOpcodes.FMarketBuyAck) is { } answer)
        {
            answer.WriteByte(1).WriteByte(unchecked((byte)Trade.SlotIndex));
            buyer.SendClientMsg(answer);
        }
        if (buyer != null)
        {
            // The sold items are in the inventory of the buyer now.
            Objects.CharacterObject? seller = game.FindObject(Trade.Sides[1].ID) as Objects.CharacterObject;
            foreach (TradeItem entry in Trade.Sides[1].Items)
            {
                Items.InventoryItem? item = buyer.Inventory.FindItemByDBID(entry.DBID);
                if (item == null)
                {
                    Diagnostics.AssertFail("CFleaMarket::OnSold: sold item");
                    continue;
                }
                if (item.IsQuestOrEventItem)
                {
                    buyer.RaiseEvent2(0x21, 0, item);
                    seller?.RaiseEvent2(0x21, 0, item);
                }
            }
        }

        if (Trade.Sides[0].Name.Length == 0)
            Diagnostics.AssertFail("CFleaMarket::OnSold: buyer name");
        Msg msg = new(TradeOpcodes.FMarketParticipants);
        msg.WriteByte(3).WriteByte(unchecked((byte)Trade.SlotIndex));
        if (buyer != null)
            msg.WriteString(buyer.JobState is 4 or 0 ? buyer.Name : buyer.NickName);
        else
            msg.WriteString("unknown");
        Info.RelinkItems(Owner!);
        Info.WriteSlots(msg);
        BroadcastToParticipants(msg);
        Trade.Reset();
    }

    /// <summary>
    /// CFleaMarket::OnBought (sub_473880, the AQ_ItemXChanger of TRADE_CONTEXT_FMARKET_BUY): the
    /// buyer (side 0) gets 0xB463 {1}; each item of side 1 (now in the buyer's inventory) that is a
    /// quest / event item raises the quest event 0x21 of the buyer and of side 1; a price of 100 000
    /// gold or more gives the buyer and the seller each a 1 in 1000 chance of an
    /// ITEM_ETC_WARENETWORK_EVENT (AddItem_EXT, answer kind 5, a new stack); the participants get
    /// 0x30B7 {4, slot, buyer name ("unknown" without a buyer), slots}; the trade ends.
    /// </summary>
    /// <remarks>Nothing in the original (or the port) makes a trade of this context.</remarks>
    public void OnBought()
    {
        if (Trade.Step != 5)
            Diagnostics.AssertFail("CFleaMarket::OnBought: step");
        PlayerCharacter? buyer = game.FindPlayerByGameID(Trade.Sides[0].ID);
        if (buyer != null)
        {
            if (buyer.AllocClientMsg(MsgFMarketBoughtAck) is { } answer)
            {
                answer.WriteByte(1);
                buyer.SendClientMsg(answer);
            }
            Objects.CharacterObject? seller = game.FindObject(Trade.Sides[1].ID) as Objects.CharacterObject;
            foreach (TradeItem entry in Trade.Sides[1].Items)
            {
                Items.InventoryItem? item = buyer.Inventory.FindItemByDBID(entry.DBID);
                if (item == null)
                {
                    Diagnostics.AssertFail("CFleaMarket::OnBought: bought item");
                    continue;
                }
                if (item.IsQuestOrEventItem)
                {
                    buyer.RaiseEvent2(0x21, 0, item);
                    seller?.RaiseEvent2(0x21, 0, item);
                }
            }
        }

        if (Trade.Sides[0].Gold <= -100000 && game.FindObject(Trade.Sides[1].ID) is PlayerCharacter sellerPC)
        {
            if (game.Stalls.Random.Next(0x8000) % 1000 == 1 && buyer != null)
                buyer.AddItemExt(game, 0, WareNetworkEventItem, 1, out _, 5, bNewStack: true);
            if (game.Stalls.Random.Next(0x8000) % 1000 == 1)
                sellerPC.AddItemExt(game, 0, WareNetworkEventItem, 1, out _, 5, bNewStack: true);
        }

        if (Trade.Sides[0].Name.Length == 0)
            Diagnostics.AssertFail("CFleaMarket::OnBought: buyer name");
        Msg msg = new(TradeOpcodes.FMarketParticipants);
        msg.WriteByte(4).WriteByte(unchecked((byte)Trade.SlotIndex));
        if (buyer != null)
            msg.WriteString(buyer.JobState is 4 or 0 ? buyer.Name : buyer.NickName);
        else
            msg.WriteString("unknown");
        Info.RelinkItems(Owner!);
        Info.WriteSlots(msg);
        BroadcastToParticipants(msg);
        Trade.Reset();
    }

    /// <summary>The answer of a bought stall item (0xB463 {1}).</summary>
    public const ushort MsgFMarketBoughtAck = 0xB463;
    /// <summary>The item of the 1 in 1000 chance of a purchase of 100 000 gold or more.</summary>
    public const string WareNetworkEventItem = "ITEM_ETC_WARENETWORK_EVENT";

    /// <summary>CFleaMarket::SendChat (sub_473BF0): the stall chat 0x3026 {9, sender, message} to the participants.</summary>
    public void SendChat(string sender, string message)
    {
        Msg msg = new(GameOpcodes.ChatNotice);
        msg.WriteByte(9).WriteString(sender).WriteString(message);
        BroadcastToParticipants(msg);
    }

    /// <summary>
    /// CFleaMarket::BroadcastToParticipants (0x473C60): the message to the client of every
    /// participant (a participant without a client is logged), then it is marked read.
    /// </summary>
    /// <remarks>
    /// Deviation: the original's static agent message s_AgentMsg is the owner map's multicast
    /// here (the same lists, emptied by Send).
    /// </remarks>
    public void BroadcastToParticipants(Msg msg)
    {
        Net.AgentMulticast? multicast = Owner?.Map?.Multicast;
        multicast?.Reset();
        int nCount = 0;
        foreach (PlayerCharacter pc in Info.Participants)
        {
            if (pc.Client is not { } client)
            {
                Diagnostics.Log(LogFlags.FatalToFile, "CFleaMarket::BroadcastToParticipants() - Cant get client context from PC!!!");
                continue;
            }
            multicast?.AddTarget(client);
            ++nCount;
        }
        if (nCount > 0)
            multicast?.Send(msg);
        msg.SkipRemaining();
    }
}
