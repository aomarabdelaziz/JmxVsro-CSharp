using JmxVsro.ServerCommon.Records;

namespace JmxVsro.GameServer.Social.Messenger;

/// <summary>
/// One friend of a messenger (Friend, TrainingCamp.h; 20 bytes, vftable 0xAFED90; the same code as
/// SR_ShardManager's with the player instead of the user).
/// </summary>
/// <remarks>The original takes the friends from a pool ("Friend", 500 per block); the port makes them with new.</remarks>
public sealed class MessengerFriend
{
    /// <summary>The online state.</summary>
    public const int StateOnline = 0;
    /// <summary>The offline state.</summary>
    public const int StateOffline = 1;

    /// <summary>Friend::ctor (sub_5DB020): offline, no record.</summary>
    public MessengerFriend(InstanceFriend record, int nState)
    {
        Record = record;
        State = nState;
    }

    /// <summary>+0x04 m_nState: 0 online, 1 offline.</summary>
    public int State { get; set; }
    /// <summary>+0x0C m_pRecord: the _Friend row, null once released.</summary>
    public InstanceFriend? Record { get; private set; }

    /// <summary>The friend's CharID (the key of the friend map).</summary>
    public uint CharID => Record is { } record ? unchecked((uint)record.FriendCharID) : 0;

    /// <summary>
    /// Friend::ReleaseRecord (0x5DB290): offline, and the record goes back to the friend table
    /// (0x14).
    /// </summary>
    public void ReleaseRecord()
    {
        State = StateOffline;
        if (Record != null)
        {
            Record.Owner?.FreeRecord(Record);
            Record = null;
        }
    }

    /// <summary>Friend::WriteToMsg (0x5DB1A0): CharID, name, RefObjID, BYTE state.</summary>
    public void WriteToMsg(Msg msg)
    {
        InstanceFriend record = Record!;
        msg.WriteInt32(record.FriendCharID).WriteString(record.FriendCharName).WriteInt32(record.RefObjID).WriteByte(unchecked((byte)State));
    }

    /// <summary>
    /// Friend::ReadFromMsg (sub_5DB200): FriendCharID, name and RefObjID straight into the record,
    /// then the state (BYTE).
    /// </summary>
    public void ReadFromMsg(Msg msg)
    {
        InstanceFriend record = Record!;
        record.FriendCharID = msg.ReadInt32();
        record.FriendCharName = msg.ReadString();
        record.RefObjID = msg.ReadInt32();
        State = msg.ReadByte();
    }
}

/// <summary>
/// One memo of a messenger (Memo, TrainingCamp.h; 16 bytes, vftable 0xAFED98): the _Memo row and
/// its number (the packed date of a loaded memo, the shard manager's number of a new one).
/// </summary>
/// <remarks>The original takes the memos from a pool ("Memo", 500 per block); the port makes them with new.</remarks>
public sealed class MessengerMemo
{
    /// <summary>Memo::Init (sub_5DB2D0): the record and the number.</summary>
    public MessengerMemo(InstanceMemo record, uint dwNo)
    {
        Record = record;
        No = dwNo;
    }

    /// <summary>+0x08 m_pRecord: the _Memo row, null once released.</summary>
    public InstanceMemo? Record { get; private set; }
    /// <summary>+0x0C m_dwNo: the memo's number.</summary>
    public uint No { get; }

    /// <summary>Memo::ReleaseRecord (0x5DB2E0): the record goes back to the memo table (0x15).</summary>
    public void ReleaseRecord()
    {
        if (Record != null)
        {
            Record.Owner?.FreeRecord(Record);
            Record = null;
        }
    }

    /// <summary>Memo::WriteToMsg (sub_5DB310): sender name, RefObjID, the number, status.</summary>
    public void WriteToMsg(Msg msg)
    {
        InstanceMemo record = Record!;
        msg.WriteString(record.FromCharName).WriteInt32(record.RefObjID).WriteUInt32(No).WriteByte(record.Status);
    }
}
