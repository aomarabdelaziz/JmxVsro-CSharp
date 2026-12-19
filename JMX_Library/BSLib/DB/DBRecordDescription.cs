namespace OpenVSRO.BSLib.DB;

/// <summary>
/// The static description of a record class (the s_TableInfo initializer of RecordT.h, e.g.
/// CInstanceUser 0x62ffe0): table name, flags, the declared columns with their field groups and
/// the record factory. It is immutable; every <see cref="DBTable"/> opened with it builds its own
/// <see cref="DBTableInfo"/> from it (and completes that one from the database).
/// </summary>
/// <remarks>
/// A description without columns is described automatically: every column of the table goes into
/// group 1 in table order (the reference tables). <see cref="StreamStrings"/> is the string rule
/// of the CDBRecStream records (a string is cut to its column size - 4 bytes).
/// </remarks>
public sealed class DBRecordDescription
{
    private readonly Func<DBRecord> _factory;

    /// <summary>A description of the given table, flags and declared columns.</summary>
    /// <param name="table">The table name (m_strTable).</param>
    /// <param name="flags">DBTABLE_* flags.</param>
    /// <param name="factory">Creates an empty record of the class.</param>
    /// <param name="columns">The declared columns in the order of the original column list.</param>
    /// <param name="streamStrings">True for a CDBRecStream record (see the remarks).</param>
    public DBRecordDescription(string table, DBTableFlags flags, Func<DBRecord> factory, IReadOnlyList<DBColumnDef> columns,
                               bool streamStrings = false)
    {
        TableName = table;
        Flags = flags;
        _factory = factory;
        StreamStrings = streamStrings;
        // The initializer reuses one DBColumnInfo: a declared size stays in the columns that
        // follow (RecordT.h, DBRecord_InitTableInfo).
        DBColumnDef[] declared = new DBColumnDef[columns.Count];
        int nSize = 0;
        for (int i = 0; i < declared.Length; ++i)
        {
            DBColumnDef def = columns[i];
            if (def.Size != 0)
                nSize = def.Size;
            declared[i] = def.Size == nSize ? def : def with { Size = nSize };
        }
        Columns = declared;
    }

    /// <summary>A description without declared columns: all columns of the table, automatically described.</summary>
    public static DBRecordDescription Auto(string table, DBTableFlags flags, bool streamStrings)
    {
        DBRecordDescription? description = null;
        description = new DBRecordDescription(table, flags, () => new DBRow(description!), [], streamStrings);
        return description;
    }

    /// <summary>The table name.</summary>
    public string TableName { get; }

    /// <summary>The DBTABLE_* flags.</summary>
    public DBTableFlags Flags { get; }

    /// <summary>The declared columns (a declared size is carried to the following columns).</summary>
    public IReadOnlyList<DBColumnDef> Columns { get; }

    /// <summary>True for the CDBRecStream records: strings are cut to the column size - 4 bytes.</summary>
    public bool StreamStrings { get; }

    /// <summary>True without declared columns (the reference tables).</summary>
    public bool IsAuto => Columns.Count == 0;

    /// <summary>The index of a declared column by name (ordinal, case-insensitive), -1 when there is none.</summary>
    public int IndexOf(string name)
    {
        for (int i = 0; i < Columns.Count; ++i)
        {
            if (string.Equals(Columns[i].Name, name, StringComparison.OrdinalIgnoreCase))
                return i;
        }
        return -1;
    }

    /// <summary>A new record of the class (not yet owned by a table).</summary>
    public DBRecord Create() => _factory();

    /// <inheritdoc/>
    public override string ToString() => TableName;
}
