using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Util;
using JmxVsro.GameServer.World;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Triggers;

/// <summary>
/// What the set-up of the triggers reads: the reference data (the original's singleton
/// GetSingleton_CGameReferenceData) and the game worlds (g_pGameWorldMgr; the "Gameworld"
/// variables a VARIABLE_SINGLE condition binds at its set-up). The worlds may be null (a layer
/// made outside a world manager): such a condition then fails its set-up.
/// </summary>
public sealed record TriggerLoadContext(ReferenceData RefData, GameWorldManager? Worlds);

/// <summary>
/// CGameTriggerVariable (GameTriggerAction.cpp; pooled in the original): a variable of a world, a
/// layer or a trigger, made from a _RefTriggerVariable row.
/// </summary>
public sealed class GameTriggerVariable
{
    /// <summary>sub_67DEB0 (Init): the copy of the row.</summary>
    public GameTriggerVariable(RefTriggerVariable row)
    {
        BindTriggerID = row.BindTriggerID;
        CodeName = row.CodeName128;
        Type = row.Type;
        Value = row.Value;
        Comment = row.Comment129;
    }

    /// <summary>The trigger of the row.</summary>
    public int BindTriggerID { get; }
    /// <summary>The code name (the key of the variable maps).</summary>
    public string CodeName { get; }
    /// <summary>The scope: "Gameworld", "Layer" or "Trigger".</summary>
    public string Type { get; }
    /// <summary>m_nValue: the value the actions change and the conditions test.</summary>
    public int Value { get; set; }
    /// <summary>Comment129.</summary>
    public string Comment { get; }

    /// <summary>
    /// sub_67DFB0 (LoadVariables): the variables of the scope. "Gameworld" / "Layer": every trigger
    /// bound to the world <paramref name="nOwnerID"/> through its categories
    /// (_RefGameWorldBindTriggerCategory, _RefTriggerCategoryBindTrigger); "Trigger": the trigger
    /// <paramref name="nOwnerID"/>. Only the rows of the scope's Type; a second variable of a code
    /// name is not inserted. Another scope asserts (false).
    /// </summary>
    public static bool LoadVariables(ReferenceData refData, int nOwnerID, Dictionary<string, GameTriggerVariable> map, string scope)
    {
        if (TriggerText.Equals("Gameworld", scope) || TriggerText.Equals("Layer", scope))
        {
            foreach (RefTriggerBind category in refData.GameWorldBindTriggerCategory[nOwnerID])
            {
                foreach (RefTriggerBind trigger in refData.TriggerCategoryBindTrigger[category.ID2])
                    LoadOfTrigger(refData, trigger.ID2, map, scope);
            }
            return true;
        }
        if (TriggerText.Equals("Trigger", scope))
        {
            LoadOfTrigger(refData, nOwnerID, map, scope);
            return true;
        }
        Diagnostics.AssertFail("CGameTriggerVariable::LoadVariables: scope " + scope);
        return false;
    }

    // sub_67DFB0's inner loop.
    private static void LoadOfTrigger(ReferenceData refData, int nTriggerID, Dictionary<string, GameTriggerVariable> map, string scope)
    {
        foreach (RefTriggerVariable row in refData.TriggerVariables[nTriggerID])
        {
            if (TriggerText.Equals(row.Type, scope))
                map.TryAdd(row.CodeName128, new GameTriggerVariable(row));
        }
    }

    /// <summary>
    /// CReferenceData::FindTriggerVariable (sub_68FE60): the first _RefTriggerVariable row of the
    /// trigger whose code name is the name; null for none.
    /// </summary>
    public static RefTriggerVariable? FindRow(ReferenceData refData, int nTriggerID, string name)
    {
        foreach (RefTriggerVariable row in refData.TriggerVariables[nTriggerID])
        {
            if (TriggerText.Equals(row.CodeName128, name))
                return row;
        }
        return null;
    }
}

/// <summary>
/// CGameTrigger (GameTriggerAction.cpp; 0x198 bytes): a _RefTrigger row loaded into a layer: its
/// events (registered into the layer's event map), its conditions (by Sequence), its actions and
/// its "Trigger" variables.
/// </summary>
public sealed class GameTrigger
{
    private readonly List<GameTriggerEvent> _events = [];
    private readonly List<GameTriggerCondition> _conditions = [];
    private readonly List<GameTriggerAction> _actions = [];
    private readonly Dictionary<string, GameTriggerVariable> _variables = new(StringComparer.Ordinal);

    /// <summary>sub_67DC60 + sub_67EAA0 (Init): the ID, the switches, the layer and the code name of the row.</summary>
    public GameTrigger(RefTrigger row, uint dwWorldLayer)
    {
        RefTriggerID = row.ID;
        IsActive = row.IsActive != 0;
        IsRepeat = row.IsRepeat != 0;
        WorldLayer = dwWorldLayer;
        CodeName = row.CodeName128;
    }

    /// <summary>m_nRefTriggerID.</summary>
    public int RefTriggerID { get; }
    /// <summary>m_dwIsActive: the trigger answers its events (SWITCH_TRIGGER turns it on / off).</summary>
    public bool IsActive { get; set; }
    /// <summary>m_dwIsRepeat: the trigger stays active after its actions ran.</summary>
    public bool IsRepeat { get; }
    /// <summary>m_dwWorldLayer: the layer of the trigger (GameWorld_MakeKey).</summary>
    public uint WorldLayer { get; }
    /// <summary>m_strCodeName.</summary>
    public string CodeName { get; }
    /// <summary>m_Events: the events of the trigger.</summary>
    public IReadOnlyList<GameTriggerEvent> Events => _events;
    /// <summary>m_Conditions: the conditions in Sequence order.</summary>
    public IReadOnlyList<GameTriggerCondition> Conditions => _conditions;
    /// <summary>m_Actions: the actions in binding order.</summary>
    public IReadOnlyList<GameTriggerAction> Actions => _actions;
    /// <summary>m_mapVariable: the "Trigger" variables by code name.</summary>
    public IReadOnlyDictionary<string, GameTriggerVariable> Variables => _variables;

    /// <summary>sub_67EAF0: the variable of the code name, null for none.</summary>
    public GameTriggerVariable? FindVariable(string name) => _variables.GetValueOrDefault(name);

    /// <summary>
    /// sub_67E6D0 (Load): the events (sub_67E740), the conditions (sub_67E860), the actions
    /// (sub_67E940) and the "Trigger" variables of the row; any failure asserts (false). Only
    /// then are the events registered into the layer's event map, in binding order.
    /// </summary>
    public bool Load(TriggerLoadContext ctx, SortedDictionary<uint, List<GameTriggerEvent>> eventMap)
    {
        if (RefTriggerID == 0 || !LoadEvents(ctx) || !LoadConditions(ctx) || !LoadActions(ctx)
            || !GameTriggerVariable.LoadVariables(ctx.RefData, RefTriggerID, _variables, "Trigger"))
        {
            Diagnostics.AssertFail("CGameTrigger::Load " + RefTriggerID);
            return false;
        }
        foreach (GameTriggerEvent ev in _events)
        {
            // sub_67E530 (CGameTriggerEvent::Register): the multimap by the type bytes.
            if (!eventMap.TryGetValue(ev.TypeKey, out List<GameTriggerEvent>? list))
                eventMap.Add(ev.TypeKey, list = []);
            list.Add(ev);
        }
        return true;
    }

    private bool LoadEvents(TriggerLoadContext ctx)
    {
        foreach (RefTriggerBind bind in ctx.RefData.TriggerBindEvent[RefTriggerID])
        {
            GameTriggerEvent? ev = GameTriggerEvent.Create(ctx, ctx.RefData.TriggerEvents.GetValueOrDefault(bind.ID2), this);
            if (ev == null)
                return false;
            _events.Add(ev);
        }
        return true;
    }

    private bool LoadConditions(TriggerLoadContext ctx)
    {
        foreach (RefTriggerBind bind in ctx.RefData.TriggerBindCondition[RefTriggerID])
        {
            GameTriggerCondition? condition = GameTriggerCondition.Create(ctx, ctx.RefData.TriggerConditions.GetValueOrDefault(bind.ID2), this);
            if (condition == null)
                return false;
            AddCondition(condition);
        }
        return true;
    }

    // sub_691ED0: push_back, then list::sort by Sequence (stable).
    private void AddCondition(GameTriggerCondition condition)
    {
        _conditions.Add(condition);
        GameTriggerCondition[] sorted = [.. _conditions.OrderBy(static c => c.Sequence)];
        _conditions.Clear();
        _conditions.AddRange(sorted);
    }

    private bool LoadActions(TriggerLoadContext ctx)
    {
        foreach (RefTriggerBind bind in ctx.RefData.TriggerBindAction[RefTriggerID])
        {
            GameTriggerAction? action = GameTriggerAction.Create(ctx, ctx.RefData.TriggerActions.GetValueOrDefault(bind.ID2), this);
            if (action == null)
                return false;
            _actions.Add(action);
        }
        return true;
    }

    /// <summary>
    /// CGameTriggerConditionComposite::vf03: <see cref="GameTriggerCondition.ReturnTrue"/> without a
    /// condition; else each condition in order with the argument rewound, until one answers other
    /// than <see cref="GameTriggerCondition.Next"/>. Running off the end asserts (RETURN_FALSE).
    /// </summary>
    public uint TestConditions(Game game, uint dwType, GameEventArg arg)
    {
        if (_conditions.Count == 0)
            return GameTriggerCondition.ReturnTrue;
        foreach (GameTriggerCondition condition in _conditions)
        {
            arg.Rewind();
            uint dwResult = condition.Test(game, dwType, arg);
            if (dwResult != GameTriggerCondition.Next)
                return dwResult;
        }
        Diagnostics.AssertFail("CGameTriggerConditionComposite::Test: no result");
        return GameTriggerCondition.ReturnFalse;
    }

    /// <summary>
    /// sub_67EA80 / CGameTriggerActionComposite::vf03: every action with the argument rewound; the
    /// action count (0 without one).
    /// </summary>
    public int RunActions(Game game, uint dwType, GameEventArg arg)
    {
        foreach (GameTriggerAction action in _actions)
        {
            arg.Rewind();
            action.Execute(game, dwType, arg);
        }
        return _actions.Count;
    }

    /// <summary>
    /// sub_67EA20 (OnEvent): an active trigger whose conditions answer RETURN_TRUE runs its
    /// actions; a trigger that does not repeat is switched off then.
    /// </summary>
    public void OnEvent(Game game, uint dwType, GameEventArg arg)
    {
        if (IsActive && TestConditions(game, dwType, arg) == GameTriggerCondition.ReturnTrue)
        {
            RunActions(game, dwType, arg);
            if (!IsRepeat)
                IsActive = false;
        }
    }

    /// <summary>
    /// sub_67EBD0 (LoadTriggers): the triggers bound to the world of <paramref name="dwWorldLayer"/>
    /// through its categories, each loaded once (several categories may bind one trigger) into the
    /// map by ID with its events in <paramref name="eventMap"/>. A bound trigger without its row
    /// asserts (false); a trigger that fails to load ends the load (false).
    /// </summary>
    public static bool LoadTriggers(TriggerLoadContext ctx, SortedDictionary<uint, GameTrigger> map, uint dwWorldLayer,
                                    SortedDictionary<uint, List<GameTriggerEvent>> eventMap)
    {
        ReferenceData refData = ctx.RefData;
        foreach (RefTriggerBind category in refData.GameWorldBindTriggerCategory[(ushort)dwWorldLayer])
        {
            foreach (RefTriggerBind bind in refData.TriggerCategoryBindTrigger[category.ID2])
            {
                if (refData.Triggers.GetValueOrDefault(bind.ID2) is not { } row)
                {
                    Diagnostics.AssertFail("CGameTrigger::LoadTriggers: no trigger " + bind.ID2);
                    return false;
                }
                if (map.ContainsKey(unchecked((uint)row.ID)))
                    continue;
                GameTrigger trigger = new(row, dwWorldLayer);
                if (!trigger.Load(ctx, eventMap))
                    return false;
                map.Add(unchecked((uint)trigger.RefTriggerID), trigger);
            }
        }
        return true;
    }

    /// <summary>
    /// sub_67E570 (FireEvents): every event of the type in the map, in order, with the argument
    /// rewound; each one hands the event to its trigger.
    /// </summary>
    public static void FireEvents(Game game, SortedDictionary<uint, List<GameTriggerEvent>> eventMap, uint dwType, GameEventArg arg)
    {
        if (!eventMap.TryGetValue(dwType, out List<GameTriggerEvent>? list))
            return;
        foreach (GameTriggerEvent ev in list.ToArray())
        {
            arg.Rewind();
            ev.OnEvent(game, dwType, arg);
        }
    }

    /// <summary>sub_67EED0 (FindByCodeName): the first trigger of the map (by ID) of the code name; null for none.</summary>
    public static GameTrigger? FindByCodeName(IEnumerable<GameTrigger> triggers, string name)
    {
        foreach (GameTrigger trigger in triggers)
        {
            if (TriggerText.Equals(trigger.CodeName, name))
                return trigger;
        }
        return null;
    }

    /// <inheritdoc/>
    public override string ToString() => $"{RefTriggerID} {CodeName}";
}
