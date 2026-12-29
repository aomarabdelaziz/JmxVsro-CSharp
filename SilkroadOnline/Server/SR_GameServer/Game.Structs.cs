using System.Numerics;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.GameServer.World;
using JmxVsro.NavMesh;
using JmxVsro.NavMesh.Zones;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer;

/// <summary>
/// The structures of the world (CGObjStruct, CGObjEventZone): their creation (CGObjFactory::CreateNPC
/// of TypeID 4-1 / 4-2), the structures of the regions (CRegion::CreateRefNPCs), the event zone
/// objects of a layer (CGameWorldLayer::CreateEventZoneObjects), and the code name searches of the
/// class link (CGObjStruct::AttachTeleportByCodeName and its twins).
/// </summary>
public sealed partial class Game
{
    /// <summary>The reference object of an event zone object.</summary>
    public const string EventZoneCodeName = "STORE_EVENTZONE_DEFAULT";

    private readonly List<StructObject> _structs = [];

    /// <summary>CClassLink&lt;CGObjStruct&gt; (0xC82608): the structures in the order they were linked.</summary>
    public IReadOnlyList<StructObject> Structs => _structs;

    /// <summary>
    /// CGObjFactory::CreateNPC of a _STRUCT record (TypeID 4-1 <see cref="StructObject"/>, 4-2
    /// <see cref="EventZoneObject"/> with its zone) and CGObj::EnterWorld at the place (flag 1):
    /// a new game ID, the object added to the game, linked and in the world. Null for another
    /// TypeID, a failed Initialize (the game ID stays taken, as in the original) or a failed entry
    /// (the object removed). A structure that is not of TypeID 4-1-2-2 keeps the y of the place
    /// (CGObjStruct::vf172).
    /// </summary>
    public StructObject? CreateStruct(RefObjCommon refObj, ushort wWorldID, ushort wLayerID, NavPlace place, float fAngle,
                                      RefEventZone? zone = null)
    {
        StructObject? obj = CreateStructObject(refObj, wWorldID, wLayerID, zone);
        if (obj == null)
            return null;
        if (!EnterStruct(obj, refObj, place, fAngle))
        {
            Diagnostics.AssertFail("CGObjStruct::EnterWorld");
            RemoveObject(obj);
            return null;
        }
        return obj;
    }

    // CGObjFactory::CreateNPC of a _STRUCT record: the object initialised (slot 212), linked and
    // added to the game; null for another TypeID or a failed Initialize.
    internal StructObject? CreateStructObject(RefObjCommon refObj, ushort wWorldID, ushort wLayerID, RefEventZone? zone)
    {
        InstanceStruct record = new() { RefObjID = refObj.ID };
        if (record.RefObjID == 0)
            Diagnostics.AssertFail("CreateStruct: RefObjID 0");
        record.ResolveRefObj(_services.RefData);
        if (record.RefObj == null)
        {
            Diagnostics.Log(0x2000001, $"someone about to create unknown object [reference id: {record.RefObjID}]");
            return null;
        }
        StructObject obj;
        if (RefTypeID.Is(refObj.TypeID, 0, 4, 1))
            obj = new StructObject(record);
        else if (RefTypeID.Is(refObj.TypeID, 0, 4, 2))
            obj = new EventZoneObject(record);
        else
        {
            Diagnostics.AssertFail("CreateStruct: TypeID " + refObj.TypeID);
            return null;
        }
        uint dwGameID = ObjectIds.Allocate();
        bool bInit = obj is EventZoneObject eventZone
            ? eventZone.Initialize(Map, dwGameID, wWorldID, wLayerID, zone)
            : obj.Initialize(Map, dwGameID, wWorldID, wLayerID);
        if (!bInit)
            return null;
        _structs.Add(obj);
        _objects.TryAdd(dwGameID, obj);
        return obj;
    }

    // CGObjStruct::vf172 (0x52EF10): CGObj::EnterWorld at the place (flag 1); a structure that is
    // not of TypeID 4-1-2-2 keeps the y of the place.
    internal static bool EnterStruct(StructObject obj, RefObjCommon refObj, NavPlace place, float fAngle)
    {
        float fY = place.Position.Y;
        if (!obj.EnterWorld(obj.WorldID, obj.LayerID, place, place, fAngle, 1))
            return false;
        if (!RefTypeID.Is(refObj.TypeID, 0, 4, 1, 2, 2))
            obj.Place.Position = obj.Place.Position with { Y = fY };
        return true;
    }

    /// <summary>
    /// CMap::InitializeStructures / CWorldMap::InitializeStructures (0x531590): every active region
    /// of every world map (in world and region order) creates its structures
    /// (<see cref="CreateRegionStructs"/>; the result is not tested). Always true.
    /// </summary>
    internal bool InitializeStructures()
    {
        foreach (WorldMap worldMap in Map.WorldMaps.Values)
        {
            foreach (Region region in worldMap.Regions.Values)
            {
                if (region.IsActive)
                    CreateRegionStructs(region, worldMap.WorldID);
            }
        }
        return true;
    }

    /// <summary>
    /// CRegion::CreateRefNPCs (RgnTerrain.cpp:252; the terrain and dungeon regions, a proxy region
    /// has none): every structure of the reference region (RefRegionRow +0x90) is made in layer 0
    /// of the world at the position of its reference object (RegionID, OffsetX / Y / Z as shorts,
    /// Dir in degrees). False at the first that fails.
    /// </summary>
    public bool CreateRegionStructs(Region region, ushort wWorldID)
    {
        if (region.Kind == RegionKind.ProxyTerrain || region.Ref is not { } refRegion)
            return false;
        foreach (RefObjCommon refObj in refRegion.Structs)
        {
            NavPlace place = default;
            place.Region = new RegionId(refObj.Region?.RegionID ?? 0);
            place.Position = new Vector3(unchecked((short)refObj.OffsetX), unchecked((short)refObj.OffsetY), unchecked((short)refObj.OffsetZ));
            float fAngle = (float)(refObj.Dir * (Math.PI / 180.0));
            if (CreateStruct(refObj, wWorldID, 0, place, fAngle) == null)
                return false;
        }
        return true;
    }

    /// <summary>
    /// CGameWorldLayer::CreateEventZoneObjects (GameWorldLayer.cpp:100): a layer other than 0 gets
    /// an event zone object (<see cref="CreateEventZoneObject"/>) for every "OBJECT" event zone of
    /// every region of its world's map; one that fails is asserted.
    /// </summary>
    public void CreateEventZoneObjects(GameWorld world, ushort wLayerID)
    {
        if (wLayerID == 0 || world.WorldMap is not { } worldMap)
            return;
        foreach (Region region in worldMap.Regions.Values)
        {
            if (!Map.RegionEventZones.TryGetValue(region.RegionID, out List<RefEventZone>? zones))
                continue;
            foreach (RefEventZone zone in zones.ToArray())
            {
                if (CreateEventZoneObject(world.ID, wLayerID, zone) == null)
                    Diagnostics.AssertFail("CreateEventZoneObjects: " + zone.CodeName128);
            }
        }
    }

    /// <summary>
    /// CGameWorldLayer::CreateEventZoneObject (GameWorldLayer.cpp:48): a zone with its zone object
    /// in a layer other than 0 gets a STORE_EVENTZONE_DEFAULT (TypeID 4-2) object at the zone
    /// object's place and angle. Null when one of them is missing or it fails.
    /// </summary>
    public EventZoneObject? CreateEventZoneObject(ushort wWorldID, ushort wLayerID, RefEventZone zone)
    {
        if (wLayerID == 0 || Map.EventZoneObjects.GetValueOrDefault(zone.ID) is not { } navZone)
            return null;
        if (_services.RefData.FindRefObjByCodeName(EventZoneCodeName) is not { } refObj)
            return null;
        if (!RefTypeID.Is(refObj.TypeID, 0, 4, 2))
            return null;
        EventZoneObject.GetPlace(navZone, out NavPlace place, out float fAngle);
        return CreateStruct(refObj, wWorldID, wLayerID, place, fAngle, zone) as EventZoneObject;
    }

    /// <summary>
    /// The search of the class link (sub_605B10 / sub_605C60 / sub_64A600 / sub_64A890): the first
    /// structure whose world and layer (slot 5 as a DWORD) are <paramref name="dwWorldKey"/> and
    /// whose code name is <paramref name="strCodeName"/> (the case ignored), null without one.
    /// </summary>
    public StructObject? FindStructByCodeName(uint dwWorldKey, string strCodeName)
    {
        foreach (StructObject obj in _structs)
        {
            if (!obj.IsStruct)
                continue;
            if ((obj.WorldID | ((uint)obj.LayerID << 16)) != dwWorldKey)
                continue;
            if (string.Equals(obj.Ref?.CodeName128, strCodeName, StringComparison.OrdinalIgnoreCase))
                return obj;
        }
        return null;
    }

    /// <summary>
    /// CTriggeredPortalSpawner::CreatePortal (sub_6435F0): a structure of "INS_QUEST_TELEPORT" (a
    /// _STRUCT record, CGObjFactory::CreateNPC flag 1) enters <paramref name="dwWorldLayer"/> at the
    /// place (the same place twice, a random angle, flag 1) and gets the custom teleport of one
    /// point (kind 2) at the target place of <paramref name="dwTargetWorldLayer"/>, anybody may use
    /// it (GOBJ_SPAWN_NOT_IN_SET). Null (the object removed) when the entry or the attach fails, or
    /// without the reference object. The shard DB table 0x1B test of the original has no
    /// counterpart (the record is made directly).
    /// </summary>
    public StructObject? CreatePortal(uint dwWorldLayer, ushort wRegionID, Vector3 position, uint dwTargetWorldLayer,
                                      ushort wTargetRegionID, Vector3 targetPosition)
    {
        if (_services.RefData.FindRefObjByCodeName("INS_QUEST_TELEPORT") is not { } refObj)
            return null;
        StructObject? obj = CreateStructObject(refObj, unchecked((ushort)dwWorldLayer), (ushort)(dwWorldLayer >> 16), null);
        if (obj == null)
            return null;
        NavPlace place = default;
        place.Region = new RegionId(wRegionID);
        place.Position = position;
        float fRand = (float)(Random.Shared.Next(0x8000) / 32767.0);
        float fAngle = (float)((fRand * 360.0 + 0.0) * (Math.PI / 180.0));
        if (!EnterStruct(obj, refObj, place, fAngle))
        {
            RemoveObject(obj);
            return null;
        }
        var info = new SpawnInfo();
        info.Condition.Kind = SpawnCondition.NotInSet;
        info.Points.Add(GamePoint.Place(dwTargetWorldLayer, wTargetRegionID, targetPosition));
        if (obj.AttachCustomTeleport(info) != 0)
            return obj;
        RemoveObject(obj);
        return null;
    }

    /// <summary>
    /// CGame::FindListBObject (Game.cpp): the first structure whose world and layer (slot 5 as a
    /// DWORD) are <paramref name="dwWorldKey"/> that is an event zone (4-2) of the zone
    /// <paramref name="nZoneID"/>; null for zone 0 or without one.
    /// </summary>
    public EventZoneObject? FindListBObject(uint dwWorldKey, int nZoneID)
    {
        if (nZoneID == 0)
            return null;
        foreach (StructObject obj in _structs)
        {
            if ((obj.WorldID | ((uint)obj.LayerID << 16)) == dwWorldKey && obj.IsEventZone &&
                obj is EventZoneObject zone && zone.EventZoneID == unchecked((uint)nZoneID))
                return zone;
        }
        return null;
    }

    /// <summary>
    /// CGObjStruct::AttachTeleportByCodeName (sub_605B10): the structure found gets the custom
    /// teleport of the description (its result); 1 when no structure matches.
    /// </summary>
    public int AttachTeleportByCodeName(uint dwWorldKey, string strCodeName, SpawnInfo info) =>
        FindStructByCodeName(dwWorldKey, strCodeName) is { } obj ? obj.AttachCustomTeleport(info) : 1;

    /// <summary>
    /// CGObjStruct::AttachTeleportByCodeNameRef (sub_64A600, the twin of RocTopManager.cpp and
    /// TJ_PenaltyKeeper.cpp): the same search; 0 when no structure matches.
    /// </summary>
    public int AttachTeleportByCodeNameRef(uint dwWorldKey, string strCodeName, SpawnInfo info) =>
        FindStructByCodeName(dwWorldKey, strCodeName) is { } obj ? obj.AttachCustomTeleport(info) : 0;

    /// <summary>CGObjStruct::DetachTeleportByCodeName (sub_64A890): the structure found loses its custom teleport; true when one was found.</summary>
    public bool DetachTeleportByCodeName(uint dwWorldKey, string strCodeName)
    {
        if (FindStructByCodeName(dwWorldKey, strCodeName) is not { } obj)
            return false;
        obj.DetachCustomTeleport();
        return true;
    }

    /// <summary>CGObjStruct::DetachTeleportByCodeNameAlways (sub_605C60): the same, true whether a structure was found or not.</summary>
    public bool DetachTeleportByCodeNameAlways(uint dwWorldKey, string strCodeName)
    {
        FindStructByCodeName(dwWorldKey, strCodeName)?.DetachCustomTeleport();
        return true;
    }
    /// <summary>
    /// CGameWorldMgr::CreateTeleport (sub_5F8D40): a structure of the code name in the gate's world /
    /// instance at the gate's place, facing rand() / 32767 * 360 degrees, given the gate's custom
    /// teleport. Null without the reference object or when the entry or the attach fails (the
    /// object removed).
    /// </summary>
    public StructObject? CreateTeleport(string codeName, GameGate gate) => SpawnGateStruct(codeName, gate, null);

    /// <summary>
    /// CGameWorldMgr::SpawnGateStruct (sub_5F8AA0): <see cref="CreateTeleport"/> whose structure first
    /// gets the structure info {<paramref name="byValue"/>, the condition's GetKind, its value,
    /// <paramref name="dwRefItemID"/>, the owner's name or "NoName"} (the item gates of a wicket).
    /// </summary>
    public StructObject? SpawnGateStruct(string codeName, GameGate gate, byte byValue, uint dwRefItemID, PlayerCharacter? owner) =>
        SpawnGateStruct(codeName, gate, (byValue, dwRefItemID, owner));

    private StructObject? SpawnGateStruct(string codeName, GameGate gate, (byte Value, uint RefItemID, PlayerCharacter? Owner)? info)
    {
        if (_services.RefData.FindRefObjByCodeName(codeName) is not { } refObj)
            return null;
        if (refObj.ID == 0)
            Diagnostics.AssertFail("CreateTeleport: RefObjID 0");
        float fRand = (float)(Random.Shared.Next(0x8000) / 32767.0);
        float fAngle = (float)((fRand * 360.0 + 0.0) * (Math.PI / 180.0));
        NavPlace place = default;
        place.Region = new RegionId(gate.RegionID);
        place.Position = gate.Position;
        StructObject? obj = CreateStructObject(refObj, unchecked((ushort)gate.WorldKey), (ushort)(gate.WorldKey >> 16), null);
        if (obj == null)
            return null;
        if (info is { } structInfo && obj.IsStruct)
            obj.SetStructInfo(structInfo.Value, unchecked((byte)gate.Info.Condition.GetKind()), gate.Info.Condition.Value,
                              structInfo.RefItemID, structInfo.Owner?.Name ?? "NoName");
        if (!EnterStruct(obj, refObj, place, fAngle) || obj.AttachCustomTeleport(gate.Info) == 0)
        {
            RemoveObject(obj);
            return null;
        }
        return obj;
    }
}
