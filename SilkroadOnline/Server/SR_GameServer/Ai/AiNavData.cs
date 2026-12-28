using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Ai;

/// <summary>
/// REF_PORTAL (RefBlock.h): the portal of a cell of a dungeon block: the cell of the block that
/// leads out, and the block and the point of the region it leads to.
/// </summary>
public readonly record struct RefPortal(ushort CellID, ushort BlockID, ushort PointID);

/// <summary>
/// CRefBlock (RefBlock.cpp, vftable 0xAF992C; PathFindEngine\AIDataCommon.h): a block of the AI
/// navigation data of a dungeon. For every pair of its cells the two points of the way between
/// them (cell count x cell count DWORDs), its custom edges and the portals of its cells.
/// </summary>
/// <remarks>The custom edges (slots 4 / 5) are read by nothing in the server and are not kept.</remarks>
public sealed class RefBlock
{
    private uint[] _portalPoints = [];
    private readonly SortedDictionary<uint, RefPortal> _portals = [];

    /// <summary>+04 m_dwID.</summary>
    public uint ID { get; private set; }
    /// <summary>+08 m_dwCellCount.</summary>
    public uint CellCount { get; private set; }
    /// <summary>+0C m_dwTotalContainEdgeCount.</summary>
    public uint EdgeCount { get; private set; }
    /// <summary>+18 m_mapPortal: the portals by cell ID.</summary>
    public IReadOnlyDictionary<uint, RefPortal> Portals => _portals;

    /// <summary>vf01 (0x5555F0, Create): the ID and the counts; the zeroed point table.</summary>
    public void Create(uint dwID, uint dwCellCount, uint dwEdgeCount)
    {
        ID = dwID;
        CellCount = dwCellCount;
        EdgeCount = dwEdgeCount;
        _portalPoints = new uint[checked((int)(dwCellCount * dwCellCount))];
    }

    /// <summary>vf03 (0x555710, SetPortalPoints): the points between two cells; only a free entry is set (else asserted, false).</summary>
    public bool SetPortalPoints(uint dwCurCellID, uint dwDestCellID, uint dwPoints)
    {
        ref uint entry = ref _portalPoints[dwCurCellID + dwDestCellID * CellCount];
        if (entry != 0)
        {
            Diagnostics.AssertFail("CRefBlock::SetPortalPoints: set");
            return false;
        }
        entry = dwPoints;
        return true;
    }

    /// <summary>
    /// vf06 (0x5557C0, GetPortalPoints): the two points of the way between two cells (HIWORD
    /// first, LOWORD second); 0xFFFFFFFF after an assert for a cell out of range.
    /// </summary>
    public uint GetPortalPoints(uint dwCurCellID, uint dwDestCellID)
    {
        if (dwCurCellID < CellCount && dwDestCellID < CellCount)
            return _portalPoints[dwCurCellID + dwDestCellID * CellCount];
        Diagnostics.AssertFail("CRefBlock::GetPortalPoints: cell");
        return 0xFFFFFFFF;
    }

    /// <summary>vf07 (0x5557F0, GetPortal): the portal of the cell, null without one.</summary>
    public RefPortal? GetPortal(uint dwCellID) => _portals.TryGetValue(dwCellID, out RefPortal portal) ? portal : null;

    /// <summary>
    /// sub_555850 (operator&gt;&gt;): the ID, the cell and edge counts (Create), the point table,
    /// then the portals (DWORD cell, WORD cell, WORD block, WORD point; a cell that already has
    /// one asserts and keeps the first).
    /// </summary>
    internal void Read(BinaryReader reader)
    {
        uint dwID = reader.ReadUInt32();
        uint dwCellCount = reader.ReadUInt32();
        uint dwEdgeCount = reader.ReadUInt32();
        long nLeft = reader.BaseStream.Length - reader.BaseStream.Position;
        if ((ulong)dwCellCount * dwCellCount * 4 > (ulong)nLeft)
            throw new EndOfStreamException();
        Create(dwID, dwCellCount, dwEdgeCount);
        for (int i = 0; i < _portalPoints.Length; ++i)
            _portalPoints[i] = reader.ReadUInt32();
        uint dwCount = reader.ReadUInt32();
        for (uint i = 0; i < dwCount; ++i)
        {
            uint dwCellID = reader.ReadUInt32();
            RefPortal portal = new(reader.ReadUInt16(), reader.ReadUInt16(), reader.ReadUInt16());
            if (!_portals.TryAdd(dwCellID, portal))
                Diagnostics.AssertFail("CRefBlock: portal twice " + dwCellID);
        }
    }
}

/// <summary>
/// CRefDungeon (RefBlock.cpp, vftable 0xAF9950; PathFindEngine\AIDataCommon.h): the AI navigation
/// data of a dungeon region: its blocks and, for every pair of blocks, the portal cell of the
/// current block on the fastest way to the destination block (block count x block count WORDs).
/// </summary>
public sealed class RefDungeon
{
    private RefBlock?[] _blocks = [];
    private ushort[] _fastestCell = [];

    /// <summary>+04 m_wRegionID.</summary>
    public ushort RegionID { get; private set; }
    /// <summary>The count of the blocks (m_vecBlock.size()).</summary>
    public uint BlockCount => (uint)_blocks.Length;

    /// <summary>vf01 (0x555AF0, Create): the region ID, the empty block slots and the table.</summary>
    public void Create(ushort wRegionID, uint dwBlockCount)
    {
        RegionID = wRegionID;
        _blocks = new RefBlock?[dwBlockCount];
        _fastestCell = new ushort[checked((int)(dwBlockCount * dwBlockCount))];
    }

    /// <summary>vf04 (0x555C40, GetBlock): the block; null (asserted) for an ID out of range.</summary>
    /// <remarks>The binary tests the opposite condition and never asserts; the C++ rewrite asserts, as here.</remarks>
    public RefBlock? GetBlock(uint dwBlockID)
    {
        if (dwBlockID < _blocks.Length)
            return _blocks[dwBlockID];
        Diagnostics.AssertFail("CRefDungeon::GetBlock: block " + dwBlockID);
        return null;
    }

    /// <summary>
    /// vf05 (0x555CA0, GetFastestCell): the portal cell of the current block on the fastest way
    /// to the destination block; -1 after an assert for a block out of range.
    /// </summary>
    public int GetFastestCell(uint dwCurBlockID, uint dwDestBlockID)
    {
        uint dwCount = BlockCount;
        if (dwCurBlockID < dwCount && dwDestBlockID < dwCount)
            return _fastestCell[dwCurBlockID + dwDestBlockID * dwCount];
        Diagnostics.AssertFail("CRefDungeon::GetFastestCell: block");
        return -1;
    }

    /// <summary>
    /// sub_555CE0 (operator&gt;&gt;): a block per slot (its ID must be the slot index, else an
    /// assert), then the table.
    /// </summary>
    internal void Read(BinaryReader reader)
    {
        for (uint i = 0; i < _blocks.Length; ++i)
        {
            RefBlock block = new();
            block.Read(reader);
            if (i != block.ID)
                Diagnostics.AssertFail("CRefDungeon: block ID " + block.ID);
            _blocks[i] = block;
        }
        for (int i = 0; i < _fastestCell.Length; ++i)
            _fastestCell[i] = reader.ReadUInt16();
    }
}

/// <summary>
/// CAINavDataManager (AINavDataManager.cpp, the global 0xCE21E0): the AI navigation data of the
/// dungeons (DATA\navmesh\AINavData*.*), by region. The simple dungeon data of the same files
/// (LoadSimpleDungeonData) is the map's (<see cref="World.GameMap.LoadSimpleDungeonData"/>).
/// </summary>
public sealed class AiNavDataManager
{
    private readonly SortedDictionary<ushort, RefDungeon> _dungeons = [];

    /// <summary>+04 m_mapDungeon: the dungeons by region ID.</summary>
    public IReadOnlyDictionary<ushort, RefDungeon> Dungeons => _dungeons;

    /// <summary>sub_556550 (Release): every dungeon gone.</summary>
    public void Release() => _dungeons.Clear();

    /// <summary>
    /// sub_5560E0 (LoadNavData): every AINavData*.* file of the navmesh folder
    /// (<paramref name="dir"/>): "AI_NAVIGATION Data [%s] Loaded" each; without files "There are no
    /// AI_NAVIGATION data files.." and true; false at the first file that fails ("Failed To Load
    /// AI_NAVIGATION Data File! [%s]").
    /// </summary>
    /// <remarks>
    /// The original reads DATA\navmesh of the working folder; the port reads the navmesh folder of
    /// the map's data folder (as the simple dungeon data does). The files are taken in the order of
    /// their names (FindFirstFile on NTFS), the name matched without case.
    /// </remarks>
    public bool LoadNavData(string dir)
    {
        string[] files = Directory.Exists(dir)
            ? Directory.GetFiles(dir, "AINavData*.*", new EnumerationOptions { MatchCasing = MatchCasing.CaseInsensitive })
            : [];
        if (files.Length == 0)
        {
            Diagnostics.Log(0x1000000, "There are no AI_NAVIGATION data files..");
            return true;
        }
        Array.Sort(files, StringComparer.OrdinalIgnoreCase);
        foreach (string path in files)
        {
            string fileName = Path.GetFileName(path);
            if (!LoadNavDataFile(path))
            {
                Diagnostics.Log(2, $"Failed To Load AI_NAVIGATION Data File! [{fileName}]");
                return false;
            }
            Diagnostics.Log(0, $"AI_NAVIGATION Data [{fileName}] Loaded");
        }
        return true;
    }

    /// <summary>
    /// sub_556240 (LoadNavDataFile): BYTE version (1, else "AINavData Version is not match!!!"),
    /// DWORD header, WORD region, DWORD block count, the dungeon (a region that has one already:
    /// "Create New Dungeon failed!!! file [%s]"), a DWORD 0 end marker (else "Invalid NavDataFile
    /// [%s]"). A file that cannot be opened: "Load NavData [%s] Failed!!!".
    /// </summary>
    /// <remarks>
    /// Not in the original (it reads past the end of a short file): a file that ends early is
    /// "Invalid NavDataFile". The dungeon of a failed file stays in the map, as in the original.
    /// </remarks>
    public bool LoadNavDataFile(string path)
    {
        byte[] data;
        try
        {
            data = File.ReadAllBytes(path);
        }
        catch (IOException)
        {
            Diagnostics.Log(0x2000000, $"Load NavData [{path}] Failed!!!");
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            Diagnostics.Log(0x2000000, $"Load NavData [{path}] Failed!!!");
            return false;
        }
        using BinaryReader reader = new(new MemoryStream(data, false));
        try
        {
            byte byVersion = reader.ReadByte();
            reader.ReadUInt32();
            if (byVersion != 1)
            {
                Diagnostics.Log(0x2000000, "AINavData Version is not match!!!");
                return false;
            }
            ushort wRegionID = reader.ReadUInt16();
            uint dwBlockCount = reader.ReadUInt32();
            if ((ulong)dwBlockCount * dwBlockCount * 2 > (ulong)data.Length)
                throw new EndOfStreamException();
            RefDungeon? dungeon = CreateDungeon(wRegionID, dwBlockCount);
            if (dungeon == null)
            {
                Diagnostics.AssertFail("CAINavDataManager::LoadNavDataFile: region twice " + wRegionID);
                Diagnostics.Log(0x2000000, $"Create New Dungeon failed!!! file [{path}]");
                return false;
            }
            dungeon.Read(reader);
            if (reader.ReadUInt32() != 0)
            {
                Diagnostics.AssertFail("CAINavDataManager::LoadNavDataFile: end marker");
                Diagnostics.Log(0x2000000, $"Invalid NavDataFile [{path}]");
                return false;
            }
            return true;
        }
        catch (EndOfStreamException)
        {
            Diagnostics.Log(0x2000000, $"Invalid NavDataFile [{path}]");
            return false;
        }
    }

    /// <summary>sub_556400 (CreateDungeon): a new dungeon for the region; null when the region has one.</summary>
    public RefDungeon? CreateDungeon(ushort wRegionID, uint dwBlockCount)
    {
        if (_dungeons.ContainsKey(wRegionID))
            return null;
        RefDungeon dungeon = new();
        dungeon.Create(wRegionID, dwBlockCount);
        _dungeons[dungeon.RegionID] = dungeon;
        return dungeon;
    }

    /// <summary>sub_5564F0 (FindDungeon): the dungeon of the region, null without one.</summary>
    public RefDungeon? FindDungeon(ushort wRegionID) => _dungeons.GetValueOrDefault(wRegionID);
}
