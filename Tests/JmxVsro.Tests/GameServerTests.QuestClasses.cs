using JmxVsro.GameServer;
using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Player;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Engine;
using JmxVsro.GameServer.Quests.Events;

namespace JmxVsro.Tests;

// The quest class skeletons (Phase 8, quest core c): CBasicQuest, CNormalEvent, CSummonScrollEvent,
// the mission handlers, their dispatch and the shared lookups.
internal static partial class GameServerTests
{
    // A basic quest that records the handlers its dispatch reaches.
    private sealed class ProbeBasicQuest(string codeName, uint dwID) : BasicQuest(codeName)
    {
        public readonly List<(string Slot, int Event)> Calls = [];
        public int ResumeResult = 77;

        public override int SetupConfig(Game game) => 1;
        public override int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other) { Calls.Add(("01", nEvent)); return 11; }
        public override int OnEvent32(Game game, GameObject? obj, int nEvent, int nKind, object? other) { Calls.Add(("32", nEvent)); return 32; }
        public override int ResumeQuest(Game game, PlayerCharacter pc) { Calls.Add(("resume", 0)); return ResumeResult; }

        public ProbeBasicQuest Init()
        {
            ID = dwID;
            return this;
        }
    }

    // An event that records the handlers its dispatch reaches.
    private sealed class ProbeNormalEvent : NormalEvent
    {
        public readonly List<int> Calls = [];

        public ProbeNormalEvent(uint dwID) : base("QEV_PROBE")
        {
            ID = dwID;
            IsEvent = 1;
        }

        public override int SetupConfig(Game game) => 1;
        public override int OnEvent60(Game game, GameObject? obj, int nEvent, int nKind, object? other) { Calls.Add(nEvent); return 60; }
    }

    private sealed class ProbeSummonEvent() : SummonScrollEvent("QEV_PROBE_SUMMON")
    {
        public readonly List<int> Calls = [];

        public override int SetupConfig(Game game) => 1;
        public override int OnEvent06(Game game, GameObject? obj, int nEvent, int nKind, object? other) { Calls.Add(nEvent); return 6; }
    }

    private sealed class ProbeMission : MissionHandler
    {
        public readonly List<int> Calls = [];

        public override int OnEvent04(Game game, QuestMission mission, GameObject? obj, int nEvent, int nKind, object? other) { Calls.Add(nEvent); return 4; }
    }

    public static void QuestClassDispatch()
    {
        using DiagScope diag = new();
        Game game = QuestPlayer().Game;

        ProbeBasicQuest quest = new ProbeBasicQuest("QNO_PROBE", 1).Init();
        Check(quest.RaiseEvent(game, null, 1, 0, null) == 11 && quest.Calls.SequenceEqual([("01", 1)]), "event 1 reaches slot 22");
        quest.Calls.Clear();
        Check(quest.RaiseEvent(game, null, 33, 0, null) == 32 && quest.RaiseEvent(game, null, 59, 0, null) == 32
              && quest.Calls.SequenceEqual([("32", 33), ("32", 59)]), "events 33 and 59 reach the body of slot 46 with their event");
        Check(quest.RaiseEvent(game, null, 7, 0, null) == 0 && quest.RaiseEvent(game, null, 12, 0, null) == 0, "the nullsub handlers answer 0");
        Check(quest.RaiseEvent(game, null, 3, 0, null) == 0 && diag.Asserts.Contains("UNHANDLED QUEST EVENT!! EVENTID[3]"), "an unknown event is asserted");

        Check(quest.Answers[0] == "SN_TALK_COMMON_OK" && quest.Answers[5] == "SN_TALK_COMMON_REWARD" && quest.PreQuestCounts.All(b => b == 1)
              && quest.Dw48C == 1 && quest.Value570 == 1 && quest.Value570Set == 1 && quest.Ready == 0, "the constructor's values");
        Check(new QuestAType("QNO_LISTED").SetupConfig(game) == 1 && new EventAType("QEV_LISTED").SetupConfig(game) == 1, "the listed quests and events set themselves up");
        Check(quest.RaiseEvent(game, null, 2, 0, null) == 0, "event 2 of a quest that is not ready: 0");
        quest.Ready = 1;
        quest.Condition = new QuestCondition { TimeKind = 1, RepeatMax = 5, LastHour = game.Quests.Server.GetGameHour() };
        Check(quest.RaiseEvent(game, null, 2, 0, null) == quest.Condition.LastHour && quest.Condition.RepeatLeft == 0, "the same hour changes nothing");

        ProbeNormalEvent evt = new(10001);
        Check(evt.RaiseEvent(game, null, 60, 0, null) == 60 && evt.Calls.SequenceEqual([60]), "event 60 reaches slot 45");
        Check(evt.RaiseEvent(game, null, 9, 0, null) == 0 && evt.RaiseEvent(game, null, 5, 0, null) == 0
              && diag.Asserts.Contains("UNHANDLED QUEST EVENT!! EVENTID[5]"), "the event's nullsubs and an unknown event");
        Check(evt.Talk == "SN_TALK_COMMON_OK" && evt.DropItemCount == 1 && evt.W8E0 == 1 && evt.W8E2 == 1 && evt.Event01Mode == 0, "the event constructor's values");

        ProbeSummonEvent summon = new();
        Check(summon.RaiseEvent(game, null, 6, 0, null) == 6 && summon.Calls.SequenceEqual([6]) && summon.RaiseEvent(game, null, 28, 0, null) == 0,
              "the summon event's dispatch");
        Check(summon.WorldID == 1 && summon.LayerID == 1, "the summon world instance is 1 / 1");

        ProbeMission mission = new();
        QuestMission2 kill = new() { QuestID = 1 };
        Check(mission.OnEvent(game, kill, null, 4, 0, null) == 4 && mission.Calls.SequenceEqual([4]), "a mission event reaches its slot");
        Check(mission.OnEvent(game, kill, null, 5, 0, null) == 1, "the base mission slots answer 1");
        Check(mission.OnEvent(game, kill, null, 2, 0, null) == 0 && diag.Asserts.Count(a => a == "UNHANDLED QUEST EVENT!! EVENTID[2]") == 1, "an unknown mission event");
        Check(MissionHandlers.ForKind(QuestMissionKind.KillMonster) == MissionHandlers.KillMonster
              && MissionHandlers.ForKind(QuestMissionKind.Talisman) == MissionHandlers.TalismanCollection
              && MissionHandlers.ForKind(QuestMissionKind.Kind5) == null, "the handlers of the kinds");
        Check(kill.Kind == QuestMissionKind.KillMonster && kill.Dw11 == 1 && kill.Dw14E == 1 && new QuestMission8().Kind == QuestMissionKind.CatchMonster
              && new QuestMission12() is { Country: 3, NotCountry: 3, Gender: 2, ShowContents: 1 }, "the mission constructors");

        byte[] raw = new byte[16];
        BasicQuestData data = new(raw)
        {
            Started = 1,
            RewardKey = 0x81,
            W06 = 0x1234,
            W0C = 0xBEEF,
        };
        data.SetKillCount(1, 7);
        Check(raw[0] == 1 && raw[3] == 0x81 && raw[6] == 0x34 && raw[7] == 0x12 && raw[10] == 7 && raw[12] == 0xEF && raw[13] == 0xBE
              && data.GetKillCount(0) == 0x1234 && data.GetKillCount(2) == 0xBEEF, "the quest data view (little-endian WORDs)");
    }

    public static void QuestClassLookups()
    {
        using DiagScope diag = new();
        (Game game, PlayerCharacter player, _, _, _) = QuestPlayer();
        QuestLookups lookups = game.Quests.Lookups;
        ProbeBasicQuest quest = new ProbeBasicQuest("QNO_PROBE", 1001).Init();

        Check(quest.RegisterAtNPC(game, "CHAR_CH_MAN_ADVENTURER") == 1 && quest.RegisterAtNPC(game, "CHAR_CH_MAN_ADVENTURER") == 1
              && lookups.RefObjQuestIDs[1907].SequenceEqual([1001u, 1001u]), "the quest registered at the NPC's reference object (repeated)");
        Check(quest.RegisterAtNPC(game, "NPC_NOWHERE") == 0 && diag.Asserts.Any(a => a.Contains("NPC_NOWHERE")), "an unknown code name is asserted");
        Check(quest.RegisterAtItem(game, "ITEM_ETC_HP_POTION_01") == 1 && lookups.RefObjItemQuestIDs[PotionRefID].SequenceEqual([1001u])
              && !lookups.RefObjQuestIDs.ContainsKey(PotionRefID), "the item registration goes to the item map");
        Check(quest.AddToKillPlayerSet(game) && !quest.AddToKillPlayerSet(game) && quest.AddToReputationSet(game)
              && lookups.KillPlayerQuests.SequenceEqual([1001u]) && lookups.ReputationQuests.SequenceEqual([1001u]), "the quest ID sets");

        // Slot 3 of a quest: the running quest 1001 resumes, the closed quest 1000 answers its status.
        Check(quest.OnAccepted(game, player) == 77 && quest.Calls.SequenceEqual([("resume", 0)]), "a running quest resumes");
        ProbeBasicQuest closed = new ProbeBasicQuest("QNO_CLOSED", 1000).Init();
        Check(closed.OnAccepted(game, player) == 5 && closed.Calls.Count == 0, "a closed quest answers its status");

        // Slot 4 of a quest: the NPC registrations dropped, the script data emptied.
        quest.NpcList = new QuestNpcList { Count = 1 };
        quest.Npcs[0] = player;
        quest.NpcHandlers01[0] = player.RegisterEventHandler(1, 1001, 1);
        quest.NpcHandlers11[0] = player.RegisterEventHandler(1, 1001, 11);
        quest.Missions.Add(new QuestMission9());
        quest.MissionHandlerList.Add(MissionHandlers.DifferentQuestClear);
        int nBefore = player.QuestEvents!.Count;
        Check(quest.Uninitialize(game) == 0 && player.QuestEvents.Count == nBefore - 2 && quest.Missions.Count == 0 && quest.MissionHandlerList.Count == 0,
              "Uninitialize drops the NPC registrations and the missions");
        Check(diag.Logs.Contains("Quest Uninitialize: QNO_PROBE[1001]"), "and logs it");

        // Slot 3 of an event: the player's event data gets the registrations of 4, 9, 15, 21 and 28.
        ProbeNormalEvent evt = new(10001);
        game.Quests.RegisterQuest(evt.ID, evt);
        Check(player.Quests.AddAutoQuests(game), "the event joins the player");
        object?[] eventData = player.Quests.FindEventData(10001)!;
        Check(eventData[0] is QuestEventRegistration { Event: 4, ID: 10001 } && eventData[1] is QuestEventRegistration { Event: 9 }
              && eventData[2] is QuestEventRegistration { Event: 15 } && eventData[3] is QuestEventRegistration { Event: 21 }
              && eventData[4] == null && eventData[5] is QuestEventRegistration { Event: 28 }, "the event's registrations in its data");

        // Slot 16 / FindNPCIndex: the NPC's first registration.
        evt.NpcObjects.Add(player);
        QuestEventRegistration? reg = (QuestEventRegistration?)eventData[0];
        Check(evt.Slot16(reg, player) == 0 && evt.GetNPCHandler(0) == reg && evt.FindNPCIndex(null) == 1, "slot 16 sets the NPC's first registration");
        Check(evt.SetHandlerValue(9, reg) == evt && evt.NpcHandlers[1, 1] == reg, "SetHandlerValue counts over the rows");
        Check(evt.Uninitialize(game) == 0 && evt.NpcObjects.Count == 0 && diag.Logs.Contains("Quest Uninitialize: QEV_PROBE[10001]"), "the event's Uninitialize");

        // The mission handlers' monster event checks.
        lookups.RefObjEventIDs[1907] = [1001u];
        QuestMission2 kill = new() { QuestID = 1001 };
        Check(MissionHandlers.KillMonster.CheckMobEvents(game, kill, player, player) == 1, "the mission's own event running");
        Check(MissionHandlers.KillMonster.CheckMobEventsPaid(game, kill, player, player) == 1, "no paid event");
        lookups.RefObjEventIDs.Clear();
        Check(MissionHandlers.KillMonster.CheckMobEvents(game, kill, player, player) == 0 && diag.Asserts.Any(a => a.StartsWith("CMissionBase: no events")),
              "no events at the monster: asserted, 0");
    }
}
