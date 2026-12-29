using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Trade;

/// <summary>The kinds of a trade (TRADE_INFO::nContext, AsyncQuery_CharDataLoader.h).</summary>
public static class TradeContext
{
    /// <summary>TRADE_CONTEXT_EXCHANGE: two players (CTradeMgr).</summary>
    public const int Exchange = 0;
    /// <summary>TRADE_CONTEXT_FMARKET_SELL: a stall sale.</summary>
    public const int FMarketSell = 1;
    /// <summary>TRADE_CONTEXT_FMARKET_BUY: a purchase answered with 0xB463 (<see cref="FleaMarket.OnBought"/>; nothing makes one, as in the original).</summary>
    public const int FMarketBuy = 2;
    /// <summary>TRADE_CONTEXT_PC_3 / PC_4: the storage update contexts of the NPC trades (no user in the port).</summary>
    public const int Pc3 = 3, Pc4 = 4;
}

/// <summary>trade_item (0x18 bytes): one offered item, its slot, the receiver's slot and its DBID.</summary>
public sealed class TradeItem
{
    /// <summary>+08 m_bySlot: the slot in the giver's inventory.</summary>
    public byte Slot;
    /// <summary>+09 m_byDestSlot: the slot in the receiver's inventory.</summary>
    public byte DestSlot;
    /// <summary>+10 m_nDBID: the ID64 of the item.</summary>
    public long DBID;

    /// <summary>trade_item(const trade_item&amp;).</summary>
    public TradeItem Clone() => new() { Slot = Slot, DestSlot = DestSlot, DBID = DBID };
}

/// <summary>TRADE_SIDE (0x40 bytes): what one player of a trade gives.</summary>
public sealed class TradeSide
{
    /// <summary>+00 the game ID of the player.</summary>
    public uint ID;
    /// <summary>+04 the character name.</summary>
    public string Name = string.Empty;
    /// <summary>+20 the CharID.</summary>
    public uint CharID;
    /// <summary>+24 the step of the side.</summary>
    public uint Step;
    /// <summary>+28 the gold (the offer, then the gain while the exchange runs).</summary>
    public long Gold;
    /// <summary>+30 the items.</summary>
    public List<TradeItem> Items { get; } = [];

    /// <summary>TRADE_SIDE::Clear (sub_43C110).</summary>
    public void Clear()
    {
        ID = 0;
        Name = string.Empty;
        CharID = 0;
        Step = 0;
        Gold = 0;
        Items.Clear();
    }

    /// <summary>TRADE_SIDE::CopyTo: the values and a copy of every item appended to the destination.</summary>
    public void CopyTo(TradeSide dest)
    {
        dest.ID = ID;
        dest.Name = Name;
        dest.CharID = CharID;
        dest.Step = Step;
        dest.Gold = Gold;
        foreach (TradeItem item in Items)
            dest.Items.Add(item.Clone());
    }
}

/// <summary>
/// TRADE_INFO (0x90 bytes, trade_p2p): a trade of two sides, the exchange of CTradeMgr or the
/// running sale of a stall.
/// </summary>
public sealed class TradeInfo
{
    /// <summary>The most items a side offers.</summary>
    public const int MaxItems = 12;

    /// <summary>+00 the trade ID (the owner's game ID for a stall sale).</summary>
    public uint ContextID;
    /// <summary>+04 the step: 1 invited, 2 open, 3 confirmed, 5 exchanging, 6 exchanged.</summary>
    public uint Step;
    /// <summary>+08 the two sides.</summary>
    public TradeSide[] Sides { get; } = [new(), new()];
    /// <summary>+88 the kind (<see cref="TradeContext"/>), -1 after <see cref="Reset"/>.</summary>
    public int Context = -1;
    /// <summary>+8C the stall slot of a sale.</summary>
    public uint SlotIndex;

    /// <summary>TRADE_INFO::Reset.</summary>
    public void Reset()
    {
        ContextID = 0;
        Step = 0;
        Sides[0].Clear();
        Sides[1].Clear();
        Context = -1;
        SlotIndex = 0;
    }

    /// <summary>TRADE_INFO::HasContent: a side offers gold or an item.</summary>
    public bool HasContent()
    {
        for (int i = 0; i < 2; ++i)
        {
            if (Sides[i].Gold != 0 || Sides[i].Items.Count > 0)
                return true;
        }
        return false;
    }

    /// <summary>TRADE_INFO::CopyTo: the values and both sides into <paramref name="dest"/>.</summary>
    public void CopyTo(TradeInfo dest)
    {
        dest.ContextID = ContextID;
        dest.Step = Step;
        dest.Context = Context;
        dest.SlotIndex = SlotIndex;
        Sides[0].CopyTo(dest.Sides[0]);
        Sides[1].CopyTo(dest.Sides[1]);
    }

    /// <summary>TRADE_INFO::FindSide: the side of the player, null for none.</summary>
    public TradeSide? FindSide(uint dwID)
    {
        for (int i = 0; i < 2; ++i)
        {
            if (Sides[i].ID == dwID)
                return Sides[i];
        }
        return null;
    }

    // aSide[dwID == aSide[1].dwID]: side 1 for its player, side 0 for any other ID.
    private TradeSide SideOf(uint dwID) => Sides[dwID == Sides[1].ID ? 1 : 0];

    /// <summary>TRADE_INFO::GetItemCount: the items of the player's side, 0 for no side.</summary>
    public int GetItemCount(uint dwID) => FindSide(dwID)?.Items.Count ?? 0;

    /// <summary>
    /// TRADE_INFO::AddItem (FleaMarket.cpp): the item at the end of the side, its index into
    /// <paramref name="byIndex"/>; an item of the same DBID is not added again (index 0).
    /// </summary>
    public void AddItem(uint dwID, TradeItem item, out byte byIndex)
    {
        byIndex = 0xFF;
        TradeSide side = SideOf(dwID);
        if (side.Items.Count > MaxItems)
            Diagnostics.AssertFail("TRADE_INFO::AddItem: count");
        foreach (TradeItem entry in side.Items)
        {
            if (entry.DBID == item.DBID)
            {
                byIndex = 0;
                return;
            }
        }
        byIndex = (byte)side.Items.Count;
        side.Items.Add(item);
    }

    /// <summary>TRADE_INFO::RemoveItem: the item of the index leaves the side (its DBID out); false when there is none.</summary>
    public bool RemoveItem(uint dwID, byte byIndex, out long nDBID)
    {
        nDBID = 0;
        if (byIndex == 0xFF || byIndex >= MaxItems)
            Diagnostics.AssertFail("TRADE_INFO::RemoveItem: index " + byIndex);
        TradeSide side = SideOf(dwID);
        if (byIndex >= side.Items.Count)
            return false;
        nDBID = side.Items[byIndex].DBID;
        side.Items.RemoveAt(byIndex);
        return true;
    }

    /// <summary>TRADE_INFO::SetGold: the gold of the side (a negative amount is ignored).</summary>
    public void SetGold(uint dwID, long nGold)
    {
        if (nGold >= 0)
            SideOf(dwID).Gold = nGold;
    }

    /// <summary>TRADE_INFO::HasItem: the side offers the DBID.</summary>
    public bool HasItem(uint dwID, long nDBID) => SideOf(dwID).Items.Exists(i => i.DBID == nDBID);

    /// <summary>TRADE_INFO::BothPresent: both sides have a player in the game.</summary>
    public bool BothPresent(Game game) =>
        Sides[0].ID != 0 && Sides[1].ID != 0 && game.FindObject(Sides[0].ID) != null && game.FindObject(Sides[1].ID) != null;

    /// <summary>
    /// TRADE_INFO::VerifyLoadedItemValidity: both players are there and every offered item is in
    /// its giver's inventory with its DBID.
    /// </summary>
    /// <remarks>
    /// A pet summon item (TypeID 3-2-1-1 / 3-2-1-2) whose pet is out (CGObjPC::vf375 of its Data:
    /// the COS of that ID) refuses too, logged to InteractionAbuser.log (line 142, the CharID).
    /// </remarks>
    public bool VerifyLoadedItemValidity(Game game)
    {
        if (!BothPresent(game))
            return false;
        for (int i = 0; i < 2; ++i)
        {
            TradeSide side = Sides[i];
            foreach (TradeItem entry in side.Items)
            {
                if (game.FindPlayerByGameID(side.ID) is not { } pc)
                    return false;
                InventoryItem? item = pc.Inventory.FindItemByDBID(entry.DBID);
                if (item == null || item.Record.RefObj == null)
                    return false;
                if (item.ID64 != entry.DBID)
                    return false;
                if ((RefTypeID.Is(item.TypeID, 0, 3, 2, 1, 1) || RefTypeID.Is(item.TypeID, 0, 3, 2, 1, 2))
                    && pc.CosMgr.FindDataByCosID(unchecked((uint)item.Record.Data))?.Cos != null)
                {
                    Log.AppendTimestampedLine("InteractionAbuser.log",
                        $"trade_p2p::VerifyLoadedItemValidity, {TradeManager.SourceFile}, 142, CharID:{pc.CharID}");
                    return false;
                }
            }
        }
        return true;
    }

    /// <summary>
    /// TRADE_INFO::AssignReceiverSlots: the items of each side get the first empty slots (from
    /// 13) of the other player; false when they do not fit.
    /// </summary>
    public bool AssignReceiverSlots(Game game)
    {
        PlayerCharacter?[] pcs = [game.FindPlayerByGameID(Sides[0].ID), game.FindPlayerByGameID(Sides[1].ID)];
        for (int i = 0; i < 2; ++i)
        {
            ItemStorage inventory = pcs[i == 0 ? 1 : 0]!.Inventory;
            TradeSide side = Sides[i != 0 ? 1 : 0];
            if (side.Items.Count > inventory.CountEmptySlot(PlayerCharacter.FirstBagSlot, -1))
                return false;
            int nFirst = PlayerCharacter.FirstBagSlot;
            foreach (TradeItem entry in side.Items)
            {
                byte bySlot = inventory.FindFirstEmptySlot(nFirst);
                if (bySlot == 0xFF)
                    return false;
                entry.DestSlot = bySlot;
                nFirst = bySlot + 1;
            }
        }
        return true;
    }
}
