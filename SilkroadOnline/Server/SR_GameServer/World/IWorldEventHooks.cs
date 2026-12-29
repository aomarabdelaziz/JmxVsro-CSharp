using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;

namespace JmxVsro.GameServer.World;

/// <summary>
/// The event handlers a world class registers on its objects and layers (CEventHandlers::AddHandler
/// in CGameWorld_*::OnObjectEnter / CreateLayer). The port has no CEventHandlers: a world whose
/// class has handlers implements this interface, and the places that fire the events ask the
/// object's world (<c>obj.World is IWorldEventHooks</c>). The results are those of
/// CEventHandlers::Fire: 3 takes the event (the caller stops), anything else lets it go on.
/// </summary>
/// <remarks>
/// The original keeps the handlers on the object from its enter into the world on; the port asks
/// the world the object is in now. A handler that unlinks itself (the layer updates) is tracked per
/// layer by the world.
/// </remarks>
public interface IWorldEventHooks
{
    /// <summary>The event 28 (kind 0) of a player selecting an object (CGObjPC::SelectObject).</summary>
    int OnSelectObject(Game game, PlayerCharacter player, GameObject target);

    /// <summary>The kill event 2 of a character (CGObjChar::TakeDamageDefault's FireKillEvent): kind 0 before the death, kind 2 after.</summary>
    int OnKilled(Game game, CharacterObject victim, CharacterObject? killer, int nKind);

    /// <summary>The event 29 (kind 0) of a player's resurrection request (CGObjPC::OnResurrectReq).</summary>
    int OnResurrectRequest(Game game, PlayerCharacter player);

    /// <summary>The event 30 (kind 0) of a dead NPC before its drops (CGObjNPC::OnDeath).</summary>
    int OnNpcDeath(Game game, NpcObject npc);

    /// <summary>
    /// CGameWorld_*::OnPCLeave with the game: the base leave (<see cref="GameWorld.OnPlayerLeave"/>),
    /// then the world's own part.
    /// </summary>
    byte OnPlayerLeave(Game game, PlayerObject player, ushort wLayerID);

    /// <summary>
    /// The update event 19 (kind 2) of a layer (CGameWorldMgr::Update, every 300 ms) with the first
    /// user of the layer as the argument.
    /// </summary>
    void UpdateLayer(Game game, GameWorldLayer layer, PlayerObject first);
}
