using System.Numerics;
using JmxVsro.GameServer.Objects.Cos;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Objects;

/// <summary>
/// A point of a spawn description (GAME_POINT, GObj.h, 0x1C bytes): its kind (dw00: 0 the return
/// point of the object, 1 a teleport record, 2 a place), the record of kind 1 (dw04), the world /
/// instance DWORD of kind 2 (dw08), the region and the position.
/// </summary>
public struct GamePoint
{
    /// <summary>The kinds of a point.</summary>
    public const uint KindReturnPoint = 0, KindRecord = 1, KindPlace = 2;

    /// <summary>+00 the kind (0xFFFFFFFF after <see cref="InitTarget"/>).</summary>
    public uint Kind;
    /// <summary>+04 the point record of kind 1 (AJ_POINT_RECORD: the reference teleport).</summary>
    public RefTeleport? Record;
    /// <summary>+08 the world (low WORD) and instance (high WORD) of kind 2.</summary>
    public uint WorldKey;
    /// <summary>+0C the region of kind 2.</summary>
    public ushort RegionID;
    /// <summary>+10 the position of kind 2.</summary>
    public Vector3 Position;

    /// <summary>A point of kind 2: the world key, the region and the position.</summary>
    public static GamePoint Place(uint dwWorldKey, ushort wRegionID, Vector3 position) =>
        new() { Kind = KindPlace, WorldKey = dwWorldKey, RegionID = wRegionID, Position = position };

    /// <summary>sub_411290: kind -1, the rest 0.</summary>
    public void InitTarget() => this = new GamePoint { Kind = 0xFFFFFFFF };

    /// <summary>sub_4864B0: kind 0 always, 1 with a record, 2 with a region; another kind is not valid.</summary>
    public readonly bool IsValid() => Kind switch
    {
        KindReturnPoint => true,
        KindRecord => Record != null,
        KindPlace => RegionID != 0,
        _ => false,
    };

    /// <summary>
    /// sub_4864E0: the target of the point for <paramref name="obj"/>: kind 0 the teleport point of
    /// the object (CGObjChar::GetReturnPointA, its result not tested) and instance 1, kind 1 the
    /// point record (AJ_POINT_RECORD::Get48) and instance 1, kind 2 the point itself. Another kind
    /// asserts (false).
    /// </summary>
    /// <remarks>Kind 0 of an object that is not a player leaves the region and position 0 (the original calls the player's slot).</remarks>
    public readonly bool GetTarget(GameObject? obj, out uint dwWorldKey, out ushort wRegionID, out Vector3 position)
    {
        dwWorldKey = 0;
        wRegionID = 0;
        position = default;
        switch (Kind)
        {
            case KindReturnPoint:
            {
                ushort wWorld = 0;
                if (obj is PlayerCharacter pc)
                    pc.GetReturnPointA(out wRegionID, out position, out wWorld);
                dwWorldKey = (uint)wWorld | (1u << 16);
                return true;
            }
            case KindRecord:
                wRegionID = Record!.GenRegion?.RegionID ?? 0;
                position = new Vector3(Record.GenPosX, Record.GenPosY, Record.GenPosZ);
                dwWorldKey = (uint)Record.GenWorldID | (1u << 16);
                return true;
            case KindPlace:
                dwWorldKey = WorldKey;
                wRegionID = RegionID;
                position = Position;
                return true;
            default:
                Diagnostics.AssertFail("GAME_POINT::GetTarget: kind " + Kind);
                return false;
        }
    }
}

/// <summary>
/// The condition of a spawn description (GOBJ_SPAWN_X, GObj.h, 0x1C bytes): who may use the
/// spawned structure.
/// </summary>
public sealed class SpawnCondition
{
    /// <summary>GOBJ_SPAWN_*.</summary>
    public const int InSet = 0, NotInSet = 1, Trader = 2, Hunter = 3, Thief = 4, TraderThief = 5, ID = 6, Party = 7, Guild = 8;

    /// <summary>+04 GOBJ_SPAWN_*; -1 after a reset.</summary>
    public int Kind { get; set; } = -1;
    /// <summary>+08 the IDs of the kinds 0 / 1.</summary>
    public HashSet<uint> IDs { get; } = [];
    /// <summary>+14 the value of the kinds 6 .. 8.</summary>
    public uint Value { get; set; }
    /// <summary>+18 the callback that replaces the kind when set (the name of the description, the object).</summary>
    public Func<string, GameObject, bool>? CheckCallback { get; set; }

    /// <summary>sub_4869B0's part: kind -1, no callback, the set cleared, value 0.</summary>
    public void Reset()
    {
        Kind = -1;
        CheckCallback = null;
        IDs.Clear();
        Value = 0;
    }

    /// <summary>sub_486950: the copy of another condition.</summary>
    public void CopyFrom(SpawnCondition other)
    {
        Kind = other.Kind;
        CheckCallback = other.CheckCallback;
        IDs.Clear();
        IDs.UnionWith(other.IDs);
        Value = other.Value;
    }

    /// <summary>sub_486580: a callback or a kind up to 8; otherwise asserted, false.</summary>
    public bool IsValid()
    {
        if (CheckCallback != null || unchecked((uint)Kind) <= 8)
            return true;
        Diagnostics.AssertFail("GOBJ_SPAWN_X::IsValid: kind " + Kind);
        return false;
    }

    /// <summary>
    /// sub_4865A0: the object may use the structure: the callback with the name of
    /// <paramref name="strName"/>, else by the kind: 2 .. 5 the trijob type of a player (1 trader, 2
    /// hunter, 3 thief, 1 or 3), 6 the ID (slot 224) is the value, 7 the party, 8 the guild; 0 / 1
    /// the ID is (not) in the set.
    /// </summary>
    /// <remarks>
    /// The trijob kinds of an object that is not a player assert in the original (it reads the
    /// player's block of any object); here they answer false.
    /// </remarks>
    public bool Check(string strName, GameObject obj)
    {
        if (CheckCallback != null)
            return CheckCallback(strName, obj);
        if (!IsValid())
        {
            Diagnostics.AssertFail("GOBJ_SPAWN_X::Check: not valid");
            return false;
        }
        PlayerCharacter? pc = obj as PlayerCharacter;
        if (Kind is Trader or Hunter or Thief or TraderThief && pc == null)
        {
            Diagnostics.AssertFail("GOBJ_SPAWN_X::Check: no trijob block");
            return false;
        }
        switch (Kind)
        {
            case Trader:
                return pc!.TrijobJobType == 1;
            case Hunter:
                return pc!.TrijobJobType == 2;
            case Thief:
                return pc!.TrijobJobType == 3;
            case TraderThief:
                return pc!.TrijobJobType is 1 or 3;
            case ID:
                return GetID64Low(obj) == Value;
            case Party:
                return (pc?.PartyID ?? 0) == Value;
            case Guild:
                return (pc?.GuildID ?? 0) == Value;
            default:
                return IDs.Contains(GetID64Low(obj)) ? Kind == InSet : Kind != InSet;
        }
    }

    /// <summary>
    /// sub_486770 (CWicket::vf10): the value of the kinds 2 .. 8 taken from the object (-1 for the
    /// trijob kinds, the ID, the party, the guild); true when it is not 0. Without an object it is
    /// asserted (false). The other kinds keep the value.
    /// </summary>
    public bool SetValueFrom(GameObject? obj)
    {
        if (obj == null)
        {
            Diagnostics.AssertFail("GOBJ_SPAWN_X::SetValueFrom: no object");
            return false;
        }
        switch (Kind)
        {
            case Trader:
            case Hunter:
            case Thief:
            case TraderThief:
                Value = 0xFFFFFFFF;
                break;
            case ID:
                Value = GetID64Low(obj);
                break;
            case Party:
                Value = (obj as PlayerCharacter)?.PartyID ?? 0;
                break;
            case Guild:
                Value = (obj as PlayerCharacter)?.GuildID ?? 0;
                break;
        }
        return Value != 0;
    }

    /// <summary>sub_486800: the kinds 2 .. 8 as they are, 1 for the others.</summary>
    public int GetKind() => Kind is >= 2 and <= 8 ? Kind : 1;

    /// <summary>(DWORD)CGObj::GetID64 (slot 224): the CharID of a player, the COS ID of a COS, 0 for the others.</summary>
    public static uint GetID64Low(GameObject obj) => obj switch
    {
        PlayerCharacter pc => pc.CharID,
        CosObject cos => unchecked((uint)cos.ID64),
        _ => 0,
    };
}

/// <summary>
/// The description of a structure's custom teleport (GOBJ_SPAWN_INFO, GObj.h, 0x4C bytes; CGObj
/// +0xDC): its name, its target points and the condition of who may use it.
/// </summary>
public sealed class SpawnInfo
{
    private readonly List<GamePoint> _points = [];

    /// <summary>sub_411370: the members, then <see cref="Reset"/>.</summary>
    public SpawnInfo()
    {
        Reset();
    }

    /// <summary>+00 the name ("Nonamed" after a reset).</summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>+1C the points.</summary>
    public List<GamePoint> Points => _points;
    /// <summary>+2C the condition.</summary>
    public SpawnCondition Condition { get; } = new();
    /// <summary>+48 true after <see cref="Assign"/>.</summary>
    public bool IsSet { get; private set; }

    /// <summary>sub_4869B0: "Nonamed", no points, the condition reset, not set.</summary>
    public void Reset()
    {
        Name = "Nonamed";
        _points.Clear();
        Condition.Reset();
        IsSet = false;
    }

    /// <summary>sub_486860: a valid condition and at least one point, every point valid.</summary>
    public bool IsValid()
    {
        if (!Condition.IsValid())
            return false;
        if (_points.Count == 0)
            return false;
        foreach (GamePoint point in _points)
        {
            if (!point.IsValid())
                return false;
        }
        return true;
    }

    /// <summary>sub_486910: a valid source copied (name, points, condition), then set; false for an invalid one.</summary>
    public bool Assign(SpawnInfo source)
    {
        if (!source.IsValid())
            return false;
        Name = source.Name;
        _points.Clear();
        _points.AddRange(source._points);
        Condition.CopyFrom(source.Condition);
        IsSet = true;
        return true;
    }

    /// <summary>sub_486A10: the condition for the object; an unset description is asserted (false).</summary>
    public bool Check(GameObject obj)
    {
        if (!IsSet)
        {
            Diagnostics.AssertFail("GOBJ_SPAWN_INFO::Check: not set");
            return false;
        }
        return Condition.Check(Name, obj);
    }

    /// <summary>
    /// sub_486A40: the target of the point <paramref name="nIndex"/> for the object
    /// (<see cref="GamePoint.GetTarget"/>, its result not tested); false when unset (asserted), out
    /// of range or refused by the condition.
    /// </summary>
    public bool GetTarget(int nIndex, GameObject obj, out uint dwWorldKey, out ushort wRegionID, out Vector3 position)
    {
        dwWorldKey = 0;
        wRegionID = 0;
        position = default;
        if (!IsSet)
        {
            Diagnostics.AssertFail("GOBJ_SPAWN_INFO::GetTarget: not set");
            return false;
        }
        if (nIndex < 0 || nIndex >= _points.Count || !Condition.Check(Name, obj))
            return false;
        _points[nIndex].GetTarget(obj, out dwWorldKey, out wRegionID, out position);
        return true;
    }

    /// <summary>
    /// sub_486AC0: the description into the message: the point count, then per point its kind and
    /// the record code name (kind 1) or the region and the position as integers (kind 2); kind 1
    /// without a record and another kind assert (nothing written for them).
    /// </summary>
    public void Write(Msg msg)
    {
        msg.WriteByte(unchecked((byte)_points.Count));
        foreach (GamePoint point in _points)
        {
            switch (point.Kind)
            {
                case GamePoint.KindReturnPoint:
                    msg.WriteByte(0);
                    break;
                case GamePoint.KindRecord:
                    if (point.Record == null)
                    {
                        Diagnostics.AssertFail("GOBJ_SPAWN_INFO::Write: no record");
                        break;
                    }
                    msg.WriteByte(1);
                    msg.WriteString(point.Record.CodeName128);
                    break;
                case GamePoint.KindPlace:
                    msg.WriteByte(2);
                    msg.WriteUInt16(point.RegionID);
                    msg.WriteInt32((int)point.Position.X);
                    msg.WriteInt32((int)point.Position.Y);
                    msg.WriteInt32((int)point.Position.Z);
                    break;
                default:
                    Diagnostics.AssertFail("GOBJ_SPAWN_INFO::Write: kind " + point.Kind);
                    break;
            }
        }
    }
}

/// <summary>
/// A gate the game builds for an instance world (GAME_GATE, Game.h): the world / instance DWORD of
/// the gate (point.dw00), its region and position, and the description of its custom teleport.
/// </summary>
public sealed class GameGate
{
    /// <summary>The parameter names of the enter gate (ENTER_GATE_PARAMS; "TARGAET" as in the data).</summary>
    private static readonly string[] s_enterNames =
    [
        "ENTER_GATE_REGION", "ENTER_GATE_X", "ENTER_GATE_Y", "ENTER_GATE_Z",
        "ENTER_GATE_TARGAET_REGION", "ENTER_GATE_TARGAET_X", "ENTER_GATE_TARGAET_Y", "ENTER_GATE_TARGAET_Z",
    ];
    /// <summary>The parameter names of the leave gate (LEAVE_GATE_PARAMS).</summary>
    private static readonly string[] s_leaveNames =
    [
        "LEAVE_GATE_REGION", "LEAVE_GATE_X", "LEAVE_GATE_Y", "LEAVE_GATE_Z",
        "LEAVE_GATE_TARGAET_REGION", "LEAVE_GATE_TARGAET_X", "LEAVE_GATE_TARGAET_Y", "LEAVE_GATE_TARGAET_Z",
    ];

    /// <summary>point.dw00: the world (low WORD) and instance (high WORD) of the gate; 1 / 1 at first (sub_41A900).</summary>
    public uint WorldKey { get; set; } = 1u | (1u << 16);
    /// <summary>point.wRegionID.</summary>
    public ushort RegionID { get; set; }
    /// <summary>point.x / y / z.</summary>
    public Vector3 Position { get; set; }
    /// <summary>info: the custom teleport of the gate.</summary>
    public SpawnInfo Info { get; } = new();

    /// <summary>
    /// sub_41AF60 (ReadEnterGate): the ENTER_ gate parameters of the world's config group: the region
    /// (INT32, as a WORD) and position (FLOAT32) of this gate and of <paramref name="target"/>. False
    /// without the reference or at the first missing parameter.
    /// </summary>
    public bool ReadEnterGate(ReferenceData refData, ref GamePoint target, RefGameWorld? worldRef) =>
        ReadGate(refData, s_enterNames, ref target, worldRef);

    /// <summary>sub_41B0C0 (ReadLeaveGate): the LEAVE_ gate parameters, as <see cref="ReadEnterGate"/>.</summary>
    public bool ReadLeaveGate(ReferenceData refData, ref GamePoint target, RefGameWorld? worldRef) =>
        ReadGate(refData, s_leaveNames, ref target, worldRef);

    // The body of sub_41AF60 / sub_41B0C0 (ReadGate, Game.cpp).
    private bool ReadGate(ReferenceData refData, string[] names, ref GamePoint target, RefGameWorld? worldRef)
    {
        if (worldRef == null)
            return false;
        string group = worldRef.ConfigGroupCodeName128;
        if (refData.GetGameWorldParamInt(names[0], group) is not { } nRegion)
            return false;
        RegionID = unchecked((ushort)nRegion);
        if (!GetFloat(refData, names[1], group, out float fX) || !GetFloat(refData, names[2], group, out float fY)
            || !GetFloat(refData, names[3], group, out float fZ))
        {
            return false;
        }
        Position = new Vector3(fX, fY, fZ);
        if (refData.GetGameWorldParamInt(names[4], group) is not { } nTargetRegion)
            return false;
        target.RegionID = unchecked((ushort)nTargetRegion);
        if (!GetFloat(refData, names[5], group, out float fTX) || !GetFloat(refData, names[6], group, out float fTY)
            || !GetFloat(refData, names[7], group, out float fTZ))
        {
            return false;
        }
        target.Position = new Vector3(fTX, fTY, fTZ);
        return true;
    }

    // CReferenceData::GetParamFloat (sub_4252B0): the FLOAT32 parameter (atof) of the group.
    private static bool GetFloat(ReferenceData refData, string name, string group, out float fValue)
    {
        fValue = 0f;
        if (refData.FindGameWorldParam(group, name, "FLOAT32") is not { } value)
            return false;
        fValue = (float)Triggers.TriggerText.Atof(value);
        return true;
    }
}
