using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Triggers;

/// <summary>
/// CGameTriggerEvent (GameTriggerEvent.cpp, GameTriggerEvent_WORLD_ENTRANCE.cpp): an event a
/// trigger waits for. The layer's event map holds it by its type bytes (<see cref="GameTriggerCommon.TypeKey"/>);
/// when the layer fires the type the event hands it to its trigger.
/// </summary>
/// <remarks>The pools of the original (CChunkAllocatorST, 500 per block) are not kept.</remarks>
public abstract class GameTriggerEvent : GameTriggerCommon
{
    /// <summary>m_pTrigger: the trigger of the event.</summary>
    public GameTrigger? Trigger { get; private set; }

    /// <summary>
    /// CGameTriggerEvent::vf05: the common row of the event's Value; the trigger is kept. False
    /// without the row or the trigger.
    /// </summary>
    protected virtual bool Init(TriggerLoadContext ctx, RefTriggerEvent? row, GameTrigger? trigger)
    {
        if (row == null || trigger == null)
            return false;
        if (!SetFromRef(ctx.RefData.TriggerCommons.GetValueOrDefault(row.Value)))
            return false;
        Trigger = trigger;
        return true;
    }

    /// <summary>
    /// sub_6999F0 (slot 3 of the five leaves): the trigger of the event (when set) gets the event.
    /// </summary>
    public virtual void OnEvent(Game game, uint dwType, GameEventArg arg) => Trigger?.OnEvent(game, dwType, arg);

    /// <summary>
    /// sub_699BC0 (Create): the leaf of the common row's TID1 1 / TID2 / TID3 (1-1 WORLD_CREATE,
    /// 1-2 WORLD_ENTRANCE, 2-1 SELECT_TALK_WINDOW, 3-1 POSITION_EVENTZONE, 4-1 MONSTER_KILL), set up
    /// for the trigger. A null row or trigger, or another kind, asserts (null); a failed set-up
    /// gives null.
    /// </summary>
    public static GameTriggerEvent? Create(TriggerLoadContext ctx, RefTriggerEvent? row, GameTrigger? trigger)
    {
        if (row == null || trigger == null)
        {
            Diagnostics.AssertFail("CGameTriggerEvent::Create: no row");
            return null;
        }
        RefTriggerCommon? common = ctx.RefData.TriggerCommons.GetValueOrDefault(row.Value);
        GameTriggerEvent? ev = null;
        if (common != null && (byte)common.TID1 == 1)
        {
            ev = ((byte)common.TID2, (byte)common.TID3) switch
            {
                (1, 1) => new GameTriggerEventWorldCreate(),
                (1, 2) => new GameTriggerEventWorldEntrance(),
                (2, 1) => new GameTriggerEventSelectTalkWindow(),
                (3, 1) => new GameTriggerEventPositionEventZone(),
                (4, 1) => new GameTriggerEventMonsterKill(),
                _ => null,
            };
        }
        if (ev == null)
        {
            Diagnostics.AssertFail("CGameTriggerEvent::Create: unknown event " + row.Value);
            return null;
        }
        return ev.Init(ctx, row, trigger) ? ev : null;
    }
}

/// <summary>CGameTriggerEvent_WORLD_CREATE (1-1-1): the layer was opened.</summary>
public sealed class GameTriggerEventWorldCreate : GameTriggerEvent;

/// <summary>CGameTriggerEvent_WORLD_ENTRANCE (1-1-2): a player entered the layer.</summary>
public sealed class GameTriggerEventWorldEntrance : GameTriggerEvent;

/// <summary>CGameTriggerEvent_SELECT_TALK_WINDOW (1-2-1).</summary>
public sealed class GameTriggerEventSelectTalkWindow : GameTriggerEvent;

/// <summary>CGameTriggerEvent_POSITION_EVENTZONE (1-3-1): a player entered or left an event zone.</summary>
public sealed class GameTriggerEventPositionEventZone : GameTriggerEvent;

/// <summary>CGameTriggerEvent_MONSTER_KILL (1-4-1): a player killed a monster.</summary>
public sealed class GameTriggerEventMonsterKill : GameTriggerEvent;
