namespace JmxVsro.GameServer;

// The pet parts of the game (the _TIMEDJOBFORPET table of the pet timed jobs).
public sealed partial class Game
{
    /// <summary>The _TIMEDJOBFORPET table of the shard DB (0x12); null when it is not loaded.</summary>
    internal JmxVsro.BSLib.DB.DBTable? TimedJobForPetTable => _services.Db.GetTable(ServerCommon.Db.ShardTableSlot.TimedJobForPet);
}
