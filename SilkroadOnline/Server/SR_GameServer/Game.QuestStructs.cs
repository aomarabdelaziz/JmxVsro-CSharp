using JmxVsro.GameServer.Objects;
using JmxVsro.NavMesh;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer;

// The structures the quest scripts make (Quest::CGameServer::CreateNPCByCodeName, slot 32) and
// enter themselves (the death teleports of QuestTemplates.h).
public sealed partial class Game
{
    /// <summary>
    /// CGObjFactory::CreateNPC (GObj.cpp:130) of a _STRUCT record of <paramref name="refObj"/>
    /// (flag 1) in the world / layer <paramref name="dwWorldLayer"/> (the world in the low WORD):
    /// the object initialised, linked and added to the game, not in the world. Null for a TypeID
    /// that is not a structure or a failed Initialize.
    /// </summary>
    internal StructObject? CreateQuestStruct(RefObjCommon refObj, uint dwWorldLayer) =>
        CreateStructObject(refObj, unchecked((ushort)dwWorldLayer), (ushort)(dwWorldLayer >> 16), null);

    /// <summary>
    /// The entry of a structure made by <see cref="CreateQuestStruct"/> (its slot 172,
    /// CGObjStruct::vf172 0x52EF10: CGObj::EnterWorld in its world / layer at the place twice, flag
    /// 1; a structure that is not of TypeID 4-1-2-2 keeps the y of the place). On failure the
    /// caller's SetLifeState(3, 0xFF, 0) is the removal of the object here.
    /// </summary>
    /// <remarks>
    /// Deviation: the original leaves the structure in life state 3 for the game to drop; the C#
    /// structure has no life state setter, so it is removed at once (as <see cref="CreatePortal"/>).
    /// </remarks>
    internal bool EnterQuestStruct(StructObject obj, NavPlace place, float fAngle)
    {
        if (obj.Record.RefObj is { } refObj && EnterStruct(obj, refObj, place, fAngle))
            return true;
        RemoveObject(obj);
        return false;
    }
}
