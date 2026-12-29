using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Triggers;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.World;

// The trigger part of a game world (GameWorld.cpp: CGameWorld::Init's LoadVariables "Gameworld",
// vf16 Update, vf51 FindTriggerVariable).
public partial class GameWorld
{
    private readonly Dictionary<string, GameTriggerVariable> _variables = new(StringComparer.Ordinal);

    /// <summary>The world manager that made the world (null for a world made alone, e.g. by a test).</summary>
    public GameWorldManager? Manager { get; internal set; }

    /// <summary>The reference data the world was initialised with (the layers load their triggers from it).</summary>
    public ReferenceData? RefData { get; private set; }

    /// <summary>m_mapVariable: the "Gameworld" variables by code name.</summary>
    public IReadOnlyDictionary<string, GameTriggerVariable> Variables => _variables;

    /// <summary>The end of CGameWorld::vf01: the reference data kept and the "Gameworld" variables loaded.</summary>
    private void LoadTriggerVariables(ReferenceData refData)
    {
        RefData = refData;
        _variables.Clear();
        GameTriggerVariable.LoadVariables(refData, Ref.ID, _variables, "Gameworld");
    }

    /// <summary>
    /// CGameWorld::vf51: a "Gameworld" variable of the world; a "Layer" / "Trigger" one of the
    /// layer (null without the layer); another scope asserts (null).
    /// </summary>
    public GameTriggerVariable? FindTriggerVariable(ushort wLayerID, string name, string scope, uint dwTriggerID)
    {
        if (TriggerText.Equals(scope, "Gameworld"))
            return _variables.GetValueOrDefault(name);
        if (!TriggerText.Equals(scope, "Layer") && !TriggerText.Equals(scope, "Trigger"))
        {
            Diagnostics.AssertFail("CGameWorld::FindTriggerVariable: scope " + scope);
            return null;
        }
        return GetLayer(wLayerID)?.FindTriggerVariable(name, scope, dwTriggerID);
    }

    /// <summary>CGameWorld::vf16 (Update): every layer of the world (<see cref="GameWorldLayer.Update"/>).</summary>
    public virtual void Update(Game game)
    {
        for (int i = 0; i < _layers.Count; ++i)
            _layers[i]?.Update(game);
    }

    // The trigger set-up of a new instance layer (the end of CGameWorldLayer::vf04).
    private void InitLayerTriggers(GameWorldLayer layer)
    {
        if (RefData != null)
            layer.InitTriggers(new TriggerLoadContext(RefData, Manager));
    }

    // The event 0x20101 of the layer's triggers for a player that entered (the end of CGameWorld::vf14).
    private void FireWorldEntrance(ushort wLayerID, PlayerObject player)
    {
        if (unchecked((uint)Ref.ID) >= 0xFFFF)
            Diagnostics.AssertFail("CGameWorld::OnObjectEnter: world ID");
        uint dwWorldLayer = GameTriggerEventTypes.MakeWorldLayer(ID, wLayerID);
        GameEventArg arg = new();
        arg.WriteUInt32(dwWorldLayer);
        arg.WriteUInt32(player.JID);
        Manager?.FireTriggerEvent(dwWorldLayer, GameTriggerEventTypes.WorldEntrance, arg);
    }
}

// The triggers, the event handlers and the triggered actors of a layer (GameWorldLayer.cpp).
public sealed partial class GameWorldLayer
{
    private readonly SortedDictionary<uint, GameTrigger> _triggers = [];
    private readonly SortedDictionary<uint, List<GameTriggerEvent>> _triggerEvents = [];
    private readonly Dictionary<string, GameTriggerVariable> _triggerVariables = new(StringComparer.Ordinal);

    /// <summary>+34 m_EventHandlers: the handlers of the layer (event 19 of its update; the instance worlds add theirs).</summary>
    public EventHandlers EventHandlers { get; } = new();
    /// <summary>m_ActorMgr: the triggered actors of the layer (the temples, the Chin's tomb floors).</summary>
    public TriggeredActorManager ActorManager { get; } = new();
    /// <summary>m_mapTrigger: the triggers of the layer by ID.</summary>
    public IReadOnlyDictionary<uint, GameTrigger> Triggers => _triggers;
    /// <summary>m_mapTriggerEvent: the events of the triggers by type.</summary>
    public IReadOnlyDictionary<uint, List<GameTriggerEvent>> TriggerEvents => _triggerEvents;
    /// <summary>m_mapTriggerVariable: the "Layer" variables by code name.</summary>
    public IReadOnlyDictionary<string, GameTriggerVariable> TriggerVariables => _triggerVariables;

    /// <summary>
    /// The trigger part of CGameWorldLayer::vf04 (Init): the event handlers cleared, the actors
    /// reset, the maps emptied; the triggers of the world (<see cref="GameTrigger.LoadTriggers"/>)
    /// and the "Layer" variables loaded (each failure asserted). Returns the variables' result.
    /// </summary>
    public bool InitTriggers(TriggerLoadContext ctx)
    {
        EventHandlers.Clear();
        ActorManager.Reset();
        _triggerEvents.Clear();
        _triggers.Clear();
        _triggerVariables.Clear();
        uint dwWorldLayer = GameTriggerEventTypes.MakeWorldLayer(WorldID, LayerID);
        if (!GameTrigger.LoadTriggers(ctx, _triggers, dwWorldLayer, _triggerEvents))
            Diagnostics.AssertFail("CGameWorldLayer::Init: LoadTriggers");
        bool bResult = GameTriggerVariable.LoadVariables(ctx.RefData, WorldID, _triggerVariables, "Layer");
        if (!bResult)
            Diagnostics.AssertFail("CGameWorldLayer::Init: LoadVariables");
        return bResult;
    }

    /// <summary>sub_5F32F0: the trigger of the ID, null for none.</summary>
    public GameTrigger? FindTrigger(uint dwTriggerID) => _triggers.GetValueOrDefault(dwTriggerID);

    /// <summary>sub_5F34D0: the first trigger (by ID) of the code name, null for none.</summary>
    public GameTrigger? FindTriggerByCodeName(string name) => GameTrigger.FindByCodeName(_triggers.Values, name);

    /// <summary>
    /// sub_5F3220: a "Layer" variable of the layer, a "Trigger" variable of the trigger of the ID
    /// (null without it); another scope asserts (null).
    /// </summary>
    public GameTriggerVariable? FindTriggerVariable(string name, string scope, uint dwTriggerID)
    {
        if (TriggerText.Equals(scope, "Layer"))
            return _triggerVariables.GetValueOrDefault(name);
        if (!TriggerText.Equals(scope, "Trigger"))
        {
            Diagnostics.AssertFail("CGameWorldLayer::FindTriggerVariable: scope " + scope);
            return null;
        }
        return FindTrigger(dwTriggerID)?.FindVariable(name);
    }

    /// <summary>sub_5F3210: the trigger events of the type (<see cref="GameTrigger.FireEvents"/>).</summary>
    public void FireTriggerEvents(Game game, uint dwType, GameEventArg arg) => GameTrigger.FireEvents(game, _triggerEvents, dwType, arg);

    /// <summary>
    /// CGameWorldLayer::vf06 (0x5F2BA0): with players in the layer and event 19 of kind 0 not
    /// blocked, the event is fired with the first player (by JID); the triggered actors update;
    /// then the same for kind 2.
    /// </summary>
    public void Update(Game game)
    {
        if (_users.Count > 0 && !EventHandlers.IsEventBlocked(game.Worlds.GlobalEventHandlers, GameEvents.KindBefore, GameEvents.LayerUpdate))
            EventHandlers.Fire(GameEvents.KindBefore, GameEvents.LayerUpdate, new GameEventArg().WriteObject(_users.First().Value));
        ActorManager.Update(game);
        if (_users.Count > 0 && !EventHandlers.IsEventBlocked(game.Worlds.GlobalEventHandlers, GameEvents.KindAfter, GameEvents.LayerUpdate))
            EventHandlers.Fire(GameEvents.KindAfter, GameEvents.LayerUpdate, new GameEventArg().WriteObject(_users.First().Value));
    }
}
