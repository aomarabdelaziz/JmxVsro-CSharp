using System.Runtime.InteropServices;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.World;

/// <summary>An item of a row of the simple dungeon data (SIMPLE_DUNGEON_CELL, 12 bytes: the x, y, z floats of a dungeon point, AiTactics.GetDungeonPoint).</summary>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct SimpleDungeonCell(uint A, uint B, uint C);

/// <summary>
/// The simple dungeon data of a dungeon region (MAP_DATA_ENTRY of g_mapMapData;
/// CAINavDataManager::LoadSimpleDungeonData, Data\navmesh\AINavData_&lt;region&gt;.DAT): rows of
/// 12-byte cells the AI walks in a dungeon.
/// </summary>
public sealed class SimpleDungeonData
{
    private SimpleDungeonData(ushort wRegionID, SimpleDungeonCell[][] rows)
    {
        RegionID = wRegionID;
        Rows = rows;
    }

    /// <summary>wRegionID: the region of the file.</summary>
    public ushort RegionID { get; }
    /// <summary>vecItem: the rows.</summary>
    public SimpleDungeonCell[][] Rows { get; }

    /// <summary>The file name of a region (AINavData_%d.DAT).</summary>
    public static string FileName(ushort wRegionID) => $"AINavData_{wRegionID}.DAT";

    /// <summary>
    /// The body of LoadSimpleDungeonData for one file: BYTE version, DWORD offset of the data;
    /// at the offset WORD region, DWORD row count, the rows (DWORD count, count × 12 bytes), and a
    /// DWORD 0. Null with the original's log line for a bad file.
    /// </summary>
    public static SimpleDungeonData? Read(Stream stream, string fileName)
    {
        using BinaryReader reader = new(stream);
        long nSize = stream.Length;
        if (nSize < 5)
        {
            Diagnostics.Log(2, $"SimpleDungeonData[{fileName}] offset is Invalid!!");
            return null;
        }
        reader.ReadByte();
        uint dwOffset = reader.ReadUInt32();
        if (nSize <= dwOffset)
        {
            // Asserts only for an offset at the very end of the file.
            if (!(nSize < dwOffset))
                Diagnostics.AssertFail("SimpleDungeonData offset");
            Diagnostics.Log(2, $"SimpleDungeonData[{fileName}] offset is Invalid!!");
            return null;
        }
        try
        {
            stream.Position = dwOffset;
            ushort wRegionID = reader.ReadUInt16();
            uint dwRowCount = reader.ReadUInt32();
            if (dwRowCount > (nSize - stream.Position) / 4)
                throw new EndOfStreamException();
            SimpleDungeonCell[][] rows = new SimpleDungeonCell[dwRowCount][];
            for (uint i = 0; i < dwRowCount; ++i)
            {
                uint dwCount = reader.ReadUInt32();
                if (dwCount > (nSize - stream.Position) / 12)
                    throw new EndOfStreamException();
                SimpleDungeonCell[] cells = new SimpleDungeonCell[dwCount];
                reader.Read(MemoryMarshal.AsBytes(cells.AsSpan()));
                rows[i] = cells;
            }
            if (reader.ReadUInt32() != 0)
            {
                Diagnostics.AssertFail("SimpleDungeonData end");
                Diagnostics.Log(LogFlags.Fatal, $"Invalid SimpleDungeonData File [{fileName}]");
                return null;
            }
            return new SimpleDungeonData(wRegionID, rows);
        }
        catch (EndOfStreamException)
        {
            // Not in the original (it reads past the end of a short file): the file is invalid.
            Diagnostics.Log(LogFlags.Fatal, $"Invalid SimpleDungeonData File [{fileName}]");
            return null;
        }
    }
}
