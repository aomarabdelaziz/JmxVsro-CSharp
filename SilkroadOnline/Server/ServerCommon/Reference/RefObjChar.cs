using JmxVsro.BSLib.DB;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.ServerCommon.Reference;

/// <summary>
/// RefObjChar (vftable 0x78cdd4, 0x408 bytes; RefDataObj.h): the _RefObjCommon row of a character
/// and its _RefObjChar row (the row whose ID is <see cref="RefObjCommon.Link"/>), with the drop
/// lists the drop tables add (slots 0x56 / 0x57).
/// </summary>
public class RefObjChar : RefObjCommon
{
    /// <summary>REF_CUSTOMIZING_DROP_GROUP_COUNT: the customizing drop groups.</summary>
    public const int CustomizingDropGroupCount = 16;

    private readonly int[] _resist = new int[32];
    private readonly int[] _defaultSkill = new int[10];
    private readonly int[] _except = new int[10];
    private readonly List<RefMonsterAssignedItemDropEntry> _assignedItemDrops = [];
    private readonly List<RefMonsterAssignedItemRndDropEntry> _assignedItemRndDrops = [];
    private readonly List<RefCustomizingReservedItemDropEntry>[] _customizingDrops = CreateGroups();

    private static List<RefCustomizingReservedItemDropEntry>[] CreateGroups()
    {
        var a = new List<RefCustomizingReservedItemDropEntry>[CustomizingDropGroupCount];
        for (int i = 0; i < a.Length; ++i)
            a[i] = [];
        return a;
    }

    /// <summary>Lvl (+198).</summary>
    public byte Lvl { get; internal set; }
    /// <summary>CharGender (+199).</summary>
    public byte CharGender { get; internal set; }
    /// <summary>MaxHP (+19C).</summary>
    public int MaxHP { get; internal set; }
    /// <summary>MaxMP (+1A0).</summary>
    public int MaxMP { get; internal set; }
    /// <summary>The 32 Resist columns (+1A4).</summary>
    public IReadOnlyList<int> Resist => _resist;
    /// <summary>InventorySize (+224).</summary>
    public byte InventorySize { get; internal set; }
    /// <summary>CanStore (+226): the CanStore_TID1..4 bit fields.</summary>
    public ushort CanStore { get; internal set; }
    /// <summary>DamagePortion (+228).</summary>
    public byte DamagePortion { get; internal set; }
    /// <summary>MaxPassenger (+22A).</summary>
    public ushort MaxPassenger { get; internal set; }
    /// <summary>AssocTactics (+22C).</summary>
    public int AssocTactics { get; internal set; }
    /// <summary>PD (+230).</summary>
    public int PD { get; internal set; }
    /// <summary>MD (+234).</summary>
    public int MD { get; internal set; }
    /// <summary>PAR (+238).</summary>
    public int PAR { get; internal set; }
    /// <summary>MAR (+23C).</summary>
    public int MAR { get; internal set; }
    /// <summary>ER (+240).</summary>
    public int ER { get; internal set; }
    /// <summary>BR (+244).</summary>
    public int BR { get; internal set; }
    /// <summary>HR (+248).</summary>
    public int HR { get; internal set; }
    /// <summary>CHR (+24C).</summary>
    public int CHR { get; internal set; }
    /// <summary>ExpToGive (+250).</summary>
    public int ExpToGive { get; internal set; }
    /// <summary>CreepType (+254).</summary>
    public int CreepType { get; internal set; }
    /// <summary>Knockdown (+258).</summary>
    public byte Knockdown { get; internal set; }
    /// <summary>KO_RecoverTime (+25C): 3000 when 0 and Knockdown is set.</summary>
    public int KORecoverTime { get; internal set; }
    /// <summary>DefaultSkill_1..10 (+260).</summary>
    public IReadOnlyList<int> DefaultSkill => _defaultSkill;
    /// <summary>m_vecAssignedItemDrop (+288): the _RefMonster_AssignedItemDrop entries (slot 0x56).</summary>
    public IReadOnlyList<RefMonsterAssignedItemDropEntry> AssignedItemDrops => _assignedItemDrops;
    /// <summary>m_vecAssignedItemRndDrop (+298): the _RefMonster_AssignedItemRndDrop entries (slot 0x36).</summary>
    public IReadOnlyList<RefMonsterAssignedItemRndDropEntry> AssignedItemRndDrops => _assignedItemRndDrops;
    /// <summary>m_avecCustomizingReservedItemDrop (+2A8): the slot 0x57 entries by group (16).</summary>
    public IReadOnlyList<IReadOnlyList<RefCustomizingReservedItemDropEntry>> CustomizingReservedItemDrops => _customizingDrops;
    /// <summary>Except_1..10 (+3A8, the first DWORD of each entry).</summary>
    public IReadOnlyList<int> Except => _except;
    /// <summary>DecreaseHGPPerSec (+3F8): 100 / (60 * Except_4) for a 1/2/3/3 COS (gold pet), 0 otherwise.</summary>
    public float DecreaseHGPPerSec { get; internal set; }
    /// <summary>m_n3FC: the last column of the _RefObjChar row.</summary>
    public int N3FC { get; internal set; }
    /// <summary>HasDefaultSkill (+400): a DefaultSkill column is set.</summary>
    public bool HasDefaultSkill { get; internal set; }

    internal void AddAssignedItemDrop(RefMonsterAssignedItemDropEntry entry) => _assignedItemDrops.Add(entry);
    internal void AddAssignedItemRndDrop(RefMonsterAssignedItemRndDropEntry entry) => _assignedItemRndDrops.Add(entry);

    internal void AddCustomizingDrop(RefCustomizingReservedItemDropEntry entry) => _customizingDrops[entry.GroupID].Add(entry);

    private static bool IsCos(ushort w, int nTID4) => RefTypeID.Is(w, 1, 1, 2, 3, nTID4);

    /// <summary>
    /// RefObjChar::vf01 (0x4915f0): the common row, then the _RefObjChar row of Link. Without the
    /// row the shard manager logs, asserts and keeps the object (the ID).
    /// </summary>
    internal override int Read(ref RefRowReader row, ReferenceData data)
    {
        int nID = base.Read(ref row, data);
        if (nID == 0 || Link == 0)
        {
            ServerCommonDiagnostics.MessageBox("ObjCommon ID can't be found within RefObjChar");
            ServerCommonDiagnostics.AssertFail("ReferenceData.cpp(1147): dwObjCommon != NULL && m_dwLink != NULL");
        }
        DBRecord? charRow = data.FindRowInTableByID(0xD, Link);
        if (charRow == null)
        {
            ServerCommonDiagnostics.LogPrintf(0x2000000,
                $"Can't find associated character data [RefObjCommon ID: {nID}, RefChar ID: {Link}]");
            ServerCommonDiagnostics.AssertFail("RefObjChar::Read no _RefObjChar row");
            return nID;
        }

        RefRowReader ch = new(charRow);
        int nCharID = ch.ReadInt32();
        if (nCharID != Link)
        {
            ServerCommonDiagnostics.MessageBox("CharID don't differ with Link from RefObjChar");
            ServerCommonDiagnostics.AssertFail("ReferenceData.cpp(1190): dwCharID == m_dwLink");
        }
        Lvl = ch.ReadByte();
        CharGender = ch.ReadByte();
        MaxHP = ch.ReadInt32();
        MaxMP = ch.ReadInt32();
        if (RefTypeID.Is(TypeID, 1, 1, 2, 1) && MaxHP == 0)
            ServerCommonDiagnostics.AssertFail("ReferenceData.cpp(1201): m_dwMaxHP > 0");
        for (int i = 0; i < 32; ++i)
            _resist[i] = ch.ReadInt32();
        InventorySize = ch.ReadByte();
        byte btStore1 = ch.ReadByte();
        byte btStore2 = ch.ReadByte();
        byte btStore3 = ch.ReadByte();
        byte btStore4 = ch.ReadByte();
        CanStore = (ushort)((4 * ((btStore1 & 7) | (btStore4 << 9))) | (CanStore & 3)
            | ((32 * ((btStore2 & 3) | (4 * (btStore3 & 0xF)))) & 0x7FF));
        byte btCanBeVehicle = ch.ReadByte();
        byte btCanControl = ch.ReadByte();
        Flags |= (btCanBeVehicle != 0 ? RefObjFlags.CanBeVehicle : 0) | (btCanControl != 0 ? RefObjFlags.CanControl : 0);
        DamagePortion = ch.ReadByte();
        MaxPassenger = ch.ReadUInt16();
        AssocTactics = ch.ReadInt32();
        PD = ch.ReadInt32();
        MD = ch.ReadInt32();
        PAR = ch.ReadInt32();
        MAR = ch.ReadInt32();
        ER = ch.ReadInt32();
        BR = ch.ReadInt32();
        HR = ch.ReadInt32();
        CHR = ch.ReadInt32();
        ExpToGive = ch.ReadInt32();
        CreepType = ch.ReadInt32();
        Knockdown = ch.ReadByte();
        KORecoverTime = ch.ReadInt32();
        if (Knockdown != 0 && KORecoverTime == 0)
            KORecoverTime = 3000;
        HasDefaultSkill = false;
        for (int i = 0; i < 10; ++i)
        {
            _defaultSkill[i] = ch.ReadInt32();
            if (_defaultSkill[i] != 0)
                HasDefaultSkill = true;
        }
        ch.Skip(); // TextureType
        for (int i = 0; i < 10; ++i)
            _except[i] = ch.ReadInt32();
        N3FC = ch.ReadInt32();

        DecreaseHGPPerSec = 0.0f;
        if (IsCos(TypeID, 3))
        {
            float f = (float)(100.0 / (double)unchecked((uint)(60 * _except[3])));
            DecreaseHGPPerSec = f;
            if (f <= 0.000001)
            {
                ServerCommonDiagnostics.LogPrintf(0x2000001, FormattableString.Invariant(
                    $"RefObjChar::ExtractData!!!! m_fDecreaseHGPPerSec <= _EPSILON. CosCodeName[{CodeName128}], DecreaseHGPPerSec[{(double)f:F6}]"));
            }
        }
        RefSpecialCodeList.Monster.ApplyToChar(this);

        if (IsCos(TypeID, 3))
        {
            if (InventorySize != 0)
            {
                ServerCommonDiagnostics.AssertFail("ReferenceData.cpp(1315): !\"Goldpet'InventorySize isn't 0\"");
                // The original exits the process here.
                Environment.Exit(1);
            }
        }
        else if (IsCos(TypeID, 4) && InventorySize != 140)
        {
            ServerCommonDiagnostics.AssertFail("ReferenceData.cpp(1333): !\"Silkpet'InventorySize isn't max(140)\"");
            Environment.Exit(1);
        }
        return nID;
    }
}
