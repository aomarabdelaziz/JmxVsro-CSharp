using JmxVsro.BSLib.DB;
using JmxVsro.BSNet;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.ServerCommon.Reference;

// The ranking tables (slots 0x40..0x45) and the quest / event rewards (slots 0x64..0x67).
public sealed partial class ReferenceData
{
    /// <summary>The size of a ranking packet (RefData_NewRankingPacket: 1280 bytes).</summary>
    public const int RankingPacketCapacity = 1280;

    // RefRankingPackets: the packets of the three ranking types (trader, robber, hunter), each
    // built once from its table; one 0 byte (no rows) until then.
    private readonly byte[][] _rankingActivityPackets = [[0], [0], [0]];
    private readonly byte[][] _rankingContributionPackets = [[0], [0], [0]];

    private readonly SortedDictionary<uint, RefQuestReward> _questRewards = [];
    private readonly Dictionary<uint, SortedDictionary<byte, List<RefQuestRewardItem>>> _questRewardItems = [];
    private readonly SortedDictionary<uint, RefEventReward> _eventRewards = [];
    private readonly Dictionary<uint, SortedDictionary<int, RefEventRewardItem>> _eventRewardItems = [];

    /// <summary>
    /// m_RankingPackets.m_vecActivity[type - 1]: the activity ranking of a type (1 trader, 2 robber,
    /// 3 hunter) as the client gets it: the row count (BYTE), then per row Rank, the name (WORD
    /// length + text), b20, dw24, b28.
    /// </summary>
    public ReadOnlySpan<byte> GetRankingActivityPacket(int nType) => _rankingActivityPackets[nType - 1];

    /// <summary>m_RankingPackets.m_vecContribution[type - 1]: the contribution ranking (rows without b28).</summary>
    public ReadOnlySpan<byte> GetRankingContributionPacket(int nType) => _rankingContributionPackets[nType - 1];

    /// <summary>m_mapQuestReward (slot 0x64): by QuestID.</summary>
    public IReadOnlyDictionary<uint, RefQuestReward> QuestRewards => _questRewards;

    /// <summary>m_mapEventReward (slot 0x66): by ID.</summary>
    public IReadOnlyDictionary<uint, RefEventReward> EventRewards => _eventRewards;

    /// <summary>CReferenceData::FindQuestReward: null when the quest has no reward.</summary>
    public RefQuestReward? FindQuestReward(uint dwQuestID) => _questRewards.GetValueOrDefault(dwQuestID);

    /// <summary>CReferenceData::FindEventReward: null when unknown.</summary>
    public RefEventReward? FindEventReward(uint dwID) => _eventRewards.GetValueOrDefault(dwID);

    /// <summary>m_mapQuestRewardItems (slot 0x65): the item groups of a quest (group → items in table order); null for none.</summary>
    public IReadOnlyDictionary<byte, List<RefQuestRewardItem>>? FindQuestRewardItems(uint dwQuestID) =>
        _questRewardItems.GetValueOrDefault(dwQuestID);

    /// <summary>m_mapEventRewardItems (slot 0x67): the items of an event reward by ItemObjID; null for none.</summary>
    public IReadOnlyDictionary<int, RefEventRewardItem>? FindEventRewardItems(uint dwEventRewardID) =>
        _eventRewardItems.GetValueOrDefault(dwEventRewardID);

    /// <summary>CRefInstanceGenerator::IsKnownRentCode: "xxx" (case-sensitive) or a known rent item.</summary>
    internal bool IsKnownRentCode(string strCodeName) => strCodeName == "xxx" || FindRentItem(strCodeName) != null;

    /// <summary>
    /// LoadRankingActivity (0x4a9f80, slots 0x40 / 0x42 / 0x44): the rows by Rank (unique, 0
    /// dropped), then the packet of the type, written even when a row fails the table.
    /// </summary>
    private bool LoadRankingActivity(RefTableEntry table, RefTableSlot slot)
    {
        SortedDictionary<uint, RefRankingActivity> rows = [];
        bool bResult = BuildUnique(table, rows, static (RefRankingActivity r, ref RefRowReader row) => r.Read(ref row));
        _rankingActivityPackets[((int)slot - 0x40) / 2] = BuildRankingPacket(rows.Values, static (writer, r) =>
        {
            writer.Byte(r.Rank);
            writer.Name(r.CharName);
            writer.Byte(r.B20);
            writer.UInt32(r.Dw24);
            writer.Byte(r.B28);
        });
        return bResult;
    }

    /// <summary>LoadRankingContribution (slots 0x41 / 0x43 / 0x45): as <see cref="LoadRankingActivity"/>.</summary>
    private bool LoadRankingContribution(RefTableEntry table, RefTableSlot slot)
    {
        SortedDictionary<uint, RefRankingContribution> rows = [];
        bool bResult = BuildUnique(table, rows, static (RefRankingContribution r, ref RefRowReader row) => r.Read(ref row));
        _rankingContributionPackets[((int)slot - 0x41) / 2] = BuildRankingPacket(rows.Values, static (writer, r) =>
        {
            writer.Byte(r.Rank);
            writer.Name(r.CharName);
            writer.Byte(r.B20);
            writer.UInt32(r.Dw24);
        });
        return bResult;
    }

    // RefQuest_BuildRankingTable: the count, then the rows in Rank order. A packet that does not
    // fit 1280 bytes asserts and throws, as the original's writer does.
    private static byte[] BuildRankingPacket<T>(ICollection<T> rows, Action<RankingWriter, T> write)
    {
        var writer = new RankingWriter(new byte[RankingPacketCapacity]);
        writer.Byte((byte)rows.Count);
        foreach (T row in rows)
            write(writer, row);
        return writer.ToArray();
    }

    private sealed class RankingWriter(byte[] buffer)
    {
        private int _position;

        public void Byte(byte value) => Take(1)[0] = value;
        public void UInt32(uint value) => System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(Take(4), value);

        public void Name(string text)
        {
            byte[] bytes = Ansi.Encoding.GetBytes(text);
            ushort wLength = (ushort)bytes.Length;
            System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(Take(2), wLength);
            bytes.AsSpan(0, wLength).CopyTo(Take(wLength));
        }

        public byte[] ToArray() => buffer[.._position];

        private Span<byte> Take(int count)
        {
            if (_position + count > buffer.Length)
            {
                ServerCommonDiagnostics.AssertFail("ranking packet overflow");
                throw new InvalidOperationException("The ranking table does not fit its 1280-byte packet.");
            }
            Span<byte> span = buffer.AsSpan(_position, count);
            _position += count;
            return span;
        }
    }

    /// <summary>LoadQuestReward (0x4a6e30): the rows the reader accepts by QuestID (the first row of a quest wins).</summary>
    private bool LoadQuestReward(DBRecord record)
    {
        RefQuestReward reward = new();
        RefRowReader row = new(record);
        if (reward.Read(ref row, this))
            _questRewards.TryAdd(reward.QuestID, reward);
        return true;
    }

    /// <summary>
    /// BuildQuestRewardItems (0x4d07f0) → LoadQuestRewardItems (0x4a6f60): the items of a quest
    /// and group in table order. False for an empty table.
    /// </summary>
    private bool BuildQuestRewardItems(RefTableEntry table)
    {
        if (table.Rows.Count == 0)
            return false;
        foreach (DBRecord record in table.Rows)
        {
            RefQuestRewardItem item = new();
            RefRowReader row = new(record);
            if (!item.Read(ref row, this))
                continue;
            if (!_questRewardItems.TryGetValue(item.QuestID, out SortedDictionary<byte, List<RefQuestRewardItem>>? groups))
            {
                groups = [];
                _questRewardItems.Add(item.QuestID, groups);
            }
            if (!groups.TryGetValue(item.B04, out List<RefQuestRewardItem>? items))
            {
                items = [];
                groups.Add(item.B04, items);
            }
            items.Add(item);
        }
        return true;
    }

    /// <summary>BuildEventReward (0x4d0860) → LoadEventReward (0x4a7230): by ID, the first row wins. False for an empty table.</summary>
    private bool BuildEventReward(RefTableEntry table)
    {
        if (table.Rows.Count == 0)
            return false;
        foreach (DBRecord record in table.Rows)
        {
            RefEventReward reward = new();
            RefRowReader row = new(record);
            if (reward.Read(ref row))
                _eventRewards.TryAdd(reward.ID, reward);
        }
        return true;
    }

    /// <summary>
    /// BuildEventRewardItems (0x4d08d0) → LoadEventRewardItems (0x4a7350): the items of a reward
    /// by ItemObjID; a second row of an item is dropped. False for an empty table.
    /// </summary>
    private bool BuildEventRewardItems(RefTableEntry table)
    {
        if (table.Rows.Count == 0)
            return false;
        foreach (DBRecord record in table.Rows)
        {
            RefEventRewardItem item = new();
            RefRowReader row = new(record);
            if (!item.Read(ref row, this))
                continue;
            if (!_eventRewardItems.TryGetValue(item.EventRewardID, out SortedDictionary<int, RefEventRewardItem>? items))
            {
                items = [];
                _eventRewardItems.Add(item.EventRewardID, items);
            }
            items.TryAdd(item.ItemObjID, item);
        }
        return true;
    }
}
