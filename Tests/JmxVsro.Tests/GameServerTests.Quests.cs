using JmxVsro.GameServer;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Engine;
using JmxVsro.GameServer.Quests.Scripting;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.Tests;

// Phase 8: the quest engine (Quest::CQuestManager, Quest::CGameServer, the script host).
internal static partial class GameServerTests
{
    private const string QuestScriptRoot = @"D:\Silkroad\VSRO_TestIn\Script\VIETNAM";

    // A quest object that records its raises.
    private sealed class RecordingQuest : QuestObject
    {
        public readonly List<(int Event, int Kind, object? Arg, GameObject? Obj)> Raises = [];
        public int Accepted;

        public RecordingQuest(string codeName, uint dwID, bool bEvent = false, bool bAuto = false, bool bGlobal = false)
            : base(codeName)
        {
            ID = dwID;
            IsEvent = (byte)(bEvent ? 1 : 0);
            AutoQuest = bAuto ? 1 : 0;
            GlobalEvent = (byte)(bGlobal ? 1 : 0);
            MinLevel = 7;
        }

        public override int RaiseEvent(Game game, GameObject? obj, int nEvent, int nKind, object? arg)
        {
            Raises.Add((nEvent, nKind, arg, obj));
            return 5;
        }

        public override int OnAccepted(Game game, PlayerCharacter pc) => ++Accepted;
        public override int Uninitialize(Game game) => 0;
        public override int Initialize(Game game) => 1;
    }

    public static void QuestEngine()
    {
        using DiagScope diag = new();
        uint dwNow = 1000;
        GameServices services = new(new ShardDb { Mode = ShardDb.GameServerMode }, new ReferenceData());
        Game game = new(services, () => dwNow);
        QuestManager quests = game.Quests;

        // RegisterQuest: a quest by ID (a duplicate is logged), an automatic one, a global event.
        RecordingQuest a = new("QA", 5, bAuto: true);
        RecordingQuest dup = new("QA2", 5);
        RecordingQuest b = new("QB", 3);
        RecordingQuest ev = new("EV", 10001, bEvent: true, bGlobal: true);
        quests.RegisterQuest(a.ID, a);
        quests.RegisterQuest(dup.ID, dup);
        quests.RegisterQuest(b.ID, b);
        quests.RegisterQuest(ev.ID, ev);
        Check(quests.Quests.Count == 2 && quests.FindQuest(5) == a, "the duplicate is not registered");
        Check(diag.Logs.Exists(l => l.StartsWith("RegisterQuest\uC5D0\uB7EC", StringComparison.Ordinal) && l.EndsWith("[5][QA2]", StringComparison.Ordinal)),
              "the duplicate is logged");
        Check(quests.AutoQuests.Count == 1 && quests.AutoQuests[0] == a, "the automatic quest");
        Check(quests.EventObjects.Count == 1 && quests.GlobalEventIDs.Count == 1 && quests.GlobalEventIDs[0] == 10001, "the global event");
        Check(quests.GetQuestMinLevel(5) == 7 && quests.GetQuestMinLevel(99) == 0, "the minimum level");

        // OnQuestDataJob: the quest of the ID, the event object of the ID, a missing one, all.
        Check(quests.OnQuestDataJob(5, 42u, 3, null, 9, false) == 5 && a.Raises[^1].Event == 9 && a.Raises[^1].Kind == 3
              && a.Raises[^1].Arg is uint dwArg && dwArg == 42 && a.Raises[^1].Obj == null, "the quest's raise");
        Check(quests.OnQuestDataJob(10001, null, 0, null, 4, false) == 5 && ev.Raises.Count == 1, "the event's raise");
        Check(quests.OnQuestDataJob(77, null, 0, null, 4, false) == 0
              && diag.Logs.Exists(l => l == "Quest:RaiseEvent\uC5D0\uB7EC : \uD574\uB2F9 \uD018\uC2A4\uD2B8\uB97C \uCC3E\uC744 \uC218 \uC5C6\uB2E4 [77]"), "a missing quest is logged");
        int nAsserts = diag.Asserts.Count;
        Check(quests.OnQuestDataJob(10077, null, 0, null, 4, false) == 0 && diag.Asserts.Count == nAsserts + 1
              && diag.Logs.Exists(l => l.EndsWith("Event\uB97C \uCC3E\uC744 \uC218 \uC5C6\uB2E4 [10077]", StringComparison.Ordinal)), "a missing event asserts and is logged");
        Check(quests.OnQuestDataJob(0, null, 0, null, 28, true) == 0 && b.Raises.Count == 1 && a.Raises.Count == 2 && ev.Raises.Count == 2,
              "every quest and event");

        // The values of slots 22 .. 25.
        Check(quests.AddValue(1, 0) == 0 && quests.GetValue(1) == 0, "a new key needs a positive value");
        Check(quests.AddValue(1, 4) == 1 && quests.AddValue(1, 3) == 1 && quests.GetValue(1) == 7, "values add up");
        quests.SetValueFlag(1, 9);
        Check(quests.IsValueFree(9) == 0 && quests.IsValueFree(8) == 1, "the value set");
        quests.Server.QuestMgrSub580240(9, 0);
        Check(quests.IsValueFree(9) == 1, "slot 24 takes (value, flag)");

        // The timers: event 2 of the quest once the interval passed (not at it).
        quests.Server.AddTimer(3, 500);
        dwNow += 500;
        quests.Update();
        Check(b.Raises.Count == 1, "not at the interval");
        dwNow += 1;
        quests.Update();
        Check(b.Raises.Count == 2 && b.Raises[^1].Event == 2 && quests.Server.Timers[0].LastTick == dwNow, "the timer raises event 2");
        quests.Server.ClearTimers();
        Check(quests.Server.Timers.Count == 0, "the timers cleared");

        // The text helpers and the percentage.
        Check(QuestServer.FindText("SN_QUEST_A", "QUEST") == 0 && QuestServer.FindText("abc", "x") == -1, "FindText");
        Check(QuestServer.CompareText("abc", "abc") == 0, "CompareText equal");
        Check(!quests.Server.CheckPercent(0), "CheckPercent 0");
        int nHits = 0;
        for (int i = 0; i < 200; ++i)
            nHits += quests.Server.CheckPercent(100) ? 1 : 0;
        Check(nHits >= 199, "CheckPercent 100");
        Check(quests.Server.GetQuestName(1234) == "NULL" && quests.Server.GetQuestIDByCodeName("none") == 0, "the quest lookups without a reference");
    }

    public static void QuestScriptLists()
    {
        if (!Directory.Exists(QuestScriptRoot))
        {
            Console.Write("(skipped: no local scripts) ");
            return;
        }
        using DiagScope diag = new();
        GameServices services = new(new ShardDb { Mode = ShardDb.GameServerMode }, new ReferenceData());
        Game game = new(services, () => 1000);
        QuestScriptHost scripts = game.Quests.Scripts;
        scripts.ScriptFolder = QuestScriptRoot;

        // The quest list pass: QuestScriptData_Reset, the files, QUEST_LIST() (LuaInsertQuest).
        QuestScriptData data = scripts.QuestData;
        data.Block.Flags = 0x1234;
        data.ResetQuestBlock();
        Check(data.Block.Flags == 0, "the block reset");
        Check(scripts.LoadQuestFiles(), "the quest scripts load: " + string.Join(" | ", diag.Asserts));
        Check(scripts.QuestState.DoString("QUEST_LIST()"), "QUEST_LIST(): " + scripts.QuestState.LastError);
        int nQuests = data.ListB.Count;
        Check(nQuests > 0 && data.ListB.Names.Count == nQuests && data.ListB.Kinds.Count == nQuests, "the quest list: " + nQuests);

        // A second pass lists the same quests (the reset empties the list).
        data.ResetQuestBlock();
        scripts.QuestState.DoString("QUEST_LIST()");
        Check(data.ListB.Count == nQuests && data.ListB.Names.Count == nQuests, "the quest list again");

        // The event list pass: the counts reset, the files, EVENT_LIST() (LuaInsertEvent).
        QuestScriptData events = scripts.EventData.ResetListCounts();
        Check(scripts.LoadEventFiles(), "the event scripts load");
        if (scripts.EventState.GetGlobal("EVENT_LIST").IsFunction)
        {
            Check(scripts.EventState.DoString("EVENT_LIST()"), "EVENT_LIST(): " + scripts.EventState.LastError);
            Check(events.ListA.Count == events.ListA.Names.Count, "the event list: " + events.ListA.Count);
        }
        Check(diag.Asserts.Count == 0, "no asserts: " + string.Join(" | ", diag.Asserts));
        Console.Write($"({nQuests} quests, {events.ListA.Count} events) ");
    }
}
