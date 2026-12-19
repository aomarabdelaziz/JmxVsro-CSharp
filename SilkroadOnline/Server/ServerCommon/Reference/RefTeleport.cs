using OpenVSRO.ServerCommon.Util;

namespace OpenVSRO.ServerCommon.Reference;

/// <summary>One restriction of a teleport link (RestrictN, DataN_1, DataN_2).</summary>
public readonly record struct RefTeleLinkRestrict(uint Restrict, uint Data1, uint Data2);

/// <summary>
/// A _RefTeleLink row (RefTeleLink, 28 bytes, RefTeleLink::Read 0x4930f0; slot 0x13), owned by
/// the teleport it leaves from.
/// </summary>
public sealed class RefTeleLink
{
    private readonly List<RefTeleLinkRestrict> _restricts = new(5);

    /// <summary>pTargetTeleport (+0).</summary>
    public RefTeleport? TargetTeleport { get; internal set; }
    /// <summary>Fee (+4).</summary>
    public uint Fee { get; internal set; }
    /// <summary>RestrictBindMethod (+8).</summary>
    public byte RestrictBindMethod { get; internal set; }
    /// <summary>RunTimeTeleportMethod (+9).</summary>
    public byte RunTimeTeleportMethod { get; internal set; }
    /// <summary>CheckResult (+A).</summary>
    public byte CheckResult { get; internal set; }
    /// <summary>vecRestrict (+C): the restrictions whose Restrict is not 0.</summary>
    public IReadOnlyList<RefTeleLinkRestrict> Restricts => _restricts;

    /// <summary>RefTeleLink::Read (0x4930f0): OwnerTeleport; 0 out of service or for an unknown target.</summary>
    internal uint Read(ref RefRowReader row, ReferenceData data)
    {
        uint dwService = row.ReadUInt32();
        if (dwService == 0)
            return 0;
        uint dwOwnerTeleport = row.ReadUInt32();
        uint dwTargetTeleport = row.ReadUInt32();
        if (dwOwnerTeleport == 0 || dwTargetTeleport == 0)
            ServerCommonDiagnostics.AssertFail("RefTeleLink::Read OwnerTeleport && TargetTeleport");
        TargetTeleport = data.FindTeleport(dwTargetTeleport);
        if (TargetTeleport == null)
        {
            ServerCommonDiagnostics.AssertFail("RefTeleLink::Read unknown target " + dwTargetTeleport);
            return 0;
        }
        Fee = row.ReadUInt32();
        RestrictBindMethod = row.ReadByte();
        RunTimeTeleportMethod = row.ReadByte();
        CheckResult = row.ReadByte();
        for (int i = 0; i < 5; ++i)
        {
            uint dwRestrict = row.ReadUInt32();
            uint dwData1 = row.ReadUInt32();
            uint dwData2 = row.ReadUInt32();
            if (dwRestrict != 0)
                _restricts.Add(new RefTeleLinkRestrict(dwRestrict, dwData1, dwData2));
        }
        return dwOwnerTeleport;
    }
}

/// <summary>
/// A _RefTeleport row (RefTeleportRow, 76 bytes, RefTeleport::Read 0x493870; slot 0x12), with
/// the links of slot 0x13.
/// </summary>
public sealed class RefTeleport
{
    private readonly List<RefTeleLink> _links = [];

    /// <summary>ID (+0).</summary>
    public uint ID { get; internal set; }
    /// <summary>CodeName128 (+4).</summary>
    public string CodeName128 { get; internal set; } = string.Empty;
    /// <summary>pGenRegion (+20): the region of GenRegionID, null when unknown.</summary>
    public RefRegion? GenRegion { get; internal set; }
    /// <summary>GenPos_X (+26).</summary>
    public short GenPosX { get; internal set; }
    /// <summary>GenPos_Y (+28).</summary>
    public short GenPosY { get; internal set; }
    /// <summary>GenPos_Z (+2A).</summary>
    public short GenPosZ { get; internal set; }
    /// <summary>GenAreaRadius (+2C).</summary>
    public ushort GenAreaRadius { get; internal set; }
    /// <summary>pAssocRefObj (+30): the object of AssocRefObjID, null without one.</summary>
    public RefObjCommon? AssocRefObj { get; internal set; }
    /// <summary>CanBringCOS (+34).</summary>
    public byte CanBringCOS { get; internal set; }
    /// <summary>vecLink (+38): the links leaving from this teleport.</summary>
    public IReadOnlyList<RefTeleLink> Links => _links;
    /// <summary>GenWorldID (+48).</summary>
    public ushort GenWorldID { get; internal set; }

    /// <summary>sub_4884C0: the link to the teleport <paramref name="dwTargetID"/>, null without one.</summary>
    public RefTeleLink? FindLink(uint dwTargetID)
    {
        foreach (RefTeleLink link in _links)
        {
            if (link.TargetTeleport != null && link.TargetTeleport.ID == dwTargetID)
                return link;
        }
        return null;
    }

    /// <summary>
    /// RefTeleport::Read (0x493870): the ID, 0 out of service. Registers the teleport with its
    /// associated object (TeleportFlags emptied, then 7 / 9 for the resurrect columns).
    /// </summary>
    internal uint Read(ref RefRowReader row, ReferenceData data)
    {
        AssocRefObj = null;
        if (!row.Service())
            return 0;
        ID = (uint)row.Id();
        CodeName128 = row.ReadString();
        row.Skip(); // ObjName128
        uint dwAssocRefObjID = row.ReadUInt32();
        row.Skip(); // ZoneName128
        if (dwAssocRefObjID != 0)
        {
            RefObjCommon? refObj = data.FindRefObj((int)dwAssocRefObjID);
            AssocRefObj = refObj;
            if (refObj != null)
            {
                if (refObj.Teleport != null)
                    ServerCommonDiagnostics.AssertFail("RefTeleport::Read object has a teleport " + refObj.ID);
                refObj.Teleport = this;
                refObj.TeleportFlagSet.Clear();
            }
            else
            {
                ServerCommonDiagnostics.LogPrintf(0x2000000, $"can't find associated ref obj with this teleport[tel id: {CodeName128}]");
            }
        }
        ushort wGenRegionID = row.ReadUInt16();
        GenRegion = data.FindRegion(wGenRegionID);
        GenPosX = row.ReadInt16();
        GenPosY = row.ReadInt16();
        GenPosZ = row.ReadInt16();
        GenAreaRadius = row.ReadUInt16();
        byte bCanBeResurrectPos = row.ReadByte();
        byte bCanGotoResurrectPos = row.ReadByte();
        if (AssocRefObj != null)
        {
            if (bCanBeResurrectPos != 0)
                AssocRefObj.TeleportFlagSet.Add(7);
            if (bCanGotoResurrectPos != 0)
                AssocRefObj.TeleportFlagSet.Add(9);
        }
        GenWorldID = row.ReadUInt16();
        CanBringCOS = row.ReadByte();
        row.Skip(); // BindInteractionMask
        return ID;
    }

    /// <summary>RefTeleport::AddLink (0x493c00): a teleport that allows pets marks its object with flag 8.</summary>
    internal void AddLink(RefTeleLink link)
    {
        _links.Add(link);
        if (AssocRefObj != null && CanBringCOS == 1)
            AssocRefObj.TeleportFlagSet.Add(8);
    }

    /// <inheritdoc/>
    public override string ToString() => $"{ID} {CodeName128}";
}
