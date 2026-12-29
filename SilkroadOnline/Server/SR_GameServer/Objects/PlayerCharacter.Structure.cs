using JmxVsro.NavMesh;

namespace JmxVsro.GameServer.Objects;

// The siege structure place of a player (GObjPC.cpp: CGObjPC +0x2284 m_Place2284, zeroed by the
// constructor; CGObjChar::CanUseStructure sub_4F10D0).
public sealed partial class PlayerCharacter
{
    /// <summary>
    /// CGObjPC +0x2284 (m_Place2284, read by CopyPlace2284 0x4AC8D0): the place on the border of a
    /// siege structure's zone that the player walks to and measures from when it attacks the
    /// structure; set by <see cref="CanUseStructure"/>, zero at first.
    /// </summary>
    public NavPlace StructurePlace;

    /// <summary>
    /// CGObjChar::CanUseStructure (sub_4F10D0): the event zone row of the structure's spot (the
    /// reference map +0xD0) and slot 28 of the navigation (the player's place moved onto the border
    /// of the spot's zone, kept in <see cref="StructurePlace"/>).
    /// </summary>
    /// <remarks>Deviation: a spot without a zone (the original passes the null +0xDC on) is
    /// refused.</remarks>
    public bool CanUseStructure(Game game, uint dwRefEventStructID)
    {
        if (game.RefData.EventZones.GetValueOrDefault(dwRefEventStructID) is not { } spot)
            return false;
        if (game.Map.EventZoneObjects.GetValueOrDefault(spot.ID) is not { } zone)
            return false;
        return game.Map.Navigation.ProjectOntoZoneBorder(Place, out StructurePlace, zone);
    }

    /// <summary>
    /// The place a chaser of <paramref name="target"/> measures against (CGCharAutoCommandActor::
    /// IsInRange, CGCharAutoNavigator::Update): a siege structure is reached at
    /// <see cref="StructurePlace"/>, anything else at its own place.
    /// </summary>
    internal NavPlace ChasePlaceOf(GameObject target) => target.IsSiegeStruct ? StructurePlace : target.Place;
}
