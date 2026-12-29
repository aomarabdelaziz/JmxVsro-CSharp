using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Engine;

namespace JmxVsro.GameServer.Quests.Content;

/// <summary>
/// CQEVENT_GUIDE (QEVENT_GUIDE.h/.cpp; vftable 0xB2DA14, 20 slots, 0x34 bytes; the global
/// g_QEVENT_GUIDE 0xD2EB44, dynamic initializer sub_88B000): a CQuestBase whose quest data only
/// holds the event guide bits of the player (CGObjPC reads the quest data of "QEVENT_GUIDE").
/// Slots 2 and 4 are empty; 3 closes the quest at once; 17 looks the quest ID up.
/// </summary>
public sealed class QuestEventGuide() : QuestObject(PlayerCharacter.EventGuideQuest)
{
    /// <summary>+30 m_dw30 (not set by the constructor; the original object is a zero-initialised global).</summary>
    public uint Dw30;

    /// <summary>Slot 2 (nullsub_6 0x92F270; eax not set): 0.</summary>
    public override int RaiseEvent(Game game, GameObject? obj, int nEvent, int nKind, object? arg) => 0;

    /// <summary>Slot 3 (vf03 0x88B0A0): the quest status of the player set to 5 (UpdateQuestStatus 5, 1, 1); its result.</summary>
    public override int OnAccepted(Game game, PlayerCharacter pc) => pc.UpdateQuestStatus(game, ID, 5, true, true) ? 1 : 0;

    /// <summary>Slot 4 (nullsub_1 0x66B100; eax not set): 0.</summary>
    public override int Uninitialize(Game game) => 0;

    /// <summary>Slot 17 (vf17 0x88B070): the ID is the quest ID of the code name; 1 when it is not 0.</summary>
    public override int Initialize(Game game)
    {
        ID = game.Quests.Server.GetQuestIDByCodeName(CodeName);
        return ID != 0 ? 1 : 0;
    }
}
