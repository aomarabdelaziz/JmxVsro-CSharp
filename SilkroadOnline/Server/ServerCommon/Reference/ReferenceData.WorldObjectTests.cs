namespace JmxVsro.ServerCommon.Reference;

// The test adder of the event zone rows (the structures and event zones of the game server).
public sealed partial class ReferenceData
{
    /// <summary>Adds a _RefEventZone row by ID (tests; the parameters stay 0).</summary>
    internal void AddTestEventZone(uint dwID, string codeName, string kind) =>
        _eventZones[dwID] = new RefEventZone { ID = dwID, CodeName128 = codeName, Kind = kind };
}
