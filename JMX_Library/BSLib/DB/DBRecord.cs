namespace OpenVSRO.BSLib.DB;

/// <summary>
/// Base of the record objects (CDBRecord, August 2011 framework). A record keeps one value per
/// column (its cells, by <see cref="DBColumnInfo.Index"/>), the dirty bits of its update groups
/// and the table that created it. Record classes expose typed properties over the cells; their
/// setters have the column setter semantics of RecordT.h (DBRecord_SetColumn):
/// <list type="bullet">
/// <item>a value equal to the current one changes nothing;</item>
/// <item>a table without <see cref="DBTableFlags.Update"/> asserts and keeps the old value;</item>
/// <item>otherwise the value is stored and, for a dirty group of 2 or more, its bit is set.</item>
/// </list>
/// Strings compare ordinally, timestamps year to second (the fraction is copied but not compared).
/// </summary>
/// <remarks>
/// The original pools records per table (CCustomAllocator over chunk allocators); here every
/// record is a plain object and <see cref="DBTable.FreeRecord"/> only detaches it.
/// </remarks>
public abstract class DBRecord
{
    private DBCell[] _cells;

    /// <summary>A record of the description, all values zero / empty.</summary>
    protected DBRecord(DBRecordDescription description)
    {
        Description = description;
        _cells = new DBCell[description.Columns.Count];
    }

    /// <summary>The static description of the record class.</summary>
    public DBRecordDescription Description { get; }

    /// <summary>m_qwDirty: bit n set when update group n changed.</summary>
    public ulong Dirty { get; set; }

    /// <summary>m_pOwner: the table that created the record, null once freed.</summary>
    public DBTable? Owner { get; internal set; }

    /// <summary>The table name of the description (slot 2, GetTableName).</summary>
    public string TableName => Description.TableName;

    /// <summary>The number of values (declared columns, or the described ones of an automatic table).</summary>
    public int CellCount => _cells.Length;

    /// <summary>The raw value of cell <paramref name="nIndex"/>.</summary>
    public ref DBCell Cell(int nIndex) => ref _cells[nIndex];

    internal void EnsureCells(int nCount)
    {
        if (_cells.Length < nCount)
            Array.Resize(ref _cells, nCount);
    }

    /// <summary>
    /// Slot 5 (CDBRecord::InitData 0x404080): the default clears the dirty bits. Record classes
    /// reset their columns the way the original does, then clear the dirty bits.
    /// </summary>
    public virtual void InitData() => Dirty = 0;

    /// <summary>
    /// Slot 7 (0x402bd0): stores one fetched value. The fetch has already applied the string rules
    /// (trailing blanks, stream cut), so the default only stores it.
    /// </summary>
    public virtual void SetField(DBColumnInfo column, in DBCell value) => _cells[column.Index] = value;

    /// <summary>Slot 8 (0x41a890): empty. Instance records copy their columns to another record of the class.</summary>
    public virtual void CopyTo(DBRecord dest)
    {
    }

    // -- dirty bits ---------------------------------------------------------------------------

    // The shift is done on the low byte of the group number (_allshl): 0 from 64 on.
    private static ulong DirtyBit(int nGroup)
    {
        byte nShift = (byte)nGroup;
        return nShift >= 64 ? 0 : 1UL << nShift;
    }

    /// <summary>CDBRecord::IsDirty (0x476880).</summary>
    public bool IsDirty(int nGroup) => (Dirty & DirtyBit(nGroup)) != 0;

    /// <summary>Obj_ClearFields8_C: all dirty bits cleared.</summary>
    public void ClearAllDirty() => Dirty = 0;

    /// <summary>CDBRecord::ClearDirty (0x43f920): a group from 64 on asserts.</summary>
    public void ClearDirty(int nGroup)
    {
        if (nGroup >= 64)
        {
            DBAssert.Fail("ClearDirty: group " + nGroup);
            return;
        }
        Dirty &= ~DirtyBit(nGroup);
    }

    /// <summary>Marks the dirty bit of a group (groups below 2 have none).</summary>
    public void MarkDirty(int nGroup)
    {
        if (nGroup >= DBGroup.FirstUpdate)
            Dirty |= DirtyBit(nGroup);
    }

    // -- typed cell access ------------------------------------------------------------------

    /// <summary>The field group of declared column <paramref name="nIndex"/> (the default dirty group of its setter).</summary>
    protected int GroupOf(int nIndex) => Description.Columns[nIndex].Group;

    /// <summary>A BYTE column.</summary>
    protected byte GetByte(int nIndex) => (byte)_cells[nIndex].Int;
    /// <summary>A short column.</summary>
    protected short GetInt16(int nIndex) => (short)_cells[nIndex].Int;
    /// <summary>A WORD column.</summary>
    protected ushort GetUInt16(int nIndex) => (ushort)_cells[nIndex].Int;
    /// <summary>An int column.</summary>
    protected int GetInt32(int nIndex) => (int)_cells[nIndex].Int;
    /// <summary>A DWORD column.</summary>
    protected uint GetUInt32(int nIndex) => (uint)_cells[nIndex].Int;
    /// <summary>An __int64 column.</summary>
    protected long GetInt64(int nIndex) => _cells[nIndex].Int;
    /// <summary>A float column.</summary>
    protected float GetSingle(int nIndex) => (float)_cells[nIndex].Real;
    /// <summary>A string column ("" for none).</summary>
    protected string GetString(int nIndex) => _cells[nIndex].Text ?? string.Empty;
    /// <summary>A timestamp column.</summary>
    protected DBTimestamp GetTimestamp(int nIndex) => _cells[nIndex].Time;

    /// <summary>Column setter of an integer column (any width; the value is already normalized).</summary>
    protected bool SetInteger(int nIndex, long value, int nDirtyGroup)
    {
        ref DBCell cell = ref _cells[nIndex];
        if (cell.Int == value)
            return false;
        if (!CanUpdate())
            return false;
        MarkDirty(nDirtyGroup);
        cell.Int = value;
        return true;
    }

    /// <summary>Column setter of a float column (compared as float: a NaN always stores).</summary>
    protected bool SetReal(int nIndex, float value, int nDirtyGroup)
    {
        ref DBCell cell = ref _cells[nIndex];
        if ((float)cell.Real == value)
            return false;
        if (!CanUpdate())
            return false;
        MarkDirty(nDirtyGroup);
        cell.Real = value;
        return true;
    }

    /// <summary>Column setter of a string column (ordinal comparison).</summary>
    protected bool SetText(int nIndex, string? value, int nDirtyGroup)
    {
        value ??= string.Empty;
        ref DBCell cell = ref _cells[nIndex];
        if (string.Equals(cell.Text ?? string.Empty, value, StringComparison.Ordinal))
            return false;
        if (!CanUpdate())
            return false;
        cell.Text = value;
        MarkDirty(nDirtyGroup);
        return true;
    }

    /// <summary>Column setter of a timestamp column (year .. second compared, the whole value copied).</summary>
    protected bool SetTime(int nIndex, in DBTimestamp value, int nDirtyGroup)
    {
        ref DBCell cell = ref _cells[nIndex];
        if (cell.Time.SameSecond(value))
            return false;
        if (!CanUpdate())
            return false;
        MarkDirty(nDirtyGroup);
        cell.Time = value;
        return true;
    }

    private bool CanUpdate()
    {
        if ((Description.Flags & DBTableFlags.Update) != 0)
            return true;
        DBAssert.Fail("column setter of a table without DBTABLE_UPDATE: " + Description.TableName);
        return false;
    }

    /// <summary>Setter of a BYTE column with its field group as dirty group.</summary>
    protected void SetByte(int nIndex, byte value) => SetInteger(nIndex, value, GroupOf(nIndex));
    /// <summary>Setter of a short column with its field group as dirty group.</summary>
    protected void SetInt16(int nIndex, short value) => SetInteger(nIndex, value, GroupOf(nIndex));
    /// <summary>Setter of a WORD column with its field group as dirty group.</summary>
    protected void SetUInt16(int nIndex, ushort value) => SetInteger(nIndex, (short)value, GroupOf(nIndex));
    /// <summary>Setter of an int column with its field group as dirty group.</summary>
    protected void SetInt32(int nIndex, int value) => SetInteger(nIndex, value, GroupOf(nIndex));
    /// <summary>Setter of a DWORD column with its field group as dirty group.</summary>
    protected void SetUInt32(int nIndex, uint value) => SetInteger(nIndex, (int)value, GroupOf(nIndex));
    /// <summary>Setter of an __int64 column with its field group as dirty group.</summary>
    protected void SetInt64(int nIndex, long value) => SetInteger(nIndex, value, GroupOf(nIndex));
    /// <summary>Setter of a float column with its field group as dirty group.</summary>
    protected void SetSingle(int nIndex, float value) => SetReal(nIndex, value, GroupOf(nIndex));
    /// <summary>Setter of a string column with its field group as dirty group.</summary>
    protected void SetString(int nIndex, string? value) => SetText(nIndex, value, GroupOf(nIndex));
    /// <summary>Setter of a timestamp column with its field group as dirty group.</summary>
    protected void SetTimestamp(int nIndex, in DBTimestamp value) => SetTime(nIndex, value, GroupOf(nIndex));

    /// <summary>Stores an integer value directly (a plain member write of the original: no check, no dirty bit).</summary>
    protected void StoreInteger(int nIndex, long value) => _cells[nIndex].Int = value;
    /// <summary>Stores a float value directly.</summary>
    protected void StoreReal(int nIndex, float value) => _cells[nIndex].Real = value;
    /// <summary>Stores a string directly.</summary>
    protected void StoreText(int nIndex, string? value) => _cells[nIndex].Text = value ?? string.Empty;
    /// <summary>Stores a timestamp directly.</summary>
    protected void StoreTime(int nIndex, in DBTimestamp value) => _cells[nIndex].Time = value;

    /// <summary>
    /// Copies column <paramref name="nIndex"/> to the same column of <paramref name="dest"/> through
    /// the dest's setter (SR_COPY_COLUMN): the dest's dirty group <paramref name="nDirtyGroup"/>.
    /// </summary>
    protected void CopyColumn(DBRecord dest, int nIndex, int nDirtyGroup)
    {
        DBCell cell = _cells[nIndex];
        switch (Description.Columns[nIndex].Type)
        {
            case DBColumnType.Float:
            case DBColumnType.Double:
                dest.SetReal(nIndex, (float)cell.Real, nDirtyGroup);
                break;
            case DBColumnType.String:
                dest.SetText(nIndex, cell.Text, nDirtyGroup);
                break;
            case DBColumnType.Timestamp:
                dest.SetTime(nIndex, cell.Time, nDirtyGroup);
                break;
            default:
                dest.SetInteger(nIndex, cell.Int, nDirtyGroup);
                break;
        }
    }

    // -- UPDATE ---------------------------------------------------------------------------------

    /// <summary>
    /// CDBTable::BuildUpdate (0x47a610) with the description of the owning table. See
    /// <see cref="BuildUpdate(DBTableInfo?, out string, int)"/>.
    /// </summary>
    public int BuildUpdate(out string sql, int nGroup) => BuildUpdate(Owner?.Info, out sql, nGroup);

    /// <summary>
    /// CDBTable::BuildUpdate (0x47a610): the UPDATE text of one dirty update group
    /// (<paramref name="nGroup"/> &gt;= 2: the group's template with its values, then the key
    /// values) or, with -1, one statement over all dirty groups ("UPDATE t SET " + each dirty
    /// group's SET part + "," ..., the last comma replaced by a blank, then the key clause). 1 with
    /// <paramref name="sql"/> set (the dirty bits used are cleared; -1 without dirty bits gives 1
    /// and an empty text), 0 when nothing can be built: no DBTABLE_UPDATE, group 0 or 1, a clean
    /// group, no key group, or a text over 3 KB.
    /// </summary>
    public int BuildUpdate(DBTableInfo? info, out string sql, int nGroup)
    {
        sql = string.Empty;
        if (info == null || (info.Flags & DBTableFlags.Update) == 0 || nGroup == 0)
            return 0;
        DBFieldGroup? key = info.FindKeyGroup();
        if (key == null)
            return 0;
        if (nGroup != -1 && (nGroup == DBGroup.All || !IsDirty(nGroup)))
            return 0;

        List<object?> args = [];
        if (nGroup != -1)
        {
            if (IsDirty(nGroup) && info.Groups.TryGetValue(nGroup, out DBFieldGroup? group))
            {
                AddArgs(args, group);
                AddArgs(args, key);
                if (!SqlFormat.TryFormatStatement(group.Update, args, out sql))
                    return 0;
            }
            // SR_ShardManager 0x6b52aa: a negative group asserts instead of being cleared.
            if (nGroup < 0)
                DBAssert.Fail("BuildUpdate: negative group");
            else
                ClearDirty(nGroup);
            return 1;
        }

        if (Dirty == 0)
            return 1;

        AddArgs(args, key);
        if (!SqlFormat.TryFormatStatement(info.KeyWhere, args, out string where))
            return 0;
        System.Text.StringBuilder sb = new();
        sb.Append("UPDATE ").Append(info.Table).Append(" SET ");
        foreach ((int nKey, DBFieldGroup group) in info.Groups)
        {
            if (nKey == DBGroup.Key || nKey == DBGroup.All || !IsDirty(nKey))
                continue;
            args.Clear();
            AddArgs(args, group);
            if (!SqlFormat.TryFormatStatement(group.Set, args, out string set))
                return 0;
            sb.Append(set).Append(',');
        }
        sb[^1] = ' ';
        sql = sb.Append(where).ToString();
        Dirty = 0;
        return 1;
    }

    private void AddArgs(List<object?> args, DBFieldGroup group)
    {
        foreach (DBColumnInfo column in group.Columns)
        {
            DBCell cell = column.Index < _cells.Length ? _cells[column.Index] : default;
            SqlFormat.AddColumnArgs(args, column.Type, cell);
        }
    }

    /// <summary>
    /// CDBRecord::Update (SR_ShardManager 0x6b2f60): <see cref="BuildUpdate(DBTableInfo?, out string, int)"/>
    /// with the table's description, executed on connection 0 of the table's pool through
    /// <see cref="Database.ExecDirectWithReturnValue"/> (no output value). 0 when nothing was
    /// built, otherwise the ODBC result (-1 for an empty text).
    /// </summary>
    public int Update(DBTable table, int nGroup)
    {
        if (BuildUpdate(table.Info, out string sql, nGroup) != 1)
            return 0;
        return Database.ExecDirectWithReturnValue(table.Session, 0, sql, false, false, out _);
    }
}

/// <summary>
/// A record without declared columns: the row of an automatically described table (the
/// reference records). Its cells are the table's columns in table order; read them with
/// <see cref="DBRecord.Cell"/>.
/// </summary>
public sealed class DBRow : DBRecord
{
    /// <summary>An empty row of an automatic description (cells are added by the table).</summary>
    public DBRow()
        : base(s_empty)
    {
    }

    /// <summary>An empty row of the given automatic description.</summary>
    public DBRow(DBRecordDescription description)
        : base(description)
    {
    }

    private static readonly DBRecordDescription s_empty = new("", DBTableFlags.None, () => new DBRow(), []);

    /// <summary>A row with the given values (tests and in-memory reference data).</summary>
    public static DBRow FromValues(params DBCell[] values)
    {
        DBRow row = new();
        row.EnsureCells(values.Length);
        for (int i = 0; i < values.Length; ++i)
            row.Cell(i) = values[i];
        return row;
    }
}
