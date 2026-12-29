using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Records;

namespace JmxVsro.GameServer.ServerEvents;

/// <summary>
/// The shard DB selects of the server event middleman (CServerEvent_Middleman::LoadSyncData /
/// sub_66FCE0): every row of _ServerEvent (table 0x35) and _ServerEventReward (table 0x36) on
/// connection 1. Tests supply their own.
/// </summary>
public interface IServerEventStore
{
    /// <summary>CDBTable::SelectAll(1) of table 0x35; false when the table is missing or the select fails.</summary>
    bool LoadEvents(List<InstanceServerEvent> list);
    /// <summary>CDBTable::SelectAll(1) of table 0x36; false when the table is missing or the select fails.</summary>
    bool LoadRewards(List<InstanceServerEventReward> list);
}

/// <summary>The selects of the middleman on the shard DB (connection 1, as the original).</summary>
public sealed class ShardServerEventStore(ShardDb db) : IServerEventStore
{
    /// <summary>The select connection of both loads.</summary>
    public const int SelectConnection = 1;

    /// <inheritdoc/>
    public bool LoadEvents(List<InstanceServerEvent> list) =>
        db.GetTable(ShardTableSlot.ServerEvent)?.SelectAll(SelectConnection, list) == 1;

    /// <inheritdoc/>
    public bool LoadRewards(List<InstanceServerEventReward> list) =>
        db.GetTable(ShardTableSlot.ServerEventReward)?.SelectAll(SelectConnection, list) == 1;
}
