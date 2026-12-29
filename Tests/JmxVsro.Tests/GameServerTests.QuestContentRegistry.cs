using JmxVsro.GameServer;
using JmxVsro.GameServer.Quests.Content;
using JmxVsro.GameServer.Quests.Engine;

namespace JmxVsro.Tests;

// Phase 8 wave 2 merge: the content registry (QuestScripts_RegisterEvents sub_9155B0 and
// QuestScripts_RegisterObjects sub_915680) and slot 17 (the set-up) of every content object on a
// test game: no object throws.
internal static partial class GameServerTests
{
    public static void QuestContentRegistry()
    {
        using DiagScope diag = new();
        (Game game, _, _, _, _) = QuestPlayer();

        List<QuestObject> objects = [.. QuestContent.CreateObjects(game)];
        Check(objects.Count == 190 && objects[0].CodeName == "QEVENT_GUIDE" && objects[1].CodeName == "QSP_ALL_POTION_3",
              "the registry: 190 objects in the original's order");
        List<string> mismatched = [];
        HashSet<string> names = [];
        foreach (QuestObject quest in objects)
        {
            if (quest is not QuestEventGuide && quest.CodeName != quest.GetType().Name)
                mismatched.Add(quest.GetType().Name + "=" + quest.CodeName);
            names.Add(quest.CodeName);
        }
        Check(mismatched.Count == 0, "the registry: each object's code name is its class name: " + string.Join(", ", mismatched));
        Check(names.Count == objects.Count, "the registry: no code name twice");

        List<QuestObject> events = [.. QuestContent.CreateEvents(game, game.Quests.Server)];
        Check(events.Count >= 6 && events[0].CodeName == "QEV_GUILD_SUPPORT" && events[5].CodeName == "QEV_CHINS_HERO_BOX",
              "the events: the six always registered first");

        List<string> thrown = [];
        foreach (QuestObject quest in events.Concat(objects))
        {
            try
            {
                quest.Initialize(game);
            }
            catch (Exception ex)
            {
                thrown.Add(quest.CodeName + ": " + ex.GetType().Name + " " + ex.Message);
            }
        }
        Check(thrown.Count == 0, "slot 17 of every content object on the test data throws nothing: " + string.Join(" | ", thrown));
    }
}
