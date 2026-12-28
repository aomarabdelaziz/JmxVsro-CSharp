using JmxVsro.GameServer.Items.Enchant;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Items.Alchemy;

/// <summary>
/// ALCHEMY_RESOLVE_RESULT (MakeStuff_ResolveEquip.h, 0xBC): two pairs of elements (0 .. 3 = earth
/// / water / fire / wind) with their counts, up to two materials of each of two kinds with a
/// parameter byte, the grade item of the alchemy merit.
/// </summary>
public sealed class AlchemyResolveResult
{
    /// <summary>+00 adwElemA.</summary>
    public uint[] ElemA { get; } = new uint[2];
    /// <summary>+08 anCountA.</summary>
    public int[] CountA { get; } = new int[2];
    /// <summary>+10 adwElemB.</summary>
    public uint[] ElemB { get; } = new uint[2];
    /// <summary>+18 anCountB.</summary>
    public int[] CountB { get; } = new int[2];
    /// <summary>+20 nMatA: at most 2 are added.</summary>
    public int MatA;
    /// <summary>+24 nMatB.</summary>
    public int MatB;
    /// <summary>+28 astrMatA: 3-3-11-2 items.</summary>
    public string[] MatANames { get; } = [string.Empty, string.Empty];
    /// <summary>+60 abyMatA.</summary>
    public byte[] MatAParams { get; } = new byte[2];
    /// <summary>+64 astrMatB: 3-3-11-1 / 3-3-11-7 items.</summary>
    public string[] MatBNames { get; } = [string.Empty, string.Empty];
    /// <summary>+9C abyMatB.</summary>
    public byte[] MatBParams { get; } = new byte[2];
    /// <summary>+A0 strGradeItem.</summary>
    public string GradeItem = string.Empty;
}

/// <summary>
/// CMakeStuff_ResolveEquip (MakeStuff_ResolveEquip.cpp; vftable 0xAF6B8C): an equipment is
/// resolved into elements, materials and a grade item for rondos (ITEM_ETC_ARCHEMY_RONDO_02):
/// price / 20000 + 1. The 0x7157 request (answer 0xB157) runs it at once.
/// </summary>
public sealed class MakeStuffResolveEquip(Game game, PlayerCharacter pc) : MakeStuff(game, pc)
{
    /// <summary>MSG_RESOLVE_EQUIP_ACK.</summary>
    public const ushort MsgResolveEquipAck = 0xB157;
    /// <summary>LOG_ITEM_RESOLVE_EQUIP (0x89).</summary>
    public const byte LogOpResolveEquip = 0x89;
    /// <summary>RONDO_2_CODE_NAME.</summary>
    public const string RondoCodeName = "ITEM_ETC_ARCHEMY_RONDO_02";
    /// <summary>The drop class of the first materials (3-3-11-2): m_aDropClass[20].</summary>
    public const int DropClassMatA = 20;
    /// <summary>The drop class of the second materials (3-3-11-1 / -7): m_aDropClass[19].</summary>
    public const int DropClassMatB = 19;

    // The degree indexes this table from 1 ("WIND_" for degree 0).
    private static readonly string[] s_elementParts =
    [
        "EARTH_", "WATER_", "FIRE_", "WIND_",
        "01", "02", "03", "04", "05", "06", "07", "08", "09", "10", "11", "12",
    ];
    private static readonly int[] s_divisors = [75, 140, 215, 290, 365, 458, 551, 660, 776, 903, 1035, 1180];
    private static readonly int[] s_stackDivisors =
        [18750, 34950, 53700, 72340, 91150, 114280, 137690, 164830, 193830, 225240, 258180, 294706];
    // The twelve ordered pairs of two different elements.
    private static readonly int[,] s_pairs =
    {
        { 0, 1 }, { 0, 2 }, { 0, 3 }, { 1, 0 }, { 1, 2 }, { 1, 3 },
        { 2, 0 }, { 2, 1 }, { 2, 3 }, { 3, 0 }, { 3, 1 }, { 3, 2 },
    };

    // +08 m_aEntry[9]: entry 0 the equipment, the others unused.
    private readonly MakeStuffEntry _equip = new();

    /// <summary>
    /// CMakeStuff_ResolveEquip::AddItem (0x50A6F0): an equipment (else 0x5806) as the one item of
    /// the request (a second one: 0x5812).
    /// </summary>
    public override ushort AddItem(InventoryItem? item, byte bySlot)
    {
        if (item == null || !item.IsEquip)
            return MakeStuffError.Item;
        if (_equip.Item != null)
            return MakeStuffError.ItemSet;
        _equip.Slot = bySlot;
        _equip.Item = item;
        _equip.Count = 1;
        return 1;
    }

    /// <summary>CMakeStuff_ResolveEquip::Prepare (0x50A740): the rondo stacks of ITEM_ETC_ARCHEMY_RONDO_02.</summary>
    public override ushort Prepare() => CollectRondo(RondoCodeName);

    /// <summary>
    /// CMakeStuff_ResolveEquip::HasEnoughRondo (sub_50A8C0): the equipment (an item 3-1) needs
    /// price / 20000 + 1 rondos; the rondo stacks up to the first one that is no longer a rondo of
    /// the code name hold as many.
    /// </summary>
    /// <remarks>The original reads an emptied stack through its null item; such a stack ends the count here.</remarks>
    private bool HasEnoughRondo(out uint dwNeeded)
    {
        dwNeeded = 0;
        InventoryItem? item = _equip.Item;
        if (item == null || !RefTypeID.Is(item.TypeID, 0, 3, 1))
            return false;
        dwNeeded = RefPrice(item) / 20000 + 1;
        uint dwHave = 0;
        foreach (MakeStuffEntry entry in State.RondoStacks)
        {
            InventoryItem? rondo = entry.Item;
            if (rondo == null || !RefTypeID.Is(rondo.TypeID, 0, 3, 3, 11, 6))
                break;
            if (!StrEqualNoCase(CodeNameOf(rondo), RondoCodeName))
                break;
            dwHave += entry.Count;
        }
        return dwHave >= dwNeeded;
    }

    /// <summary>
    /// CMakeStuff_ResolveEquip::AddElement (sub_50AFB0): <paramref name="nCount"/> of the element
    /// item ITEM_ETC_ARCHEMY_ELEMENT_&lt;element&gt;&lt;degree&gt; (an unknown one asserts) in full stacks,
    /// then the rest (AddItem_EXT with the test mode and the new stack flag); each new stack
    /// (result 1) counts, 0x189A is accepted, any other result fails.
    /// </summary>
    private bool AddElement(byte byElement, int nDegree, int nCount, int nTest, ref byte byCount, bool bNewStack)
    {
        int nDegreeIndex = 3 + nDegree;
        if (byElement >= 4 || (uint)nDegreeIndex >= (uint)s_elementParts.Length)
            return false;
        string codeName = "ITEM_ETC_ARCHEMY_ELEMENT_" + s_elementParts[byElement] + s_elementParts[nDegreeIndex];
        RefObjItem? reference = FindRefItem(codeName);
        if (reference == null)
        {
            Diagnostics.AssertFail("CMakeStuff_ResolveEquip::AddElement: " + codeName);
            return false;
        }
        int nMaxStack = reference.MaxStack;
        if (nCount <= 0)
            return true;
        ushort wResult;
        while (nMaxStack < nCount)
        {
            PC.AddItemExt(Game, InventoryOps.KindInventory, codeName, nMaxStack, out wResult, 0, 0, nTest, 0, bNewStack, 0);
            if (wResult == AddItemDone)
                ++byCount;
            else if (wResult != AddItemDone2)
                return false;
            nCount -= nMaxStack;
            if (nCount <= 0)
                return true;
        }
        PC.AddItemExt(Game, InventoryOps.KindInventory, codeName, nCount, out wResult, 0, 0, nTest, 0, bNewStack, 0);
        if (wResult == AddItemDone)
        {
            ++byCount;
            return true;
        }
        return wResult == AddItemDone2;
    }

    /// <summary>
    /// CMakeStuff_ResolveEquip::AddMaterial (sub_50B2C0) / AddGradeItem (sub_50B3D0): one item of
    /// the code name (with its parameter byte as the plus of a material); 1 or 0x189A counts, a
    /// failure outside the test logs "ALCHEMY : Why Fail Add Item : [%s] error_code[%d]".
    /// </summary>
    private bool AddOne(ref byte byCount, int nTest, string codeName, byte byParam, bool bNewStack)
    {
        PC.AddItemExt(Game, InventoryOps.KindInventory, codeName, 1, out ushort wResult, 0, 0, nTest, 0, bNewStack, byParam);
        if (wResult is AddItemDone or AddItemDone2)
        {
            ++byCount;
            return true;
        }
        if (nTest == 0)
            Diagnostics.Log(LogFlags.Fatal, $"ALCHEMY : Why Fail Add Item : [{codeName}] error_code[{wResult}]");
        return false;
    }

    /// <summary>
    /// CMakeStuff_ResolveEquip::HasRoomForResult (sub_50ABA0) with <paramref name="nTest"/> 1, and
    /// AddResult (sub_50BAF0) with 0: the elements, at most two materials of each kind and the
    /// grade item are added (test: counted); the test needs as many empty slots as new stacks.
    /// </summary>
    private bool AddResultItems(AlchemyResolveResult result, int nTest)
    {
        InventoryItem? item = _equip.Item;
        if (item == null || !item.IsEquip)
            return false;
        int nDegree = item.GetDegree();
        bool bNewStack = nTest != 0;
        byte byCount = 0;
        for (int i = 0; i < 2; ++i)
        {
            if (!AddElement((byte)result.ElemA[i], nDegree, result.CountA[i], nTest, ref byCount, bNewStack)
                || !AddElement((byte)result.ElemB[i], nDegree, result.CountB[i], nTest, ref byCount, bNewStack))
                return false;
        }
        if (result.MatA > 2)
            result.MatA = 2;
        for (int i = 0; i < result.MatA; ++i)
        {
            if (!AddOne(ref byCount, nTest, result.MatANames[i], result.MatAParams[i], bNewStack))
                return false;
        }
        if (result.MatB > 2)
            result.MatB = 2;
        for (int i = 0; i < result.MatB; ++i)
        {
            if (!AddOne(ref byCount, nTest, result.MatBNames[i], result.MatBParams[i], bNewStack))
                return false;
        }
        if (nTest == 0)
            return result.GradeItem.Length == 0 || AddOne(ref byCount, 0, result.GradeItem, 0, false);
        if (result.GradeItem.Length != 0 && !AddOne(ref byCount, 1, result.GradeItem, 0, true))
            return false;
        return PC.FindEmptySlotNum(InventoryOps.KindInventory, out _) >= byCount;
    }

    /// <summary>
    /// CMakeStuff_ResolveEquip::CalcResult (sub_50B4E0): two random element pairs; their counts
    /// ((rand % 6 + 15) / 100 + 0.025 x plus, (rand % 6 + 10) / 100 + 0.02 x plus) x price / the
    /// divisor of the degree, + 1; (rand % 6 + 5) x price / 100 / the stack divisor first materials
    /// (two drawn from drop class 20, 3-3-11-2 only) and (rand % 6 + 5) x (magic parameters x price)
    /// / 100 / the stack divisor second materials (two from drop class 19, 3-3-11-1 / -7); a merit
    /// whose low byte is set gives the grade item of that byte (none asserts). False on failure.
    /// </summary>
    /// <remarks>
    /// The original indexes its divisor tables by the degree from 1 without a check; a degree
    /// outside 1 .. 12 fails here.
    /// </remarks>
    private bool CalcResult(AlchemyResolveResult result)
    {
        InventoryItem? item = _equip.Item;
        if (item == null || !item.IsEquip)
            return false;
        int nPrice = item.Record.RefObj?.Price ?? 0;
        int nOptLevel = item.Record.OptLevel;
        int nDegree = item.GetDegree();
        byte byMagParamNum = item.Record.MagParamNum;
        if (byMagParamNum > 12)
        {
            Diagnostics.Log(LogFlags.FatalToFile, $"Item's MagParamNum({byMagParamNum}) is out of range");
            Diagnostics.AssertFail("CMakeStuff_ResolveEquip::CalcResult: MagParamNum");
        }
        if (nDegree < 1 || nDegree > s_divisors.Length)
            return false;
        int nMagParamNum = byMagParamNum;
        int nPairA = Rand() % 12;
        int nPairB = Rand() % 12;
        float fOptLevel = nOptLevel;
        double dOptA = (double)0.025f * fOptLevel;
        double dOptB = fOptLevel * (double)0.02f;
        float fPrice = nPrice;
        double dRatio = fPrice / (double)s_divisors[nDegree - 1];
        for (int i = 0; i < 2; ++i)
        {
            result.ElemA[i] = (uint)s_pairs[nPairA, i];
            result.ElemB[i] = (uint)s_pairs[nPairB, i];
            result.CountA[i] = (int)(((double)(Rand() % 6 + 15) / 100.0 + dOptA) * dRatio) + 1;
            result.CountB[i] = (int)(((double)(Rand() % 6 + 10) / 100.0 + dOptB) * dRatio) + 1;
        }
        float fStackDivisor = s_stackDivisors[nDegree - 1];
        int nRand = Rand() % 6 + 5;
        result.MatA = (int)((double)nRand * fPrice / 100.0 / fStackDivisor);
        IReadOnlyList<RefDropClassSlot> dropClasses = RefData.MagicOpt.DropClasses;
        for (int i = 0; i < 2; ++i)
        {
            RefDropItemAssign? assign = Game.DropGenerator.PickFromList(dropClasses[DropClassMatA].Entries[0], nDegree - 1);
            if (assign?.Item is not RefObjItem reference)
                return false;
            if (!RefTypeID.Is(reference.TypeID, 0, 3, 3, 11, 2))
                return false;
            result.MatAParams[i] = PickElementByte(reference);
            result.MatANames[i] = reference.CodeName128;
        }
        nRand = Rand() % 6 + 5;
        result.MatB = (int)((double)nRand * ((double)nMagParamNum * fPrice) / 100.0 / fStackDivisor);
        for (int i = 0; i < 2; ++i)
        {
            RefDropItemAssign? assign = Game.DropGenerator.PickFromList(dropClasses[DropClassMatB].Entries[0], nDegree - 1);
            if (assign?.Item is not RefObjItem reference)
                return false;
            if (!RefTypeID.Is(reference.TypeID, 0, 3, 3, 11, 1) && !RefTypeID.Is(reference.TypeID, 0, 3, 3, 11, 7))
                return false;
            result.MatBParams[i] = PickElementByte(reference);
            result.MatBNames[i] = reference.CodeName128;
        }
        int nMerit = (int)AlchemyMerit.Calc(RefData, item);
        if ((byte)nMerit != 0)
        {
            RefObjItem? grade = item.RefItem is { } itemRef ? AlchemyMerit.FindGradeItem(RefData, itemRef, (byte)nMerit) : null;
            if (grade == null)
            {
                Diagnostics.AssertFail("CMakeStuff_ResolveEquip::CalcResult: no grade item");
                return false;
            }
            result.GradeItem = grade.CodeName128;
        }
        return true;
    }

    /// <summary>
    /// CMakeStuff_ResolveEquip::ConsumeRondo (sub_50BD30): the check of the rondo stacks, the
    /// rondos are deleted, then the equipment (a failure asserts).
    /// </summary>
    private bool ConsumeRondo(uint dwNeeded)
    {
        if (!CheckRondoStacks(RondoCodeName, dwNeeded))
            return false;
        if (!DeleteRondo(dwNeeded))
            return false;
        if (_equip.Item != null)
        {
            InventoryOps.DelItemExt(Game, PC, InventoryOps.KindInventory, (byte)_equip.Slot, 1, out ushort wResult, 4, 0);
            if (wResult == 1)
                return true;
        }
        Diagnostics.AssertFail("CMakeStuff_ResolveEquip::ConsumeRondo: equipment");
        return false;
    }

    /// <summary>
    /// CMakeStuff_ResolveEquip::Execute (0x50BE60): the rondos (else 0x5807), the result (else 2),
    /// the room for it (else 0x5808), the result is added (else 2); the item log 0x89 {slot, 0xFF,
    /// the rondos}; the rondos and the equipment are consumed (else 2).
    /// </summary>
    public override ushort Execute()
    {
        if (!HasEnoughRondo(out uint dwNeeded))
            return MakeStuffError.Rondo;
        AlchemyResolveResult result = new();
        if (!CalcResult(result))
            return 2;
        if (!AddResultItems(result, 1))
            return MakeStuffError.InventoryFull;
        if (!AddResultItems(result, 0))
            return 2;
        Game.Services.Log.LogItem(PC, null, LogOpResolveEquip, (byte)_equip.Slot, 0xFF, dwNeeded, 0, null, null, 0);
        if (!ConsumeRondo(dwNeeded))
            return 2;
        return 1;
    }

    /// <summary>
    /// CMakeStuff_ResolveEquip::CheckItem (0x50C070): an equipment (else 2) that is no avatar item
    /// (0x5816), no devil spirit (0x5817) and has neither the 'nrep' (0x5813) nor the 'rep' (0x5815)
    /// magic parameter.
    /// </summary>
    public override ushort CheckItem(InventoryItem item, int nIndex, byte bySlot)
    {
        if (!item.IsEquip)
            return 2;
        if (item.IsAvatarItem)
            return MakeStuffError.Avatar;
        if (item.IsDevilSpirit)
            return MakeStuffError.DevilSpirit;
        if (item.FindMagParam(RefData, InventoryItem.MagParamNoRepair, out _, out _, out _, out _) != -1)
            return MakeStuffError.MagParamNoRepair;
        if (item.FindMagParam(RefData, InventoryItem.MagParamRepair, out _, out _, out _, out _) != -1)
            return MakeStuffError.MagParamRepair;
        return 1;
    }
}
