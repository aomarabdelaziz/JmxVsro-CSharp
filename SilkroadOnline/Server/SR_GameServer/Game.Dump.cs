using JmxVsro.BSLib.DB;
using JmxVsro.BSNet;
using JmxVsro.GameServer.Items.Ground;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Objects.Siege;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Db;

namespace JmxVsro.GameServer;

/// <summary>The object and record counts of the server window's dump (CGObjFactory::Dump, GObjIDAllocator.cpp).</summary>
public sealed partial class Game
{
    // The kinds of CGObjFactory::m_anCount: the name and the instance table of each.
    private static readonly (string Name, int Table)[] DumpKinds =
        [("Item", 4), ("NPC(NPC + MOB + COS)", 7), ("PC", 1), ("Struct", 27), ("SkillObj", 28)];

    /// <summary>
    /// CGObjFactory::Dump (sub_489A10, CGameServer::CustomDump): with GObjCountEnabled, the object
    /// count of each kind against the record usage of its instance table ("%s >> GObj Count:%d,
    /// Record Usage: %d / %d"; a count that differs from the used records is logged as fatal), then
    /// the record usage of every other instance table ("%s >> Record Usage: %d / %d").
    /// </summary>
    /// <remarks>
    /// Deviation: the port has no object counter of the factory; the counts are the objects of the
    /// game's object map by kind (a siege structure is counted as a structure, not as an NPC). The
    /// original's items include every CGItem (the items in the storages too); the port's are the
    /// items on the ground, so the item line differs from the item records.
    /// </remarks>
    public void DumpObjects()
    {
        if (!Config.GObjCountEnabled)
            return;
        int[] anCount = new int[DumpKinds.Length];
        foreach (GameObject obj in _objects.Values)
        {
            int nKind = obj switch
            {
                GroundItem => 0,
                SiegeStructObject => 3,
                PlayerCharacter => 2,
                NpcObject => 1,
                SkillObject => 4,
                _ => -1,
            };
            if (nKind >= 0)
                ++anCount[nKind];
        }

        IReadOnlyList<DBTable?> tables = _services.Db.InstanceTables.Tables;
        List<int> shown = [];
        Diagnostics.Log(LogFlags.Notify, "=============== GObj Related =================");
        for (int i = 0; i < DumpKinds.Length; ++i)
        {
            (string name, int nTable) = DumpKinds[i];
            uint dwUsed = 0, dwTotal = 0;
            if (nTable < tables.Count && tables[nTable] is { } table)
                table.GetRecordUsage(out dwUsed, out dwTotal);
            else
                Diagnostics.AssertFail("CGObjFactory::Dump: instance table " + nTable);
            Diagnostics.Log((uint)anCount[i] != dwUsed ? LogFlags.Fatal : LogFlags.Notify,
                $"{name} >> GObj Count:{anCount[i]}, Record Usage: {(int)dwUsed} / {(int)dwTotal}");
            shown.Add(nTable);
        }

        Diagnostics.Log(LogFlags.Notify, "=============== Raw Records =================");
        for (int nTable = 0; nTable < ShardDb.InstanceSlotCount; ++nTable)
        {
            if (shown.Contains(nTable))
                continue;
            if (nTable >= tables.Count)
            {
                Diagnostics.AssertFail("CGObjFactory::Dump: instance table " + nTable);
                continue;
            }
            if (tables[nTable] is not { } table)
                continue;
            table.GetRecordUsage(out uint dwUsed, out uint dwTotal);
            Diagnostics.Log(LogFlags.Notify, $"{table.Name} >> Record Usage: {(int)dwUsed} / {(int)dwTotal}");
        }
        Diagnostics.Log(LogFlags.Notify, "=============================================");
    }
}
