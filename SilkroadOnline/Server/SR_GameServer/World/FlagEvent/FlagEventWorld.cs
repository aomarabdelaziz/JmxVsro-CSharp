using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.World.Arena;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.World.FlagEvent;

/// <summary>
/// CGameWorld_Flag (GameWorld.cpp, chunk 86): the world of the flag event (INS_EVENT_RANDOMMATCH)
/// with the handlers of FLAG_WORLD_EVENT_HANDLERS.
/// </summary>
/// <remarks>
/// <para>
/// The handlers of the original are objects in the event handler lists; here the world answers
/// the events (<see cref="IWorldEventHooks"/>). The three update handlers of a layer unlink
/// themselves; the world keeps which are still linked per layer.
/// </para>
/// <para>
/// OnEventZoneEntered (kind 1, event 25) is <see cref="OnEventZoneEntered"/>, which
/// <see cref="CharacterObject.UseTeleport"/> asks for an object of this world.
/// </para>
/// </remarks>
public sealed class FlagEventWorld(RefGameWorld refWorld, FlagWorldManager manager)
    : GameWorld(refWorld, GameWorldKind.Flag), IWorldEventHooks
{
    // The update handlers still linked per layer: bit 0 OnUpdate_InitialSpawn, bit 1
    // OnUpdate_OnPlayStarted, bit 2 OnUpdate_FlagChecker.
    private readonly Dictionary<ushort, int> _layerHandlers = [];

    /// <summary>The flag world manager (the original's g_pFlagWorldManager).</summary>
    public FlagWorldManager FlagManager { get; } = manager;

    /// <summary>The update handlers still linked to the layer (bits 0 .. 2).</summary>
    public int GetLayerHandlers(ushort wLayerID) => _layerHandlers.GetValueOrDefault(wLayerID);

    /// <summary>
    /// CGameWorld_Flag::vf13: the base layer with the update handlers OnUpdate_InitialSpawn,
    /// OnUpdate_OnPlayStarted and OnUpdate_FlagChecker (kind 2, event 19).
    /// </summary>
    public override GameWorldLayer? CreateLayer(ushort wLayerID, uint dwInstanceID, uint dwOpenTime = 0)
    {
        GameWorldLayer? layer = base.CreateLayer(wLayerID, dwInstanceID, dwOpenTime);
        if (layer != null)
            _layerHandlers[wLayerID] = 7;
        return layer;
    }

    /// <summary>
    /// CGameWorld_Flag::vf14: the base enter; every object gets OnEventZoneEntered (here
    /// <see cref="OnEventZoneEntered"/>, asked by the object's UseTeleport while it is in this
    /// world), a monster OnDropItems (30), a player OnSelectObj (28), OnDead (2), OnResurrectMyChar
    /// (29) and the body mode 2 (next 0, 6 s).
    /// </summary>
    public override byte OnObjectEnter(ushort wLayerID, GameObject obj)
    {
        byte byResult = base.OnObjectEnter(wLayerID, obj);
        if (obj is PlayerCharacter pc)
            pc.SetBodyMode(2, 0, 6.0f, 0);
        return byResult;
    }

    /// <summary>
    /// FLAG_WORLD_EVENT_HANDLERS::OnEventZoneEntered (0x5F1A70; kind 1, event 25 {object, zone,
    /// flag}): 1 when the zone is a gate whose team score (<see cref="FlagWorldManager.GetGateTeamScore"/>
    /// of the object's world / layer and the zone's first DWORD, its ID) is not 0; otherwise a
    /// character stops at its move angle (notified), a player gets the notice 0x34B1 {0xFF, 8}, and 3.
    /// </summary>
    public int OnEventZoneEntered(GameObject obj, RefEventZone zone)
    {
        if (FlagManager.GetGateTeamScore(GameWorldManager.MakeKey(obj.WorldID, obj.LayerID), zone.ID) != 0)
            return 1;
        if (obj is CharacterObject chr)
            chr.StopMove(chr.Movement.MoveAngle, true);
        if (obj is PlayerCharacter pc)
            FlagWorldManager.SendNotice(pc, 8);
        return 3;
    }

    /// <summary>CGameWorld_Flag::vf15: the base leave, then CFlagWorldManager::OnPlayerLeave.</summary>
    public byte OnPlayerLeave(Game game, PlayerObject player, ushort wLayerID)
    {
        byte byResult = OnPlayerLeave(player, wLayerID);
        if (player is PlayerCharacter pc)
            FlagManager.OnPlayerLeave(game, pc);
        return byResult;
    }

    /// <summary>FLAG_WORLD_EVENT_HANDLERS::OnSelectObj (<see cref="FlagWorldManager.OnSelectObject"/>).</summary>
    public int OnSelectObject(Game game, PlayerCharacter player, GameObject target) =>
        FlagManager.OnSelectObject(game, player, target);

    /// <summary>
    /// FLAG_WORLD_EVENT_HANDLERS::OnDead (a player, kind 0) and the event monsters' OnDead_Monster_Key
    /// (kind 0) / OnDead_Monster (kind 2) (<see cref="FlagWorldManager.OnPlayerKilled"/>,
    /// <see cref="FlagWorldManager.OnMonsterKilled"/>).
    /// </summary>
    public int OnKilled(Game game, CharacterObject victim, CharacterObject? killer, int nKind)
    {
        if (victim is PlayerCharacter)
            return nKind == 0 ? FlagManager.OnPlayerKilled(game, victim, killer) : 2;
        return FlagManager.OnMonsterKilled(game, victim, killer, nKind);
    }

    /// <summary>FLAG_WORLD_EVENT_HANDLERS::OnResurrectMyChar: the revival wait of the match (CFlagWorldManager::OnResurrect); 3.</summary>
    public int OnResurrectRequest(Game game, PlayerCharacter player)
    {
        FlagManager.OnResurrect(player);
        return 3;
    }

    /// <summary>FLAG_WORLD_EVENT_HANDLERS::OnDropItems: a monster drops nothing (3); 2 otherwise.</summary>
    public int OnNpcDeath(Game game, NpcObject npc) => npc.IsMonster ? 3 : 2;

    /// <summary>
    /// The update event 19 (kind 2) of a layer for its first user: OnUpdate_InitialSpawn (the state
    /// 1: the poles spawn, unlink, stop), OnUpdate_OnPlayStarted (10 s after the start: the event
    /// monsters, the entry opens, unlink, stop), OnUpdate_FlagChecker
    /// (<see cref="FlagWorldManager.UpdateFlagChecker"/>; 0 unlinks).
    /// </summary>
    public void UpdateLayer(Game game, GameWorldLayer layer, PlayerObject first)
    {
        int nHandlers = _layerHandlers.GetValueOrDefault(layer.LayerID);
        if (nHandlers == 0 || first is not PlayerCharacter pc)
            return;
        uint dwWorldLayer = FlagWorldManager.WorldKeyOf(pc);
        if ((nHandlers & 1) != 0 && FlagManager.State == 1)
        {
            FlagManager.SpawnInitialFlagPoles(game, dwWorldLayer);
            _layerHandlers[layer.LayerID] = nHandlers & ~1;
            return;
        }
        if ((nHandlers & 2) != 0 && unchecked(FlagManager.TickBase + 10000) <= FlagManager.TickCount)
        {
            FlagManager.SpawnEventMonsters(game, dwWorldLayer);
            FlagManager.OpenEntry(game);
            _layerHandlers[layer.LayerID] = nHandlers & ~2;
            return;
        }
        if ((nHandlers & 4) != 0 && FlagManager.UpdateFlagChecker(game, pc) == 0)
            _layerHandlers[layer.LayerID] = nHandlers & ~4;
    }
}
