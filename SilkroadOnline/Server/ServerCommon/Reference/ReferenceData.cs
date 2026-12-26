using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.ServerCommon.Reference;

/// <summary>
/// The reference data of the shard (CReferenceData + CRefInstanceGenerator, the static object
/// 0x89B020 of SR_ShardManager): built once at startup from the reference tables
/// (<see cref="ShardDb.RegisterRefTables"/> calls <see cref="BuildAllTables"/>) and read-only
/// afterwards, so any thread may read it. The shard manager creates and owns one instance.
/// </summary>
/// <remarks>
/// The lookups are in the partial files by topic (Objects, Skills, Regions, Teleports, Quests,
/// GameWorld, ServerEvents, MagicOpt, Drops, CharGen). The rows are exposed through read-only
/// views; only the builders (this assembly) change them.
/// </remarks>
public sealed partial class ReferenceData
{
    // m_pTables: the table entries of the running BuildAllTables (FindRowInTable reads the rows of
    // other slots); null outside the build.
    private IReadOnlyList<RefTableEntry?>? _tables;

    /// <summary>A reference data object with empty tables.</summary>
    public ReferenceData()
    {
        CharGen = new RefCharGen(this);
    }

    /// <summary>
    /// The local time of the build (GM_GetLocalTimestamp, the server event end-time filter);
    /// <see cref="DateTime.Now"/> unless a test sets another clock.
    /// </summary>
    public Func<DateTime> LocalNow { get; init; } = static () => DateTime.Now;

    /// <summary>
    /// The game server's variants of the readers (#ifdef SR_GAMESERVER, e.g. _RefOptionalTeleport
    /// rejects a row of an unknown region); false for the shard manager's.
    /// </summary>
    public bool GameServerRules { get; init; }

    /// <summary>
    /// CRefInstanceGenerator::BuildAllTables (0x4ad5a0): builds every registered table in slot
    /// order. An empty table is logged ("!!! there is no record in this[%s] table !!!", fatal) and
    /// skipped; the first table whose builder fails shows "!!! failed to build reference data from
    /// this[%s] table" and stops the build (false). The entries are reachable by the builders
    /// (<see cref="FindRowInTable"/>) while the build runs.
    /// </summary>
    public bool BuildAllTables(IReadOnlyList<RefTableEntry?> tables)
    {
        _tables = tables;
        try
        {
            for (int i = 0; i < tables.Count; ++i)
            {
                if (tables[i] is not { } table)
                    continue;
                if (table.Rows.Count == 0)
                {
                    ServerCommonDiagnostics.LogPrintf(0x2000000, $"!!! there is no record in this[{table.TableName}] table !!!");
                    continue;
                }
                if (!BuildFromTable(table, i))
                {
                    ServerCommonDiagnostics.MessageBox($"!!! failed to build reference data from this[{table.TableName}] table");
                    return false;
                }
            }
            return true;
        }
        finally
        {
            ClearBuildState();
        }
    }

    /// <summary>
    /// CRefInstanceGenerator::BuildFromTable (0x4ac550): the builder of one slot (a slot out of
    /// range asserts and fails). Outside <see cref="BuildAllTables"/> the builders that read other
    /// tables find no rows.
    /// </summary>
    public bool BuildFromTable(RefTableEntry table, int nSlot)
    {
        if ((uint)nSlot >= RefTables.SlotCount)
        {
            ServerCommonDiagnostics.AssertFail("BuildFromTable slot " + nSlot);
            return false;
        }
        return BuildSlot(table, (RefTableSlot)nSlot);
    }
}
