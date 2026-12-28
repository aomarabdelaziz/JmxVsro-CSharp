using JmxVsro.GameServer.Ai;
using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.GameServer.World;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Triggers;

/// <summary>
/// CGameTriggerAction (GameTriggerAction.cpp): what a trigger does when its conditions answer
/// RETURN_TRUE. The argument starts with the world / layer DWORD and a second DWORD (a JID or
/// unused) for every action.
/// </summary>
/// <remarks>
/// The pools of the original are not kept. The Delay of the row is kept (+m_dwDelay) and not used,
/// as in the original.
/// </remarks>
public abstract class GameTriggerAction : GameTriggerCommon
{
    private Dictionary<string, GameTriggerParam> _params = new(StringComparer.Ordinal);

    /// <summary>m_dwDelay: the Delay of the row (unused by the original).</summary>
    public int Delay { get; private set; }
    /// <summary>The parameter group (ParamGroupCodeName128).</summary>
    public string ParamGroup { get; private set; } = string.Empty;
    /// <summary>m_pTrigger: the trigger of the action (set once the parameters loaded).</summary>
    public GameTrigger? Trigger { get; private set; }
    /// <summary>m_mapParam: the parameters of the group by name.</summary>
    public IReadOnlyDictionary<string, GameTriggerParam> Params => _params;

    /// <summary>The parameter of the name, null without one.</summary>
    protected GameTriggerParam? Param(string name) => _params.GetValueOrDefault(name);

    /// <summary>The action (slot 3) for the event type and its argument (rewound by the caller).</summary>
    public abstract int Execute(Game game, uint dwType, GameEventArg arg);

    /// <summary>
    /// CGameTriggerAction::vf05: the common row, the Delay, the parameter group and its parameters
    /// (TriggerActionParams); then the trigger is kept.
    /// </summary>
    protected virtual bool Init(TriggerLoadContext ctx, RefTriggerAction row, GameTrigger trigger)
    {
        if (!SetFromRef(ctx.RefData.TriggerCommons.GetValueOrDefault(row.RefTriggerCommonID)))
            return false;
        Delay = row.Delay;
        ParamGroup = row.ParamGroupCodeName128;
        _params = GameTriggerParam.Load(ctx.RefData.TriggerActionParams, row.ParamGroupCodeName128);
        Trigger = trigger;
        return true;
    }

    /// <summary>
    /// sub_6857D0 (Create): the leaf of the common row's TID1 3 / TID2 / TID3 (1-1
    /// MONSTER_LOAD_MONSTER, 1-2 MONSTER_ACTIVE_NEST, 2-1 CREATEOBJECT_STRUCT, 2-2
    /// CREATEOBJECT_TELEPORT, 3-1 SWITCH_EVENTZONE, 3-2 SWITCH_TRIGGER, 3-3 SWITCH_TELEPORT, 4-1
    /// MESSAGE_NOTIFY_WINDOW, 4-2 MESSAGE_SYSTEM_WINDOW, 5-1 VARIABLE_VALUE, 5-2 VARIABLE_ADDITION,
    /// 5-3 VARIABLE_SUBTRACTION), set up for the trigger. Null without the row; another kind
    /// asserts (null); a failed set-up gives null.
    /// </summary>
    /// <remarks>The original reads the common row without a NULL test; a missing row asserts here.</remarks>
    public static GameTriggerAction? Create(TriggerLoadContext ctx, RefTriggerAction? row, GameTrigger? trigger)
    {
        if (row == null || trigger == null)
            return null;
        RefTriggerCommon? common = ctx.RefData.TriggerCommons.GetValueOrDefault(row.RefTriggerCommonID);
        GameTriggerAction? action = null;
        if (common != null && (byte)common.TID1 == 3)
        {
            action = ((byte)common.TID2, (byte)common.TID3) switch
            {
                (1, 1) => new GameTriggerActionMonsterLoadMonster(),
                (1, 2) => new GameTriggerActionMonsterActiveNest(),
                (2, 1) => new GameTriggerActionCreateObjectStruct(),
                (2, 2) => new GameTriggerActionCreateObjectTeleport(),
                (3, 1) => new GameTriggerActionSwitchEventZone(),
                (3, 2) => new GameTriggerActionSwitchTrigger(),
                (3, 3) => new GameTriggerActionSwitchTeleport(),
                (4, 1) => new GameTriggerActionMessageWindow(1),
                (4, 2) => new GameTriggerActionMessageWindow(2),
                (5, 1) => new GameTriggerActionVariable(GameTriggerVariableOp.Value),
                (5, 2) => new GameTriggerActionVariable(GameTriggerVariableOp.Addition),
                (5, 3) => new GameTriggerActionVariable(GameTriggerVariableOp.Subtraction),
                _ => null,
            };
        }
        if (action == null)
        {
            Diagnostics.AssertFail("CGameTriggerAction::Create: unknown action " + row.RefTriggerCommonID);
            return null;
        }
        return action.Init(ctx, row, trigger) ? action : null;
    }

    /// <summary>The MAKELONG(1, 1) the readers of the world / layer DWORD start with.</summary>
    protected const uint DefaultWorldLayer = 0x00010001;

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> s_noted = new(StringComparer.Ordinal);

    /// <summary>The "Not ported yet" log of an action's part, once per process for each text.</summary>
    protected static void NoteNotPorted(string text)
    {
        if (s_noted.TryAdd(text, true))
            Diagnostics.Log(LogFlags.Notify, "Not ported yet: " + text);
    }
}

/// <summary>
/// CGameTriggerAction_MONSTER_LOAD_MONSTER (3-1-1): with the chance FLOAT_INPUT, NUM_INPUT_2
/// monsters of MONSTER_SELECT (the spawn flags NUM_INPUT_1) around the players of
/// TARGET_PLAYER_INS_SELECT, within 300.
/// </summary>
public sealed class GameTriggerActionMonsterLoadMonster : GameTriggerAction
{
    /// <summary>m_byFlags (NUM_INPUT_1).</summary>
    public byte Flags { get; private set; }
    /// <summary>m_strMonster (MONSTER_SELECT).</summary>
    public string Monster { get; private set; } = string.Empty;
    /// <summary>m_dwChance: FLOAT_INPUT * 1000000, at most 1000000.</summary>
    public uint Chance { get; private set; }
    /// <summary>m_strTarget (TARGET_PLAYER_INS_SELECT).</summary>
    public string Target { get; private set; } = string.Empty;
    /// <summary>m_nCount (NUM_INPUT_2).</summary>
    public int Count { get; private set; }

    /// <summary>vf05: the five parameters (a missing one or a wrong type fails).</summary>
    protected override bool Init(TriggerLoadContext ctx, RefTriggerAction row, GameTrigger trigger)
    {
        if (!base.Init(ctx, row, trigger))
            return false;
        GameTriggerParam? flags = Param("NUM_INPUT_1");
        GameTriggerParam? monster = Param("MONSTER_SELECT");
        GameTriggerParam? chance = Param("FLOAT_INPUT");
        GameTriggerParam? target = Param("TARGET_PLAYER_INS_SELECT");
        GameTriggerParam? count = Param("NUM_INPUT_2");
        if (flags == null || monster == null || chance == null || target == null || count == null)
            return false;
        if (!flags.GetInt(out int nFlags))
            return false;
        Flags = (byte)nFlags;
        if (!monster.GetString(out string monsterName))
            return false;
        Monster = monsterName;
        if (!chance.GetFloat(out float fChance))
            return false;
        // fistp of a truncating control word: the 64-bit value, its low DWORD (unsigned) capped.
        uint dwChance = unchecked((uint)(long)((double)fChance * 1000000.0));
        Chance = dwChance >= 1000000 ? 1000000u : dwChance;
        if (!target.GetString(out string targetText))
            return false;
        Target = targetText;
        if (!count.GetInt(out int nCount))
            return false;
        Count = nCount;
        return true;
    }

    /// <summary>
    /// vf03: the target mode (none: 0); the draw rand() | rand() &lt;&lt; 15; when the chance
    /// reaches draw % 1000000 + 1 the monsters spawn (a failure asserts).
    /// </summary>
    public override int Execute(Game game, uint dwType, GameEventArg arg)
    {
        uint dwWorldLayer = arg.ReadUInt32(DefaultWorldLayer);
        uint dwID = arg.ReadUInt32();
        int nMode = GameWorldManager.ToTargetMode(Target);
        if (nMode == 0)
            return 0;
        uint dwLow = (uint)Random.Shared.Next(0x8000);
        uint dwHigh = (uint)Random.Shared.Next(0x8000);
        uint dwDraw = dwLow | (dwHigh << 15);
        int nResult = (int)(dwDraw / 1000000);
        if (Chance >= dwDraw % 1000000 + 1)
        {
            nResult = game.Worlds.SpawnMonstersAroundUsers(game, nMode, dwID, Monster, Flags, (byte)Count, dwWorldLayer, 300.0f);
            if (nResult == 0)
            {
                Diagnostics.AssertFail("CGameTriggerAction_MONSTER_LOAD_MONSTER::Execute: spawn");
                return 0;
            }
        }
        return nResult;
    }
}

/// <summary>
/// CGameTriggerAction_MONSTER_ACTIVE_NEST (3-1-2): the nest of NEST_MONSTER_SELECT in the world
/// of the argument gets its no-respawn switch set in the layer of the argument.
/// </summary>
public sealed class GameTriggerActionMonsterActiveNest : GameTriggerAction
{
    /// <summary>m_dwNestID.</summary>
    public uint NestID { get; private set; }

    /// <summary>vf05: NEST_MONSTER_SELECT (missing: asserted; an INT32).</summary>
    protected override bool Init(TriggerLoadContext ctx, RefTriggerAction row, GameTrigger trigger)
    {
        if (!base.Init(ctx, row, trigger))
            return false;
        if (Param("NEST_MONSTER_SELECT") is not { } nest)
        {
            Diagnostics.AssertFail("CGameTriggerAction_MONSTER_ACTIVE_NEST::Init: NEST_MONSTER_SELECT");
            return false;
        }
        if (!nest.GetInt(out int nNestID))
            return false;
        NestID = unchecked((uint)nNestID);
        return true;
    }

    /// <summary>vf03: the nest, its hive, the world and the layer; the nest's slot gets NoRespawnType 1. 0.</summary>
    public override int Execute(Game game, uint dwType, GameEventArg arg)
    {
        uint dwWorldLayer = arg.ReadUInt32(DefaultWorldLayer);
        arg.ReadUInt32();
        ushort wWorldID = (ushort)dwWorldLayer;
        Nest? nest = game.AI.FindNestInWorld(wWorldID, NestID);
        if (nest == null)
            return 0;
        Hive? hive = game.AI.FindHive(wWorldID, nest.Ref.HiveID);
        if (hive == null)
            return 0;
        GameWorldLayer? layer = game.Worlds.FindWorld(wWorldID)?.GetLayer((ushort)(dwWorldLayer >> 16));
        if (layer == null)
            return 0;
        if (hive.Index >= layer.HiveSlots.Count || nest.Index >= layer.HiveSlots[hive.Index].Nests.Length)
        {
            // vector::at throws in the original.
            Diagnostics.AssertFail("CGameTriggerAction_MONSTER_ACTIVE_NEST::Execute: slot out of range");
            return 0;
        }
        layer.HiveSlots[hive.Index].Nests[nest.Index].NoRespawnType = true;
        return 0;
    }
}

/// <summary>CGameTriggerAction_CREATEOBJECT_STRUCT (3-2-1): the original only asserts.</summary>
public sealed class GameTriggerActionCreateObjectStruct : GameTriggerAction
{
    /// <summary>vf03 (0x699D80): an assert.</summary>
    public override int Execute(Game game, uint dwType, GameEventArg arg)
    {
        Diagnostics.AssertFail("CGameTriggerAction_CREATEOBJECT_STRUCT::Execute");
        return 0;
    }
}

/// <summary>
/// CGameTriggerAction_CREATEOBJECT_TELEPORT (3-2-2): a runtime teleport RUNTIME_POTAL_SELECT (the
/// original's spelling) at NUM_INPUT_1 / FLOAT_INPUT_1..3 to NUM_INPUT_2 / FLOAT_INPUT_4..6 of the
/// argument's layer (CGameWorldMgr::CreateTeleport).
/// </summary>
public sealed class GameTriggerActionCreateObjectTeleport : GameTriggerAction
{
    /// <summary>m_strCodeName.</summary>
    public string CodeName { get; private set; } = string.Empty;
    /// <summary>m_wRegionID.</summary>
    public ushort RegionID { get; private set; }
    /// <summary>m_fX / m_fY / m_fZ.</summary>
    public float X { get; private set; }
    /// <summary>m_fY.</summary>
    public float Y { get; private set; }
    /// <summary>m_fZ.</summary>
    public float Z { get; private set; }
    /// <summary>m_wDestRegionID.</summary>
    public ushort DestRegionID { get; private set; }
    /// <summary>m_fDestX.</summary>
    public float DestX { get; private set; }
    /// <summary>m_fDestY.</summary>
    public float DestY { get; private set; }
    /// <summary>m_fDestZ.</summary>
    public float DestZ { get; private set; }

    /// <summary>vf05: the nine parameters; a missing one or a wrong type fails (the members read so far stay).</summary>
    protected override bool Init(TriggerLoadContext ctx, RefTriggerAction row, GameTrigger trigger)
    {
        if (!base.Init(ctx, row, trigger))
            return false;
        GameTriggerParam? code = Param("RUNTIME_POTAL_SELECT");
        GameTriggerParam? region = Param("NUM_INPUT_1");
        GameTriggerParam? x = Param("FLOAT_INPUT_1");
        GameTriggerParam? y = Param("FLOAT_INPUT_2");
        GameTriggerParam? z = Param("FLOAT_INPUT_3");
        GameTriggerParam? destRegion = Param("NUM_INPUT_2");
        GameTriggerParam? destX = Param("FLOAT_INPUT_4");
        GameTriggerParam? destY = Param("FLOAT_INPUT_5");
        GameTriggerParam? destZ = Param("FLOAT_INPUT_6");
        if (code == null)
            return false;
        if (region == null || x == null || y == null || z == null || destRegion == null || destX == null || destY == null || destZ == null)
            return false;
        if (!code.GetString(out string codeName))
            return false;
        CodeName = codeName;
        if (!region.GetInt(out int nRegion))
            return false;
        RegionID = (ushort)nRegion;
        if (!x.GetFloat(out float fX))
            return false;
        X = fX;
        if (!y.GetFloat(out float fY))
            return false;
        Y = fY;
        if (!z.GetFloat(out float fZ))
            return false;
        Z = fZ;
        if (!destRegion.GetInt(out nRegion))
            return false;
        DestRegionID = (ushort)nRegion;
        if (!destX.GetFloat(out float fDestX))
            return false;
        DestX = fDestX;
        if (!destY.GetFloat(out float fDestY))
            return false;
        DestY = fDestY;
        if (!destZ.GetFloat(out float fDestZ))
            return false;
        DestZ = fDestZ;
        return true;
    }

    /// <summary>
    /// vf03: the world / layer and one more DWORD (not used) come from the argument; the gate is at
    /// the place (RegionID, X / Y / Z) of that world / layer, its one point (kind 2) is the place
    /// (DestRegionID, DestX / Y / Z) there, anybody may use it (GOBJ_SPAWN_NOT_IN_SET, empty set).
    /// A failed teleport (<see cref="Game.CreateTeleport"/>) asserts. 0 (the binary returns void).
    /// </summary>
    public override int Execute(Game game, uint dwType, GameEventArg arg)
    {
        uint dwWorldLayer = arg.ReadUInt32(DefaultWorldLayer);
        arg.ReadUInt32();
        var gate = new GameGate
        {
            Position = new System.Numerics.Vector3(X, Y, Z),
            WorldKey = dwWorldLayer,
            RegionID = RegionID,
        };
        gate.Info.Condition.Kind = SpawnCondition.NotInSet;
        gate.Info.Points.Add(GamePoint.Place(dwWorldLayer, DestRegionID, new System.Numerics.Vector3(DestX, DestY, DestZ)));
        if (game.CreateTeleport(CodeName, gate) == null)
            Diagnostics.AssertFail("CGameTriggerAction_CREATEOBJECT_TELEPORT::Execute: CreateTeleport");
        return 0;
    }
}

/// <summary>
/// CGameTriggerAction_SWITCH_EVENTZONE (3-3-1): the event zone object of EVENT_ZONE_SELECT in the
/// argument's layer is switched ON (state 2) or OFF (state 1) by ON_OFF_SWITCH.
/// </summary>
public sealed class GameTriggerActionSwitchEventZone : GameTriggerAction
{
    /// <summary>m_pZoneRef.</summary>
    public RefEventZone? Zone { get; private set; }
    /// <summary>m_strSwitch: "ON" or "OFF".</summary>
    public string Switch { get; private set; } = string.Empty;

    /// <summary>vf05: EVENT_ZONE_SELECT names a known zone, ON_OFF_SWITCH a STRING.</summary>
    protected override bool Init(TriggerLoadContext ctx, RefTriggerAction row, GameTrigger trigger)
    {
        if (!base.Init(ctx, row, trigger))
            return false;
        if (Param("EVENT_ZONE_SELECT") is not { } zone || Param("ON_OFF_SWITCH") is not { } sw)
            return false;
        if (!zone.GetString(out string zoneName))
            return false;
        Zone = ctx.RefData.FindEventZoneByName(zoneName);
        if (Zone == null)
            return false;
        if (!sw.GetString(out string text))
            return false;
        Switch = text;
        return true;
    }

    /// <summary>
    /// vf03: the event zone object of the argument's world / layer (<see cref="Game.FindListBObject"/>,
    /// asserted without one) gets CGObjEventZone::SetZoneState 2 for "ON", 1 for "OFF" (the case
    /// ignored, CompareStringA); another text asserts. 0: the original returns SetZoneState's
    /// result (vf298's, which nobody reads); the port returns 0.
    /// </summary>
    public override int Execute(Game game, uint dwType, GameEventArg arg)
    {
        uint dwWorldLayer = arg.ReadUInt32(DefaultWorldLayer);
        arg.ReadUInt32();
        if (game.FindListBObject(dwWorldLayer, unchecked((int)(Zone?.ID ?? 0))) is not { } zone)
        {
            Diagnostics.AssertFail("CGameTriggerAction_SWITCH_EVENTZONE::Execute: no event zone");
            return 0;
        }
        if (string.Equals(Switch, "ON", StringComparison.OrdinalIgnoreCase))
            zone.SetZoneState(EventZoneObject.StateOpen);
        else if (string.Equals(Switch, "OFF", StringComparison.OrdinalIgnoreCase))
            zone.SetZoneState(EventZoneObject.StateClosed);
        else
            Diagnostics.AssertFail("CGameTriggerAction_SWITCH_EVENTZONE::Execute: " + Switch);
        return 0;
    }
}

/// <summary>
/// CGameTriggerAction_SWITCH_TRIGGER (3-3-2): the trigger TRIGGER_SELECT of the argument's layer
/// is switched on or off by ON_OFF_SWITCH.
/// </summary>
public sealed class GameTriggerActionSwitchTrigger : GameTriggerAction
{
    /// <summary>m_dwTriggerID.</summary>
    public uint TriggerID { get; private set; }
    /// <summary>m_strSwitch.</summary>
    public string Switch { get; private set; } = string.Empty;

    /// <summary>vf05: TRIGGER_SELECT (an INT32) and ON_OFF_SWITCH (a STRING).</summary>
    protected override bool Init(TriggerLoadContext ctx, RefTriggerAction row, GameTrigger trigger)
    {
        if (!base.Init(ctx, row, trigger))
            return false;
        if (Param("TRIGGER_SELECT") is not { } id || Param("ON_OFF_SWITCH") is not { } sw || !id.GetInt(out int nTriggerID))
            return false;
        TriggerID = unchecked((uint)nTriggerID);
        if (!sw.GetString(out string text))
            return false;
        Switch = text;
        return true;
    }

    /// <summary>vf03: "ON" makes the trigger active, "OFF" inactive; no trigger or another text asserts.</summary>
    public override int Execute(Game game, uint dwType, GameEventArg arg)
    {
        uint dwWorldLayer = arg.ReadUInt32(DefaultWorldLayer);
        arg.ReadUInt32();
        GameTrigger? trigger = game.Worlds.FindTrigger(dwWorldLayer, TriggerID);
        if (trigger == null)
        {
            Diagnostics.AssertFail("CGameTriggerAction_SWITCH_TRIGGER::Execute: no trigger " + TriggerID);
            return 0;
        }
        if (TriggerText.Equals(Switch, "ON"))
        {
            trigger.IsActive = true;
            return 0;
        }
        if (TriggerText.Equals(Switch, "OFF"))
        {
            trigger.IsActive = false;
            return 0;
        }
        Diagnostics.AssertFail("CGameTriggerAction_SWITCH_TRIGGER::Execute: switch " + Switch);
        return 0;
    }
}

/// <summary>CGameTriggerAction_SWITCH_TELEPORT (3-3-3): the original only asserts.</summary>
public sealed class GameTriggerActionSwitchTeleport : GameTriggerAction
{
    /// <summary>vf03 (0x699D80): an assert.</summary>
    public override int Execute(Game game, uint dwType, GameEventArg arg)
    {
        Diagnostics.AssertFail("CGameTriggerAction_SWITCH_TELEPORT::Execute");
        return 0;
    }
}

/// <summary>
/// CGameTriggerAction_MESSAGE_NOTIFY_WINDOW (3-4-1, notice type 1) / _MESSAGE_SYSTEM_WINDOW (3-4-2,
/// notice type 2): the text STRING_INPUT to the players of TARGET_PLAYER_INS_SELECT in the
/// argument's layer (the second DWORD is the user of TARGET_PLAYER_EVENT_USER).
/// </summary>
public sealed class GameTriggerActionMessageWindow(byte byType) : GameTriggerAction
{
    /// <summary>The notice type: 1 the notify window, 2 the system window.</summary>
    public byte NoticeType { get; } = byType;
    /// <summary>m_strText.</summary>
    public string Text { get; private set; } = string.Empty;
    /// <summary>m_strTarget.</summary>
    public string Target { get; private set; } = string.Empty;

    /// <summary>vf05: STRING_INPUT and TARGET_PLAYER_INS_SELECT (STRINGs).</summary>
    protected override bool Init(TriggerLoadContext ctx, RefTriggerAction row, GameTrigger trigger)
    {
        if (!base.Init(ctx, row, trigger))
            return false;
        if (Param("STRING_INPUT") is not { } text || Param("TARGET_PLAYER_INS_SELECT") is not { } target)
            return false;
        if (!text.GetString(out string textValue))
            return false;
        Text = textValue;
        if (!target.GetString(out string targetValue))
            return false;
        Target = targetValue;
        return true;
    }

    /// <summary>vf03: <see cref="GameWorldManager.SendNoticeToUsers"/> with the mode of the target (none: 0).</summary>
    public override int Execute(Game game, uint dwType, GameEventArg arg)
    {
        uint dwWorldLayer = arg.ReadUInt32(DefaultWorldLayer);
        uint dwID = arg.ReadUInt32();
        int nMode = GameWorldManager.ToTargetMode(Target);
        if (nMode == 0)
            return 0;
        return game.Worlds.SendNoticeToUsers(dwWorldLayer, dwID, Text, nMode, NoticeType);
    }
}

/// <summary>The change a variable action makes.</summary>
public enum GameTriggerVariableOp
{
    /// <summary>VARIABLE_VALUE (3-5-1): =.</summary>
    Value,
    /// <summary>VARIABLE_ADDITION (3-5-2): +=.</summary>
    Addition,
    /// <summary>VARIABLE_SUBTRACTION (3-5-3): -=.</summary>
    Subtraction,
}

/// <summary>
/// CGameTriggerAction_VARIABLE_VALUE / _ADDITION / _SUBTRACTION (3-5-1 .. 3): the variable of
/// VARIABLE_SELECT (a _RefTriggerVariable row of the trigger, in its scope) gets NUM_INPUT
/// assigned, added or subtracted.
/// </summary>
public sealed class GameTriggerActionVariable(GameTriggerVariableOp op) : GameTriggerAction
{
    private ReferenceData? _refData;

    /// <summary>The change.</summary>
    public GameTriggerVariableOp Op { get; } = op;
    /// <summary>m_strVariable.</summary>
    public string Variable { get; private set; } = string.Empty;
    /// <summary>m_nValue.</summary>
    public int Value { get; private set; }

    /// <summary>vf05: VARIABLE_SELECT (a STRING) and NUM_INPUT (an INT32); anything else asserts.</summary>
    protected override bool Init(TriggerLoadContext ctx, RefTriggerAction row, GameTrigger trigger)
    {
        if (!base.Init(ctx, row, trigger))
            return false;
        _refData = ctx.RefData;
        if (Param("VARIABLE_SELECT") is { } variable && Param("NUM_INPUT") is { } value && variable.GetString(out string name))
        {
            Variable = name;
            if (!value.GetInt(out int nValue))
                return false;
            Value = nValue;
            return true;
        }
        Diagnostics.AssertFail("CGameTriggerAction_VARIABLE_*::Init");
        return false;
    }

    /// <summary>
    /// vf03: the row of the variable in the trigger's rows, then the variable of its scope in the
    /// trigger's layer (CGameWorldMgr::FindTriggerVariable); 0 without one, else 1 (the original
    /// returns the variable's pointer).
    /// </summary>
    public override int Execute(Game game, uint dwType, GameEventArg arg)
    {
        arg.ReadUInt32(DefaultWorldLayer);
        arg.ReadUInt32();
        if (Trigger == null)
            return 0;
        if (GameTriggerVariable.FindRow(_refData ?? game.RefData, Trigger.RefTriggerID, Variable) is not { } row)
            return 0;
        GameTriggerVariable? variable = game.Worlds.FindTriggerVariable(Trigger.WorldLayer, row.CodeName128, row.Type, unchecked((uint)Trigger.RefTriggerID));
        if (variable == null)
            return 0;
        variable.Value = Op switch
        {
            GameTriggerVariableOp.Addition => unchecked(variable.Value + Value),
            GameTriggerVariableOp.Subtraction => unchecked(variable.Value - Value),
            _ => Value,
        };
        return 1;
    }
}
