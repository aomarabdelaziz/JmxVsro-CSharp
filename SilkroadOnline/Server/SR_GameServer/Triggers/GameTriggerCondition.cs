using JmxVsro.GameServer.Ai;
using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Util;
using JmxVsro.GameServer.World;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Triggers;

/// <summary>
/// CGameTriggerCondition (GameTriggerCondition.cpp, GameTriggerCondition_2.cpp): a test of a
/// trigger. Each answers its OnTrue or its OnFalse (<see cref="Next"/>, <see cref="ReturnTrue"/>,
/// <see cref="ReturnFalse"/>); the trigger runs its actions when the first answer other than
/// NEXT is RETURN_TRUE.
/// </summary>
/// <remarks>The pools of the original are not kept.</remarks>
public abstract class GameTriggerCondition : GameTriggerCommon
{
    /// <summary>GAME_TRIGGER_COND_NEXT: the next condition decides.</summary>
    public const uint Next = 1;
    /// <summary>GAME_TRIGGER_COND_RETURN_TRUE: the actions run.</summary>
    public const uint ReturnTrue = 2;
    /// <summary>GAME_TRIGGER_COND_RETURN_FALSE: the actions do not run.</summary>
    public const uint ReturnFalse = 3;

    private Dictionary<string, GameTriggerParam> _params = new(StringComparer.Ordinal);

    /// <summary>+40 m_wSequence: the order of the condition in its trigger.</summary>
    public ushort Sequence { get; private set; }
    /// <summary>+44 m_dwOnTrue.</summary>
    public uint OnTrue { get; private set; }
    /// <summary>+48 m_dwOnFalse.</summary>
    public uint OnFalse { get; private set; }
    /// <summary>The parameter group (ParamGroupCodeName128).</summary>
    public string ParamGroup { get; private set; } = string.Empty;
    /// <summary>m_pTrigger: the trigger of the condition.</summary>
    public GameTrigger? Trigger { get; private set; }
    /// <summary>m_mapParam: the parameters of the group by name.</summary>
    public IReadOnlyDictionary<string, GameTriggerParam> Params => _params;

    /// <summary>The parameter of the name, null without one (the map's operator[] of the original).</summary>
    protected GameTriggerParam? Param(string name) => _params.GetValueOrDefault(name);

    /// <summary>
    /// The test of the condition (slot 3) for the event type and its argument (rewound by the
    /// caller): <see cref="OnTrue"/> or <see cref="OnFalse"/>.
    /// </summary>
    public abstract uint Test(Game game, uint dwType, GameEventArg arg);

    /// <summary>
    /// CGameTriggerCondition::vf05: the common row, OnTrue then OnFalse ("NEXT", "RETURN_TRUE",
    /// "RETURN_FALSE"; another text asserts and fails, OnTrue stays set), the Sequence, the
    /// parameter group and its parameters (TriggerConditionParams).
    /// </summary>
    protected virtual bool Init(TriggerLoadContext ctx, RefTriggerCondition row, GameTrigger trigger)
    {
        if (!SetFromRef(ctx.RefData.TriggerCommons.GetValueOrDefault(row.RefTriggerCommonID)))
            return false;
        uint dwOnTrue = ParseResult(row.OnTrue);
        if (dwOnTrue == 0)
        {
            Diagnostics.AssertFail("CGameTriggerCondition::Init: OnTrue " + row.OnTrue);
            return false;
        }
        OnTrue = dwOnTrue;
        uint dwOnFalse = ParseResult(row.OnFalse);
        if (dwOnFalse == 0)
        {
            Diagnostics.AssertFail("CGameTriggerCondition::Init: OnFalse " + row.OnFalse);
            return false;
        }
        OnFalse = dwOnFalse;
        Sequence = unchecked((ushort)row.Sequence);
        ParamGroup = row.ParamGroupCodeName128;
        Trigger = trigger;
        _params = GameTriggerParam.Load(ctx.RefData.TriggerConditionParams, row.ParamGroupCodeName128);
        return true;
    }

    // TriggerCondition_ParseResult.
    private static uint ParseResult(string text)
    {
        if (TriggerText.Equals(text, "NEXT"))
            return Next;
        if (TriggerText.Equals(text, "RETURN_TRUE"))
            return ReturnTrue;
        if (TriggerText.Equals(text, "RETURN_FALSE"))
            return ReturnFalse;
        return 0;
    }

    /// <summary>
    /// sub_691C60 (Create): the leaf of the common row's TID1 2 / TID2 / TID3 (1-1
    /// POSITION_EVENTZONE_IN, 1-2 _OUT, 2-1 MONSTER_KILL, 2-2 MONSTER_HIVE_KILL, 2-3
    /// MONSTER_RARITY_KILL, 2-4 MONSTER_LEVEL_KILL, 3-1 VARIABLE_SINGLE, 4-1 USER_LEVEL), set up for
    /// the trigger. Null without the row; another kind asserts (null); a failed set-up gives null.
    /// </summary>
    /// <remarks>The original reads the common row without a NULL test; a missing row asserts here.</remarks>
    public static GameTriggerCondition? Create(TriggerLoadContext ctx, RefTriggerCondition? row, GameTrigger? trigger)
    {
        if (row == null || trigger == null)
            return null;
        RefTriggerCommon? common = ctx.RefData.TriggerCommons.GetValueOrDefault(row.RefTriggerCommonID);
        GameTriggerCondition? condition = null;
        if (common != null && (byte)common.TID1 == 2)
        {
            condition = ((byte)common.TID2, (byte)common.TID3) switch
            {
                (1, 1) => new GameTriggerConditionPositionEventZone(true),
                (1, 2) => new GameTriggerConditionPositionEventZone(false),
                (2, 1) => new GameTriggerConditionMonsterKill(),
                (2, 2) => new GameTriggerConditionMonsterHiveKill(),
                (2, 3) => new GameTriggerConditionMonsterRarityKill(),
                (2, 4) => new GameTriggerConditionMonsterLevelKill(),
                (3, 1) => new GameTriggerConditionVariableSingle(),
                (4, 1) => new GameTriggerConditionUserLevel(),
                _ => null,
            };
        }
        if (condition == null)
        {
            Diagnostics.AssertFail("CGameTriggerCondition::Create: unknown condition " + row.RefTriggerCommonID);
            return null;
        }
        return condition.Init(ctx, row, trigger) ? condition : null;
    }

    /// <summary>
    /// sub_691F50 + sub_6920B0: the signed compare of SIGN_SELECT ("SIGN_LEFT_BIG" &gt;,
    /// "SIGN_RIGHT_BIG" &lt;, "SIGN_EQUAL", "SIGN_NOT_EQUAL", "SIGN_LEFT_BIG_EQUAL" &gt;=,
    /// "SIGN_RIGHT_BIG_EQUAL" &lt;=); another sign asserts (twice, as the original) and fails.
    /// </summary>
    public static bool TestSign(string sign, int nLeft, int nRight)
    {
        if (TriggerText.Equals(sign, "SIGN_LEFT_BIG"))
            return nLeft > nRight;
        if (TriggerText.Equals(sign, "SIGN_RIGHT_BIG"))
            return nLeft < nRight;
        if (TriggerText.Equals(sign, "SIGN_EQUAL"))
            return nLeft == nRight;
        if (TriggerText.Equals(sign, "SIGN_NOT_EQUAL"))
            return nLeft != nRight;
        if (TriggerText.Equals(sign, "SIGN_LEFT_BIG_EQUAL"))
            return nLeft >= nRight;
        if (TriggerText.Equals(sign, "SIGN_RIGHT_BIG_EQUAL"))
            return nLeft <= nRight;
        Diagnostics.AssertFail("TriggerSign_GetKind: " + sign);
        Diagnostics.AssertFail("TriggerSign_Test: " + sign);
        return false;
    }

    /// <summary>The MAKELONG(1, 1) the readers of the world / layer DWORD start with.</summary>
    protected const uint DefaultWorldLayer = 0x00010001;
}

/// <summary>
/// CGameTriggerCondition_POSITION_EVENTZONE_IN (2-1-1) / _OUT (2-1-2): for the event 1-3-1, the
/// zone of EVENT_ZONE_SELECT is the zone of the argument {DWORD, DWORD, zone ID, BYTE flag} and the
/// flag is 1 (IN) / 0 (OUT).
/// </summary>
public sealed class GameTriggerConditionPositionEventZone(bool bIn) : GameTriggerCondition
{
    /// <summary>IN (true) or OUT (false).</summary>
    public bool In { get; } = bIn;
    /// <summary>m_pZoneRef: the zone (by EVENT_ZONE_SELECT).</summary>
    public RefEventZone? Zone { get; private set; }

    /// <summary>vf05 (0x6900D0 / 0x6903B0): EVENT_ZONE_SELECT (missing or not a STRING: asserted) names a known zone.</summary>
    protected override bool Init(TriggerLoadContext ctx, RefTriggerCondition row, GameTrigger trigger)
    {
        if (!base.Init(ctx, row, trigger))
            return false;
        if (Param("EVENT_ZONE_SELECT") is not { } param)
        {
            Diagnostics.AssertFail("TriggerCondition_FindZoneParam: no EVENT_ZONE_SELECT");
            return false;
        }
        if (!param.GetString(out string zone))
        {
            Diagnostics.AssertFail("TriggerCondition_FindZoneParam: EVENT_ZONE_SELECT type");
            return false;
        }
        Zone = ctx.RefData.FindEventZoneByName(zone);
        return Zone != null;
    }

    /// <summary>vf03 (0x690230 / 0x690510).</summary>
    public override uint Test(Game game, uint dwType, GameEventArg arg)
    {
        if (!IsType(dwType, 1, 3, 1))
            return OnFalse;
        uint dwValue = arg.ReadUInt32(DefaultWorldLayer);
        dwValue = arg.ReadUInt32(dwValue);
        uint dwZoneID = arg.ReadUInt32();
        byte byFlag = arg.ReadByte();
        if (Zone != null && Zone.ID == dwZoneID && byFlag == (In ? 1 : 0))
            return OnTrue;
        return OnFalse;
    }
}

/// <summary>
/// CGameTriggerCondition_MONSTER_KILL (2-2-1): for the event 1-4-1, the killed object (the third
/// DWORD, its game ID) is a monster of the reference of MONSTER_SELECT.
/// </summary>
public sealed class GameTriggerConditionMonsterKill : GameTriggerCondition
{
    /// <summary>m_dwRefObjID: the reference of MONSTER_SELECT.</summary>
    public int RefObjID { get; private set; }

    /// <summary>vf05: MONSTER_SELECT (missing or not a STRING: asserted) names a known object.</summary>
    /// <remarks>The binary runs the base's set-up twice; once here.</remarks>
    protected override bool Init(TriggerLoadContext ctx, RefTriggerCondition row, GameTrigger trigger)
    {
        if (!base.Init(ctx, row, trigger))
            return false;
        if (Param("MONSTER_SELECT") is not { } param)
        {
            Diagnostics.AssertFail("CGameTriggerCondition_MONSTER_KILL::Init: no MONSTER_SELECT");
            return false;
        }
        if (!param.GetString(out string codeName))
        {
            Diagnostics.AssertFail("CGameTriggerCondition_MONSTER_KILL::Init: MONSTER_SELECT type");
            return false;
        }
        if (ctx.RefData.FindRefObjByCodeName(codeName) is not { } refObj)
            return false;
        RefObjID = refObj.ID;
        return true;
    }

    /// <summary>vf03.</summary>
    public override uint Test(Game game, uint dwType, GameEventArg arg)
    {
        if (!IsType(dwType, 1, 4, 1))
            return OnFalse;
        arg.ReadUInt32(DefaultWorldLayer);
        arg.ReadUInt32();
        uint dwGameID = arg.ReadUInt32();
        arg.ReadByte();
        if (game.FindObject(dwGameID) is { IsMonster: true } obj && obj.Ref?.ID == RefObjID)
            return OnTrue;
        return OnFalse;
    }
}

/// <summary>
/// CGameTriggerCondition_MONSTER_HIVE_KILL (2-2-2): for the event 1-4-1, a monster of the hive of
/// HIVE_MONSTER_SELECT was killed: the kill counter of the hive in the layer (+0x34 of its slot)
/// goes up; RETURN its OnTrue once it reaches the hive's total of its nests' maxima.
/// </summary>
public sealed class GameTriggerConditionMonsterHiveKill : GameTriggerCondition
{
    /// <summary>m_dwHiveID.</summary>
    public uint HiveID { get; private set; }
    /// <summary>m_dwMaxCount: the hive's total at the last count.</summary>
    public uint MaxCount { get; private set; }

    /// <summary>vf05: HIVE_MONSTER_SELECT (an INT32; else asserted).</summary>
    protected override bool Init(TriggerLoadContext ctx, RefTriggerCondition row, GameTrigger trigger)
    {
        if (!base.Init(ctx, row, trigger))
            return false;
        if (Param("HIVE_MONSTER_SELECT") is not { } param || !param.GetInt(out int nHiveID))
        {
            Diagnostics.AssertFail("CGameTriggerCondition_MONSTER_HIVE_KILL::Init: HIVE_MONSTER_SELECT");
            return false;
        }
        HiveID = unchecked((uint)nHiveID);
        return true;
    }

    /// <summary>vf03.</summary>
    public override uint Test(Game game, uint dwType, GameEventArg arg)
    {
        if (!IsType(dwType, 1, 4, 1))
            return OnFalse;
        uint dwWorldLayer = arg.ReadUInt32(DefaultWorldLayer);
        arg.ReadUInt32();
        uint dwGameID = arg.ReadUInt32();
        if (game.FindObject(dwGameID) is not MonsterObject mob || mob.HiveID != HiveID)
            return OnFalse;
        ushort wWorldID = (ushort)dwWorldLayer;
        Hive? hive = game.AI.FindHive(wWorldID, HiveID);
        GameWorld? world = game.Worlds.FindWorld(wWorldID);
        if (hive == null || world == null)
            return OnFalse;
        GameWorldLayer? layer = world.GetLayer((ushort)(dwWorldLayer >> 16));
        if (layer == null || hive.Index >= layer.HiveSlots.Count)
            return OnFalse;
        MaxCount = hive.GetNestMaxTotalCount();
        HiveSlot slot = layer.HiveSlots[hive.Index];
        if (++slot.KillCount < MaxCount)
            return OnFalse;
        return OnTrue;
    }
}

/// <summary>
/// CGameTriggerCondition_MONSTER_RARITY_KILL (2-2-3): for the event 1-4-1, the class BYTE of the
/// argument is NUM_INPUT.
/// </summary>
public sealed class GameTriggerConditionMonsterRarityKill : GameTriggerCondition
{
    /// <summary>m_byRarity (0xFF before the set-up).</summary>
    public byte Rarity { get; private set; } = 0xFF;

    /// <summary>vf05: NUM_INPUT (an INT32; else asserted).</summary>
    protected override bool Init(TriggerLoadContext ctx, RefTriggerCondition row, GameTrigger trigger)
    {
        if (!base.Init(ctx, row, trigger))
            return false;
        if (Param("NUM_INPUT") is not { } param || !param.GetInt(out int nRarity))
        {
            Diagnostics.AssertFail("CGameTriggerCondition_MONSTER_RARITY_KILL::Init: NUM_INPUT");
            return false;
        }
        Rarity = (byte)nRarity;
        return true;
    }

    /// <summary>vf03: the BYTE after three DWORDs.</summary>
    public override uint Test(Game game, uint dwType, GameEventArg arg)
    {
        if (!IsType(dwType, 1, 4, 1))
            return OnFalse;
        uint dwValue = arg.ReadUInt32(0x00010001);
        dwValue = arg.ReadUInt32(dwValue);
        dwValue = arg.ReadUInt32(dwValue);
        Span<byte> by = stackalloc byte[1];
        if (arg.Read(by))
            dwValue = (dwValue & 0xFFFFFF00) | by[0];
        return Rarity == (byte)dwValue ? OnTrue : OnFalse;
    }
}

/// <summary>
/// CGameTriggerCondition_MONSTER_LEVEL_KILL (2-2-4): for the event 1-4-1, the killed monster's
/// level passes SIGN_SELECT against NUM_INPUT.
/// </summary>
public sealed class GameTriggerConditionMonsterLevelKill : GameTriggerCondition
{
    /// <summary>m_strSign.</summary>
    public string Sign { get; private set; } = string.Empty;
    /// <summary>m_byLevel (0xFF before the set-up).</summary>
    public byte Level { get; private set; } = 0xFF;

    /// <summary>vf05: SIGN_SELECT (a STRING, else 0 without an assert) and NUM_INPUT (an INT32); a missing one asserts.</summary>
    protected override bool Init(TriggerLoadContext ctx, RefTriggerCondition row, GameTrigger trigger)
    {
        if (!base.Init(ctx, row, trigger))
            return false;
        if (Param("SIGN_SELECT") is { } sign && Param("NUM_INPUT") is { } level)
        {
            if (!sign.GetString(out string text))
                return false;
            Sign = text;
            if (level.GetInt(out int nLevel))
            {
                Level = (byte)nLevel;
                return true;
            }
        }
        Diagnostics.AssertFail("CGameTriggerCondition_MONSTER_LEVEL_KILL::Init");
        return false;
    }

    /// <summary>vf03.</summary>
    public override uint Test(Game game, uint dwType, GameEventArg arg)
    {
        if (!IsType(dwType, 1, 4, 1))
            return OnFalse;
        arg.ReadUInt32(DefaultWorldLayer);
        arg.ReadUInt32();
        uint dwGameID = arg.ReadUInt32();
        arg.ReadByte();
        if (game.FindObject(dwGameID) is CharacterObject { IsMonster: true } mob && TestSign(Sign, mob.Level, Level))
            return OnTrue;
        return OnFalse;
    }
}

/// <summary>
/// CGameTriggerCondition_VARIABLE_SINGLE (2-3-1): the variable of VARIABLE_SELECT passes
/// SIGN_SELECT against NUM_INPUT. A "Gameworld" variable is bound at the set-up; a "Layer" /
/// "Trigger" one at the first test (the layer is still loading at the set-up).
/// </summary>
public sealed class GameTriggerConditionVariableSingle : GameTriggerCondition
{
    /// <summary>m_pVariable: the bound variable (null until bound).</summary>
    public GameTriggerVariable? Variable { get; private set; }
    /// <summary>m_strSign.</summary>
    public string Sign { get; private set; } = string.Empty;
    /// <summary>m_nValue.</summary>
    public int Value { get; private set; }

    private ReferenceData? _refData;

    /// <summary>
    /// vf05: VARIABLE_SELECT (a STRING; missing ones assert) names a variable row of the trigger;
    /// a "Gameworld" row must find its variable; another scope than "Layer" / "Trigger" fails.
    /// Then SIGN_SELECT and NUM_INPUT.
    /// </summary>
    protected override bool Init(TriggerLoadContext ctx, RefTriggerCondition row, GameTrigger trigger)
    {
        if (!base.Init(ctx, row, trigger))
            return false;
        _refData = ctx.RefData;
        GameTriggerParam? variable = Param("VARIABLE_SELECT");
        GameTriggerParam? sign = Param("SIGN_SELECT");
        GameTriggerParam? value = Param("NUM_INPUT");
        if (variable == null || sign == null || value == null)
        {
            Diagnostics.AssertFail("CGameTriggerCondition_VARIABLE_SINGLE::Init: parameters");
            return false;
        }
        if (!variable.GetString(out string name))
        {
            Diagnostics.AssertFail("CGameTriggerCondition_VARIABLE_SINGLE::Init: VARIABLE_SELECT type");
            return false;
        }
        if (GameTriggerVariable.FindRow(ctx.RefData, trigger.RefTriggerID, name) is not { } varRow)
            return false;
        Variable = null;
        if (TriggerText.Equals(varRow.Type, "Gameworld"))
        {
            Variable = ctx.Worlds?.FindTriggerVariable(trigger.WorldLayer, varRow.CodeName128, varRow.Type, unchecked((uint)trigger.RefTriggerID));
            if (Variable == null)
                return false;
        }
        else if (!TriggerText.Equals(varRow.Type, "Layer") && !TriggerText.Equals(varRow.Type, "Trigger"))
        {
            return false;
        }
        if (!sign.GetString(out string signText) || !value.GetInt(out int nValue))
            return false;
        Sign = signText;
        Value = nValue;
        return true;
    }

    /// <summary>vf03: two DWORDs of the argument (unused); the variable bound at the first test.</summary>
    public override uint Test(Game game, uint dwType, GameEventArg arg)
    {
        arg.ReadUInt32(DefaultWorldLayer);
        arg.ReadUInt32();
        if (Variable == null)
        {
            if (Param("VARIABLE_SELECT") is not { } param || !param.GetString(out string name) || Trigger == null)
                return OnFalse;
            if (GameTriggerVariable.FindRow(_refData ?? game.RefData, Trigger.RefTriggerID, name) is not { } row)
                return OnFalse;
            Variable = game.Worlds.FindTriggerVariable(Trigger.WorldLayer, row.CodeName128, row.Type, unchecked((uint)Trigger.RefTriggerID));
            if (Variable == null)
                return OnFalse;
        }
        return TestSign(Sign, Variable.Value, Value) ? OnTrue : OnFalse;
    }
}

/// <summary>
/// CGameTriggerCondition_USER_LEVEL (2-4-1): the level of the player of the argument's JID
/// {world / layer, JID} passes SIGN_SELECT against NUM_INPUT.
/// </summary>
public sealed class GameTriggerConditionUserLevel : GameTriggerCondition
{
    /// <summary>m_strSign.</summary>
    public string Sign { get; private set; } = string.Empty;
    /// <summary>m_nLevel.</summary>
    public int Level { get; private set; }

    /// <summary>vf05: SIGN_SELECT, NUM_INPUT (a missing one asserts; a wrong type fails).</summary>
    protected override bool Init(TriggerLoadContext ctx, RefTriggerCondition row, GameTrigger trigger)
    {
        if (!base.Init(ctx, row, trigger))
            return false;
        if (Param("SIGN_SELECT") is not { } sign || Param("NUM_INPUT") is not { } level)
        {
            Diagnostics.AssertFail("CGameTriggerCondition_USER_LEVEL::Init: parameters");
            return false;
        }
        if (!sign.GetString(out string text))
            return false;
        Sign = text;
        if (!level.GetInt(out int nLevel))
            return false;
        Level = nLevel;
        return true;
    }

    /// <summary>vf03.</summary>
    public override uint Test(Game game, uint dwType, GameEventArg arg)
    {
        arg.ReadUInt32(DefaultWorldLayer);
        uint dwJID = arg.ReadUInt32();
        if (game.FindPlayerByJID(dwJID) is { } player && TestSign(Sign, player.Level, Level))
            return OnTrue;
        return OnFalse;
    }
}
