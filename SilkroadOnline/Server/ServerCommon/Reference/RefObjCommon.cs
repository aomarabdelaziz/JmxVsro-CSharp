using JmxVsro.BSLib.DB;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.ServerCommon.Reference;

/// <summary>The bits of <see cref="RefObjCommon.Flags"/> (REFOBJ_*, RefDataObj.h).</summary>
[Flags]
public enum RefObjFlags : uint
{
    /// <summary>No flag.</summary>
    None = 0,
    /// <summary>REFOBJ_CAN_TRADE.</summary>
    CanTrade = 0x1,
    /// <summary>REFOBJ_CAN_SELL.</summary>
    CanSell = 0x2,
    /// <summary>REFOBJ_CAN_DROP: CanDrop bit 0.</summary>
    CanDrop = 0x10,
    /// <summary>REFOBJ_CAN_PICK.</summary>
    CanPick = 0x20,
    /// <summary>REFOBJ_CAN_REPAIR.</summary>
    CanRepair = 0x40,
    /// <summary>REFOBJ_CAN_REVIVE.</summary>
    CanRevive = 0x80,
    /// <summary>REFOBJ_CAN_USE.</summary>
    CanUse = 0x100,
    /// <summary>REFOBJ_CAN_THROW.</summary>
    CanThrow = 0x200,
    /// <summary>REFOBJ_CAN_BE_VEHICLE (RefObjChar).</summary>
    CanBeVehicle = 0x400,
    /// <summary>REFOBJ_CAN_CONTROL (RefObjChar).</summary>
    CanControl = 0x800,
    /// <summary>REFOBJ_CAN_BORROW_80: CanBorrow bit 7.</summary>
    CanBorrow80 = 0x1000,
    /// <summary>REFOBJ_CAN_BORROW_40: CanBorrow bit 6.</summary>
    CanBorrow40 = 0x2000,
    /// <summary>CanDrop bit 1 (0x4000 of the packing).</summary>
    CanDrop2 = 0x4000,
}

/// <summary>One ReqLevelType / ReqLevel column pair (RefObjReqLevel, 8 bytes).</summary>
public readonly record struct RefObjReqLevel(int Type, byte Level);

/// <summary>
/// The object of a _RefObjCommon row (RefObjCommon, vftable 0x78c814, 0x198 bytes; RefDataObj.h).
/// The derived classes add the row of <see cref="Link"/> in _RefObjItem / _RefObjChar /
/// _RefObjStruct. Built by slot 0xB (RefObjCommon::ReadAndCreate 0x4a2cf0); read-only outside
/// the build.
/// </summary>
public class RefObjCommon
{
    private readonly SortedSet<byte> _teleportFlags = [];
    private readonly RefObjReqLevel[] _reqLevel = new RefObjReqLevel[4];
    private readonly string[] _assocFile = [string.Empty, string.Empty, string.Empty, string.Empty, string.Empty];

    /// <summary>ID (+8).</summary>
    public int ID { get; internal set; }
    /// <summary>OrgObjID (+C): the ID of the original object of the same TID1 / TID2 (IndexObjByLinkName).</summary>
    public int OrgObjID { get; internal set; }
    /// <summary>CodeName128 (+10).</summary>
    public string CodeName128 { get; internal set; } = string.Empty;
    /// <summary>ObjName128 (+2C).</summary>
    public string ObjName128 { get; internal set; } = string.Empty;
    /// <summary>OrgObjCodeName128 (+48): "xxx" -> empty.</summary>
    public string OrgObjCodeName128 { get; internal set; } = string.Empty;
    /// <summary>DescStrID128 (+64): "xxx" -> empty.</summary>
    public string DescStrID128 { get; internal set; } = string.Empty;
    /// <summary>The packed TypeID (+80, <see cref="RefTypeID"/>).</summary>
    public ushort TypeID { get; internal set; }
    /// <summary>DecayTime (+84) in seconds (the column / 1000).</summary>
    public float DecayTime { get; internal set; }
    /// <summary>Country (+88).</summary>
    public byte Country { get; internal set; }
    /// <summary>Rarity (+89).</summary>
    public byte Rarity { get; internal set; }
    /// <summary>Flags (+8C): the Can* columns (<see cref="RefObjFlags"/>).</summary>
    public RefObjFlags Flags { get; internal set; }
    /// <summary>TeleportFlags (+90): 7, 8, 9 set by the teleport tables (slots 0x12 / 0x13).</summary>
    public IReadOnlySet<byte> TeleportFlags => _teleportFlags;
    /// <summary>Price (+9C).</summary>
    public int Price { get; internal set; }
    /// <summary>CostBorrow (+A0).</summary>
    public int CostBorrow { get; internal set; }
    /// <summary>CostRepair (+A4).</summary>
    public int CostRepair { get; internal set; }
    /// <summary>CostRevive (+A8).</summary>
    public int CostRevive { get; internal set; }
    /// <summary>KeepingFee (+AC).</summary>
    public int KeepingFee { get; internal set; }
    /// <summary>SellPrice (+B0).</summary>
    public int SellPrice { get; internal set; }
    /// <summary>ReqLevelType1..4 / ReqLevel1..4 (+B4).</summary>
    public IReadOnlyList<RefObjReqLevel> ReqLevel => _reqLevel;

    /// <summary>Tests: requirement <paramref name="nIndex"/> (the rows set them when they are read).</summary>
    internal void SetReqLevel(int nIndex, RefObjReqLevel req) => _reqLevel[nIndex] = req;
    /// <summary>MaxContain (+D4).</summary>
    public int MaxContain { get; internal set; }
    /// <summary>pRegion (+D8): the region of the RegionID column, null without one.</summary>
    public RefRegion? Region { get; internal set; }
    /// <summary>Dir (+DC).</summary>
    public ushort Dir { get; internal set; }
    /// <summary>OffsetX (+DE).</summary>
    public ushort OffsetX { get; internal set; }
    /// <summary>OffsetY (+E0).</summary>
    public ushort OffsetY { get; internal set; }
    /// <summary>OffsetZ (+E2).</summary>
    public ushort OffsetZ { get; internal set; }
    /// <summary>Speed1 (+E4).</summary>
    public ushort Speed1 { get; internal set; }
    /// <summary>Speed2 (+E6).</summary>
    public ushort Speed2 { get; internal set; }
    /// <summary>Scale (+E8).</summary>
    public int Scale { get; internal set; }
    /// <summary>BCHeight (+EC).</summary>
    public ushort BCHeight { get; internal set; }
    /// <summary>BCRadius (+EE).</summary>
    public ushort BCRadius { get; internal set; }
    /// <summary>EventID (+F0).</summary>
    public int EventID { get; internal set; }
    /// <summary>AssocFile (+F4): AssocFileObj128, AssocFileDrop128, AssocFileIcon128, AssocFile1_128, AssocFile2_128.</summary>
    public IReadOnlyList<string> AssocFile => _assocFile;
    /// <summary>GP (+180): the number after "GP:" in AssocFile1_128, 0 without one.</summary>
    public int GP { get; internal set; }
    /// <summary>Link (+184): the ID of the row in the derived table.</summary>
    public int Link { get; internal set; }
    /// <summary>SpecialFlag1 (+188): set by the special code lists (<see cref="RefSpecialCodeList"/>).</summary>
    public uint SpecialFlag1 { get; internal set; }
    /// <summary>SpecialFlag2 (+18C): set by the special code lists.</summary>
    public uint SpecialFlag2 { get; internal set; }
    /// <summary>pTeleport (+190): the teleport whose AssocRefObjID is this object (slot 0x12), null without one.</summary>
    public RefTeleport? Teleport { get; internal set; }

    internal SortedSet<byte> TeleportFlagSet => _teleportFlags;

    /// <summary>
    /// RefObjCommon::vf01 (0x48edc0): reads the _RefObjCommon row; the ID, 0 for a row out of
    /// service. The derived classes read their own table after it.
    /// </summary>
    internal virtual int Read(ref RefRowReader row, ReferenceData data)
    {
        if (!row.Service())
            return 0;
        ID = row.ReadInt32();
        CodeName128 = row.ReadString();
        ObjName128 = row.ReadString();
        OrgObjCodeName128 = row.ReadString();
        if (RefText.EqualsNoCase(OrgObjCodeName128, RefText.Unused))
            OrgObjCodeName128 = string.Empty;
        row.Skip(); // NameStrID128
        DescStrID128 = row.ReadString();
        if (RefText.EqualsNoCase(DescStrID128, RefText.Unused))
            DescStrID128 = string.Empty;

        byte btCash = row.ReadByte();
        byte btBionic = row.ReadByte();
        byte btTID1 = row.ReadByte();
        byte btTID2 = row.ReadByte();
        byte btTID3 = row.ReadByte();
        byte btTID4 = row.ReadByte();
        TypeID = RefTypeID.Pack(btCash, btBionic, btTID1, btTID2, btTID3, btTID4);

        uint dwDecayTime = row.ReadUInt32();
        DecayTime = (float)(dwDecayTime / 1000.0);
        Country = row.ReadByte();
        Rarity = row.ReadByte();

        byte btCanTrade = row.ReadByte();
        byte btCanSell = row.ReadByte();
        row.ReadByte(); // CanBuy
        byte btCanBorrow = row.ReadByte();
        byte btCanDrop = row.ReadByte();
        byte btCanPick = row.ReadByte();
        byte btCanRepair = row.ReadByte();
        byte btCanRevive = row.ReadByte();
        byte btCanUse = row.ReadByte();
        byte btCanThrow = row.ReadByte();
        if (btCanTrade == 0 && btCanDrop == 1)
            btCanDrop = 0;
        uint dwFlags = (btCanTrade != 0 ? 0x1u : 0) | (btCanSell != 0 ? 0x2u : 0);
        if ((sbyte)btCanBorrow < 0)
            dwFlags |= 0x1000;
        if ((btCanBorrow & 0x40) != 0)
            dwFlags |= 0x2000;
        dwFlags |= (btCanPick != 0 ? 0x20u : 0) | (btCanRepair != 0 ? 0x40u : 0)
            | (btCanRevive != 0 ? 0x80u : 0) | (btCanUse != 0 ? 0x100u : 0)
            | (btCanThrow != 0 ? 0x200u : 0)
            | (uint)(16 * ((btCanDrop & 1) | ((btCanDrop & 2) << 9)));
        Flags = (RefObjFlags)dwFlags;

        Price = row.ReadInt32();
        CostRepair = row.ReadInt32();
        CostRevive = row.ReadInt32();
        CostBorrow = row.ReadInt32();
        KeepingFee = row.ReadInt32();
        SellPrice = row.ReadInt32();
        for (int i = 0; i < 4; ++i)
        {
            int nType = row.ReadInt32();
            byte btLevel = row.ReadByte();
            _reqLevel[i] = new RefObjReqLevel(nType, btLevel);
        }
        if (btTID1 != 3 || btTID2 != 3 || btTID3 != 13 || btTID4 != 13)
        {
            for (int i = 0; i < 4; ++i)
            {
                for (int j = i + 1; j < 4; ++j)
                {
                    if (_reqLevel[i].Type != -1 && _reqLevel[j].Type != -1 && _reqLevel[i].Type == _reqLevel[j].Type)
                    {
                        ServerCommonDiagnostics.LogPrintf(0x2000001,
                            $"ReqLevelType[{i}] == ReqLevelType[{j}] are same value!, RefObjCommonID[{ID}]");
                        ServerCommonDiagnostics.AssertFail("RefObjCommon::Read ReqLevelType");
                    }
                }
            }
        }

        MaxContain = row.ReadInt32();
        ushort wRegionID = row.ReadUInt16();
        Region = wRegionID != 0 ? data.FindRegion(wRegionID) : null;
        Dir = row.ReadUInt16();
        OffsetX = row.ReadUInt16();
        OffsetY = row.ReadUInt16();
        OffsetZ = row.ReadUInt16();
        Speed1 = row.ReadUInt16();
        Speed2 = row.ReadUInt16();
        Scale = row.ReadInt32();
        BCHeight = row.ReadUInt16();
        BCRadius = row.ReadUInt16();
        EventID = row.ReadInt32();
        for (int i = 0; i < 5; ++i)
            _assocFile[i] = row.ReadString();

        GP = 0;
        const string strTag = "GP:";
        string strFile = _assocFile[3];
        if (!RefText.EqualsNoCase(strFile, RefText.Unused))
        {
            int nPos = strFile.IndexOf(strTag, StringComparison.Ordinal);
            if (nPos >= 0)
                GP = RefText.Atoi(strFile[(nPos + strTag.Length)..]);
        }
        Link = row.ReadInt32();
        return ID;
    }

    /// <summary>RefObjCommon::CopyFrom (0x4ebf60): the data part; the teleport is kept.</summary>
    internal void CopyFrom(RefObjCommon src)
    {
        ID = src.ID;
        OrgObjID = src.OrgObjID;
        CodeName128 = src.CodeName128;
        ObjName128 = src.ObjName128;
        OrgObjCodeName128 = src.OrgObjCodeName128;
        DescStrID128 = src.DescStrID128;
        TypeID = src.TypeID;
        DecayTime = src.DecayTime;
        Country = src.Country;
        Rarity = src.Rarity;
        Flags = src.Flags;
        if (!ReferenceEquals(this, src))
        {
            _teleportFlags.Clear();
            _teleportFlags.UnionWith(src._teleportFlags);
        }
        Price = src.Price;
        CostBorrow = src.CostBorrow;
        CostRepair = src.CostRepair;
        CostRevive = src.CostRevive;
        KeepingFee = src.KeepingFee;
        SellPrice = src.SellPrice;
        Array.Copy(src._reqLevel, _reqLevel, 4);
        MaxContain = src.MaxContain;
        Region = src.Region;
        Dir = src.Dir;
        OffsetX = src.OffsetX;
        OffsetY = src.OffsetY;
        OffsetZ = src.OffsetZ;
        Speed1 = src.Speed1;
        Speed2 = src.Speed2;
        Scale = src.Scale;
        BCHeight = src.BCHeight;
        BCRadius = src.BCRadius;
        EventID = src.EventID;
        Array.Copy(src._assocFile, _assocFile, 5);
        GP = src.GP;
        Link = src.Link;
        SpecialFlag1 = src.SpecialFlag1;
        SpecialFlag2 = src.SpecialFlag2;
    }

    /// <summary>RefObj_IsEquipItem (0x51ac90): 3/1 (equipment).</summary>
    public bool IsEquipItem => RefTypeID.Is(TypeID, 0, 3, 1);

    /// <summary>RefObj_IsEquipOfCountry (0x4eaa20): equipment of this Rarity (not Country).</summary>
    public bool IsEquipOfCountry(byte btRarity) => RefTypeID.Is(TypeID, 0, 3, 1) && btRarity == Rarity;

    /// <summary>RefObj_IsValidSlotForItem (0x51ada0): equipment below slot 12, anything else slot 0.</summary>
    public bool IsValidSlotForItem(byte btSlot) => IsEquipItem ? btSlot < 12 : btSlot == 0;

    /// <inheritdoc/>
    public override string ToString() => $"{ID} {CodeName128}";
}

/// <summary>RefObjDummy (vftable 0x78cde0): DUMMY_OBJECT, ID -1, a copy of STORE_CH_GATE.</summary>
public sealed class RefObjDummy : RefObjCommon
{
}

/// <summary>RefObjEventDaemon (vftable 0x78cdec): EVENT_DAEMON, ID -2, a copy of STORE_CH_GATE.</summary>
public sealed class RefObjEventDaemon : RefObjCommon
{
}

/// <summary>
/// RefObjStruct (vftable 0x78d278, 0x198 bytes): a structure; its _RefObjStruct row is checked
/// and the object is added to the structures of its region.
/// </summary>
public sealed class RefObjStruct : RefObjCommon
{
    /// <summary>The second column of the _RefObjStruct row (read and not used by the original).</summary>
    public uint StructValue { get; internal set; }

    /// <summary>RefObjStruct::vf01 (0x493020).</summary>
    internal override int Read(ref RefRowReader row, ReferenceData data)
    {
        int nID = base.Read(ref row, data);
        if (nID == 0 || Link == 0)
            ServerCommonDiagnostics.AssertFail("RefObjStruct::Read nID && m_dwLink");
        DBRecord? structRow = data.FindRowInTableByID(0xE, Link);
        if (structRow == null)
        {
            ServerCommonDiagnostics.AssertFail("RefObjStruct::Read no _RefObjStruct row " + Link);
            return 0;
        }
        RefRowReader st = new(structRow);
        int nStructID = st.ReadInt32();
        if (nStructID != Link)
            ServerCommonDiagnostics.AssertFail("RefObjStruct::Read nStructID == m_dwLink");
        StructValue = st.ReadUInt32();
        Region?.AddUniqueStruct(this);
        return nID;
    }
}
