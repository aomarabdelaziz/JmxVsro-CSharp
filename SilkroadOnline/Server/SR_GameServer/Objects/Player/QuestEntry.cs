using System.Buffers.Binary;
using JmxVsro.BSNet;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.GameServer.Objects.Player;

/// <summary>
/// sQuestContents (GObjPC_QuestManager.h, 0x33 bytes): one contents line of a quest of a player
/// (CGObjPC slot 111, UpdateContentsString): the text, up to three values and the changed state the
/// next quest update writes once.
/// </summary>
public sealed class QuestContents
{
    /// <summary>The values a contents line holds (+26, +2A, +2E).</summary>
    public const int MaxValues = 3;

    /// <summary>+05 m_strText.</summary>
    public string Text { get; internal set; } = string.Empty;
    /// <summary>+21 m_dwState: set by an update, cleared once written (the 0x10 part of the mask).</summary>
    public bool Changed { get; internal set; }
    /// <summary>+25 m_by25: the count of the values written (the original does not check it against the three).</summary>
    public byte ValueCount { get; internal set; }
    /// <summary>+26 / +2A / +2E: the values.</summary>
    public uint[] Values { get; } = new uint[MaxValues];
    /// <summary>+32 m_by32: 1 from the constructor, then the update's argument 8.</summary>
    public byte Kind { get; internal set; } = 1;

    /// <summary>
    /// The value <paramref name="i"/> of the count. A count above three reads past the three values
    /// in the original (the next members of the record); 0 here.
    /// </summary>
    public uint GetValue(int i) => i < MaxValues ? Values[i] : 0;
}

/// <summary>
/// sQuestManagerData (GObjPC_QuestManager.h, 0x9D bytes): one quest of a player: its reference, its
/// _CHARQUEST record, the 16 bytes of quest data the quest objects lay their state over (the head
/// PC_QUEST_DATA_HEAD, QuestData1 / QuestData2 of the record), the volatile data (+21, the player
/// event handlers of the quest), the contents lines, the NPC marks and the time limit.
/// </summary>
public sealed class QuestEntry
{
    /// <summary>m_dwTimeLimit -1: no time limit.</summary>
    public const uint NoTimeLimit = uint.MaxValue;
    /// <summary>The DWORD slots of the volatile data (+21, 0x5C bytes).</summary>
    public const int VolatileSlots = 0x5C / 4;

    private readonly byte[] _data = new byte[16];

    /// <summary>
    /// The quest data of a record (CGObjPC_QuestManager::Init / AddNewQuest): the reference, the
    /// record and its quest data values.
    /// </summary>
    internal QuestEntry(RefQuest refQuest, InstanceQuest record)
    {
        Ref = refQuest;
        Record = record;
        QuestData1 = record.QuestData1;
        QuestData2 = record.QuestData2;
    }

    /// <summary>+09 m_pQuestRef: the quest of the reference data.</summary>
    public RefQuest Ref { get; }
    /// <summary>+0D m_pRecord: the _CHARQUEST record.</summary>
    public InstanceQuest Record { get; }
    /// <summary>sQuestManagerData::GetQuestID: the ID of the reference.</summary>
    public uint QuestID => unchecked((uint)Ref.ID);

    /// <summary>
    /// +11 .. +20: the quest data (IGObj::GetQuestData, slot 97): QuestData1 then QuestData2. The
    /// quest objects read their state from it (sBasicQuestData).
    /// </summary>
    public Span<byte> Data => _data;
    /// <summary>+11 m_nQuestData1.</summary>
    public long QuestData1
    {
        get => BinaryPrimitives.ReadInt64LittleEndian(_data);
        set => BinaryPrimitives.WriteInt64LittleEndian(_data, value);
    }
    /// <summary>+19 m_nQuestData2.</summary>
    public long QuestData2
    {
        get => BinaryPrimitives.ReadInt64LittleEndian(_data.AsSpan(8));
        set => BinaryPrimitives.WriteInt64LittleEndian(_data.AsSpan(8), value);
    }

    /// <summary>
    /// +21 m_ab21 (IGObj::GetVolatileQuestData, slot 131): the DWORDs the quest keeps for the player
    /// while it is loaded (the player event registrations of the quest, sBasicQuestHandlers). Not
    /// saved; empty at the load.
    /// </summary>
    public object?[] Volatile { get; } = new object?[VolatileSlots];

    /// <summary>+7D m_mapContents: the contents lines by index.</summary>
    public SortedDictionary<byte, QuestContents> Contents { get; } = [];
    /// <summary>+89 m_vecNpcID: the NPC marks (UpdateNpcID), written once by the 0x40 part.</summary>
    public List<uint> NpcIDs { get; } = [];
    /// <summary>+99 m_dwTimeLimit: <see cref="NoTimeLimit"/>, or the month, day and hour bits (UpdateTimeLimit).</summary>
    public uint TimeLimit { get; internal set; } = NoTimeLimit;

    /// <summary>The status of the record.</summary>
    public byte Status => Record.Status;

    /// <summary>
    /// PC_QUEST_DATA_HEAD::StoreQuestData (sub_50CDE0): QuestData1 / QuestData2 into the record
    /// (dirty group 2 when they changed).
    /// </summary>
    public void StoreQuestData()
    {
        Record.QuestData1 = QuestData1;
        Record.QuestData2 = QuestData2;
    }

    /// <summary>sQuestManagerData::CountChangedContents: the contents lines whose state is set.</summary>
    public byte CountChangedContents()
    {
        byte byCount = 0;
        foreach (QuestContents contents in Contents.Values)
        {
            if (contents.Changed)
                ++byCount;
        }
        return byCount;
    }

    /// <summary>
    /// The part mask of the quest's data (WriteToStream, UpdateStartDataAll): 8, 0x18 with a changed
    /// contents line, | 4 with a time limit, | 0x40 with NPC marks.
    /// </summary>
    public byte FullMask()
    {
        byte byMask = 8;
        foreach (QuestContents contents in Contents.Values)
        {
            if (contents.Changed)
            {
                byMask = 0x18;
                break;
            }
        }
        if (TimeLimit != NoTimeLimit)
            byMask |= 4;
        if (NpcIDs.Count != 0)
            byMask |= 0x40;
        return byMask;
    }

    /// <summary>
    /// sQuestManagerData::WriteToStream (sub_578140): the mask, then the parts it selects: 1 asserts,
    /// 4 the time limit, 8 the status, 0x10 the changed contents lines (their state cleared), 0x40 the
    /// NPC marks (cleared).
    /// </summary>
    public void Write(ByteStream stream, byte byMask)
    {
        stream.WriteByte(byMask);
        if ((byMask & 0x01) != 0)
            Diagnostics.AssertFail("sQuestManagerData::WriteToStream: mask 1");
        if ((byMask & 0x04) != 0)
            stream.WriteDword(TimeLimit);
        if ((byMask & 0x08) != 0)
            stream.WriteByte(Record.Status);
        if ((byMask & 0x10) != 0)
        {
            stream.WriteByte(CountChangedContents());
            foreach ((byte byIndex, QuestContents contents) in Contents)
            {
                if (!contents.Changed)
                    continue;
                stream.WriteByte(byIndex).WriteByte(contents.Kind).WriteString(contents.Text).WriteByte(contents.ValueCount);
                for (int i = 0; i < contents.ValueCount; ++i)
                    stream.WriteDword(contents.GetValue(i));
                contents.Changed = false;
            }
        }
        if ((byMask & 0x40) != 0)
        {
            stream.WriteByte(unchecked((byte)NpcIDs.Count));
            foreach (uint dwNpcID in NpcIDs)
                stream.WriteDword(dwNpcID);
            NpcIDs.Clear();
        }
    }

    /// <summary>sQuestManagerData::WriteToMsg (sub_5785E0): the same into a message.</summary>
    public void Write(Msg msg, byte byMask)
    {
        msg.WriteByte(byMask);
        if ((byMask & 0x01) != 0)
            Diagnostics.AssertFail("sQuestManagerData::WriteToMsg: mask 1");
        if ((byMask & 0x04) != 0)
            msg.WriteUInt32(TimeLimit);
        if ((byMask & 0x08) != 0)
            msg.WriteByte(Record.Status);
        if ((byMask & 0x10) != 0)
        {
            msg.WriteByte(CountChangedContents());
            foreach ((byte byIndex, QuestContents contents) in Contents)
            {
                if (!contents.Changed)
                    continue;
                msg.WriteByte(byIndex).WriteByte(contents.Kind).WriteString(contents.Text).WriteByte(contents.ValueCount);
                for (int i = 0; i < contents.ValueCount; ++i)
                    msg.WriteUInt32(contents.GetValue(i));
                contents.Changed = false;
            }
        }
        if ((byMask & 0x40) != 0)
        {
            msg.WriteByte(unchecked((byte)NpcIDs.Count));
            foreach (uint dwNpcID in NpcIDs)
                msg.WriteUInt32(dwNpcID);
            NpcIDs.Clear();
        }
    }
}
