namespace JmxVsro.ServerCommon.Reference;

// The test adders of the siege rows (the fortresses, their dungeons, the world parameters and the
// teleports a fortress world reads).
public sealed partial class ReferenceData
{
    /// <summary>Adds a _RefSiegeFortress row (tests).</summary>
    internal void AddSiegeFortress(RefSiegeFortress fortress) => _siegeFortresses.Add(fortress);

    /// <summary>Adds a _RefSiegeDungeon row by FortressID (tests).</summary>
    internal void AddSiegeDungeon(RefSiegeDungeon dungeon) => _siegeDungeons[dungeon.FortressID] = dungeon;

    /// <summary>Adds a _RefGameWorldConfig row to its group (tests).</summary>
    internal void AddSiegeTestWorldConfig(RefGameWorldConfig config)
    {
        if (!_gameWorldConfigs.TryGetValue(config.GroupCodeName128, out List<RefGameWorldConfig>? list))
        {
            list = [];
            _gameWorldConfigs.Add(config.GroupCodeName128, list);
        }
        list.Add(config);
    }

    /// <summary>Adds a _RefTeleport row by ID (tests).</summary>
    internal void AddSiegeTestTeleport(RefTeleport teleport) => _teleports[teleport.ID] = teleport;
}
