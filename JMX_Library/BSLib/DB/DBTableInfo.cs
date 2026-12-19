using System.Text;
using OpenVSRO.BSNet;

namespace OpenVSRO.BSLib.DB;

/// <summary>
/// The table description of one opened table (CDBTableInfo): the field groups with their columns,
/// completed from SQLColumns by <see cref="ApplyDescription"/>, and the SQL templates
/// <see cref="BuildSqlTemplates"/> prepares from them. The templates are printf formats
/// (<see cref="SqlFormat"/>) and have the exact text of the C++.
/// </summary>
public sealed class DBTableInfo
{
    private readonly List<DBColumnInfo> _cells = [];

    /// <summary>The empty groups 0 and 1 and the declared columns of the description, in their groups.</summary>
    public DBTableInfo(DBRecordDescription description)
    {
        Description = description;
        Table = description.TableName;
        Flags = description.Flags;
        for (int nGroup = DBGroup.Key; nGroup <= DBGroup.All; ++nGroup)
            Groups.Add(nGroup, new DBFieldGroup());
        for (int i = 0; i < description.Columns.Count; ++i)
        {
            DBColumnDef def = description.Columns[i];
            DBColumnInfo column = new()
            {
                Name = def.Name,
                DeclaredType = def.Type,
                Index = i,
                Group = def.Group,
                Size = def.Size,
            };
            if (!Groups.TryGetValue(def.Group, out DBFieldGroup? group))
                Groups.Add(def.Group, group = new DBFieldGroup());
            group.Columns.Add(column);
            _cells.Add(column);
        }
    }

    /// <summary>The record description the table was opened with.</summary>
    public DBRecordDescription Description { get; }

    /// <summary>m_strTable: the table name.</summary>
    public string Table { get; }

    /// <summary>m_dwFlags: DBTABLE_*.</summary>
    public DBTableFlags Flags { get; }

    /// <summary>m_mapGroups: the field groups by number (ordered: the order reaches the SQL text).</summary>
    public SortedDictionary<int, DBFieldGroup> Groups { get; } = [];

    /// <summary>m_strUpdateAll: "UPDATE t SET &lt;all non-key columns&gt; WHERE ...".</summary>
    public string UpdateAll { get; private set; } = string.Empty;

    /// <summary>m_strInsert: "INSERT INTO t(a,b ) VALUES(%d,'%s' )".</summary>
    public string Insert { get; private set; } = string.Empty;

    /// <summary>m_strSelect: "SELECT ... FROM t [WHERE ...]".</summary>
    public string Select { get; private set; } = string.Empty;

    /// <summary>m_strSelectNoLock: the select with " WITH (NOLOCK)" after the table.</summary>
    public string SelectNoLock { get; private set; } = string.Empty;

    /// <summary>m_strDelete: "DELETE FROM t".</summary>
    public string Delete { get; private set; } = string.Empty;

    /// <summary>m_strCount: "SELECT COUNT(k) FROM t WHERE ...".</summary>
    public string Count { get; private set; } = string.Empty;

    /// <summary>m_strKeyWhere: "WHERE k1=%d AND k2='%s'".</summary>
    public string KeyWhere { get; private set; } = string.Empty;

    /// <summary>m_nRowSize: the sum of the BUFFER_LENGTHs of the bound columns.</summary>
    public int RowSize { get; private set; }

    /// <summary>m_nColumns: the columns over all groups (after the templates are built).</summary>
    public int ColumnCount { get; private set; }

    /// <summary>The number of columns SQLColumns reported.</summary>
    public int DescribedCount { get; private set; }

    /// <summary>m_pIdentity: the identity column, if any.</summary>
    public DBColumnInfo? Identity { get; private set; }

    /// <summary>True once the columns were described and the templates built.</summary>
    public bool IsDescribed { get; private set; }

    /// <summary>
    /// True when the rows are fetched by ordinal (every column of the table is a column of the
    /// description: FetchBoundByOrdinal), false when the result columns are taken in group order
    /// (FetchBoundSequential).
    /// </summary>
    public bool FetchByOrdinal { get; private set; }

    /// <summary>The columns by value index (the record cells).</summary>
    public IReadOnlyList<DBColumnInfo> Cells => _cells;

    /// <summary>CDBTable::FindField (0x476690): group 0, null when there is none.</summary>
    public DBFieldGroup? FindKeyGroup() => Groups.TryGetValue(DBGroup.Key, out DBFieldGroup? group) ? group : null;

    /// <summary>The columns in group order (the order of the result columns and of SetField).</summary>
    public IEnumerable<DBColumnInfo> ColumnsInGroupOrder()
    {
        foreach (DBFieldGroup group in Groups.Values)
        {
            foreach (DBColumnInfo column in group.Columns)
                yield return column;
        }
    }

    /// <summary>
    /// CDBTable::DescribeColumns (0x478e40) after SQLColumns: with exactly two groups every
    /// described column is appended to group 1 (the automatic description); otherwise the
    /// described columns complete the declared column of the same name (case-insensitive) and the
    /// others only take their place in the row. Then <see cref="BuildSqlTemplates"/> and the fetch
    /// mode. False (nothing built) for an empty description or an unsupported column type (logged
    /// "unsupported column type %d [%s::%s]").
    /// </summary>
    public bool ApplyDescription(IEnumerable<DBDescribedColumn> described)
    {
        bool bAuto = Groups.Count == 2;
        RowSize = 0;
        int nBufOffset = 0;
        int nDescribed = 0;
        DBColumnInfo? previous = null;
        foreach (DBDescribedColumn row in described)
        {
            if (row.Name.Length == 0)
                break;
            ++nDescribed;
            DBColumnType type = DBColumnTypes.FromSqlType(row.SqlType);
            string? format = DBColumnTypes.Format(type);
            if (bAuto)
            {
                if (format == null)
                {
                    NetEngineLog.Write(0x2000001, $"unsupported column type {row.SqlType} [{Table}::{row.Name}]");
                    return false;
                }
                DBColumnInfo column = new()
                {
                    Name = row.Name,
                    Type = type,
                    DeclaredType = type,
                    Index = _cells.Count,
                    Group = DBGroup.All,
                    Size = row.BufferLength,
                    BufOffset = nBufOffset,
                    Nullable = row.Nullable,
                    Ordinal = row.Ordinal,
                    Identity = row.TypeName.Contains("identity", StringComparison.Ordinal),
                    Format = format,
                };
                Groups[DBGroup.All].Columns.Add(column);
                _cells.Add(column);
                if (column.Identity)
                    Identity = column;
                RowSize += row.BufferLength;
            }
            else
            {
                DBColumnInfo? column = FindDeclared(row.Name);
                if (column != null)
                {
                    column.Nullable = row.Nullable;
                    column.Ordinal = row.Ordinal;
                    column.Identity = row.TypeName.Contains("identity", StringComparison.Ordinal);
                    if (column.Size != 0 && column.Type == DBColumnType.String && column.Size != row.BufferLength)
                    {
                        // "string column whose length differs from the declared one!"
                        DBAssert.Fail($"string column whose length differs from the declared one! [TblName:{Table}, ColName:{row.Name}]");
                    }
                    column.Size = row.BufferLength;
                    column.BufOffset = nBufOffset;
                    column.Type = type;
                    if (format == null)
                    {
                        NetEngineLog.Write(0x2000001, $"unsupported column type {row.SqlType} [{Table}::{row.Name}]");
                        return false;
                    }
                    column.Format = format;
                    // The original checks that the member offset follows the previous bound
                    // member: here, that the declared columns are bound in declaration order.
                    if (previous == null ? column.Index != 0 : column.Index != previous.Index + 1)
                    {
                        // "a declared column was not bound! a column that should have been bound
                        // before is missing, or its name differs from the DB"
                        DBAssert.Fail($"a declared column was not bound! [{Table}::{row.Name}] a column that should have been bound before it is missing, or its name differs from the DB");
                    }
                    previous = column;
                    if (column.Identity)
                        Identity = column;
                    RowSize += row.BufferLength;
                }
            }
            nBufOffset += row.BufferLength;
        }
        if (nDescribed == 0)
            return false;
        BuildSqlTemplates(nDescribed);
        return true;
    }

    private DBColumnInfo? FindDeclared(string name)
    {
        foreach (DBFieldGroup group in Groups.Values)
        {
            foreach (DBColumnInfo column in group.Columns)
            {
                if (string.Equals(column.Name, name, StringComparison.OrdinalIgnoreCase))
                    return column;
            }
        }
        return null;
    }

    /// <summary>
    /// CDBTableInfo::BuildSqlTemplates (0x479630): the key clause, the UPDATE text of each update
    /// group and of all groups (DBTABLE_UPDATE and a key), the INSERT text (DBTABLE_INSERT,
    /// identity columns left out), the SELECT text (the declared columns when their number
    /// differs from the table's, else "SELECT *") with and without NOLOCK, the DELETE text
    /// (DBTABLE_DELETE) and the COUNT text (a key). <paramref name="nDescribed"/> is the number of
    /// columns SQLColumns reported. Also chooses the fetch mode.
    /// </summary>
    public void BuildSqlTemplates(int nDescribed)
    {
        DescribedCount = nDescribed;
        string firstKey = string.Empty;
        StringBuilder sb = new();

        // key clause
        KeyWhere = string.Empty;
        if (Groups.TryGetValue(DBGroup.Key, out DBFieldGroup? key) && key.Columns.Count != 0)
        {
            sb.Append("WHERE ");
            for (int i = 0; i < key.Columns.Count; ++i)
            {
                DBColumnInfo column = key.Columns[i];
                sb.Append(column.Name).Append('=').Append(column.Format);
                if (firstKey.Length == 0)
                    firstKey = column.Name;
                if (i == key.Columns.Count - 1)
                    break;
                sb.Append(" AND ");
            }
            KeyWhere = sb.ToString();
        }

        // UPDATE text of each update group, then over all groups
        if ((Flags & DBTableFlags.Update) != 0 && KeyWhere.Length != 0)
        {
            foreach ((int nGroup, DBFieldGroup group) in Groups)
            {
                if (nGroup == DBGroup.Key || nGroup == DBGroup.All)
                    continue;
                StringBuilder set = new();
                for (int i = 0; i < group.Columns.Count; ++i)
                {
                    DBColumnInfo column = group.Columns[i];
                    set.Append(column.Name).Append('=').Append(column.Format);
                    if (i == group.Columns.Count - 1)
                        break;
                    set.Append(',');
                }
                group.Set = set.ToString();
                group.Update = "UPDATE " + Table + " SET " + group.Set + " " + KeyWhere;
            }

            sb.Clear().Append("UPDATE ").Append(Table).Append(" SET ");
            foreach ((int nGroup, DBFieldGroup group) in Groups)
            {
                if (nGroup == DBGroup.Key)
                    continue;
                foreach (DBColumnInfo column in group.Columns)
                    sb.Append(column.Name).Append('=').Append(column.Format).Append(',');
            }
            sb[^1] = ' ';
            UpdateAll = sb.Append(KeyWhere).ToString();
        }

        // INSERT text (identity columns left out)
        if ((Flags & DBTableFlags.Insert) != 0)
        {
            sb.Clear().Append("INSERT INTO ").Append(Table).Append('(');
            foreach (DBColumnInfo column in ColumnsInGroupOrder())
            {
                if (!column.Identity)
                    sb.Append(column.Name).Append(',');
            }
            sb[^1] = ' ';
            sb.Append(") VALUES(");
            foreach (DBColumnInfo column in ColumnsInGroupOrder())
            {
                if (!column.Identity)
                    sb.Append(column.Format).Append(',');
            }
            sb[^1] = ' ';
            Insert = sb.Append(')').ToString();
        }

        ColumnCount = 0;
        foreach (DBFieldGroup group in Groups.Values)
            ColumnCount += group.Columns.Count;

        // SELECT text: the declared columns when they differ from the table's
        if (Groups.Count > 1 && ColumnCount != nDescribed)
        {
            sb.Clear().Append("SELECT ");
            foreach (DBColumnInfo column in ColumnsInGroupOrder())
                sb.Append(column.Name).Append(',');
            sb[^1] = ' ';
            sb.Append("FROM ").Append(Table);
        }
        else
        {
            sb.Clear().Append("SELECT * FROM ").Append(Table);
        }
        Select = sb.ToString();
        SelectNoLock = Select + " WITH (NOLOCK)";
        if (KeyWhere.Length != 0)
        {
            Select += " " + KeyWhere;
            SelectNoLock += " " + KeyWhere;
        }

        if ((Flags & DBTableFlags.Delete) != 0)
            Delete = "DELETE FROM " + Table;

        if (KeyWhere.Length != 0)
            Count = "SELECT COUNT(" + firstKey + ") FROM " + Table + " " + KeyWhere;

        FetchByOrdinal = ColumnCount == nDescribed;
        IsDescribed = true;
    }
}
