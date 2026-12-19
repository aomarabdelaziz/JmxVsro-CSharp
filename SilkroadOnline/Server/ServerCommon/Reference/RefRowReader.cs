using OpenVSRO.BSLib.DB;
using OpenVSRO.ServerCommon.Util;

namespace OpenVSRO.ServerCommon.Reference;

/// <summary>
/// The sequential reader of a reference row (CRefRow over a CDBRecStream / the members of a
/// CDBRecord reference record): every Read takes the next column of the table, in table order,
/// converted to the requested type. Reading past the last column asserts and gives 0 / "" (the
/// original asserts and leaves the value as it was for strings).
/// </summary>
/// <remarks>
/// The C++ readers take sizeof(T) bytes of the packed row, so a reader type must match the column
/// type there; the port reads one column per call whatever the requested width.
/// </remarks>
public ref struct RefRowReader
{
    private readonly DBRecord _row;

    /// <summary>A reader at the first column of the row.</summary>
    public RefRowReader(DBRecord row)
    {
        _row = row;
        Position = 0;
    }

    /// <summary>The index of the next column (m_nFieldCount).</summary>
    public int Position { get; private set; }

    /// <summary>The number of columns of the row.</summary>
    public readonly int Count => _row.CellCount;

    /// <summary>True when every column was read.</summary>
    public readonly bool AtEnd => Position >= _row.CellCount;

    private DBCell Next()
    {
        if (Position >= _row.CellCount)
        {
            ServerCommonDiagnostics.AssertFail("CRefRow: read past the row of " + _row.TableName);
            ++Position;
            return default;
        }
        return _row.Cell(Position++);
    }

    /// <summary>A BYTE column.</summary>
    public byte ReadByte() => (byte)Next().Int;
    /// <summary>A bool from a BYTE / int column (not 0).</summary>
    public bool ReadBool() => Next().Int != 0;
    /// <summary>A short column.</summary>
    public short ReadInt16() => (short)Next().Int;
    /// <summary>A WORD column.</summary>
    public ushort ReadUInt16() => (ushort)Next().Int;
    /// <summary>An int column.</summary>
    public int ReadInt32() => (int)Next().Int;
    /// <summary>A DWORD column.</summary>
    public uint ReadUInt32() => (uint)Next().Int;
    /// <summary>An __int64 column.</summary>
    public long ReadInt64() => Next().Int;
    /// <summary>A float column.</summary>
    public float ReadSingle()
    {
        DBCell cell = Next();
        return (float)cell.Real;
    }
    /// <summary>A string column ("" for none).</summary>
    public string ReadString() => Next().Text ?? string.Empty;
    /// <summary>A timestamp column.</summary>
    public DBTimestamp ReadTimestamp() => Next().Time;

    /// <summary>
    /// The leading Service column of most tables (CRefRow::Service): false for a row out of service.
    /// </summary>
    public bool Service() => Next().Int != 0;

    /// <summary>The ID column (CRefRow::Id): an ID of 0 asserts.</summary>
    public int Id()
    {
        int nID = ReadInt32();
        if (nID == 0)
            ServerCommonDiagnostics.AssertFail("CRefRow::Id: 0 in " + _row.TableName);
        return nID;
    }

    /// <summary>RefData_SkipServiceFilteredColumn (0x49f880): skips the next column.</summary>
    public void Skip() => ++Position;

    /// <summary>Skips <paramref name="nCount"/> columns.</summary>
    public void Skip(int nCount) => Position += nCount;
}
