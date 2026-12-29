using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Objects.Siege;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer;

/// <summary>
/// The siege objects and structures of the game (CGameWorld::CreateSpawnObject / vf07 for TypeID
/// 1-2-5 and CreateSpawnObject2 / vf08 for 1-2-4, CGObjFactory::CreateNPC of their records).
/// </summary>
public sealed partial class Game
{
    /// <summary>
    /// The siege path of CGameWorld::SpawnObject: CreateSpawnObject asserts without the record
    /// (null); CGObjFactory::CreateNPC makes the object of the TypeID with the record (a structure
    /// of an <see cref="InstanceSiegeFortressStruct"/>, an object of an
    /// <see cref="InstanceSiegeFortressObject"/>; another record asserts), gives it a game ID and
    /// initialises it; then the world entry at the place (reason 1), the tactics (with
    /// <paramref name="fRange"/>, CTactics::Init's last argument) and the update, as the other
    /// NPCs. Null when anything fails (the object is removed; the record stays the caller's).
    /// </summary>
    /// <remarks>
    /// The NPC base keeps an <see cref="InstanceCOS"/>: the object gets a shadow one of its
    /// reference (RefCharID = the record's RefObjID). The guild manager goes to the object for
    /// the owner guild's name of its spawn data.
    /// </remarks>
    private NpcObject? SpawnSiegeObject(ushort wWorldID, ushort wLayerID, RefObjChar refChar, RefTactics tactics,
                                        NavPlace place, float fAngle, InstanceChar? record, float fRange)
    {
        if (record == null)
        {
            Diagnostics.AssertFail("CGameWorld::CreateSpawnObject: no record");
            return null;
        }
        InstanceCOS shadow = new()
        {
            RefCharID = refChar.ID,
            HP = record.GetHP(),
        };
        shadow.ResolveRefObj(_services.RefData);
        NpcObject obj;
        if (RefTypeID.Is(refChar.TypeID, 1, 1, 2, 5) && record is InstanceSiegeFortressStruct structRecord)
        {
            obj = new SiegeStructObject(structRecord, shadow) { Guilds = Guilds };
        }
        else if (RefTypeID.Is(refChar.TypeID, 1, 1, 2, 4) && record is InstanceSiegeFortressObject objectRecord)
        {
            obj = new SiegeObject(objectRecord, shadow) { Guilds = Guilds };
        }
        else
        {
            Diagnostics.AssertFail("CGObjFactory::CreateNPC: the record of " + refChar.CodeName128);
            return null;
        }
        if (record.RefObj == null)
            record.ResolveRefObj(_services.RefData);
        uint dwGameID = ObjectIds.Allocate();
        if (!obj.Initialize(Map, dwGameID, wWorldID, wLayerID))
        {
            obj.Release(ObjectIds);
            return null;
        }
        _objects.TryAdd(dwGameID, obj);
        if (!obj.EnterWorld(wWorldID, wLayerID, place, place, fAngle, 1))
        {
            RemoveObject(obj);
            return null;
        }
        obj.TacticsRef = tactics;
        if (!AttachTactics(obj, null, tactics, place, fRange))
        {
            RemoveObject(obj);
            return null;
        }
        _npcs.Add(obj);
        return obj;
    }

    /// <summary>
    /// The spawn of a siege object or structure (CGameWorldMgr::SpawnMonster with no nest, no
    /// radius, kind 0, the record as its character data, Except_0 of the reference as the
    /// tactics' range and the unique notice flag; CSiegeFortressCommon::SpawnObjects passes the
    /// tactics of the reference, the query answers none: SiegeQuery_Spawn).
    /// </summary>
    public NpcObject? SpawnSiegeCharacter(NavPlace place, ushort wWorldID, ushort wLayerID, RefObjChar refChar, RefTactics? tactics,
                                          float fAngle, InstanceChar record)
    {
        float fExcept = unchecked((uint)refChar.Except[0]);
        return SpawnMonster(place, wWorldID, wLayerID, refChar, null, tactics, fAngle, 0f, 0, out _, true,
                            null, null, record, fExcept);
    }
}
