using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Objects;

/// <summary>
/// GOBJPC_TOKEN: a token stack of the inventory found for a token currency: its slot, the item
/// and the count still to pay with.
/// </summary>
public sealed class PlayerToken
{
    /// <summary>nSlot.</summary>
    public int Slot;
    /// <summary>pItem (null once the stack is used up).</summary>
    public InventoryItem? Item;
    /// <summary>nCount.</summary>
    public uint Count;
}

// The token currencies 6 .. 10 of an NPC shop purchase (operation 0x2B): the token stacks of the
// inventory (CGObjPC m_mapToken, GetTokens / ReleaseTokens / PayWithTokens, GObjPC.cpp:10854).
public sealed partial class PlayerCharacter
{
    /// <summary>TOKEN_UPDATE_OPERATION: the sub-update of a used token stack.</summary>
    public const byte TokenUpdateOperation = 0x0F;

    private readonly SortedDictionary<int, List<PlayerToken>> _tokens = [];

    /// <summary>
    /// TokenKind_GetItemName (GObjPC.cpp:1718): the code name of the token item of a kind (6 .. 10),
    /// null (asserted) for another kind.
    /// </summary>
    public static string? TokenItemName(int nKind)
    {
        switch (nKind)
        {
            case 6: return "ITEM_ETC_SD_TOKEN_01";
            case 7: return "ITEM_ETC_SD_TOKEN_02";
            case 8: return "ITEM_ETC_SD_TOKEN_03";
            case 9: return "ITEM_ETC_SD_TOKEN_04";
            case 10: return "ITEM_ETC_ARENA_COIN";
            default:
                Diagnostics.AssertFail("TokenKind_GetItemName: kind " + nKind);
                return null;
        }
    }

    /// <summary>
    /// CGObjPC::GetTokens: with <paramref name="bRefresh"/> the stacks of the bag (from slot 13) whose
    /// item is a token (TypeID 3-3-5-1) of the kind's code name are taken again (none: the kind
    /// leaves the map); then the stacks of the kind, null without any.
    /// </summary>
    public List<PlayerToken>? GetTokens(int nKind, bool bRefresh)
    {
        string? name = TokenItemName(nKind);
        if (bRefresh)
        {
            List<PlayerToken> tokens = [];
            int nSize = Inventory.Capacity;
            for (int nSlot = FirstBagSlot; nSlot < nSize; ++nSlot)
            {
                if (Inventory[nSlot] is not { } item || !RefTypeID.Is(item.TypeID, 0, 3, 3, 5, 1))
                    continue;
                if (!string.Equals(item.Record.RefObj?.CodeName128, name, StringComparison.Ordinal))
                    continue;
                tokens.Add(new PlayerToken { Slot = nSlot, Item = item, Count = item.StockCount });
            }
            if (tokens.Count == 0)
                _tokens.Remove(nKind);
            else
                _tokens[nKind] = tokens;
        }
        return _tokens.GetValueOrDefault(nKind);
    }

    /// <summary>
    /// Shop_GetTokenCount (GPackageItem.cpp:475): the stacks of the kind are refreshed; false without
    /// any, else the sum of their counts.
    /// </summary>
    public bool GetTokenCount(int nKind, out uint dwCount)
    {
        dwCount = 0;
        List<PlayerToken>? tokens = GetTokens(nKind, true);
        if (tokens == null || tokens.Count == 0)
            return false;
        foreach (PlayerToken token in tokens)
            dwCount += token.Count;
        return true;
    }

    /// <summary>CGObjPC::ReleaseTokens (0x4F1DA0): the token stacks are forgotten.</summary>
    public void ReleaseTokens() => _tokens.Clear();

    /// <summary>
    /// CGObjPC::PayWithTokens (0x4F1EE0): the price of the kind (<paramref name="update"/>'s cost) is
    /// taken from the kind's stacks in order. A stack that covers the rest loses it (its record's
    /// group 2 dirty bit cleared); a smaller one is used up and leaves the inventory. Each stack used
    /// adds a sub-update (operation 0x0F, its slot, the reference ID, the kind and the old count,
    /// 2, the serial, answer byte 8, the count left).
    /// </summary>
    public void PayWithTokens(StorageUpdate update, int nKind)
    {
        if (GetTokens(nKind, false) is not { } tokens)
            return;
        long nRemain = update.Costs[nKind];
        foreach (PlayerToken token in tokens)
        {
            InventoryItem item = token.Item!;
            StorageUpdate sub = new()
            {
                PC = this,
                PC2 = this,
                Operation = TokenUpdateOperation,
                SrcSlot = unchecked((byte)token.Slot),
                ItemSerial = item.Record.Serial64,
                By08 = 8,
            };
            sub.Params[1] = unchecked((uint)item.Record.RefItemID);
            sub.Params[2] = (ushort)nKind | (uint)(ushort)token.Count << 16;
            sub.Params[3] = 2;
            if (nRemain < token.Count)
            {
                token.Count -= unchecked((uint)nRemain);
                sub.Count = unchecked((ushort)token.Count);
                item.StockCount = unchecked((ushort)(item.StockCount - (int)nRemain));
                item.Record.ClearDirty(2);
                nRemain = 0;
            }
            else
            {
                nRemain -= token.Count;
                token.Count = 0;
                sub.Count = 0;
                token.Item = null;
                Inventory.RemoveItem(token.Slot);
            }
            update.Subs.Add(sub);
            if (nRemain == 0)
                break;
        }
    }
}
