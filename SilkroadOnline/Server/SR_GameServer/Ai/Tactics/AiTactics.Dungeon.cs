using System.Globalization;
using System.Numerics;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.GameServer.World;
using JmxVsro.NavMesh;

namespace JmxVsro.GameServer.Ai.Tactics;

// AITactics.cpp: the dungeon path of AI::CTactics (MoveInDungeon) over the AI navigation data
// (CAINavDataManager, CRefDungeon, CRefBlock) and the points of the region's simple dungeon data.
public sealed partial class AiTactics
{
    // The two path logs of MoveInDungeon (DUNGEON_PATH_FORMAT / DUNGEON_PORTAL_FORMAT).
    private const string DungeonPathFormat =
        "Total Block Size : {0}, CurBlockID : {1}, DestBlockID : {2}, CurPosRegionID : {3}, "
        + "CurPosRegion X : {4}, CurPosRegion Z : {5}, CurPosX : {6}, CurPosY : {7}, CurPosZ : {8}, "
        + "DestPosRegionID : {9}, DestPosRegion X : {10}, DestPosRegion Z : {11}, DestPosX : {12}, "
        + "DestPosY : {13}, DestPosZ : {14}, WorldID : {15}, RefObjID : {16}, TacticsID : {17}";
    private const string DungeonPortalFormat =
        "Total Block Size : {0}, CurBlockID : {1}, DestBlockID : {2}, FastestCurBlockCellID : {3}, "
        + "CurPosRegionID : {4}, CurPosRegion X : {5}, CurPosRegion Z : {6}, CurPosX : {7}, CurPosY : "
        + "{8}, CurPosZ : {9}, DestPosRegionID : {10}, DestPosRegion X : {11}, DestPosRegion Z : {12}, "
        + "DestPosX : {13}, DestPosY : {14}, DestPosZ : {15}, WorldID : {16}, RefObjID : {17}, TacticsID : {18}";

    /// <summary>
    /// AI::CTactics::MoveInDungeon (AITactics.cpp): the move of the owner at
    /// <paramref name="place"/> towards <paramref name="dest"/> through the dungeon portals. In
    /// another block: the portal cell of the fastest way (CRefDungeon::GetFastestCell); in that
    /// cell straight to the portal's point, else on towards the portal cell. In the block: the
    /// first point of the way between the two cells (CRefBlock::GetPortalPoints), the second one
    /// when the navigation collides on the way to the first. The step is at least 5; the skill's
    /// path mode becomes 1. 0 after the move, 1 (logged / asserted) when there is no way.
    /// </summary>
    /// <remarks>
    /// The block of a place is the index of its dungeon block (CRTNavCellTri::GetPlaceCell, the
    /// ID of the mesh object), the cell the index of its cell (GetMember08, 0 without a cell); a
    /// place without a block reads as 0xFFFFFFFF (the original reads through NULL). The points are
    /// the rows of the region's simple dungeon data (CRgnObject::GetCellData: row = block, column
    /// = point).
    /// </remarks>
    public int MoveInDungeon(NavPlace dest, NavPlace place)
    {
        if (!place.Region.IsDungeon)
        {
            Diagnostics.AssertFail("AI::CTactics::MoveInDungeon: not a dungeon place");
            return 1;
        }
        CharacterObject owner = Owner!;
        Region? region = Game.Map.FindRegion(owner.WorldID, place.Region.Value);
        RefDungeon? refDungeon = _ai.NavData.FindDungeon(place.Region.Value);
        if (region == null)
        {
            Diagnostics.AssertFail("AI::CTactics::MoveInDungeon: no region");
            Diagnostics.Log(0x2000001, $"pRegion == NULL. WorldID : {owner.WorldID}, RegionID : {place.Region.Value}");
            return 1;
        }
        if (refDungeon == null)
        {
            Diagnostics.AssertFail("AI::CTactics::MoveInDungeon: no dungeon");
            Diagnostics.Log(0x2000001, $"pRefDungeon == NULL. RegionID : {place.Region.Value}");
            return 1;
        }
        uint dwCurBlock = PlaceBlock(place);
        if (!dest.Region.IsDungeon)
            Diagnostics.AssertFail("AI::CTactics::MoveInDungeon: not a dungeon destination");
        uint dwDestBlock = PlaceBlock(dest);
        uint dwCurCell = place.Cell != null ? (uint)place.Cell.Index : 0;
        uint dwDestCell = dest.Cell != null ? (uint)dest.Cell.Index : 0;

        if (dwCurBlock != dwDestBlock)
        {
            int nFastest = refDungeon.GetFastestCell(dwCurBlock, dwDestBlock);
            if (nFastest == -1)
            {
                LogDungeonPath(refDungeon, "Abnormal value is dwFastestCurBlockCellID!! ", dwCurBlock, dwDestBlock, null, place, dest);
                return 1;
            }
            RefBlock? curBlock = refDungeon.GetBlock(dwCurBlock);
            if (curBlock == null)
            {
                LogNoBlock(refDungeon, dwCurBlock);
                return 1;
            }
            if (curBlock.GetPortal((uint)nFastest) is not { } portal)
            {
                LogDungeonPath(refDungeon, "pPortalInfo == NULL ", dwCurBlock, dwDestBlock, (uint)nFastest, place, dest);
                return 1;
            }
            if (dwCurCell == portal.CellID)
            {
                // In the portal cell: straight to the portal point.
                if (GetDungeonPoint(region, portal.BlockID, portal.PointID) is not { } point)
                {
                    Diagnostics.AssertFail("AI::CTactics::MoveInDungeon: no portal point");
                    return 1;
                }
                dest.Position = point;
                Vector3 offset = RegionId.OffsetXZ(place.Position, place.Region, dest.Position, dest.Region);
                float fLength = offset.Length();
                offset = Normalize(offset);
                fLength = ClampDungeonStep(fLength);
                MoveTo(offset, fLength);
                _skill.PathMode = 1;
                return 0;
            }
            // Towards the portal cell inside the current block.
            dwDestBlock = dwCurBlock;
            dwDestCell = portal.CellID;
        }

        RefBlock? block = refDungeon.GetBlock(dwCurBlock);
        if (block == null)
        {
            LogNoBlock(refDungeon, dwCurBlock);
            return 1;
        }
        uint dwPoints = block.GetPortalPoints(dwCurCell, dwDestCell);
        if (dwPoints != 0xFFFFFFFF && GetDungeonPoint(region, dwDestBlock, dwPoints >> 16) is { } first)
        {
            dest.Position = first;
            NavPlace from = place;
            NavPlace check = dest;
            NavMoveResult result = Game.Map.Navigation.ResolveMove(owner.IsPlayer || owner.IsCos ? 1 : 0, 1, ref from, ref check, 2);
            bool bMove = true;
            if ((result & NavMoveResult.Collided) != 0)
            {
                // The first point is blocked: the second one.
                if (GetDungeonPoint(region, dwDestBlock, dwPoints & 0xFFFF) is { } second)
                    dest.Position = second;
                else
                    bMove = false;
            }
            if (bMove)
            {
                Vector3 offset = RegionId.OffsetXZ(place.Position, place.Region, dest.Position, dest.Region);
                float fLength = ClampDungeonStep(offset.Length());
                offset = Normalize(offset);
                _skill.PathMode = 1;
                MoveTo(offset, fLength);
                return 0;
            }
        }
        Diagnostics.AssertFail("AI::CTactics::MoveInDungeon: no way");
        return 1;
    }

    // CRTNavCellTri::GetPlaceCell: the block of a dungeon place (0xFFFFFFFF without one).
    private static uint PlaceBlock(in NavPlace place) =>
        place.Placement is JmxVsro.NavMesh.Meshes.DungeonBlock block ? (uint)block.Index : 0xFFFFFFFF;

    // DungeonStep_Clamp: the step length of MoveInDungeon, 5 .. 4294967296.
    private static float ClampDungeonStep(float fLength)
    {
        if (fLength < 5.0f)
            return 5.0f;
        if (fLength >= 4294967296.0f)
            return 4294967296.0f;
        return fLength;
    }

    /// <summary>
    /// CRegion::GetCellData (slot 13) of a dungeon region (CRgnObject::GetCellData, 0x...; RgnTerrain.cpp):
    /// the 12-byte item of the row and column of the region's simple dungeon data as a point;
    /// null (asserted) without the data or out of range. Another region has none (null).
    /// </summary>
    public static Vector3? GetDungeonPoint(Region region, uint dwRow, uint dwColumn)
    {
        if (region is not DungeonRegion dungeon)
            return null;
        if (dungeon.CellTable is not { } table)
        {
            Diagnostics.AssertFail("CRgnObject::GetCellData: no cell table");
            return null;
        }
        if (dwRow < table.Rows.Length && table.Rows[dwRow] is { } row && dwColumn < row.Length)
        {
            SimpleDungeonCell cell = row[dwColumn];
            return new Vector3(BitConverter.UInt32BitsToSingle(cell.A), BitConverter.UInt32BitsToSingle(cell.B),
                BitConverter.UInt32BitsToSingle(cell.C));
        }
        Diagnostics.AssertFail("CRgnObject::GetCellData: out of range");
        return null;
    }

    // The block of the path is missing: asserted and logged.
    private static void LogNoBlock(RefDungeon refDungeon, uint dwBlock)
    {
        Diagnostics.AssertFail("AI::CTactics::MoveInDungeon: no block");
        Diagnostics.Log(0x2000001, $"pRefBlock == NULL. RegionID : {refDungeon.RegionID}, BlockID : {dwBlock}");
    }

    // DungeonPath_Log: the blocks, the places, the world, the reference object and the tactics
    // (the portal cell only in the second format) after the text of the log.
    private void LogDungeonPath(RefDungeon refDungeon, string strLog, uint dwCurBlock, uint dwDestBlock, uint? dwFastest,
                                NavPlace place, NavPlace dest)
    {
        ushort wWorldID = Owner?.WorldID ?? 0;
        uint dwRefObjID = Ref?.Dw04 ?? 0;
        uint dwTacticsID = Ref?.TacticsID ?? 0;
        ushort wPlace = place.Region.Value;
        ushort wDest = dest.Region.Value;
        string F(float f) => ((double)f).ToString("F6", CultureInfo.InvariantCulture);
        List<object> args = [refDungeon.BlockCount, dwCurBlock, dwDestBlock];
        if (dwFastest is { } fastest)
            args.Add(fastest);
        args.AddRange([(uint)wPlace, (uint)(wPlace & 0xFF), (uint)(wPlace >> 8), F(place.Position.X), F(place.Position.Y),
            F(place.Position.Z), (uint)wDest, (uint)(wDest & 0xFF), (uint)(wDest >> 8), F(dest.Position.X), F(dest.Position.Y),
            F(dest.Position.Z), (uint)wWorldID, dwRefObjID, dwTacticsID]);
        string strArg = string.Format(CultureInfo.InvariantCulture, dwFastest != null ? DungeonPortalFormat : DungeonPathFormat, [.. args]);
        Diagnostics.Log(0x2000001, strLog + strArg);
    }
}
