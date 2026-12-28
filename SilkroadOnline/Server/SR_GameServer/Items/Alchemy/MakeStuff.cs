using JmxVsro.GameServer.Items.Enchant;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Items.Alchemy;

/// <summary>The errors of the make-stuff objects (MakeStuff.h MAKESTUFF_ERR_*).</summary>
public static class MakeStuffError
{
    /// <summary>MAKESTUFF_ERR_ITEM: no item / wrong kind / no rondo.</summary>
    public const ushort Item = 0x5806;
    /// <summary>MAKESTUFF_ERR_RONDO: too few rondos.</summary>
    public const ushort Rondo = 0x5807;
    /// <summary>MAKESTUFF_ERR_INVENTORY_FULL.</summary>
    public const ushort InventoryFull = 0x5808;
    /// <summary>MAKESTUFF_ERR_MATERIAL: the compound misses a material.</summary>
    public const ushort Material = 0x5809;
    /// <summary>MAKESTUFF_ERR_NO_COUNT: a request with no item.</summary>
    public const ushort NoCount = 0x5810;
    /// <summary>MAKESTUFF_ERR_INVALID_SLOT.</summary>
    public const ushort InvalidSlot = 0x5811;
    /// <summary>MAKESTUFF_ERR_ITEM_SET: the equipment resolution has its item.</summary>
    public const ushort ItemSet = 0x5812;
    /// <summary>MAKESTUFF_ERR_MAGPARAM_NREP: the equipment has the 'nrep' parameter.</summary>
    public const ushort MagParamNoRepair = 0x5813;
    /// <summary>MAKESTUFF_ERR_MAGPARAM_REP: the equipment has the 'rep' parameter.</summary>
    public const ushort MagParamRepair = 0x5815;
    /// <summary>MAKESTUFF_ERR_AVATAR.</summary>
    public const ushort Avatar = 0x5816;
    /// <summary>MAKESTUFF_ERR_DEVIL_SPIRIT.</summary>
    public const ushort DevilSpirit = 0x5817;
}

/// <summary>
/// CMakeStuff (MakeStuff.h): a temporary make-stuff object of a player: it checks the items of
/// a request (<see cref="CheckItem"/>, <see cref="AddItem"/>) and keeps them in the player's
/// make-stuff block, then runs a step (<see cref="Execute"/>). The helpers are the ones the
/// original has in its anonymous namespaces (MakeStuff.cpp, MakeStuff_ResolveEquip.cpp).
/// </summary>
public abstract class MakeStuff(Game game, PlayerCharacter pc)
{
    /// <summary>MSG_MAKESTUFF_ACK.</summary>
    public const ushort MsgMakeStuffAck = 0xB155;
    /// <summary>The AddItem_EXT results that count as added (1, and 0x189A: on a stack).</summary>
    public const ushort AddItemDone = 1;
    /// <summary>ADD_ITEM_DONE_2.</summary>
    public const ushort AddItemDone2 = PlayerCharacter.AddItemStacked;

    /// <summary>The game.</summary>
    protected Game Game { get; } = game;
    /// <summary>m_pPC.</summary>
    protected PlayerCharacter PC { get; } = pc;
    /// <summary>The reference data.</summary>
    protected ReferenceData RefData => Game.Services.RefData;
    /// <summary>The make-stuff block of the player.</summary>
    protected MakeStuffState State => PC.MakeStuff;

    /// <summary>Slot 0: the item of the request.</summary>
    public abstract ushort AddItem(InventoryItem? item, byte bySlot);
    /// <summary>Slot 1: what the request needs before its items.</summary>
    public abstract ushort Prepare();
    /// <summary>Slot 2: the step.</summary>
    public abstract ushort Execute();
    /// <summary>Slot 3: the check of the item of index <paramref name="nIndex"/> of the request.</summary>
    public abstract ushort CheckItem(InventoryItem item, int nIndex, byte bySlot);

    /// <summary>rand() of the original.</summary>
    protected int Rand() => Game.Services.Enchant.Rand();

    /// <summary>
    /// StrEqualNoCase: CompareStringA with NORM_IGNORECASE | NORM_IGNOREKANATYPE (the code names
    /// are ASCII).
    /// </summary>
    protected static bool StrEqualNoCase(string? s1, string? s2) => string.Equals(s1 ?? string.Empty, s2 ?? string.Empty, StringComparison.OrdinalIgnoreCase);

    /// <summary>The code name of the item's reference.</summary>
    protected static string CodeNameOf(InventoryItem item) => item.Record.RefObj?.CodeName128 ?? string.Empty;

    /// <summary>CGItem::GetRefParamDesc: Params[nIndex].Desc of the item's reference (empty without one).</summary>
    protected static string ParamDesc(InventoryItem item, int nIndex) =>
        item.RefItem is { } reference && nIndex < reference.Params.Count ? reference.Params[nIndex].Desc : string.Empty;

    /// <summary>GetItemParam: Params[nIndex].Param of the reference item; 0 for an index from 20 on or no reference.</summary>
    protected static uint ItemParam(InventoryItem item, int nIndex) =>
        item.RefItem is { } reference && nIndex < reference.Params.Count ? unchecked((uint)reference.Params[nIndex].Param) : 0;

    /// <summary>FindRefItem: the reference object of the code name as an item (FindObjByCodeName).</summary>
    protected RefObjItem? FindRefItem(string codeName) => RefData.ObjectsByCodeName.GetValueOrDefault(codeName) as RefObjItem;

    /// <summary>CGItem::GetRefPrice: Price of the reference (+9C).</summary>
    protected static uint RefPrice(InventoryItem item) => unchecked((uint)(item.Record.RefObj?.Price ?? 0));

    private static bool IsRondoType(InventoryItem item) => RefTypeID.Is(item.TypeID, 0, 3, 3, 11, 6);

    /// <summary>
    /// CollectRondo (sub_5085D0 / sub_50A740): the rondo stacks (3-3-11-6) of the code name in the
    /// inventory (slots 13 up to the inventory size, inclusive) go to the rondo vector; 1, or
    /// 0x5806 for none.
    /// </summary>
    protected ushort CollectRondo(string codeName)
    {
        List<MakeStuffEntry> rondo = State.RondoStacks;
        rondo.Clear();
        int nLast = PC.Inventory.Size;
        for (int nSlot = PlayerCharacter.FirstBagSlot; nSlot <= nLast; ++nSlot)
        {
            InventoryItem? item = PC.Inventory[nSlot];
            if (item == null)
                continue;
            if (IsRondoType(item) && StrEqualNoCase(CodeNameOf(item), codeName))
                rondo.Add(new MakeStuffEntry { Slot = (uint)nSlot, Item = item, Count = item.StockCount });
        }
        return rondo.Count != 0 ? (ushort)1 : MakeStuffError.Item;
    }

    /// <summary>
    /// CheckRondoStacks (sub_508800 / sub_50AA50): every rondo stack with a count is still a rondo
    /// of the code name (an entry without item asserts) and they hold at least
    /// <paramref name="dwNeeded"/>.
    /// </summary>
    protected bool CheckRondoStacks(string codeName, uint dwNeeded)
    {
        uint dwHave = 0;
        foreach (MakeStuffEntry entry in State.RondoStacks)
        {
            if (entry.Count == 0)
                continue;
            if (entry.Item == null)
            {
                Diagnostics.AssertFail("CheckRondoStacks: no item");
                return false;
            }
            if (!IsRondoType(entry.Item) || !StrEqualNoCase(CodeNameOf(entry.Item), codeName))
                return false;
            dwHave += entry.Count;
        }
        return dwHave >= dwNeeded;
    }

    /// <summary>
    /// DeleteRondo (sub_508F20 / sub_50BD30): <paramref name="dwNeeded"/> rondos are deleted stack by
    /// stack (DelItem_EXT kind 0, answer 4; an emptied stack forgets its item). A failed delete asserts: false.
    /// </summary>
    protected bool DeleteRondo(uint dwNeeded)
    {
        foreach (MakeStuffEntry entry in State.RondoStacks)
        {
            uint dwCount = entry.Count;
            if (dwCount == 0)
                continue;
            if (dwNeeded < dwCount)
            {
                InventoryOps.DelItemExt(Game, PC, InventoryOps.KindInventory, (byte)entry.Slot, (int)dwNeeded, out ushort wPart, 4, 0);
                if (wPart == 1)
                {
                    entry.Count -= dwNeeded;
                    return true;
                }
                Diagnostics.AssertFail("DeleteRondo: part of a stack");
                return false;
            }
            InventoryOps.DelItemExt(Game, PC, InventoryOps.KindInventory, (byte)entry.Slot, (int)dwCount, out ushort wResult, 4, 0);
            if (wResult != 1)
            {
                Diagnostics.AssertFail("DeleteRondo: a stack");
                return false;
            }
            dwNeeded -= entry.Count;
            entry.Item = null;
            entry.Count = 0;
            if (dwNeeded == 0)
                return true;
        }
        return true;
    }

    /// <summary>CMakeStuff::HasEmptySlot: the inventory has an empty slot from 13 (FindEmptySlotNum kind 0).</summary>
    protected bool HasEmptySlot() => PC.FindEmptySlotNum(InventoryOps.KindInventory, out _) != 0;

    /// <summary>
    /// CMakeStuff::PickParamByte (MakeStuff.cpp:753): a random one of the non-zero bytes of
    /// Params[1].Param of the reference (rand() % their count); 0 without one.
    /// </summary>
    protected byte PickParamByte(RefObjItem? reference)
    {
        if (reference == null)
            return 0;
        List<byte> bytes = [];
        AddNonZeroBytes(bytes, unchecked((uint)reference.Params[1].Param));
        if (bytes.Count == 0)
            return 0;
        return bytes[Rand() % bytes.Count];
    }

    /// <summary>
    /// CMakeStuff::PickElementByte (MakeStuff_ResolveEquip.cpp): a random one of the non-zero bytes
    /// of Params[1] and Params[2] of the reference; 0 without one.
    /// </summary>
    protected byte PickElementByte(RefObjItem? reference)
    {
        if (reference == null)
            return 0;
        List<byte> bytes = [];
        AddNonZeroBytes(bytes, unchecked((uint)reference.Params[1].Param));
        AddNonZeroBytes(bytes, unchecked((uint)reference.Params[2].Param));
        if (bytes.Count == 0)
            return 0;
        return bytes[Rand() % bytes.Count];
    }

    private static void AddNonZeroBytes(List<byte> bytes, uint dwParam)
    {
        for (int nShift = 0; nShift < 32; nShift += 8)
        {
            byte by = (byte)((dwParam & (0xFFu << nShift)) >> nShift);
            if (by != 0)
                bytes.Add(by);
        }
    }
}
