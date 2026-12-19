using OpenVSRO.BSLib.DB;
using OpenVSRO.ServerCommon.Db;
using OpenVSRO.ServerCommon.Util;

namespace OpenVSRO.ServerCommon.Reference;

// Slots 1 (_RefClimate), 2 (_RefRegionBindAssocServer) and 3 (_RefRegion): RefDataTeleport.cpp.
public sealed partial class ReferenceData
{
    private readonly SortedDictionary<uint, RefClimate> _climates = [];
    private readonly List<RefRegionBindAssocServer> _regionBindAssocServers = [];
    private readonly Dictionary<uint, RefRegion> _regions = [];
    // FindRowInTable(3): the _RefRegion row and the read position after its reader, by region ID.
    private readonly Dictionary<uint, (DBRecord Row, int Position)> _regionRows = [];

    // The fortress areas and the region each one belongs to.
    private static readonly (string Fortress, string Region)[] s_aFortressRegion =
    [
        ("FORT_JA_AREA", "CHINA"),
        ("FORT_BJ_AREA", "CHINA"),
        ("FORT_DW_AREA", "West_China"),
        ("FORT_HM_AREA", "West_China"),
        ("FORT_HT_AREA", "Oasis_Kingdom"),
        ("FORT_CT_AREA", "Eu"),
        ("FORT_ER_AREA", "Am"),
        ("FORT_SK_AREA", "Ca"),
    ];

    /// <summary>m_mapClimate (slot 1): the climates by ID, in ID order (the shard manager walks them).</summary>
    public IReadOnlyDictionary<uint, RefClimate> Climates => _climates;

    /// <summary>m_vecRegionBindAssocServer (slot 2): the rows with an AssocServer, in table order.</summary>
    public IReadOnlyList<RefRegionBindAssocServer> RegionBindAssocServers => _regionBindAssocServers;

    /// <summary>m_mapRegion (slot 3): the regions by ID.</summary>
    public IReadOnlyDictionary<uint, RefRegion> Regions => _regions;

    /// <summary>The climate of an ID, null when unknown.</summary>
    public RefClimate? FindClimate(int nID) => _climates.GetValueOrDefault(unchecked((uint)nID));

    /// <summary>CReferenceData::FindRegion (0x42db00): the region of an ID, null when unknown.</summary>
    public RefRegion? FindRegion(uint dwID) => _regions.GetValueOrDefault(dwID);

    /// <summary>RefData_GetRegionName (0x486590): AreaName of a region, "Unknown Region" for an unknown ID.</summary>
    public string GetRegionName(ushort wRegionID) => FindRegion(wRegionID)?.AreaName ?? "Unknown Region";

    /// <summary>
    /// CRefInstanceGenerator::FindRegionIdByName (0x4a1c80): AssocServer of the first
    /// _RefRegionBindAssocServer row whose AreaName equals the name (case ignored); 0 without one.
    /// </summary>
    public int FindAssocServerByAreaName(string strName)
    {
        foreach (RefRegionBindAssocServer row in _regionBindAssocServers)
        {
            if (RefText.EqualsNoCase(row.AreaName, strName))
                return row.AssocServer;
        }
        return 0;
    }

    // -- slot 1 ---------------------------------------------------------------------------------

    /// <summary>AddRowUnique&lt;CRefClimate&gt;: the climate by ID (0 dropped, a duplicate fails).</summary>
    private bool LoadClimate(DBRecord record)
    {
        RefClimate climate = new();
        RefRowReader row = new(record);
        uint dwKey = unchecked((uint)climate.Read(ref row));
        return InsertUnique(_climates, climate, dwKey);
    }

    // -- slot 2 ---------------------------------------------------------------------------------

    /// <summary>
    /// RefData_BuildRefRegionBindAssocServer (0x4cfa20): a copy of every row with an AssocServer
    /// (CRefInstanceGenerator::LoadStringList 0x4a54a0), then CheckRegionAssocServerSetting.
    /// </summary>
    private bool BuildRegionBindAssocServer(RefTableEntry table)
    {
        bool bResult = BuildLoaded(table, record =>
        {
            RefRowReader row = new(record);
            RefRegionBindAssocServer item = new()
            {
                AreaName = row.ReadString(),
                AssocServer = row.ReadInt32(),
            };
            if (item.AssocServer != 0)
                _regionBindAssocServers.Add(item);
            return true;
        });
        if (!bResult)
            return false;
        return CheckRegionAssocServerSetting();
    }

    /// <summary>
    /// CRefInstanceGenerator::CheckRegionAssocServerSetting (0x4e6c20): every fortress area must have
    /// the AssocServer of its region (FORT_JA/BJ_AREA - CHINA, FORT_DW/HM_AREA - West_China,
    /// FORT_HT_AREA - Oasis_Kingdom, FORT_CT_AREA - Eu, FORT_ER_AREA - Am, FORT_SK_AREA - Ca);
    /// another FORT* area is unknown. A mismatch or an unknown area shows a message box and fails.
    /// </summary>
    private bool CheckRegionAssocServerSetting()
    {
        // AreaName -> AssocServer, the first row of a name wins (std::map: byte order).
        SortedDictionary<string, int> mapAssoc = new(StringComparer.Ordinal);
        foreach (RefRegionBindAssocServer row in _regionBindAssocServers)
            mapAssoc.TryAdd(row.AreaName, row.AssocServer);

        foreach ((string strFortress, string strRegion) in s_aFortressRegion)
        {
            if (!mapAssoc.TryGetValue(strFortress, out int nFortress) || !mapAssoc.TryGetValue(strRegion, out int nRegion))
                continue;
            if (nFortress != nRegion)
            {
                ServerCommonDiagnostics.MessageBox(
                    "!!!! WARNING !!!!\n" +
                    "Please double check the region setting in table [_RefRegionBindAssocServer]\n" +
                    $"The un-matched values between '{strFortress}' ({nFortress}) and '{strRegion}' ({nRegion}) makes server unstable\n" +
                    "Make sure these two 'AssocServer' values are equal");
                return false;
            }
            mapAssoc.Remove(strFortress);
        }

        foreach (string strName in mapAssoc.Keys)
        {
            if (strName.Length != 0 && strName.StartsWith("FORT", StringComparison.Ordinal))
            {
                // A known fortress area whose region row is missing names that region.
                foreach ((string strFortress, string strRegion) in s_aFortressRegion)
                {
                    if (strName == strFortress)
                    {
                        ServerCommonDiagnostics.MessageBox(
                            $"The region '{strRegion}' of the fortress area '{strFortress}' has no row in [_RefRegionBindAssocServer]!!");
                        return false;
                    }
                }
                ServerCommonDiagnostics.MessageBox(
                    "There's no hardcoded entry for Sirge Fortress!! Please update source code for entry!!\nor ask your development company for update!!");
                return false;
            }
        }
        return true;
    }

    // -- slot 3 ---------------------------------------------------------------------------------

    /// <summary>
    /// RefData_BuildRefRegion (0x4cef80): the regions by ID (RefData_AddRowRefRegion 0x4d20e0: a
    /// row without AssocServer is dropped, a duplicate fails), then LinkRegions.
    /// </summary>
    private bool BuildRegion(RefTableEntry table)
    {
        bool bResult = BuildLoaded(table, record =>
        {
            RefRegion region = new();
            RefRowReader row = new(record);
            uint dwKey = unchecked((uint)region.Read(ref row, this));
            if (dwKey == 0)
                return true;
            if (_regions.ContainsKey(dwKey))
            {
                ServerCommonDiagnostics.AssertFail("RefData_AddRowRefRegion duplicate " + dwKey);
                return false;
            }
            _regions.Add(dwKey, region);
            // The reader stores the region ID in the record (+0x30) for LinkRegions.
            _regionRows.TryAdd(region.RegionID, (record, row.Position));
            return true;
        });
        if (!bResult)
            return false;
        return LinkRegions();
    }

    /// <summary>
    /// CRefInstanceGenerator::LinkRegions (0x4a9930): reads the ten LinkedRegion columns of every
    /// region from its _RefRegion row, after the columns its reader took. False when a region has
    /// no row.
    /// </summary>
    private bool LinkRegions()
    {
        // std::map order: by region ID.
        List<uint> keys = [.. _regions.Keys];
        keys.Sort();
        foreach (uint dwKey in keys)
        {
            RefRegion region = _regions[dwKey];
            if (region.RegionID == 0)
                ServerCommonDiagnostics.AssertFail("LinkRegions wRegionID");
            DBRecord? record = FindRowInTable(3, region.RegionID);
            if (record == null || !_regionRows.TryGetValue(region.RegionID, out (DBRecord Row, int Position) entry))
            {
                ServerCommonDiagnostics.AssertFail("LinkRegions no row " + region.RegionID);
                return false;
            }
            RefRowReader row = new(record);
            row.Skip(entry.Position);
            if (region.ReadLinkedRegions(ref row, this) == 0)
                return false;
        }
        return true;
    }
}
