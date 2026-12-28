using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.World.Arena;

/// <summary>
/// CGameWorld_BattleArena (GameWorld.cpp, chunk 75): a world of the battle arena
/// (INS_ARENA_SCORE_* / INS_ARENA_FLAG_*) with the handlers of BATTLE_ARENA_EVENT_HANDLERS.
/// </summary>
/// <remarks>
/// The handlers of the original are objects in the event handler lists; here the world answers
/// the events (<see cref="IWorldEventHooks"/>). The two update handlers of a layer unlink
/// themselves; the world keeps which are still linked per layer.
/// </remarks>
public sealed class BattleArenaWorld(RefGameWorld refWorld, BattleArenaManager manager)
    : GameWorld(refWorld, GameWorldKind.BattleArena), IWorldEventHooks
{
    // The update handlers still linked per layer: bit 0 OnUpdate_OnPlayStarted, bit 1 OnUpdate_Arena.
    private readonly Dictionary<ushort, int> _layerHandlers = [];

    /// <summary>The battle arena manager (the original's g_pBattleArenaManager).</summary>
    public BattleArenaManager ArenaManager { get; } = manager;

    /// <summary>The update handlers still linked to the layer (bit 0 the play start, bit 1 the arena).</summary>
    public int GetLayerHandlers(ushort wLayerID) => _layerHandlers.GetValueOrDefault(wLayerID);

    /// <summary>
    /// CGameWorld_BattleArena::vf13: the base layer ("failed CGameWorld_BattleArena::CreateWorld()"
    /// without one); for a world of this server's arenas (BattleArena_HasGameWorld) the update
    /// handlers OnUpdate_OnPlayStarted and OnUpdate_Arena (kind 2, event 19).
    /// </summary>
    public override GameWorldLayer? CreateLayer(ushort wLayerID, uint dwInstanceID, uint dwOpenTime = 0)
    {
        GameWorldLayer? layer = base.CreateLayer(wLayerID, dwInstanceID, dwOpenTime);
        if (layer == null)
        {
            Diagnostics.Log(LogFlags.FatalToFile, "failed CGameWorld_BattleArena::CreateWorld()");
            return layer;
        }
        if (ArenaManager.HasGameWorld(ID))
            _layerHandlers[wLayerID] = 3;
        else
            _layerHandlers.Remove(wLayerID);
        return layer;
    }

    /// <summary>
    /// CGameWorld_BattleArena::vf14: the base enter; a player gets the handlers OnSelectObj (28),
    /// OnDead (2) and OnResurrectMyChar (29) and the body mode 2 (next 0, 6 s).
    /// </summary>
    public override byte OnObjectEnter(ushort wLayerID, GameObject obj)
    {
        byte byResult = base.OnObjectEnter(wLayerID, obj);
        if (obj is PlayerCharacter pc)
            pc.SetBodyMode(2, 0, 6.0f, 0);
        return byResult;
    }

    /// <summary>CGameWorld_BattleArena::vf15: the base leave, then CBattleArenaManager::OnMemberEvent (event 2).</summary>
    public byte OnPlayerLeave(Game game, PlayerObject player, ushort wLayerID)
    {
        byte byResult = OnPlayerLeave(player, wLayerID);
        if (player is PlayerCharacter pc)
            ArenaManager.OnMemberEvent(game, pc, 2);
        return byResult;
    }

    /// <summary>
    /// BATTLE_ARENA_EVENT_HANDLERS::OnSelectObj: a player selecting an NPC in an arena touches it
    /// (CBattleArenaInfo slot 6). 0; 2 otherwise.
    /// </summary>
    public int OnSelectObject(Game game, PlayerCharacter player, GameObject target)
    {
        if (!target.IsNpc)
            return 2;
        if (ArenaManager.FindArena(player) is not { } arena)
            return 2;
        arena.OnTouch(game, player, target);
        return 0;
    }

    /// <summary>
    /// BATTLE_ARENA_EVENT_HANDLERS::OnDead (a player, kind 0) and OnDead_Monster (a monster the
    /// point arena spawned, kind 0): with a killer, while the arena's table value is 0, the arena's
    /// OnPlayerKilled / OnMonsterKilled (a monster killed by a player only; an arena missing for a
    /// monster asserts): 1. 2 otherwise.
    /// </summary>
    public int OnKilled(Game game, CharacterObject victim, CharacterObject? killer, int nKind)
    {
        if (nKind != 0 || killer == null)
            return 2;
        if (victim is PlayerCharacter)
        {
            if (ArenaManager.FindArena(victim) is not { } arena)
                return 2;
            if (ArenaManager.GetTableValue(arena.Kind, arena.Type) != 0)
                return 2;
            arena.OnPlayerKilled(game, victim, killer);
            return 1;
        }
        if (killer is not PlayerCharacter)
            return 2;
        if (ArenaManager.FindArena(victim) is not { } monsterArena)
        {
            // Only a monster with the handler (one an arena spawned) gets here in the original.
            return 2;
        }
        if (monsterArena is not BattleArenaInfoPoint point || !point.HasMonster(victim))
            return 2;
        if (ArenaManager.GetTableValue(monsterArena.Kind, monsterArena.Type) != 0)
            return 2;
        monsterArena.OnMonsterKilled(game, victim, killer);
        return 1;
    }

    /// <summary>BATTLE_ARENA_EVENT_HANDLERS::OnResurrectMyChar: the revival wait of the arena (CBattleArenaManager::OnResurrect); 3.</summary>
    public int OnResurrectRequest(Game game, PlayerCharacter player)
    {
        ArenaManager.OnResurrect(player);
        return 3;
    }

    /// <summary>No handler of event 30 in an arena world: 2.</summary>
    public int OnNpcDeath(Game game, NpcObject npc) => 2;

    /// <summary>
    /// The update event 19 (kind 2) of a layer: OnUpdate_OnPlayStarted (0x5EE570): with the arena of
    /// the first user's world / layer and its slot time over, the play start is reported
    /// (<see cref="BattleArenaManager.NotifyPlayStarted"/>), the handler unlinks and the event stops
    /// (1). Else OnUpdate_Arena (0x5EE640): <see cref="BattleArenaManager.UpdateArena"/>; 0 unlinks.
    /// </summary>
    public void UpdateLayer(Game game, GameWorldLayer layer, PlayerObject first)
    {
        int nHandlers = _layerHandlers.GetValueOrDefault(layer.LayerID);
        if (nHandlers == 0)
            return;
        if ((nHandlers & 1) != 0 && ArenaManager.FindArena(first) is { } arena
            && ArenaManager.IsSlotTimeOver(arena.Kind, arena.Type) == 1)
        {
            ArenaManager.NotifyPlayStarted(game, arena.WorldKey);
            _layerHandlers[layer.LayerID] = nHandlers & ~1;
            return;
        }
        if ((nHandlers & 2) != 0 && ArenaManager.UpdateArena(game, BattleArenaManager.WorldKeyOf(first)) == 0)
            _layerHandlers[layer.LayerID] = nHandlers & ~2;
    }
}
