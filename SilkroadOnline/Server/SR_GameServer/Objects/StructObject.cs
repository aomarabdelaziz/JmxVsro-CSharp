using JmxVsro.GameServer.Util;
using JmxVsro.GameServer.World;
using JmxVsro.NavMesh;
using JmxVsro.NavMesh.Zones;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.GameServer.Objects;

/// <summary>
/// A structure of the world (CGObjStruct, GObjStruct.cpp, TypeID 4-1: the teleport buildings and
/// gates of the regions; record CInstanceStruct of table 27 _STRUCT): its life state bytes, its
/// structure info (slots 300 .. 304) and its teleport interactions.
/// </summary>
/// <remarks>
/// The class link of the structures (CClassLink&lt;CGObjStruct&gt;, 0xC82608) is the game's list
/// (<see cref="Game.Structs"/>): a structure joins it in <see cref="Game.CreateStruct"/> after its
/// Initialize and leaves it when it is removed. The pool of the original is not kept.
/// </remarks>
public class StructObject : GameObject
{
    /// <summary>0x351E: a state change of a structure {DWORD game ID, BYTE kind, BYTE value}.</summary>
    public const ushort MsgStateChange = 0x351E;
    /// <summary>The kind of a life value change (slot 298 sends it).</summary>
    public const byte StateKindLifeValue = 16;
    /// <summary>The structure info kind whose name is sent (m_by15F 6).</summary>
    public const byte InfoKindName = 6;

    /// <summary>A structure of the record.</summary>
    public StructObject(InstanceStruct record)
    {
        Record = record;
    }

    /// <summary>m_pRecord: the _STRUCT record.</summary>
    public InstanceStruct Record { get; }

    /// <summary>+15C m_byLifeState (CGObj +0x30 points here): 1 after the spawn.</summary>
    public byte LifeState { get; private set; }
    /// <summary>+15D: the second life state byte (slot 232 reads it, slot 298 sets it).</summary>
    public byte LifeValue { get; private set; }
    /// <summary>+15E (slot 301).</summary>
    public byte Info15E { get; private set; }
    /// <summary>+15F (slot 302): 1 after a reset; 6 sends the name.</summary>
    public byte Info15F { get; private set; } = 1;
    /// <summary>+160 (slot 303).</summary>
    public uint Info160 { get; private set; }
    /// <summary>+164 (slot 304).</summary>
    public uint Info164 { get; private set; }
    /// <summary>+168 the name of the structure info.</summary>
    public string InfoName { get; private set; } = string.Empty;

    /// <summary>
    /// CGObjStruct::vf212 (0x52EDF0): CGObj's; the teleport flags of the reference object become
    /// available interactions (those not there yet).
    /// </summary>
    public virtual bool Initialize(GameMap map, uint dwGameID, ushort wWorldID, ushort wLayerID)
    {
        if (Record.RefObj is not { } refObj)
            return false;
        if (!Initialize(map, dwGameID, refObj, wWorldID, wLayerID))
            return false;
        foreach (byte byKind in refObj.TeleportFlags)
        {
            if (!HasInteraction(byKind))
                AddInteraction(byKind);
        }
        return true;
    }

    /// <summary>CGObj::SetSpawnLifeState (slot 226): life state 1.</summary>
    protected override void OnSpawn() => LifeState = 1;

    /// <summary>
    /// CGObjStruct::vf298 (0x52F0E0): a changed value is sent (0x351E kind 16) and kept
    /// (CGObj::vf298); an unchanged value does nothing.
    /// </summary>
    public void SetLifeValue(byte byValue)
    {
        if (byValue == LifeValue)
            return;
        SendStateChange(StateKindLifeValue, byValue);
        LifeValue = byValue;
    }

    /// <summary>CGObjStruct::vf305 (0x52F120): 0x351E {game ID, kind, value} to the players around.</summary>
    public void SendStateChange(byte byKind, byte byValue)
    {
        Msg msg = new(MsgStateChange);
        msg.WriteUInt32(GameID).WriteByte(byKind).WriteByte(byValue);
        SendToBlock(msg);
    }

    /// <summary>CGObjStruct::vf300 (0x52DAE0): the four values and the name.</summary>
    public void SetStructInfo(byte by15E, byte by15F, uint dw160, uint dw164, string name)
    {
        Info15E = by15E;
        Info15F = by15F;
        Info160 = dw160;
        Info164 = dw164;
        InfoName = name;
    }

    /// <summary>
    /// CGObjStruct::vf294 (0x52F000): the record (the reference object ID), the state (CGObj
    /// slot 293: the game ID, the region, the position and the packed angle), the two life state
    /// bytes and the structure info (kind 6: the name and +164; else +160 and +164).
    /// </summary>
    public override void WriteSpawn(SpawnWriter writer)
    {
        ByteStream stream = writer.BeginStream();
        WriteData(stream, 2);
        writer.EndStream();
    }

    /// <summary>The stream of <see cref="WriteSpawn"/> (CGObjStruct::WriteToStream).</summary>
    protected virtual void WriteData(ByteStream stream, int nMode)
    {
        Record.Write(stream, nMode);
        float fAngle = Angle;
        if (fAngle < 0f)
            fAngle = (float)(fAngle + 2.0 * Math.PI);
        stream.WriteDword(GameID).WriteWord(Place.Region.Value)
              .Write(Place.Position.X).Write(Place.Position.Y).Write(Place.Position.Z)
              .WriteWord(MoveInfo.PackAngle(fAngle));
        stream.WriteByte(LifeState).WriteByte(LifeValue);
        if (Info15F == InfoKindName)
        {
            stream.WriteByte(Info15E).WriteByte(InfoKindName);
            stream.WriteString(InfoName);
            stream.WriteDword(Info164);
        }
        else
        {
            stream.WriteByte(Info15E).WriteByte(Info15F).WriteDword(Info160).WriteDword(Info164);
        }
    }

    /// <summary>CGObjStruct::vf214 (0x52EDA0): CGObj's; the life state and the structure info reset.</summary>
    public override void Release(GameObjectIds ids, bool bClosing = false)
    {
        base.Release(ids, bClosing);
        LifeState = 0;
        LifeValue = 0;
        SetStructInfo(0, 1, 0, 0, string.Empty);
    }
}

/// <summary>
/// An event zone of a world layer (CGObjEventZone, GObjStruct.cpp, TypeID 4-2; STORE_EVENTZONE_DEFAULT):
/// the reference event zone it stands for and its state (1 closed, 2 open).
/// </summary>
public sealed class EventZoneObject : StructObject
{
    /// <summary>The states of a zone.</summary>
    public const int StateClosed = 1, StateOpen = 2;

    /// <summary>A zone object of the record.</summary>
    public EventZoneObject(InstanceStruct record)
        : base(record)
    {
    }

    /// <summary>+184 the zone reference (RefTeleportLinkedEvent: the reference zone).</summary>
    public RefEventZone? Zone { get; private set; }
    /// <summary>+188 the state: 1 after the reset.</summary>
    public int ZoneState { get; private set; } = StateClosed;

    /// <summary>CGObjEventZone::vf233 (0x52DEB0): the ID of the zone, 0 without one.</summary>
    public uint EventZoneID => Zone?.ID ?? 0;

    /// <summary>The structure Initialize without a zone asserts and fails (CGObjEventZone::vf212 needs the zone).</summary>
    public override bool Initialize(GameMap map, uint dwGameID, ushort wWorldID, ushort wLayerID)
    {
        Diagnostics.AssertFail("CGObjEventZone::Initialize: no zone");
        return false;
    }

    /// <summary>CGObjEventZone::vf212 (0x52DD40): the structure's, then state 1 and the zone (null asserted, false).</summary>
    public bool Initialize(GameMap map, uint dwGameID, ushort wWorldID, ushort wLayerID, RefEventZone? zone)
    {
        if (!base.Initialize(map, dwGameID, wWorldID, wLayerID))
            return false;
        ZoneState = StateClosed;
        Zone = zone;
        if (zone != null)
            return true;
        Diagnostics.AssertFail("CGObjEventZone::Initialize: no zone");
        return false;
    }

    /// <summary>
    /// CGObjEventZone::vf306 (0x52DE60, SetZoneState): 1 is the life value 0, 2 the life value 1
    /// (<see cref="StructObject.SetLifeValue"/>); another state is asserted.
    /// </summary>
    public void SetZoneState(int nState)
    {
        ZoneState = nState;
        if (nState == StateClosed)
            SetLifeValue(0);
        else if (nState == StateOpen)
            SetLifeValue(1);
        else
            Diagnostics.AssertFail("CGObjEventZone::SetZoneState: state " + nState);
    }

    /// <summary>CGObjEventZone::vf294 (0x52DE20): the structure's, the zone ID and the state as a BYTE.</summary>
    protected override void WriteData(ByteStream stream, int nMode)
    {
        base.WriteData(stream, nMode);
        stream.WriteDword(EventZoneID);
        stream.WriteByte(unchecked((byte)ZoneState));
    }

    /// <summary>CGObjEventZone::vf214 (0x52DD20): the structure's, the zone and the state reset.</summary>
    public override void Release(GameObjectIds ids, bool bClosing = false)
    {
        base.Release(ids, bClosing);
        Zone = null;
        ZoneState = StateClosed;
    }

    /// <summary>The place of the zone (EventZone_GetPlaceData: the navigation zone object's region, position and angle +0x1C).</summary>
    public static bool GetPlace(NavZone? zone, out NavPlace place, out float fAngle)
    {
        place = default;
        fAngle = 0f;
        if (zone == null)
            return false;
        place.Region = zone.Region;
        place.Position = zone.Position;
        fAngle = zone.Radius;
        return true;
    }
}
