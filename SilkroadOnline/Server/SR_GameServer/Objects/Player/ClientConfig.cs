using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.GameServer.Objects.Player;

/// <summary>
/// The client settings a player keeps on the server (CPCClientConfig, PCClientConfig.cpp; the
/// <c>_ClientConfig</c> rows): a value, the quick slots, three WORD options and a BYTE option.
/// </summary>
/// <remarks>The client changes them with 0x7158 (<see cref="OnRequest"/>); the save collects the dirty records.</remarks>
public sealed class ClientConfig
{
    /// <summary>The config types of the rows (CLIENT_CONFIG_*; 11 .. 14 the options).</summary>
    public static class ConfigType
    {
        /// <summary>The value.</summary>
        public const byte Value = 0;
        /// <summary>A quick slot.</summary>
        public const byte QuickSlot = 1;
    }

    /// <summary>A quick slot (_QuickSlotData): its index, type and data, and the record.</summary>
    public sealed class QuickSlot(InstanceClientConfig record)
    {
        /// <summary>The record of the slot.</summary>
        public InstanceClientConfig Record { get; } = record;
        /// <summary>The index of the slot.</summary>
        public byte SlotSeq { get; } = record.SlotSeq;
        /// <summary>The kind of what the slot holds (0: empty).</summary>
        public byte SlotType { get; set; } = record.SlotType;
        /// <summary>What the slot holds.</summary>
        public uint Data { get; set; } = unchecked((uint)record.Data);
    }

    private readonly List<QuickSlot> _quickSlots = [];
    private readonly ushort[] _wordOptions = new ushort[3];
    private readonly InstanceClientConfig?[] _wordOptionRecords = new InstanceClientConfig?[3];

    /// <summary>m_dwValue: the value row's Data.</summary>
    public uint Value { get; private set; }
    /// <summary>m_pValueRecord.</summary>
    public InstanceClientConfig? ValueRecord { get; private set; }
    /// <summary>m_vecQuickSlot, in row order.</summary>
    public IReadOnlyList<QuickSlot> QuickSlots => _quickSlots;
    /// <summary>m_aOptionW: the options of the types 11 .. 13.</summary>
    public IReadOnlyList<ushort> WordOptions => _wordOptions;
    /// <summary>m_OptionB: the option of the type 14.</summary>
    public byte ByteOption { get; private set; }
    /// <summary>The record of the BYTE option.</summary>
    public InstanceClientConfig? ByteOptionRecord { get; private set; }

    /// <summary>
    /// CPCClientConfig::Load (sub_4F1A90): each row by its type (an unknown type is logged and
    /// asserted); no row at all is asserted and logged. The list is emptied.
    /// </summary>
    public void Load(List<InstanceClientConfig> rows, uint dwCharID)
    {
        if (rows.Count == 0)
        {
            Diagnostics.AssertFail("CPCClientConfig::Load: no rows");
            Diagnostics.Log(LogFlags.FatalToFile, $"No Client Config Char is exists!! CharID[{unchecked((int)dwCharID)}]");
        }
        foreach (InstanceClientConfig row in rows)
        {
            switch (row.ConfigType)
            {
                case ConfigType.Value:
                    Value = unchecked((uint)row.Data);
                    ValueRecord = row;
                    break;
                case ConfigType.QuickSlot:
                    _quickSlots.Add(new QuickSlot(row));
                    break;
                case 11:
                case 12:
                case 13:
                    _wordOptions[row.ConfigType - 11] = unchecked((ushort)row.Data);
                    _wordOptionRecords[row.ConfigType - 11] = row;
                    break;
                case 14:
                    ByteOption = unchecked((byte)row.Data);
                    ByteOptionRecord = row;
                    break;
                default:
                    Diagnostics.Log(LogFlags.FatalToFile, $"Unhandled ConfigType was detected!!! ({row.ConfigType})");
                    Diagnostics.AssertFail("CPCClientConfig::Load: config type");
                    break;
            }
        }
        rows.Clear();
    }

    /// <summary>
    /// CPCClientConfig::Serialize (sub_4F0E80's callee): the BYTE of the value, the count of the used
    /// quick slots and each (index, type, data), the three WORD options, the BYTE option.
    /// </summary>
    public void Write(ByteStream stream)
    {
        stream.WriteByte(unchecked((byte)Value));
        byte byCount = 0;
        foreach (QuickSlot slot in _quickSlots)
        {
            if (slot.SlotType != 0 || slot.Data != 0)
                ++byCount;
        }
        stream.WriteByte(byCount);
        foreach (QuickSlot slot in _quickSlots)
        {
            if (slot.SlotType != 0 || slot.Data != 0)
                stream.WriteByte(slot.SlotSeq).WriteByte(slot.SlotType).WriteDword(slot.Data);
        }
        foreach (ushort wOption in _wordOptions)
            stream.WriteWord(wOption);
        stream.WriteByte(ByteOption);
    }

    /// <summary>The update group of the Data and SlotType columns, marked again by every writer of the original.</summary>
    private const int DataGroup = 2;

    /// <summary>
    /// CGObjPC::OnClientConfigRequest (0x7158, 0x518C20): BYTE kind; 0 resets everything to the
    /// value read, 1 sets a quick slot, 2 sets the options. Another kind is logged and asserted
    /// (the rest of the packet stays unread).
    /// </summary>
    public void OnRequest(Msg msg)
    {
        byte byKind = msg.ReadByte();
        switch (byKind)
        {
            case 0:
                Reset(msg.ReadByte());
                return;
            case 1:
                OnSetQuickSlot(msg.ReadByte(), msg.ReadByte(), msg.ReadUInt32());
                return;
            case 2:
                OnSetOptions(msg);
                return;
        }
        Diagnostics.Log(LogFlags.FatalToFile, $"Unhandled Client Config Data Msg Type was Detected!!! ({byKind})");
        Diagnostics.AssertFail("CGObjPC::OnClientConfigRequest: kind " + byKind);
    }

    /// <summary>CPCClientConfig::Reset: the value, then every quick slot and option to 0.</summary>
    public void Reset(byte byValue)
    {
        Value = byValue;
        SetData(ValueRecord, byValue);
        for (int i = 0; i < _quickSlots.Count; ++i)
            SetQuickSlot(i, 0, 0);
        for (int i = 0; i < _wordOptions.Length; ++i)
        {
            _wordOptions[i] = 0;
            SetData(_wordOptionRecords[i], 0);
        }
        ByteOption = 0;
        SetData(ByteOptionRecord, 0);
    }

    /// <summary>
    /// CPCClientConfig::OnSetQuickSlot: a slot index past the slots is logged ("Invalid QuickSlot
    /// Seq Requested!!").
    /// </summary>
    public void OnSetQuickSlot(byte bySeq, byte bySlotType, uint dwData)
    {
        if (bySeq < _quickSlots.Count)
        {
            SetQuickSlot(bySeq, bySlotType, dwData);
            return;
        }
        Diagnostics.Log(LogFlags.FatalToFile, $"Invalid QuickSlot Seq Requested!! Num[{bySeq}] QuickSlotSize[{_quickSlots.Count}]");
    }

    /// <summary>
    /// CPCClientConfig::OnSetOptions: three WORDs, then the BYTE. (The original saved a WORD read
    /// into a stack int with garbage above it; the value read is saved, as in the C++ rewrite.)
    /// </summary>
    public void OnSetOptions(Msg msg)
    {
        for (int i = 0; i < _wordOptions.Length; ++i)
        {
            ushort wValue = msg.ReadUInt16();
            _wordOptions[i] = wValue;
            SetData(_wordOptionRecords[i], wValue);
        }
        ByteOption = msg.ReadByte();
        SetData(ByteOptionRecord, ByteOption);
    }

    // CPCClientConfig::SetQuickSlot: the record's index must match (asserted).
    private void SetQuickSlot(int nSeq, byte bySlotType, uint dwData)
    {
        QuickSlot slot = _quickSlots[nSeq];
        if (slot.Record.SlotSeq != nSeq)
            Diagnostics.AssertFail("CPCClientConfig::SetQuickSlot: seq " + nSeq);
        slot.SlotType = bySlotType;
        slot.Data = dwData;
        slot.Record.SlotType = bySlotType;
        SetData(slot.Record, unchecked((int)dwData));
    }

    // ClientConfigRecord_SetData: the Data column and the group 2 dirty bit (a missing record
    // crashes the original; skipped here).
    private static void SetData(InstanceClientConfig? record, int nData)
    {
        if (record == null)
            return;
        record.Data = nData;
        record.MarkDirty(DataGroup);
    }

    /// <summary>
    /// CPCClientConfig::CollectUpdates (0x800 of the save): the UPDATE of every dirty group of the
    /// value record, each quick slot record, the three WORD option records and the BYTE option
    /// record, those that exist and changed.
    /// </summary>
    public void CollectUpdates(List<string> queries)
    {
        AppendUpdate(queries, ValueRecord);
        foreach (QuickSlot slot in _quickSlots)
            AppendUpdate(queries, slot.Record);
        foreach (InstanceClientConfig? record in _wordOptionRecords)
            AppendUpdate(queries, record);
        AppendUpdate(queries, ByteOptionRecord);
    }

    /// <summary>
    /// CPCClientConfig::ReleaseRecords (CGObjPC::Release): every record back to its table and the quick
    /// slots emptied (the values stay).
    /// </summary>
    public void ReleaseRecords()
    {
        Free(ValueRecord);
        ValueRecord = null;
        foreach (QuickSlot slot in _quickSlots)
            Free(slot.Record);
        _quickSlots.Clear();
        for (int i = 0; i < _wordOptionRecords.Length; ++i)
        {
            Free(_wordOptionRecords[i]);
            _wordOptionRecords[i] = null;
        }
        Free(ByteOptionRecord);
        ByteOptionRecord = null;
    }

    private static void Free(InstanceClientConfig? record) => record?.Owner?.FreeRecord(record);

    // AppendUpdate (PCClientConfig.cpp): nothing without a record.
    private static void AppendUpdate(List<string> queries, InstanceClientConfig? record)
    {
        if (record == null)
            return;
        record.BuildUpdate(out string sql, -1);
        if (sql.Length != 0)
            queries.Add(sql);
    }
}
