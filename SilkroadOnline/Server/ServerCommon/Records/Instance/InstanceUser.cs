using OpenVSRO.BSLib.DB;

namespace OpenVSRO.ServerCommon.Records;

/// <summary>
/// _USER (CInstanceUser: ctor 0x52f520, slots 2 / 3 0x520a50 / 0x520a70, table description
/// 0x62ffe0): the character of an account. Flags 0x5 (update, DBTABLE_04).
/// </summary>
public sealed class InstanceUser : DBRecord
{
    /// <summary>The table description: UserJID (key), CharID (group 2).</summary>
    public static readonly DBRecordDescription Table = new("_USER", DBTableFlags.Update | DBTableFlags.Flag04, () => new InstanceUser(),
    [
        DBColumnDef.Int("UserJID", 0),
        DBColumnDef.Int("CharID", 2),
    ]);

    /// <summary>An empty record (use <see cref="DBTable.CreateRecord{T}"/> for a record of a table).</summary>
    public InstanceUser()
        : base(Table)
    {
    }

    /// <summary>UserJID (key).</summary>
    public int UserJID { get => GetInt32(0); set => SetInt32(0, value); }

    /// <summary>CharID (group 2).</summary>
    public int CharID { get => GetInt32(1); set => SetInt32(1, value); }

    /// <summary>0x520a80: both columns 0 through the setters, then the dirty bits cleared.</summary>
    public override void InitData()
    {
        UserJID = 0;
        CharID = 0;
        ClearAllDirty();
    }
}
