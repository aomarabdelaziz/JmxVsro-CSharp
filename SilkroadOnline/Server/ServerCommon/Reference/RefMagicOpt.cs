using JmxVsro.ServerCommon.Util;

namespace JmxVsro.ServerCommon.Reference;

/// <summary>
/// A magic option parameter descriptor (mfunc_desc, ReferenceData.h): built from Param1..Param5 of
/// a _RefMagicOpt row by the parameter code (Param1). <see cref="Random"/> rolls a value,
/// <see cref="GetMin"/> / <see cref="GetMax"/> give its range.
/// </summary>
public abstract class RefMagicOptFunc
{
    /// <summary>m_dwCode: Param1.</summary>
    public uint Code { get; private protected set; }
    /// <summary>m_dw08.</summary>
    public uint Dw08 { get; private protected set; }
    /// <summary>m_dw0C: Param2.</summary>
    public uint Dw0C { get; private protected set; }

    /// <summary>vf01: pParam = Param1..Param5.</summary>
    internal abstract void Init(IReadOnlyList<int> param);

    /// <summary>
    /// The DWORD +0x10 of the descriptor, which the game server reads directly (the plus of
    /// 'rein', the durability of 'nrep', the %d of the magic texts): the value of a single value,
    /// the minimum of a range. A six-values descriptor holds its vector there in the original (a
    /// pointer, not a value): 0 here.
    /// </summary>
    public virtual uint Dword10 => 0;
    /// <summary>The DWORD +0x14 of the descriptor (the "(%d%%)" of the magic texts): the maximum of a range; 0 for the other kinds (a value past a single value, a part of the vector of six values in the original).</summary>
    public virtual uint Dword14 => 0;

    /// <summary>A rolled value.</summary>
    public abstract uint Random();
    /// <summary>The lowest value.</summary>
    public abstract uint GetMin();
    /// <summary>The highest value.</summary>
    public abstract uint GetMax();

    /// <summary>rand() of the MS runtime: 0 .. 32767.</summary>
    private protected static int Rand() => System.Random.Shared.Next(32768);
}

/// <summary>mfunc_single_value (ctor 0x42e9b0): one value (Param3); Random is always 0.</summary>
public sealed class RefMagicOptSingleValue : RefMagicOptFunc
{
    /// <summary>m_dwValue: Param3.</summary>
    public uint Value { get; private set; }

    internal override void Init(IReadOnlyList<int> param)
    {
        Code = (uint)param[0];
        Dw0C = (uint)param[1];
        Value = (uint)param[2];
        Dw08 = (uint)param[3];
    }

    /// <inheritdoc/>
    public override uint Dword10 => Value;

    /// <summary>0x525690: always 0.</summary>
    public override uint Random() => 0;
    /// <summary>0x430460.</summary>
    public override uint GetMin() => Value;
    /// <summary>0x430460.</summary>
    public override uint GetMax() => Value;
}

/// <summary>mfunc_single_range (ctor 0x42ea10): a range Param3 .. Param4 (a maximum below the minimum asserts).</summary>
public sealed class RefMagicOptSingleRange : RefMagicOptFunc
{
    /// <summary>m_dwMin: Param3.</summary>
    public uint Min { get; private set; }
    /// <summary>m_dwMax: Param4.</summary>
    public uint Max { get; private set; }

    /// <summary>0x4304f0.</summary>
    internal override void Init(IReadOnlyList<int> param)
    {
        Code = (uint)param[0];
        Dw0C = (uint)param[1];
        Min = (uint)param[2];
        Max = (uint)param[3];
        Dw08 = (uint)param[4];
        if (Max < Min)
            ServerCommonDiagnostics.AssertFail("mfunc_single_range::Init m_dwMax < m_dwMin");
    }

    /// <inheritdoc/>
    public override uint Dword10 => Min;
    /// <inheritdoc/>
    public override uint Dword14 => Max;

    /// <summary>0x430470: Min + (Max - Min) * rand() / 32767.</summary>
    public override uint Random()
    {
        uint dwRange = unchecked(Max - Min);
        if (dwRange == 0)
            return Min;
        float fRate = (float)(Rand() / 32767.0);
        return unchecked((uint)(long)(fRate * (double)dwRange + (double)Min));
    }

    /// <summary>0x430460.</summary>
    public override uint GetMin() => Min;
    /// <summary>0x430450.</summary>
    public override uint GetMax() => Max;
}

/// <summary>mfunc_6_values (ctor 0x42ea70): up to six values, the non-zero WORDs of Param2..Param4, high WORD first.</summary>
public sealed class RefMagicOptSixValues : RefMagicOptFunc
{
    private readonly List<uint> _values = [];

    /// <summary>m_vecValue.</summary>
    public IReadOnlyList<uint> Values => _values;

    /// <summary>0x42ff00.</summary>
    internal override void Init(IReadOnlyList<int> param)
    {
        Code = (uint)param[0];
        Dw0C = (uint)param[1];
        for (int i = 1; i <= 3; ++i)
        {
            ushort wHigh = (ushort)((uint)param[i] >> 16);
            if (wHigh != 0)
                _values.Add(wHigh);
            ushort wLow = (ushort)param[i];
            if (wLow != 0)
                _values.Add(wLow);
        }
        Dw08 = (uint)param[4];
    }

    /// <summary>0x42fec0: a random value, 0 without one.</summary>
    public override uint Random() => _values.Count == 0 ? 0 : _values[Rand() % _values.Count];

    /// <summary>0x42fe80: the first value (an empty list asserts; 0 here).</summary>
    public override uint GetMin()
    {
        if (_values.Count == 0)
        {
            ServerCommonDiagnostics.AssertFail("mfunc_6_values::GetMin empty");
            return 0;
        }
        return _values[0];
    }

    /// <summary>0x42fdb0: the last value (an empty list asserts; 0 here).</summary>
    public override uint GetMax()
    {
        if (_values.Count == 0)
        {
            ServerCommonDiagnostics.AssertFail("mfunc_6_values::GetMax empty");
            return 0;
        }
        return _values[^1];
    }
}

/// <summary>An item a magic option applies to (RefMagicOptAvailItem, 12 bytes, RefMagicOpt::ParseAvailItemType 0x42ec20).</summary>
public readonly record struct RefMagicOptAvailItem(int Kind, uint TypeID, RefObjCommon? Object, int ReqClass)
{
    /// <summary>KIND_TYPE_ID: <see cref="TypeID"/> (TID3 2 = any weapon).</summary>
    public const int KindTypeID = 0;
    /// <summary>KIND_OBJECT: <see cref="Object"/>.</summary>
    public const int KindObject = 1;

    /// <summary>RefMagicOptAvailItem::IsApplicableToItem (0x430890).</summary>
    public bool IsApplicableToItem(RefObjCommon? obj)
    {
        if (Kind == -1)
            ServerCommonDiagnostics.AssertFail("RefMagicOptAvailItem::IsApplicableToItem kind");
        if (obj == null)
        {
            ServerCommonDiagnostics.AssertFail("RefMagicOptAvailItem::IsApplicableToItem null");
            return false;
        }
        ushort wObjType = obj.TypeID;
        if ((wObjType & 2) != 0 || (wObjType & 0x1C) != 0xC || (wObjType & 0x60) != 0x20)
            ServerCommonDiagnostics.AssertFail("RefMagicOptAvailItem::IsApplicableToItem not equipment");
        if (Kind == KindObject)
            return ReferenceEquals(Object, obj);
        if (Kind != KindTypeID)
        {
            ServerCommonDiagnostics.AssertFail("RefMagicOptAvailItem::IsApplicableToItem kind");
            return false;
        }
        ushort wType = (ushort)TypeID;
        int wTID3 = (wType >> 7) & 0xF;
        int wObjTID3 = wObjType & 0x780;
        if (wTID3 == 2)
        {
            // Any weapon: TID3 1, 2, 3, 9, 10, 11 or 13.
            if (wObjTID3 != 0x80 && wObjTID3 != 0x100 && wObjTID3 != 0x180 && wObjTID3 != 0x480 &&
                wObjTID3 != 0x500 && wObjTID3 != 0x580 && wObjTID3 != 0x680)
                return false;
        }
        else if (wTID3 != (wObjTID3 >> 7))
        {
            return false;
        }
        int wTID4 = wType >> 11;
        if (wTID4 != 0 && wTID4 != (wObjType >> 11))
            return false;
        return ((obj as RefObjItem)?.ItemClass ?? 0) >= ReqClass;
    }
}

/// <summary>One _RefMagicOpt row in service (RefMagicOptLevel, 40 bytes, InitMembers 0x51d810): the level of its group.</summary>
public sealed class RefMagicOptLevel
{
    internal readonly List<RefMagicOptAvailItem> AvailItemList = [];

    /// <summary>ID (+0).</summary>
    public ushort ID { get; internal set; }
    /// <summary>MLevel (+4).</summary>
    public uint MLevel { get; internal set; }
    /// <summary>dwProb (+8): Prob * 1000000.</summary>
    public uint Prob { get; internal set; }
    /// <summary>Weight (+C).</summary>
    public uint Weight { get; internal set; }
    /// <summary>pDesc (+10): the parameter descriptor, null for an unknown parameter code.</summary>
    public RefMagicOptFunc? Desc { get; internal set; }
    /// <summary>pGroup (+14): the group of the MOptName128.</summary>
    public RefMagicOptGroupByName? Group { get; internal set; }
    /// <summary>vecAvailItem (+18).</summary>
    public IReadOnlyList<RefMagicOptAvailItem> AvailItems => AvailItemList;

    /// <summary>RefMagicOptLevel::CountApplicableParams (0x42f590): one item of the level applies.</summary>
    public bool CountApplicableParams(RefObjCommon obj)
    {
        foreach (RefMagicOptAvailItem item in AvailItemList)
        {
            if (item.IsApplicableToItem(obj))
                return true;
        }
        return false;
    }
}

/// <summary>The rows of one MOptName128 (RefMagicOptGroupByName, 76 bytes, InitMembers 0x51dc20).</summary>
public sealed class RefMagicOptGroupByName
{
    internal readonly List<RefMagicOptLevel> LevelList = [];
    internal readonly List<uint> ExcFuncList = [];

    /// <summary>MOptName128 (+0).</summary>
    public string MOptName128 { get; internal set; } = string.Empty;
    /// <summary>dwParamCode (+1C): Param1 (the "ID" of FindMagicOptById).</summary>
    public uint ParamCode { get; internal set; }
    /// <summary>bNoPlus (+20): AttrType has no '+' (the slot of the assign tables).</summary>
    public bool NoPlus { get; internal set; }
    /// <summary>bHasAt (+24): AttrType has an '@'.</summary>
    public bool HasAt { get; internal set; }
    /// <summary>vecLevel (+28).</summary>
    public IReadOnlyList<RefMagicOptLevel> Levels => LevelList;
    /// <summary>vecExcFunc (+38): ExcFunc1..6 up to the first 0.</summary>
    public IReadOnlyList<uint> ExcFunc => ExcFuncList;
    /// <summary>dwParam10 (+48): Param10.</summary>
    public uint Param10 { get; internal set; }

    /// <summary>RefMagicOpt::FindLevelEntryById (0x51c8f0): the level of this group with this ID.</summary>
    public RefMagicOptLevel? FindLevelEntryById(ushort wID)
    {
        foreach (RefMagicOptLevel level in LevelList)
        {
            if (level.ID == wID)
                return level;
        }
        return null;
    }

    /// <summary>MagOptEachLevel_FindByID (0x49e780): the level of this group with this MLevel.</summary>
    public RefMagicOptLevel? FindByMLevel(uint dwMLevel)
    {
        foreach (RefMagicOptLevel level in LevelList)
        {
            if (level.MLevel == dwMLevel)
                return level;
        }
        return null;
    }

    /// <summary>MagOptEachLevel_IsValueInRange (0x4a0dc0): the level of the MLevel exists and the value lies in its range.</summary>
    public bool IsValueInRange(uint dwValue, uint dwMLevel)
    {
        RefMagicOptLevel? level = FindByMLevel(dwMLevel);
        return level?.Desc != null && level.Desc.GetMin() <= dwValue && level.Desc.GetMax() >= dwValue;
    }
}

/// <summary>The magic options an item type may get (MagOptEachLevelSlots, 32 bytes): by <see cref="RefMagicOptGroupByName.NoPlus"/>.</summary>
public sealed class RefMagOptEachLevelSlots
{
    internal readonly List<RefMagicOptGroupByName>[] GroupLists = [[], []];

    /// <summary>avecGroup: [0] the groups with '+', [1] those without.</summary>
    public IReadOnlyList<IReadOnlyList<RefMagicOptGroupByName>> Groups => GroupLists;

    /// <summary>MagOptEachLevelSlots::AddUnique (0x51c930): a group already there asserts.</summary>
    internal void AddUnique(RefMagicOptGroupByName group)
    {
        List<RefMagicOptGroupByName> list = GroupLists[group.NoPlus ? 1 : 0];
        if (list.Contains(group))
        {
            ServerCommonDiagnostics.AssertFail("MagOptEachLevelSlots::AddUnique duplicate " + group.MOptName128);
            return;
        }
        list.Add(group);
    }
}
