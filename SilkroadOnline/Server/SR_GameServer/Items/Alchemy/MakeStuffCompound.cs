using JmxVsro.GameServer.Items.Enchant;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Items.Alchemy;

/// <summary>
/// CMakeStuff_Compound (MakeStuff.cpp, kind 2): a recipe (3-3-11-3) and its four materials
/// (3-3-11-5) make the item of the recipe's fifth parameter.
/// </summary>
public sealed class MakeStuffCompound(Game game, PlayerCharacter pc) : MakeStuff(game, pc)
{
    /// <summary>LOG_ITEM_COMPOUND (0x88).</summary>
    public const byte LogOpCompound = 0x88;

    private static bool IsRecipe(InventoryItem item) => RefTypeID.Is(item.TypeID, 0, 3, 3, 11, 3);
    private static bool IsMaterial(InventoryItem item) => RefTypeID.Is(item.TypeID, 0, 3, 3, 11, 5);

    /// <summary>
    /// CMakeStuff_Compound::AddItem (MakeStuff.cpp:529): the recipe only as the first item, the
    /// materials only behind one (else 0x5806); the entry keeps the stock count.
    /// </summary>
    public override ushort AddItem(InventoryItem? item, byte bySlot)
    {
        if (item == null)
            return MakeStuffError.Item;
        bool bRecipe = false;
        if (IsRecipe(item))
        {
            if (State.Owned.Count != 0)
                return MakeStuffError.Item;
            bRecipe = true;
        }
        if (IsMaterial(item))
        {
            if (State.Owned.Count == 0)
                return MakeStuffError.Item;
        }
        else if (!bRecipe)
            return MakeStuffError.Item;
        State.Owned.Add(new MakeStuffEntry { Slot = bySlot, Item = item, Count = item.StockCount });
        return 1;
    }

    /// <summary>CMakeStuff_Compound::Prepare (0x506380): 1.</summary>
    public override ushort Prepare() => 1;

    /// <summary>
    /// CMakeStuff_Compound::CheckMaterials (MakeStuff.cpp:567): each of the four materials of the
    /// recipe needs an item of the request (from the second on) with its code name and at least the
    /// recipe's count; a matching name with too few is passed over.
    /// </summary>
    private bool CheckMaterials()
    {
        InventoryItem? recipe = State.Owned[0].Item;
        if (recipe == null || !IsRecipe(recipe))
            return false;
        int nFound = 0;
        bool bResult = false;
        for (int nParam = 0; nParam < 4; ++nParam)
        {
            string codeName = ParamDesc(recipe, nParam);
            if (codeName.Length == 0)
                return false;
            if (FindRefItem(codeName) == null)
            {
                Diagnostics.AssertFail("CMakeStuff_Compound::CheckMaterials: " + codeName);
                return false;
            }
            uint dwCount = ItemParam(recipe, nParam);
            for (int i = 1; i < State.Owned.Count; ++i)
            {
                InventoryItem? item = State.Owned[i].Item;
                if (item == null)
                    return false;
                if (StrEqualNoCase(codeName, CodeNameOf(item)) && dwCount <= State.Owned[i].Count)
                {
                    ++nFound;
                    break;
                }
            }
            bResult = true;
        }
        if (nFound != 4)
            return false;
        return bResult;
    }

    /// <summary>
    /// CMakeStuff_Compound::ConsumeMaterials (MakeStuff.cpp:610): each material is test-deleted
    /// (mode 1) from the first item of its name (a material without a matching item keeps slot 0
    /// and is deleted from there), then all four are deleted, then one recipe. A failed delete asserts.
    /// </summary>
    private bool ConsumeMaterials()
    {
        uint[] adwCount = new uint[4];
        uint[] adwSlot = new uint[4];
        InventoryItem? recipe = State.Owned[0].Item;
        if (recipe == null)
            return false;
        ushort wResult;
        for (int nParam = 0; nParam < 4; ++nParam)
        {
            string codeName = ParamDesc(recipe, nParam);
            if (codeName.Length == 0)
                return false;
            if (FindRefItem(codeName) == null)
            {
                Diagnostics.AssertFail("CMakeStuff_Compound::ConsumeMaterials: " + codeName);
                return false;
            }
            uint dwCount = ItemParam(recipe, nParam);
            adwCount[nParam] = dwCount;
            int i;
            for (i = 1; i < State.Owned.Count; ++i)
            {
                InventoryItem? item = State.Owned[i].Item;
                if (item == null)
                {
                    Diagnostics.AssertFail("CMakeStuff_Compound::ConsumeMaterials: no item");
                    return false;
                }
                if (StrEqualNoCase(codeName, CodeNameOf(item)))
                    break;
            }
            if (i >= State.Owned.Count)
                continue;
            adwSlot[nParam] = State.Owned[i].Slot;
            InventoryOps.DelItemExt(Game, PC, InventoryOps.KindInventory, (byte)adwSlot[nParam], (int)dwCount, out wResult, 4, 1);
            if (wResult != 1)
            {
                Diagnostics.AssertFail("CMakeStuff_Compound::ConsumeMaterials: test delete");
                return false;
            }
        }
        for (int k = 0; k < 4; ++k)
        {
            InventoryOps.DelItemExt(Game, PC, InventoryOps.KindInventory, (byte)adwSlot[k], (int)adwCount[k], out wResult, 4, 0);
            if (wResult != 1)
            {
                Diagnostics.AssertFail("CMakeStuff_Compound::ConsumeMaterials: delete");
                return false;
            }
        }
        InventoryOps.DelItemExt(Game, PC, InventoryOps.KindInventory, (byte)State.Owned[0].Slot, 1, out wResult, 4, 0);
        if (wResult == 1)
            return true;
        Diagnostics.AssertFail("CMakeStuff_Compound::ConsumeMaterials: recipe");
        return false;
    }

    /// <summary>
    /// CMakeStuff_Compound::CreateResult (MakeStuff.cpp:671): the item of the recipe's Params[4]
    /// Desc (an unknown one asserts) goes to the first empty bag slot as a new stack (AddItem_EXT
    /// bNewStack, the plus a random byte of its Params[1] for a 3-3-11-1 / -2 item; 1 or 0x189A,
    /// else asserted); when the slot holds the item, the item log 0x88 {slot, 0xFF, recipe RefItemID};
    /// then the materials are consumed.
    /// </summary>
    private bool CreateResult()
    {
        InventoryItem? recipe = State.Owned[0].Item;
        if (recipe == null)
            return false;
        string codeName = recipe.RefItem is { } recipeRef ? recipeRef.Params[4].Desc : string.Empty;
        if (codeName.Length == 0)
            return false;
        RefObjItem? reference = FindRefItem(codeName);
        if (reference == null)
        {
            Diagnostics.AssertFail("CMakeStuff_Compound::CreateResult: " + codeName);
            return false;
        }
        byte byParam = 0;
        if (RefTypeID.Is(reference.TypeID, 0, 3, 3, 11, 1) || RefTypeID.Is(reference.TypeID, 0, 3, 3, 11, 2))
            byParam = PickParamByte(reference);
        byte bySlot = PC.Inventory.FindFirstEmptySlot(PlayerCharacter.FirstBagSlot);
        PC.AddItemExt(Game, InventoryOps.KindInventory, codeName, 1, out ushort wResult, 0, 0, 0, 0, true, byParam);
        if (wResult != AddItemDone && wResult != AddItemDone2)
        {
            Diagnostics.AssertFail("CMakeStuff_Compound::CreateResult: add");
            return false;
        }
        if (PC.Inventory[bySlot] is { } created && StrEqualNoCase(CodeNameOf(created), codeName))
            Game.Services.Log.LogItem(PC, null, LogOpCompound, bySlot, 0xFF, unchecked((uint)recipe.Record.RefItemID), 0, null, null, 0);
        if (ConsumeMaterials())
            return true;
        Diagnostics.AssertFail("CMakeStuff_Compound::CreateResult: consume");
        return false;
    }

    /// <summary>
    /// CMakeStuff_Compound::Execute (MakeStuff.cpp:712): the materials (else 0x5809), an empty slot
    /// (else 0x5808), the result (else 2); the recipe's count goes down by one; the answer 0xB155
    /// {1, 2, the recipe slot, DWORD 1}.
    /// </summary>
    public override ushort Execute()
    {
        if (State.Owned.Count == 0)
            return 2;
        if (!CheckMaterials())
            return MakeStuffError.Material;
        if (!HasEmptySlot())
            return MakeStuffError.InventoryFull;
        if (!CreateResult())
            return 2;
        --State.Owned[0].Count;
        if (PC.AllocClientMsg(MsgMakeStuffAck) is { } msg)
        {
            msg.WriteByte(1).WriteByte(2).WriteByte((byte)State.Owned[0].Slot).WriteUInt32(1);
            PC.SendClientMsg(msg);
        }
        return 1;
    }

    /// <summary>CMakeStuff_Compound::CheckItem (MakeStuff.cpp:735): the first item must be a recipe, the others materials (else 2).</summary>
    public override ushort CheckItem(InventoryItem item, int nIndex, byte bySlot)
    {
        if (nIndex != 0)
            return IsMaterial(item) ? (ushort)1 : (ushort)2;
        return IsRecipe(item) ? (ushort)1 : (ushort)2;
    }
}
