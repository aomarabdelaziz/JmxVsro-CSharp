using OpenVSRO.BSLib.DB;
using OpenVSRO.ServerCommon.Db;
using OpenVSRO.ServerCommon.Util;

namespace OpenVSRO.ServerCommon.Reference;

// Slots 0x55 (_RefRentItem), 0x60 (_RefServerEvent) and 0x61..0x63 (_RefServerEventReward,
// _ExpUPForPlayers, _SpawnMonster): ReferenceData.cpp.
public sealed partial class ReferenceData
{
    private readonly SortedDictionary<uint, RefServerEvent> _serverEvents = [];
    private readonly SortedDictionary<uint, RefServerEventReward> _serverEventRewards = [];
    // m_mmapServerEventRewardID: event ID -> reward IDs (multimap: key order, insertion order per key).
    private readonly SortedDictionary<uint, List<uint>> _serverEventRewardIDs = [];
    private readonly Dictionary<string, RefRentItem> _rentItems = new(StringComparer.Ordinal);

    /// <summary>m_mapServerEvent (slot 0x60): the events in service that have not ended, by ID.</summary>
    public IReadOnlyDictionary<uint, RefServerEvent> ServerEvents => _serverEvents;

    /// <summary>m_mapServerEventReward (slot 0x61): the rewards by ID.</summary>
    public IReadOnlyDictionary<uint, RefServerEventReward> ServerEventRewards => _serverEventRewards;

    /// <summary>m_hashRentItem (slot 0x55): the rent items by code name (case-sensitive).</summary>
    public IReadOnlyDictionary<string, RefRentItem> RentItems => _rentItems;

    /// <summary>CRefInstanceGenerator::FindServerEvent: null when unknown.</summary>
    public RefServerEvent? FindServerEvent(uint dwID) => _serverEvents.GetValueOrDefault(dwID);

    /// <summary>RefData_FindServerEventReward (0x47d980): null when unknown.</summary>
    public RefServerEventReward? FindServerEventReward(uint dwID) => _serverEventRewards.GetValueOrDefault(dwID);

    /// <summary>m_mmapServerEventRewardID.equal_range: the reward IDs of a server event in table order, empty without one.</summary>
    public IReadOnlyList<uint> GetServerEventRewardIDs(uint dwServerEventID) =>
        _serverEventRewardIDs.TryGetValue(dwServerEventID, out List<uint>? list) ? list : [];

    /// <summary>CRefInstanceGenerator::FindObjByCodeName (0x4a0980): the rent item of a code name, null when unknown.</summary>
    public RefRentItem? FindRentItem(string strCodeName) => _rentItems.GetValueOrDefault(strCodeName);

    // -- slot 0x55 ------------------------------------------------------------------------------

    /// <summary>
    /// CRefInstanceGenerator::LoadRentItem (0x4a6d10): by the key column; a row in service that the
    /// reader rejects (a bad value count) fails the build; a key already there keeps the first row.
    /// </summary>
    private bool LoadRentItem(DBRecord record)
    {
        RefRentItem item = new();
        RefRowReader row = new(record);
        if (!item.Read(ref row, out uint dwService))
            return dwService == 0;
        _rentItems.TryAdd(item.CodeName, item);
        return true;
    }

    // -- slot 0x60 ------------------------------------------------------------------------------

    /// <summary>
    /// CRefInstanceGenerator::LoadServerEvent (0x4a69a0): the rows in service that have not ended
    /// (local time, <see cref="LocalNow"/>); a duplicate ID asserts and fails the build.
    /// </summary>
    private bool LoadServerEvent(DBRecord record)
    {
        RefServerEvent item = new();
        RefRowReader row = new(record);
        if (!item.Read(ref row, LocalNow()))
            return true;
        if (_serverEvents.ContainsKey(item.ID))
        {
            ServerCommonDiagnostics.AssertFail("LoadServerEvent duplicate " + item.ID);
            return false;
        }
        _serverEvents.Add(item.ID, item);
        return true;
    }

    // -- slots 0x61..0x63 -----------------------------------------------------------------------

    /// <summary>
    /// RefData_BuildRefServerEventReward (0x4d0650): the base table (0x61), then the two detail
    /// tables. A failing row asserts twice and stops the build.
    /// </summary>
    private bool BuildServerEventReward(RefTableEntry table, RefTableSlot slot)
    {
        if (table.Rows.Count == 0)
            return false;
        foreach (DBRecord record in table.Rows)
        {
            bool bResult = false;
            if (slot == RefTableSlot.ServerEventReward)
                bResult = LoadServerEventReward(record);
            else if (slot > RefTableSlot.ServerEventReward && slot <= RefTableSlot.ServerEventReward_SpawnMonster)
                bResult = ReadServerEventRewardDetail(record);
            if (!bResult)
            {
                ServerCommonDiagnostics.AssertFail("BuildServerEventReward " + table.TableName);
                ServerCommonDiagnostics.AssertFail("BuildServerEventReward");
                return false;
            }
        }
        return true;
    }

    /// <summary>
    /// CRefInstanceGenerator::LoadServerEventReward (0x4a6ad0): the base row decides the class of
    /// the reward (an unknown type asserts and fails); a row out of service or of an unknown event
    /// is skipped; a duplicate ID asserts and fails. The reward is also listed under its event.
    /// </summary>
    private bool LoadServerEventReward(DBRecord record)
    {
        RefServerEventReward baseRow = new();
        RefRowReader row = new(record);
        if (!baseRow.Read(ref row, this))
            return true;
        RefServerEventReward reward;
        switch (baseRow.Type)
        {
            case RefServerEventReward.TypeExpUpForPlayers:
                reward = new RefServerEventRewardExpUpForPlayers(baseRow);
                break;
            case RefServerEventReward.TypePlain:
                reward = baseRow.Copy();
                break;
            case RefServerEventReward.TypeSpawnMonster:
                reward = new RefServerEventRewardSpawnMonster(baseRow);
                break;
            default:
                ServerCommonDiagnostics.AssertFail("LoadServerEventReward type " + baseRow.Type);
                return false;
        }
        if (_serverEventRewards.ContainsKey(reward.ID))
        {
            ServerCommonDiagnostics.AssertFail("LoadServerEventReward duplicate " + reward.ID);
            return false;
        }
        _serverEventRewards.Add(reward.ID, reward);
        if (!_serverEventRewardIDs.TryGetValue(reward.ServerEventID, out List<uint>? ids))
        {
            ids = [];
            _serverEventRewardIDs.Add(reward.ServerEventID, ids);
        }
        ids.Add(reward.ID);
        return true;
    }

    /// <summary>
    /// CRefInstanceGenerator::ReadServerEventRewardDetail (0x4a6c90): the first column is the reward
    /// ID; the reward's class reads the rest (a row of an unknown reward is skipped).
    /// </summary>
    private bool ReadServerEventRewardDetail(DBRecord record)
    {
        RefRowReader row = new(record);
        uint dwID = row.ReadUInt32();
        if (!_serverEventRewards.TryGetValue(dwID, out RefServerEventReward? reward))
            return true;
        return reward.Read(ref row, this);
    }
}
