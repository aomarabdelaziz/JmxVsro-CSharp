using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Util;
using JmxVsro.GameServer.World;
using JmxVsro.GameServer.World.FlagEvent;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Objects;

// The event zones a character walks into (CGObjChar::UseTeleport, slot 309).
public abstract partial class CharacterObject
{
    private static int s_nSiegeZoneNoted;

    /// <summary>
    /// CGObjChar::UseTeleport (GObjChar.cpp, slot 309): the event 25 (kind 1) {character, zone,
    /// flag} when it is not blocked (3 stops here with 1); a closed event zone object (state 1) of
    /// the zone in the character's world / layer stops the move (1). Then by the zone's kind
    /// (Params[0], +0x3C): 1 stops the move on entering (flag 1), 2 / 3 test the siege structures
    /// of the zone (see the remarks); another kind and a leave of kind 1 pass (0). A stop is
    /// StopMove at the move angle (notified) and 1.
    /// </summary>
    /// <remarks>
    /// The flag world's handler of the event (FLAG_WORLD_EVENT_HANDLERS::OnEventZoneEntered, added
    /// to every object entering the world) is <see cref="FlagEventWorld.OnEventZoneEntered"/>, asked
    /// first. Not ported yet (noted once): the kinds 2 / 3 need the siege structures
    /// (CSiegeFortressMgr::HasStruct / HasActiveStruct, CGObjSiegeStruct); they pass (0).
    /// </remarks>
    public virtual int UseTeleport(Game game, RefEventZone target, int nFlag)
    {
        if (World is FlagEventWorld flagWorld && flagWorld.OnEventZoneEntered(this, target) == 3)
            return 1;
        if (!IsEventBlocked(GameEvents.KindNotify, GameEvents.UseTeleport))
        {
            GameEventArg arg = new();
            arg.WriteObject(this).WriteObject(target).WriteUInt32(unchecked((uint)nFlag));
            if (FireEvent(GameEvents.KindNotify, GameEvents.UseTeleport, arg) == 3)
                return 1;
        }
        if (game.FindListBObject(GameWorldManager.MakeKey(WorldID, LayerID), unchecked((int)target.ID)) is { } zone
            && zone.IsEventZone && zone.ZoneState == EventZoneObject.StateClosed)
        {
            StopMove(Movement.MoveAngle, true);
            return 1;
        }
        int nKind = unchecked((int)target.Params[0]);
        if (nKind == 1)
        {
            if (nFlag != 1)
                return 0;
        }
        else if (nKind == 2 || nKind == 3)
        {
            GameWorld.NoteOnce(ref s_nSiegeZoneNoted, "the siege structure zones of kind 2 / 3 (CGObjChar::UseTeleport: CSiegeFortressMgr::HasStruct / HasActiveStruct, CGObjSiegeStruct)");
            return 0;
        }
        else
        {
            return 0;
        }
        StopMove(Movement.MoveAngle, true);
        return 1;
    }
}
