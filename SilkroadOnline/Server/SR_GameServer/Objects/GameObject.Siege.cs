using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Objects;

// The siege type predicates of a game object (GObj.h: CGObj::IsSiegeObject / IsSiegeStruct and
// their IsSiegeObjectTypeN / IsSiegeStructTypeN slots).
public abstract partial class GameObject
{
    /// <summary>CGObj::IsSiegeObject: TypeID 1-2-4 (a siege object, CGObjSiegeObject).</summary>
    public bool IsSiegeObject => RefTypeID.Is(TypeID, 1, 1, 2, 4);

    /// <summary>CGObj::IsSiegeStruct: TypeID 1-2-5 (a siege structure, CGObjSiegeStruct).</summary>
    public bool IsSiegeStruct => RefTypeID.Is(TypeID, 1, 1, 2, 5);

    /// <summary>CGObj::IsSiegeObjectType1 .. 4: TypeID 1-2-4-<paramref name="nType"/>.</summary>
    public bool IsSiegeObjectOfType(int nType) => RefTypeID.Is(TypeID, 1, 1, 2, 4, nType);

    /// <summary>CGObj::IsSiegeStructType1 .. 6: TypeID 1-2-5-<paramref name="nType"/>.</summary>
    public bool IsSiegeStructOfType(int nType) => RefTypeID.Is(TypeID, 1, 1, 2, 5, nType);
}
