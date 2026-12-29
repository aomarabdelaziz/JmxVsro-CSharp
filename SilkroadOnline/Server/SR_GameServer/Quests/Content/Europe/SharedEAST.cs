using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Basic;

namespace JmxVsro.GameServer.Quests.Content.Europe;

/// <summary>
/// The function bodies of the QNO_EU_EASTEU_*.cpp files that classes of other areas use (folded
/// slots of the binary).
/// </summary>
public static class SharedEAST
{
    /// <summary>
    /// CQNO_EU_EASTEU_5::SaveGameDayEvent05 (sub_8AEC40, C126 / C127; QNO_EU_EASTEU_12.cpp by address;
    /// slot 23 of CQNO_EU_EASTEU_5 / 11_1 / 14_1 / 17_1 / 19 and CQNO_CA_GORIA_6, CQNO_EU_GENERAL_1):
    /// a player (<paramref name="other"/>, pPlayer) with quest data gets the game day into m_w0C
    /// (saved); then CBasicQuest::OnEvent05 (<paramref name="baseOnEvent05"/>: pass
    /// <c>base.OnEvent05</c>) and its result.
    /// </summary>
    public static int SaveGameDayEvent05(Game game, BasicQuest quest, GameObject? obj, int nEvent, int nKind, object? other,
                                         QuestEventSlot baseOnEvent05)
    {
        if (other is PlayerCharacter pc && pc.GetQuestData(quest.ID) is { } entry)
        {
            new BasicQuestData(entry.Data).W0C = unchecked((ushort)game.Quests.Server.GetGameDay());
            pc.SaveQuestNow(game, quest.ID);
        }
        return baseOnEvent05(game, obj, nEvent, nKind, other);
    }
}
