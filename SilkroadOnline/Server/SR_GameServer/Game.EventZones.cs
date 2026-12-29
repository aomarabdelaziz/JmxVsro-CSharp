using JmxVsro.GameServer.Objects;
using JmxVsro.NavMesh.Zones;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer;

/// <summary>
/// The event zones a character walks into (CMap::OnEventZoneObject, CGame::ApplyRef0D0): the zone's
/// reference row goes to the character's UseTeleport.
/// </summary>
public sealed partial class Game
{
    /// <summary>
    /// CMap::OnEventZoneObject (WorldLayerObjContainer.cpp): 0 without the zone or the object, else
    /// <see cref="ApplyRef0D0"/> with the zone's ID (+4) and the flag (1 entered, 0 left).
    /// </summary>
    internal uint OnEventZoneObject(NavZone zone, int nEnter, object obj)
    {
        if (zone == null || obj == null)
            return 0;
        return unchecked((uint)ApplyRef0D0(obj as CharacterObject, zone.ZoneId, nEnter));
    }

    /// <summary>
    /// CGame::ApplyRef0D0 (sub_418110): a character and the event zone row of the ID (the reference
    /// map +0xD0, CReferenceData::Find0D0) give the character's UseTeleport; 0 when one of them is
    /// missing.
    /// </summary>
    public int ApplyRef0D0(CharacterObject? chr, uint dwRefID, int nArg)
    {
        if (chr == null || !chr.IsChar)
            return 0;
        if (_services.RefData.EventZones.GetValueOrDefault(dwRefID) is not { } zone)
            return 0;
        return chr.UseTeleport(this, zone, nArg);
    }
}
