using OpenVSRO.BSLib.DB;
using OpenVSRO.ServerCommon.Guilds;
using OpenVSRO.ServerCommon.Records;
using OpenVSRO.ShardManager.Users;

namespace OpenVSRO.ShardManager.Messenger;

/// <summary>One friend of a messenger (Friend, Messenger.h; 20 bytes, pool "Friend").</summary>
public sealed class Friend : PooledObject
{
    /// <summary>The online state of a friend.</summary>
    public const int StateOnline = 0;
    /// <summary>The offline state of a friend.</summary>
    public const int StateOffline = 1;

    /// <summary>The _Friend table the record goes back to (g_pShardDB-&gt;GetTable(SHARD_TABLE_FRIEND)).</summary>
    private readonly DBTable? _table;

    /// <summary>Friend::ctor (0x44c8e0): offline, no record, no user.</summary>
    public Friend(DBTable? table)
    {
        _table = table;
    }

    /// <summary>+0x04 m_nState: 0 online, 1 offline.</summary>
    public int State { get; set; } = StateOffline;
    /// <summary>+0x0C m_pRecord: the _Friend row.</summary>
    public InstanceFriend? Record { get; set; }
    /// <summary>+0x10 m_pUser: the friend's user when he was online.</summary>
    public User? User { get; set; }

    /// <inheritdoc/>
    protected override string PoolName => "Friend";

    /// <inheritdoc/>
    protected override void ResetForPool() => ReleaseRecord();

    /// <summary>Friend::ReleaseRecord (0x44ca90): offline, no user, the record back to the _Friend table.</summary>
    public void ReleaseRecord()
    {
        User = null;
        State = StateOffline;
        if (Record != null)
        {
            _table?.FreeRecord(Record);
            Record = null;
        }
    }

    /// <summary>Friend::WriteToMsg (0x44ca30): CharID, name, RefObjID, BYTE state.</summary>
    public void WriteToMsg(Msg msg)
    {
        InstanceFriend record = Record!;
        msg.WriteInt32(record.FriendCharID).WriteString(record.FriendCharName).WriteInt32(record.RefObjID).WriteByte((byte)State);
    }
}

/// <summary>One memo (Memo, Messenger.h; 12 bytes, pool "Memo"). Nothing fills the memo list of a messenger.</summary>
public sealed class Memo(DBTable? table) : PooledObject
{
    /// <summary>+0x08 m_pRecord: the _Memo row.</summary>
    public InstanceMemo? Record { get; set; }

    /// <inheritdoc/>
    protected override string PoolName => "Memo";

    /// <inheritdoc/>
    protected override void ResetForPool() => ReleaseRecord();

    /// <summary>Memo::ReleaseRecord (0x44cad0): the record back to the _Memo table.</summary>
    public void ReleaseRecord()
    {
        if (Record != null)
        {
            table?.FreeRecord(Record);
            Record = null;
        }
    }
}
