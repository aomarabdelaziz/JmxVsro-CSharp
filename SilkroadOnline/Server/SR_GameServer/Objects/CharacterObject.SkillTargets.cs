using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Objects;

// The kinds of characters the skill engine sends the AI's damage event (ZoeZoeRnd.cpp:2254).
public abstract partial class CharacterObject
{
    // CGObj::IsSiegeObjectType1 / 3 / 4 (slots 242 / 245 / 243): TypeID 1 / 2 / 4 / 1, 3, 4.
    private bool IsSiegeObjectType(int nTID4) => RefTypeID.Is(TypeID, 1, 1, 2, 4, nTID4);

    /// <summary>
    /// CGObjChar::IsMercenarySiegeOrMonster (ZoeZoeRnd.cpp:2254): a mercenary, a siege object of
    /// type 1, 4 or 3, or a monster.
    /// </summary>
    public bool IsMercenarySiegeOrMonster =>
        IsMercenary || IsSiegeObjectType(1) || IsSiegeObjectType(4) || IsSiegeObjectType(3) || IsMonster;

    /// <summary>
    /// CGObjChar::IsAliveSiegeOrMonster (sub_589CC0): a living siege object of type 1, one of
    /// type 4 or 3, or a monster.
    /// </summary>
    public bool IsAliveSiegeOrMonster =>
        (LifeState == 1 && IsSiegeObjectType(1)) || IsSiegeObjectType(4) || IsSiegeObjectType(3) || IsMonster;
}
