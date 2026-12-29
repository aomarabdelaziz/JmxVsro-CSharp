using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;

namespace JmxVsro.GameServer.Quests.Content.Europe;

/// <summary>
/// The bodies of the C++ files of the class agent EUR (QNO_EU_ADVENTURER_1, CONS_*, FERRY2_1,
/// GENERAL_1, IVY_1, IVY_3, WITCH_1 / 1_1 .cpp) that quests of other files use.
/// </summary>
public static class SharedEUR
{
    /// <summary>
    /// sub_8BBBE0 (QuestMonsterTimeOut, C137; QNO_EU_IVY_3.cpp): slot 1 of QNO_EU_IVY_3::OnTimer,
    /// QNO_EU_GENERAL_2::OnTimer and QNO_CA_TREASURE_5::OnTimer (one body, identical code folding).
    /// {monster}: 2 without one; else the spawned monster dies (SetLifeState 3, 255, 0.0) and the
    /// handler unlinks itself. 0.
    /// </summary>
    /// <remarks>SetLifeState(3, 0xFF, 0) is SetLifeState(3) (the C# slot takes the state only).</remarks>
    public static int QuestMonsterTimeOut(GameEventHandler handler, GameEventArg arg)
    {
        object? mob = arg.ReadObject();
        if (mob == null)
            return 2;
        if (mob is CharacterObject character)
            character.SetLifeState(3);
        handler.Unlink();
        return 0;
    }
}

/// <summary>
/// The OnTimer handlers of QNO_EU_IVY_3 (vftable of QNO_EU_IVY_3::OnTimer), QNO_EU_GENERAL_2
/// (vftable 0xb340f4) and QNO_CA_TREASURE_5: a spawned monster's handler (kind 1, event 20, once
/// after the time the quest sets); slot 1 sub_8BBBE0 (<see cref="SharedEUR.QuestMonsterTimeOut"/>).
/// </summary>
public sealed class QuestMonsterTimeOutHandler : GameEventHandler
{
    /// <inheritdoc/>
    public override int Handle(GameEventArg arg) => SharedEUR.QuestMonsterTimeOut(this, arg);
}
