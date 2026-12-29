using JmxVsro.GameServer.Items.Enchant;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Items.Alchemy;

/// <summary>
/// CMakeStuff_ResolveMaterial (MakeStuff.cpp, kind 1): each item 3-3-11-4 of the request is
/// resolved into the four materials of its parameters for rondos (ITEM_ETC_ARCHEMY_RONDO_01):
/// count x (price / 1000 + 1); one item per step.
/// </summary>
public sealed class MakeStuffResolveMaterial(Game game, PlayerCharacter pc) : MakeStuff(game, pc)
{
    /// <summary>RONDO_CODE_NAME.</summary>
    public const string RondoCodeName = "ITEM_ETC_ARCHEMY_RONDO_01";
    /// <summary>LOG_ITEM_RESOLVE (0x8A).</summary>
    public const byte LogOpResolve = 0x8A;

    // MAKESTUFF_RONDO_LOG (+08): the counts [0..3], the reference ID [4], the rondo [5]; the names.
    private readonly uint[] _log = new uint[6];
    private readonly string[] _logNames = [string.Empty, string.Empty, string.Empty, string.Empty];
    // +90 m_dwCount: the stock count of the item of the step.
    private uint _dwCount;

    private static bool Is3_3_11_4(InventoryItem item) => RefTypeID.Is(item.TypeID, 0, 3, 3, 11, 4);

    /// <summary>
    /// CMakeStuff_ResolveMaterial::AddItem (MakeStuff.cpp:317): a 3-3-11-4 item goes to the request
    /// with its stock count (else 0x5806).
    /// </summary>
    public override ushort AddItem(InventoryItem? item, byte bySlot)
    {
        if (item == null || !Is3_3_11_4(item))
            return MakeStuffError.Item;
        State.Owned.Add(new MakeStuffEntry { Slot = bySlot, Item = item, Count = item.StockCount });
        return 1;
    }

    /// <summary>CMakeStuff_ResolveMaterial::Prepare: the rondo stacks of ITEM_ETC_ARCHEMY_RONDO_01 (none: 0x5806).</summary>
    public override ushort Prepare() => CollectRondo(RondoCodeName);

    /// <summary>
    /// CMakeStuff_ResolveMaterial::HasEnoughRondo (MakeStuff.cpp:341): the rondo stacks hold
    /// count x (price / 1000 + 1).
    /// </summary>
    private bool HasEnoughRondo(InventoryItem item, out uint dwNeeded)
    {
        dwNeeded = unchecked(_dwCount * (RefPrice(item) / 1000 + 1));
        uint dwHave = 0;
        foreach (MakeStuffEntry entry in State.RondoStacks)
        {
            if (entry.Count != 0)
                dwHave += entry.Count;
        }
        return dwHave >= dwNeeded;
    }

    /// <summary>
    /// CMakeStuff_ResolveMaterial::HasRoomForMaterials (MakeStuff.cpp:365): each material takes
    /// count x Params[i].Param: above a full stack it needs that many more slots, below one it fits
    /// an existing stack (a free slot less needed); the inventory needs 4 plus the extra stacks. A
    /// material whose code name is unknown asserts.
    /// </summary>
    private bool HasRoomForMaterials(InventoryItem item)
    {
        byte byFree = PC.FindEmptySlotNum(InventoryOps.KindInventory, out _);
        byte byNeeded = 4;
        for (int i = 0; i < 4; ++i)
        {
            string codeName = ParamDesc(item, i);
            RefObjItem? reference = FindRefItem(codeName);
            if (reference == null)
            {
                Diagnostics.AssertFail("CMakeStuff_ResolveMaterial::HasRoomForMaterials: " + codeName);
                return false;
            }
            uint dwTotal = unchecked(_dwCount * ItemParam(item, i));
            uint dwMaxStack = unchecked((uint)reference.MaxStack);
            if (dwTotal > dwMaxStack)
                byNeeded = unchecked((byte)(byNeeded + (byte)(dwTotal / dwMaxStack)));
            else if (dwTotal < dwMaxStack)
            {
                if (PC.Inventory.FindStackSlotByCodeName(RefData, codeName, (int)dwTotal) != 0xFF)
                    byFree = unchecked((byte)(byFree + 1));
            }
        }
        return byFree >= byNeeded;
    }

    /// <summary>
    /// CMakeStuff_ResolveMaterial::AddMaterials (MakeStuff.cpp:398): the four materials in full
    /// stacks first, then the rest (AddItem_EXT kind 0, answer 4; 1 or 0x189A accepted, otherwise
    /// asserted); the log keeps each count and the name from character 25 on. Then the item of the
    /// slot goes (DelItem_EXT of the count).
    /// </summary>
    private bool AddMaterials(InventoryItem item, uint dwSlot)
    {
        _log[4] = unchecked((uint)item.Record.RefItemID);
        for (int i = 0; i < 4; ++i)
        {
            string codeName = ParamDesc(item, i);
            if (codeName.Length == 0)
                return false;
            RefObjItem? reference = FindRefItem(codeName);
            if (reference == null)
            {
                Diagnostics.AssertFail("CMakeStuff_ResolveMaterial::AddMaterials: " + codeName);
                return false;
            }
            uint dwTotal = unchecked(ItemParam(item, i) * _dwCount);
            _log[i] = dwTotal;
            _logNames[i] = codeName.Length > 25 ? codeName[25..] : string.Empty;
            uint dwMaxStack = unchecked((uint)reference.MaxStack);
            ushort wResult;
            if (dwTotal > dwMaxStack)
            {
                for (;;)
                {
                    PC.AddItemExt(Game, InventoryOps.KindInventory, codeName, (int)dwMaxStack, out wResult, 4, 0, 0, 0, false, 0);
                    if (wResult != AddItemDone && wResult != AddItemDone2)
                    {
                        Diagnostics.AssertFail("CMakeStuff_ResolveMaterial::AddMaterials: full stack");
                        return false;
                    }
                    dwMaxStack = unchecked((uint)reference.MaxStack);
                    dwTotal -= dwMaxStack;
                    if (dwTotal <= dwMaxStack)
                        break;
                }
            }
            PC.AddItemExt(Game, InventoryOps.KindInventory, codeName, (int)dwTotal, out wResult, 4, 0, 0, 0, false, 0);
            if (wResult != AddItemDone && wResult != AddItemDone2)
            {
                Diagnostics.AssertFail("CMakeStuff_ResolveMaterial::AddMaterials: rest");
                return false;
            }
        }
        InventoryOps.DelItemExt(Game, PC, InventoryOps.KindInventory, (byte)dwSlot, (int)_dwCount, out ushort wDel, 4, 0);
        if (wDel == 1)
            return true;
        Diagnostics.AssertFail("CMakeStuff_ResolveMaterial::AddMaterials: delete");
        return false;
    }

    /// <summary>CMakeStuff_ResolveMaterial::ConsumeRondo: the check of the rondo stacks, then the delete.</summary>
    private bool ConsumeRondo(uint dwNeeded) => CheckRondoStacks(RondoCodeName, dwNeeded) && DeleteRondo(dwNeeded);

    /// <summary>
    /// CMakeStuff_ResolveMaterial::Execute (MakeStuff.cpp:459): the first item of the request with
    /// a count left (none: 2) needs its rondos (else 0x5807); its count becomes 0; a 3-3-11-4 needs
    /// the room for its materials (else 0x5808) and is resolved into them (else 2); the rondos are
    /// consumed (else 2); the item log 0x8A {0xFF, 0xFF, count} with the counts and names; the
    /// answer 0xB155 {1, 2, slot, DWORD count}.
    /// </summary>
    public override ushort Execute()
    {
        List<MakeStuffEntry> items = State.Owned;
        int i = 0;
        for (; ; ++i)
        {
            if (i >= items.Count)
                return 2;
            if (items[i].Count != 0)
                break;
        }
        InventoryItem? item = items[i].Item;
        uint dwSlot = items[i].Slot;
        if (item == null)
        {
            Diagnostics.AssertFail("CMakeStuff_ResolveMaterial::Execute: no item");
            return 2;
        }
        _dwCount = item.StockCount;
        if (!HasEnoughRondo(item, out uint dwNeeded))
            return MakeStuffError.Rondo;
        items[i].Count = 0;
        if (Is3_3_11_4(item))
        {
            if (!HasRoomForMaterials(item))
                return MakeStuffError.InventoryFull;
            if (!AddMaterials(item, dwSlot))
                return 2;
        }
        if (!ConsumeRondo(dwNeeded))
            return 2;
        _log[5] = dwNeeded;
        Game.Services.Log.LogItem(PC, null, LogOpResolve, 0xFF, 0xFF, _dwCount, 0, _log, _logNames, 0);
        if (PC.AllocClientMsg(MsgMakeStuffAck) is { } msg)
        {
            msg.WriteByte(1).WriteByte(2).WriteByte((byte)dwSlot).WriteUInt32(_dwCount);
            PC.SendClientMsg(msg);
        }
        return 1;
    }

    /// <summary>CMakeStuff_ResolveMaterial::CheckItem (MakeStuff.cpp:509): a 3-3-11-4 not yet in the request (else 2).</summary>
    public override ushort CheckItem(InventoryItem item, int nIndex, byte bySlot)
    {
        if (!Is3_3_11_4(item))
            return 2;
        foreach (MakeStuffEntry entry in State.Owned)
        {
            if (entry.Slot == bySlot)
                return 2;
        }
        return 1;
    }
}
