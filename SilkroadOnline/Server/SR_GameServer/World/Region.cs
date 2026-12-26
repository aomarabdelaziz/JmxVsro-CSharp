using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;
using JmxVsro.NavMesh.Meshes;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.World;

/// <summary>The kinds of region (CRegion::m_nType).</summary>
public enum RegionKind
{
    /// <summary>CRgnTerrain: a field region this server runs.</summary>
    Terrain = 0,
    /// <summary>CRgnProxyTerrain: a field region of another server (never made by the world maps).</summary>
    ProxyTerrain = 1,
    /// <summary>CRgnObject: a dungeon region (ID bit 0x8000).</summary>
    Object = 2,
}

/// <summary>
/// A region of a world map (CRegion, Region.cpp / RgnTerrain.cpp): its reference region, its kind,
/// whether it may be entered, the regions next to it and its message blocks (6 × 6 for a terrain
/// region, one per cell for a dungeon).
/// </summary>
public abstract class Region
{
    /// <summary>0x3809: the climate time of a region (WORD).</summary>
    public const ushort MsgRegionTime = 0x3809;

    private protected Region(ushort wServerIndex, RegionKind kind, bool canEnter)
    {
        ServerIndex = wServerIndex;
        Kind = kind;
        CanEnterFlag = canEnter;
    }

    /// <summary>+04 m_nType.</summary>
    public RegionKind Kind { get; }
    /// <summary>
    /// +08 the game server position the region was made with (the constructor's argument; the
    /// original names the field m_wRegionID, and <see cref="GameMap.SetGameServerOnline"/> compares
    /// it with a body ID).
    /// </summary>
    public ushort ServerIndex { get; }
    /// <summary>+0C: the region may be entered (CRegion::CanEnter; the online state of SetOnline).</summary>
    public bool CanEnterFlag { get; set; }
    /// <summary>+10 m_pRef: the reference region (set by <see cref="Initialize"/>).</summary>
    public RefRegion? Ref { get; private set; }
    /// <summary>+28 m_wTime: the climate time of the region (CRegion::SetTime).</summary>
    public ushort Time { get; private set; }
    /// <summary>The region ID of the reference (0 before <see cref="Initialize"/>).</summary>
    public ushort RegionID => Ref?.RegionID ?? 0;
    /// <summary>The map of the region (set by <see cref="Initialize"/>).</summary>
    public GameMap Map { get; private set; } = null!;

    /// <summary>CRegion::vf11: the region is active (terrain and dungeon yes, proxy no).</summary>
    public abstract bool IsActive { get; }

    /// <summary>The regions next to this one (CRegion::m_vecLinked): 8 direction slots for terrain, a list for a dungeon.</summary>
    public abstract IReadOnlyList<Region?> Linked { get; }

    /// <summary>The blocks of the region.</summary>
    public abstract IEnumerable<MessageBlock> Blocks { get; }

    /// <summary>CRegion::vf02 (0x538000): the reference region and the map; true.</summary>
    public virtual bool Initialize(RefRegion refRegion, GameMap map, int nLayerCount)
    {
        Ref = refRegion;
        Map = map;
        return true;
    }

    /// <summary>CRegion::vf03 (0x538010): the region may be entered.</summary>
    public virtual bool CanEnter(GameObject obj, Region? from) => CanEnterFlag;

    /// <summary>CRegion::vf04 (0x538080): the reference is asserted; the neighbours, then the links of the blocks.</summary>
    public void Activate(GameMap map, ushort wWorldID, ushort wLayerID)
    {
        if (Ref == null)
            Diagnostics.AssertFail("CRegion::Activate: no reference");
        LinkNeighbours(map, wWorldID, wLayerID);
        BuildBlocks();
    }

    /// <summary>CRegion::vf14: links a region next to this one.</summary>
    public abstract void LinkRegion(Region region);

    /// <summary>CRegion::vf15: links the regions next to this one in the world map.</summary>
    protected abstract void LinkNeighbours(GameMap map, ushort wWorldID, ushort wLayerID);

    /// <summary>CRegion::vf16: links the blocks to each other (and to the blocks of the regions next to this one).</summary>
    protected abstract void BuildBlocks();

    /// <summary>CRegion::vf17: the difference lists of the blocks.</summary>
    public abstract void BuildBlockDiffs();

    /// <summary>CRegion::vf06: the block of the place, null without one.</summary>
    public abstract MessageBlock? FindBlock(in NavPlace place);

    /// <summary>CRegion::vf12: the block of an index (terrain: MAKELONG(z, x)), null without one.</summary>
    public virtual MessageBlock? GetBlock(uint dwIndex) => null;

    /// <summary>CRegion::vf07: the message to the players of the layer (0xFFFF: the layers from 1) in every block.</summary>
    public virtual void SendToLayer(ushort wLayerID, Msg msg)
    {
        foreach (MessageBlock block in Blocks)
            block.SendToLayerPlayers(wLayerID, msg);
    }

    /// <summary>
    /// CRegion::vf08 (empty in the base): the blocks around the place within the radius
    /// (CMap::CollectCells; the skills and the AI), looked up in the world of <paramref name="wWorldID"/>.
    /// </summary>
    public virtual void CollectBlocks(ushort wWorldID, in NavPlace place, float fRadius, List<MessageBlock> result)
    {
    }

    /// <summary>
    /// CRegion::vf09 (0x538020): the climate time of the region, sent to the players of its layers
    /// from 1 (0x3809).
    /// </summary>
    public void SetTime(ushort wTime)
    {
        Time = wTime;
        Msg msg = new(MsgRegionTime);
        msg.WriteUInt16(wTime);
        SendToLayer(0xFFFF, msg);
    }

    /// <summary>sub_5380B0: the player count of the layer in the block of the place, 0 without a block.</summary>
    public int GetPlayerCountAt(ushort wLayerID, in NavPlace place) => FindBlock(place)?.GetPlayerCount(wLayerID) ?? 0;

    /// <inheritdoc/>
    public override string ToString() => $"{RegionID} ({Kind})";
}

/// <summary>
/// A field region this server runs (CRgnTerrain, 0x158C bytes): 1920 × 1920 split into 6 × 6
/// terrain blocks of 320; the 8 regions around it by direction.
/// </summary>
public sealed class TerrainRegion : Region
{
    /// <summary>The blocks on each axis.</summary>
    public const int BlocksPerSide = 6;

    /// <summary>g_aRegionNeighborStep: the (dx, dz) of the 8 directions.</summary>
    public static readonly (int X, int Z)[] NeighbourSteps =
        [(-1, -1), (0, -1), (1, -1), (-1, 0), (1, 0), (-1, 1), (0, 1), (1, 1)];

    private readonly Region?[] _linked = new Region?[8];
    // m_aBlock[z cell][x cell], row by row.
    private readonly TerrainBlock[] _blocks = new TerrainBlock[BlocksPerSide * BlocksPerSide];

    /// <summary>CRgnTerrain::ctor: enterable, kind 0, 8 empty slots, the blocks.</summary>
    public TerrainRegion(ushort wServerIndex) : base(wServerIndex, RegionKind.Terrain, true)
    {
        for (int i = 0; i < _blocks.Length; ++i)
            _blocks[i] = new TerrainBlock();
    }

    public override bool IsActive => true;

    public override IReadOnlyList<Region?> Linked => _linked;

    public override IEnumerable<MessageBlock> Blocks => _blocks;

    /// <summary>The block of a cell (m_aBlock[z][x]).</summary>
    public TerrainBlock BlockAt(int nCellX, int nCellZ) => _blocks[nCellZ * BlocksPerSide + nCellX];

    /// <summary>CRgnTerrain::vf02 / vf18 (0x53A9A0, 0x53A9D0): the reference, then each block with its cell and the layer count.</summary>
    public override bool Initialize(RefRegion refRegion, GameMap map, int nLayerCount)
    {
        base.Initialize(refRegion, map, nLayerCount);
        for (int nZ = 0; nZ < BlocksPerSide; ++nZ)
        {
            for (int nX = 0; nX < BlocksPerSide; ++nX)
                BlockAt(nX, nZ).Initialize(this, TerrainBlock.MakeID(nX, nZ), nLayerCount);
        }
        return true;
    }

    /// <summary>
    /// CRgnTerrain::vf06 (0x53AD30): the block of x / 320 and z / 320. A place outside the region
    /// asserts (null here when the cell is out of range; the original goes on with the address).
    /// </summary>
    public override MessageBlock? FindBlock(in NavPlace place)
    {
        double dX = place.Position.X, dZ = place.Position.Z;
        if (dX < 0.0 || dX >= 1920.0 || dZ < 0.0 || dZ >= 1920.0)
            Diagnostics.AssertFail("CRgnTerrain::FindBlock: outside the region");
        int nX = (int)(dX / 320.0), nZ = (int)(dZ / 320.0);
        if ((uint)nX >= BlocksPerSide || (uint)nZ >= BlocksPerSide)
        {
            Diagnostics.AssertFail("CRgnTerrain::FindBlock: cell");
            return null;
        }
        return BlockAt(nX, nZ);
    }

    /// <summary>CRgnTerrain::vf12 (0x53A820): the block of MAKELONG(z cell, x cell) (out of range: null).</summary>
    public override MessageBlock? GetBlock(uint dwIndex)
    {
        int nZ = (int)(dwIndex & 0xFFFF), nX = (int)(dwIndex >> 16);
        return (uint)nX < BlocksPerSide && (uint)nZ < BlocksPerSide ? BlockAt(nX, nZ) : null;
    }

    /// <summary>
    /// CRgnTerrain::LinkRegion: the slot of the direction of the other field region (a region of
    /// another kind, not next to this one, or a taken slot asserts).
    /// </summary>
    public override void LinkRegion(Region region)
    {
        if (region.Kind is not (RegionKind.Terrain or RegionKind.ProxyTerrain))
        {
            Diagnostics.AssertFail("CRgnTerrain::LinkRegion: kind");
            return;
        }
        if (region.Ref == null || Ref == null)
        {
            Diagnostics.AssertFail("CRgnTerrain::LinkRegion: no reference");
            return;
        }
        ushort wOther = region.Ref.RegionID;
        ushort wThis = Ref.RegionID;
        int nDX = (wOther & 0xFF) - (wThis & 0xFF);
        int nDZ = (wOther >> 8) - (wThis >> 8);
        int nDir = Array.IndexOf(NeighbourSteps, (nDX, nDZ));
        if (nDir < 0)
        {
            Diagnostics.AssertFail("CRgnTerrain::LinkRegion: not a neighbour");
            return;
        }
        if (_linked[nDir] != null)
            Diagnostics.AssertFail("CRgnTerrain::LinkRegion: slot taken");
        _linked[nDir] = region;
    }

    /// <summary>
    /// CRgnTerrain::LinkNeighbours: the 10 linked regions of the reference found in the world map
    /// are linked; a missing one is logged in layer 1 ("LINK_REGION ERROR").
    /// </summary>
    protected override void LinkNeighbours(GameMap map, ushort wWorldID, ushort wLayerID)
    {
        RefRegion refRegion = Ref!;
        foreach (RefRegion? linked in refRegion.LinkedRegions)
        {
            if (linked == null)
                continue;
            Region? region = map.FindRegion(wWorldID, linked.RegionID);
            if (region != null)
                LinkRegion(region);
            else if (wWorldID == 1)
                Diagnostics.Log(LogFlags.FatalToFile,
                    $"LINK_REGION ERROR [({refRegion.RegionID & 0xFF},{refRegion.RegionID >> 8}) -> ({linked.RegionID & 0xFF},{linked.RegionID >> 8})]");
        }
    }

    /// <summary>
    /// CRgnTerrain::vf16 (0x53AB90): each block links to the blocks of the 8 cells around it (in the
    /// regions next to this one at the edge).
    /// </summary>
    protected override void BuildBlocks()
    {
        for (int nZ = 0; nZ < BlocksPerSide; ++nZ)
        {
            for (int nX = 0; nX < BlocksPerSide; ++nX)
            {
                TerrainBlock block = BlockAt(nX, nZ);
                foreach ((int nStepX, int nStepZ) in NeighbourSteps)
                {
                    if (GetNeighbourBlock(nZ + nStepZ, nX + nStepX) is { } neighbour)
                        block.Link(neighbour);
                }
            }
        }
    }

    /// <summary>
    /// sub_53AC20: the block of a cell -1 .. 6 on each axis, in this region or the region next to it
    /// in that direction; null without an enterable field region there.
    /// </summary>
    private MessageBlock? GetNeighbourBlock(int nZ, int nX)
    {
        int nCellZ = (nZ + BlocksPerSide) % BlocksPerSide;
        int nCellX = (nX + BlocksPerSide) % BlocksPerSide;
        int nDir = RegionId.GetNeighborIndex((nX + BlocksPerSide) / BlocksPerSide - 1, (nZ + BlocksPerSide) / BlocksPerSide - 1);
        Region? region = nDir == 8 ? this : _linked[nDir];
        if (region == null || !region.CanEnterFlag)
            return null;
        if (region.Kind is not (RegionKind.Terrain or RegionKind.ProxyTerrain))
            return null;
        return region.GetBlock(TerrainBlock.MakeID(nCellX, nCellZ));
    }

    /// <summary>CRgnTerrain::vf17 (0x53ACF0): the difference lists of every block.</summary>
    public override void BuildBlockDiffs()
    {
        foreach (TerrainBlock block in _blocks)
            block.BuildDiffs();
    }

    /// <summary>
    /// CRgnTerrain::vf08 (0x53AE20): the blocks under the 3 × 3 points around the place, the radius
    /// apart (clamped to 1 .. 310), in this region or the region one step over an edge (enterable
    /// and active); a row or column of the same cell as the last one taken is skipped.
    /// </summary>
    public override void CollectBlocks(ushort wWorldID, in NavPlace place, float fRadius, List<MessageBlock> result)
    {
        if (fRadius < 1.0f)
            fRadius = 1.0f;
        else if (fRadius >= 310.0f)
            fRadius = 310.0f;
        ushort wPlaceRegion = place.Region.Value;
        ushort wRegionID = wPlaceRegion;
        float fX0 = place.Position.X + -fRadius;
        float fZ0 = place.Position.Z + -fRadius;
        int nLastZ = -100000000;
        for (int nRow = 0; nRow < 3; ++nRow)
        {
            int nLastX = -100000000;
            float fZ = (float)(nRow * (double)fRadius + fZ0);
            byte byRegionZ;
            int nCellZ;
            if (fZ < 0.0f)
            {
                byRegionZ = unchecked((byte)((wPlaceRegion >> 8) - 1));
                nCellZ = 5;
            }
            else if (fZ >= 1920.0)
            {
                byRegionZ = unchecked((byte)((wPlaceRegion >> 8) + 1));
                nCellZ = 0;
            }
            else
            {
                byRegionZ = (byte)(wPlaceRegion >> 8);
                nCellZ = (int)(fZ / 320.0);
            }
            wRegionID = (ushort)((wRegionID & 0xFF) | (byRegionZ << 8));
            if (nCellZ == nLastZ)
                continue;
            for (int nCol = 0; nCol < 3; ++nCol)
            {
                float fX = (float)(nCol * (double)fRadius + fX0);
                byte byRegionX;
                int nCellX;
                if (fX < 0.0f)
                {
                    byRegionX = unchecked((byte)(wPlaceRegion - 1));
                    nCellX = 5;
                }
                else if (fX >= 1920.0)
                {
                    byRegionX = unchecked((byte)(wPlaceRegion + 1));
                    nCellX = 0;
                }
                else
                {
                    byRegionX = (byte)wPlaceRegion;
                    nCellX = (int)(fX / 320.0);
                }
                wRegionID = (ushort)((wRegionID & 0xFF00) | byRegionX);
                if (nCellX == nLastX)
                    continue;
                Region? region = Map.FindRegion(wWorldID, wRegionID);
                if (region == null || !region.CanEnterFlag || !region.IsActive)
                    continue;
                if ((uint)nCellX > 5 || (uint)nCellZ > 5)
                    continue;
                if (region.GetBlock(TerrainBlock.MakeID(nCellX, nCellZ)) is not { } block)
                    continue;
                result.Add(block);
                nLastX = nCellX;
            }
            nLastZ = nCellZ;
        }
    }
}

/// <summary>
/// A field region of another game server (CRgnProxyTerrain): not active, not enterable, no blocks;
/// only an object that allows it may enter.
/// </summary>
public sealed class ProxyTerrainRegion : Region
{
    /// <summary>CRgnProxyTerrain::ctor: not enterable, kind 1.</summary>
    public ProxyTerrainRegion(ushort wServerIndex) : base(wServerIndex, RegionKind.ProxyTerrain, false)
    {
    }

    public override bool IsActive => false;

    public override IReadOnlyList<Region?> Linked => [];

    public override IEnumerable<MessageBlock> Blocks => [];

    /// <summary>CRgnProxyTerrain::vf03 (0x53A7E0): CRegion's, then the object's own consent (slot 221).</summary>
    public override bool CanEnter(GameObject obj, Region? from) => base.CanEnter(obj, from) && obj.CanEnterProxyTerrain;

    public override MessageBlock? FindBlock(in NavPlace place) => null;

    public override void LinkRegion(Region region)
    {
    }

    protected override void LinkNeighbours(GameMap map, ushort wWorldID, ushort wLayerID)
    {
    }

    protected override void BuildBlocks()
    {
    }

    public override void BuildBlockDiffs()
    {
    }
}

/// <summary>
/// A dungeon region (CRgnObject): its navigation mesh (a dungeon of the region manager), a message
/// block per cell, and the simple dungeon data of the AI (<see cref="CellTable"/>).
/// </summary>
public sealed class DungeonRegion : Region
{
    private readonly List<Region?> _linked = [];
    private DungeonBlock[] _blocks = [];

    /// <summary>CRgnObject::ctor: enterable, kind 2.</summary>
    public DungeonRegion(ushort wServerIndex) : base(wServerIndex, RegionKind.Object, true)
    {
    }

    public override bool IsActive => true;

    public override IReadOnlyList<Region?> Linked => _linked;

    public override IEnumerable<MessageBlock> Blocks => _blocks;

    /// <summary>m_pNav: the dungeon mesh of the region.</summary>
    public DungeonMesh? Mesh { get; private set; }
    /// <summary>The cells of the mesh (one message block each).</summary>
    public int CellCount => _blocks.Length;
    /// <summary>m_pCellTable: the simple dungeon data of the region (AINavData_*.dat).</summary>
    public SimpleDungeonData? CellTable { get; set; }

    /// <summary>
    /// CRgnObject::Initialize (0x5384E0): the reference (a region ID without bit 0x8000 asserts),
    /// the dungeon mesh of the region (none: asserted, false) and a block per cell (none asserted).
    /// </summary>
    public override bool Initialize(RefRegion refRegion, GameMap map, int nLayerCount)
    {
        base.Initialize(refRegion, map, nLayerCount);
        if ((refRegion.RegionID & 0x8000) == 0)
            Diagnostics.AssertFail("CRgnObject::Initialize: not a dungeon region");
        Mesh = map.Navigation.GetDungeon(new RegionId(refRegion.RegionID));
        if (Mesh == null)
        {
            Diagnostics.AssertFail("CRgnObject::Initialize: no dungeon mesh " + refRegion.RegionID);
            return false;
        }
        int nCells = Mesh.CellCount;
        if (nCells == 0)
            Diagnostics.AssertFail("CRgnObject::Initialize: no cells");
        _blocks = new DungeonBlock[nCells];
        for (int i = 0; i < nCells; ++i)
        {
            _blocks[i] = new DungeonBlock();
            if (!_blocks[i].Initialize(this, (uint)i, nLayerCount))
                return false;
        }
        return true;
    }

    /// <summary>CRgnObject::vf06 (0x538A00): the block of the place's cell, null without one.</summary>
    public override MessageBlock? FindBlock(in NavPlace place)
    {
        if (!place.Region.IsDungeon)
            Diagnostics.AssertFail("CRgnObject::FindBlock: not a dungeon place");
        if (place.Cell == null)
            return null;
        uint dwCell = place.Cell.GetDungeonCellIndex(place);
        return dwCell < (uint)_blocks.Length ? _blocks[dwCell] : null;
    }

    /// <summary>CRgnObject::vf12 (0x5382D0): the block of the cell, null out of range.</summary>
    public override MessageBlock? GetBlock(uint dwIndex) => dwIndex < (uint)_blocks.Length ? _blocks[dwIndex] : null;

    /// <summary>CRgnObject::LinkRegion: appended once; a second link of a region asserts unless it is a field region.</summary>
    public override void LinkRegion(Region region)
    {
        if (!_linked.Contains(region))
        {
            _linked.Add(region);
            return;
        }
        if (region.Kind >= RegionKind.Object)
            Diagnostics.AssertFail("CRgnObject::LinkRegion: twice");
    }

    /// <summary>
    /// CRgnObject::LinkNeighbours: a block links the region of its entrance only when IDungeon slot 8
    /// says so, and slot 8 is always 0 in the server (<see cref="DungeonMesh.GetCellKind"/>): a
    /// dungeon links nothing.
    /// </summary>
    protected override void LinkNeighbours(GameMap map, ushort wWorldID, ushort wLayerID)
    {
        if (Ref == null || Mesh == null)
            Diagnostics.AssertFail("CRgnObject::LinkNeighbours: not initialised");
    }

    /// <summary>
    /// CRgnObject::vf16 (0x538670): the block of each cell links the blocks of its neighbour cells.
    /// (The cells that would link to the terrain of world 1 are those of slot 8, never set: see
    /// <see cref="LinkNeighbours"/>.)
    /// </summary>
    protected override void BuildBlocks()
    {
        if (Mesh == null)
            return;
        List<int> neighbours = [];
        for (int i = 0; i < _blocks.Length; ++i)
        {
            neighbours.Clear();
            Mesh.GetNeighbors(i, neighbours);
            foreach (int nCell in neighbours)
            {
                if ((uint)nCell >= (uint)_blocks.Length)
                {
                    Diagnostics.AssertFail("CRgnObject::BuildBlocks: cell " + nCell);
                    continue;
                }
                _blocks[i].Link(_blocks[nCell]);
            }
        }
    }

    /// <summary>CRgnObject::vf17 (0x538990): the difference lists of every block.</summary>
    public override void BuildBlockDiffs()
    {
        foreach (DungeonBlock block in _blocks)
            block.BuildDiffs();
    }

    /// <summary>
    /// CRgnObject::vf08 (0x538B30): the block of the place's cell, then its linked blocks of dungeon
    /// regions (CMsgBlockObject::CollectObjectRegionBlocks).
    /// </summary>
    public override void CollectBlocks(ushort wWorldID, in NavPlace place, float fRadius, List<MessageBlock> result)
    {
        if (place.Cell == null)
        {
            Diagnostics.AssertFail("CRgnObject::CollectBlocks: no cell");
            return;
        }
        if (!place.Region.IsDungeon)
            Diagnostics.AssertFail("CRgnObject::CollectBlocks: not a dungeon place");
        uint dwCell = place.Cell.GetDungeonCellIndex(place);
        if (dwCell >= (uint)_blocks.Length)
            return;
        DungeonBlock block = _blocks[dwCell];
        result.Add(block);
        foreach (MessageBlock linked in block.Linked)
        {
            if (linked.Region.Kind >= RegionKind.Object)
                result.Add(linked);
        }
    }
}
