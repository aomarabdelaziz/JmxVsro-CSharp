using JmxVsro.BSNet;
using JmxVsro.GameServer;
using JmxVsro.GameServer.Commands;
using JmxVsro.GameServer.Login;
using JmxVsro.GameServer.Net;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Player;
using JmxVsro.GameServer.Quests.Engine;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;
using JmxVsro.ServerCommon.Util;
using JmxVsro.ServerFramework;

namespace JmxVsro.Tests;

// The player's quest manager (CGObjPC_QuestManager) and the quest requests (Phase 8, quest core b).
internal static partial class GameServerTests
{
    /// <summary>The event guide quest the 0x3013 data and 0x70EA read (every real shard has it).</summary>
    private const int EventGuideQuestID = 9000;

    /// <summary>A quest object of a test: it records the events raised to it.</summary>
    private sealed class TestQuest : QuestObject
    {
        public TestQuest(RefQuest refQuest, int nAutoQuest = 0, int nMinLevel = 1) : base(refQuest.CodeName)
        {
            ID = unchecked((uint)refQuest.ID);
            AutoQuest = nAutoQuest;
            MinLevel = nMinLevel;
        }

        public readonly List<(int Event, int Kind, object? Arg)> Raised = [];
        public readonly List<PlayerCharacter> Accepted = [];

        public override int RaiseEvent(Game game, GameObject? obj, int nEvent, int nKind, object? arg)
        {
            Raised.Add((nEvent, nKind, arg));
            return 0;
        }

        public override int OnAccepted(Game game, PlayerCharacter pc)
        {
            Accepted.Add(pc);
            return 0;
        }

        public override int Uninitialize(Game game) => 0;
        public override int Initialize(Game game) => 1;
    }

    /// <summary>
    /// What the quest manager's start does in a test without scripts: the event guide quest joins the
    /// reference data, the code names are indexed and every reference quest gets a test object.
    /// </summary>
    private static void UseTestQuests(Game game)
    {
        if (game.RefData.FindQuest(EventGuideQuestID) == null)
            game.RefData.AddQuest(new RefQuest { Service = 1, ID = EventGuideQuestID, CodeName = "QEVENT_GUIDE" });
        game.Quests.IndexCodeNames();
        foreach (RefQuest refQuest in game.RefData.Quests.Values)
        {
            if (game.Quests.FindQuest(unchecked((uint)refQuest.ID)) == null)
                game.Quests.RegisterQuest(unchecked((uint)refQuest.ID), new TestQuest(refQuest));
        }
    }

    // A player of the character data with quests 1000 (5), 1001 (1, count 2), 1002 (0) and 4242 (no
    // reference); quest 1003 is automatic, 1004 automatic from level 200. The client messages go to
    // the link, the database jobs to the list.
    private static (Game Game, PlayerCharacter Player, RecordingLink Link, List<OverlapJobLocal> Jobs, Dictionary<uint, TestQuest> Quests) QuestPlayer()
    {
        ReferenceData refData = CharDataRefData();
        foreach (int nID in new[] { 1002, 1003, 1004 })
            refData.AddQuest(new RefQuest { Service = 1, ID = nID, CodeName = "QNO_TEST_" + nID });
        GameServices services = new(new ShardDb { Mode = ShardDb.GameServerMode }, refData);
        Game game = services.Game;
        game.LocalNow = () => CharDataNow;
        Dictionary<uint, TestQuest> quests = [];
        game.Quests.RegisterQuest(1003, quests[1003] = new TestQuest(refData.FindQuest(1003)!, nAutoQuest: 1));
        game.Quests.RegisterQuest(1004, quests[1004] = new TestQuest(refData.FindQuest(1004)!, nAutoQuest: 1, nMinLevel: 200));
        UseTestQuests(game);
        foreach (QuestObject quest in game.Quests.Quests.Values)
            quests.TryAdd(quest.ID, (TestQuest)quest);
        List<OverlapJobLocal> jobs = [];
        game.TimedJobPoster = job => { jobs.Add(job); return true; };

        CharacterData data = FullCharData();
        data.Quests.Add(new InstanceQuest { CharID = 77, QuestID = 1002, Status = 0, QuestData1 = 7 });
        data.Quests.Add(new InstanceQuest { CharID = 77, QuestID = 4242, Status = 1 });
        PlayerCharacter player = game.CreatePlayer(600, data)!;
        RecordingLink link = new();
        player.AttachCommandSource(new CommandSource(player, UserInfo(600, 77), 0), link);
        return (game, player, link, jobs, quests);
    }

    // The client messages sent since the mark, as (opcode, payload).
    private static List<(ushort Opcode, byte[] Payload)> SentSince(RecordingLink link, int nMark) =>
        link.Sent.Skip(nMark).Select(s => ClientMsg(s.Msg)).Select(m => (m.Opcode, m.Payload)).ToList();

    private static Msg QuestRequest(ushort wOpcode, uint dwValue)
    {
        Msg msg = new(wOpcode);
        msg.WriteUInt32(dwValue);
        msg.ReadPos = Msg.HeaderSize;
        return msg;
    }

    public static void PlayerQuestLoadAndStream()
    {
        using DiagScope diag = new();
        (Game game, PlayerCharacter player, RecordingLink link, List<OverlapJobLocal> jobs, Dictionary<uint, TestQuest> quests) = QuestPlayer();
        PlayerQuestManager manager = player.Quests;

        Check(manager.Quests.Keys.SequenceEqual([1000u, 1001u, 1002u]) && manager.InLoadOrder.Select(q => q.QuestID).SequenceEqual([1000u, 1001u, 1002u]),
              "a record without its reference quest is dropped");
        QuestEntry reset = manager.Find(1002)!;
        Check(reset.Status == 4 && reset.Record.QuestData1 == 0 && reset.QuestData1 == 0, "status 0 becomes 4 with the quest data 0");
        Check(quests[1001].Accepted.SequenceEqual([player]) && quests[1002].Accepted.SequenceEqual([player]) && quests[1000].Accepted.Count == 0,
              "the active quests and status 4 are announced");
        Check(quests[1001].Raised.SequenceEqual([(20, 0, (object?)null)]) && quests[1002].Raised.Count == 0, "the quest blocks: event 20 of the active quests");

        int nMark = link.Sent.Count;
        ByteStream stream = new(1024);
        manager.Write(game, stream);
        Check(manager.Find(1003) is { Status: 1 } auto && auto.Record.CharID == 77 && auto.Record.StartTime.Year == CharDataNow.Year && manager.Find(1004) == null,
              "the automatic quest of the player's level is added (status 1)");
        Check(jobs.OfType<QuestDataJob>().Single() is { Op: QuestDataJob.OpPrepare, QuestID: 1003, Query: "exec _quest_manage 0,77,1003" }, "its _quest_manage job");
        Check(quests[1003].Accepted.SequenceEqual([player]), "the automatic quest is announced");
        List<(ushort Opcode, byte[] Payload)> sent = SentSince(link, nMark);
        Check(sent.Count == 1 && sent[0].Opcode == PlayerQuestManager.MsgQuestUpdate
              && sent[0].Payload.SequenceEqual(Bytes((byte)2, 1003u, (byte)0, (byte)0, (byte)8, (byte)1)), "0x30D5 {2, 1003, counts, divide, mask 8, status 1}");

        ByteStream expected = new(1024);
        expected.WriteWord(2).WriteDword(1000).WriteDword(1002);
        expected.WriteByte(2);
        expected.WriteDword(1001).WriteByte(2).WriteByte(0).WriteByte(8).WriteByte(1);
        expected.WriteDword(1003).WriteByte(0).WriteByte(0).WriteByte(8).WriteByte(1);
        Check(stream.Data.SequenceEqual(expected.Data), "the quest part of 0x3013");
        Check(manager.AcceptedQuestIDs.SequenceEqual([1003u, 1001u, 1003u]) && manager.CompletedQuestIDs.Count == 0,
              "the accepted IDs: the added quest, then the list filled again without a duplicate check");
        Check(manager.GetRecvQuestCount() == 2, "two quests in progress");
        Check(diag.Asserts.Count == 0, "no asserts: " + string.Join(" | ", diag.Asserts));
    }

    public static void PlayerQuestUpdates()
    {
        using DiagScope diag = new();
        (Game game, PlayerCharacter player, RecordingLink link, _, _) = QuestPlayer();
        PlayerQuestManager manager = player.Quests;
        manager.AddAcceptedQuestID(game, 1001);

        int nMark = link.Sent.Count;
        Check(manager.UpdateContentsString(game, 1001, 1, "SN_CON_1", 2, 5, 6, 0, 1, false), "contents");
        Check(manager.UpdateNpcID(1001, 0x55) && manager.UpdateNpcID(1001, 0) && manager.Find(1001)!.NpcIDs.SequenceEqual([0x55u]), "a non-zero NPC ID is kept");
        Check(manager.UpdateContentsString(game, 1001, 2, "SN_CON_2", 0, 0, 0, 0, 3, false), "contents with NPC marks");
        Check(manager.UpdateContentsString(game, 1001, 3, "SN_CON_3", 0, 0, 0, 0, 1, true), "contents without an update");
        Check(manager.UpdateTimeLimit(game, 1001, 50, 3, false), "time limit");
        Check(!manager.UpdateContentsString(game, 4242, 1, "X", 0, 0, 0, 0, 1, false), "no quest");
        List<(ushort Opcode, byte[] Payload)> sent = SentSince(link, nMark);
        byte[] head = Bytes((byte)2, 1001u, (byte)2, (byte)0);
        Check(sent.Count == 3 && sent.All(m => m.Opcode == PlayerQuestManager.MsgQuestUpdate), "three updates");
        Check(sent[0].Payload.SequenceEqual(Concat(head, Bytes((byte)0x10, (byte)1, (byte)1, (byte)1), Bytes((ushort)8), "SN_CON_1"u8.ToArray(), Bytes((byte)2, 5u, 6u))),
              "mask 0x10: the changed line");
        Check(sent[1].Payload.SequenceEqual(Concat(head, Bytes((byte)0x50, (byte)1, (byte)2, (byte)3), Bytes((ushort)8), "SN_CON_2"u8.ToArray(), Bytes((byte)0, (byte)1, 0x55u))),
              "mask 0x50: the new line and the NPC marks (the first line was written)");
        uint dwLimit = (2u << 15) | ((2u | (3u << 10)) << 10);
        Check(sent[2].Payload.SequenceEqual(Concat(head, Bytes((byte)4, dwLimit))), "mask 4: 50 hours of month 3");
        Check(manager.Find(1001)!.NpcIDs.Count == 0 && manager.Find(1001)!.Contents[3].Changed, "the marks are written once; the unsent line stays changed");

        nMark = link.Sent.Count;
        Check(manager.UpdateQuestStatus(game, 1001, 8, true, false), "completed");
        Check(manager.AcceptedQuestIDs.Count == 0 && manager.CompletedQuestIDs.SequenceEqual([1001u]), "accepted -> completed");
        manager.Find(1001)!.QuestData1 = 9;
        Check(manager.UpdateQuestStatus(game, 1001, 6, false, false), "failed without notice");
        Check(manager.Find(1001)!.QuestData1 == 0 && manager.Find(1001)!.Record.QuestData1 == 0 && manager.CompletedQuestIDs.Count == 0, "status 6 clears the data and the IDs");
        Check(manager.UpdateQuestStatus(game, 1001, 5, true, false) && manager.UpdateQuestStatus(game, 1001, 5, true, false), "done (the same status again: nothing)");
        sent = SentSince(link, nMark);
        Check(sent.Count == 3 && sent[0].Payload.SequenceEqual(Concat(head, Bytes((byte)8, (byte)8)))
              && sent[1].Payload.SequenceEqual(Bytes((byte)4, 1001u)) && sent[2].Payload.SequenceEqual(Bytes((byte)3, 1001u)),
              "0x30D5 {mask 8, status 8}, {4, ID}, {3, ID}");

        Check(manager.AddAchievementCount(game, 1001) && manager.GetAchievementCount(1001) == 3 && manager.SetAchievementCount(game, 1001, 7) && manager.GetAchievementCount(1001) == 7,
              "achievement counts");
        Check(manager.GetAchievementCountByName(game, "QNO_TEST_1001") == 7 && manager.GetAchievementCountByName(game, "NOPE") == 0
              && diag.Logs.Contains("QuestCodeName(NOPE) is not RefQuest in Database."), "by code name");
        Check(!manager.UpdateQuestStatus(game, 4242, 1, true, false) && diag.Asserts.Count == 1, "a status of a quest the player has not got asserts");
    }

    public static void PlayerQuestRequests()
    {
        using DiagScope diag = new();
        (Game game, PlayerCharacter player, RecordingLink link, List<OverlapJobLocal> jobs, Dictionary<uint, TestQuest> quests) = QuestPlayer();
        PlayerQuestManager manager = player.Quests;
        PlayerCommandTable table = PlayerCommands.CreateDefault();
        quests[1001].Raised.Clear();

        int nMark = link.Sent.Count;
        Check(table.Dispatch(game, player, QuestRequest(QuestCommands.MsgRequestD8, 1001)), "0x70D8 on a quest of status 1");
        manager.Find(1001)!.Record.Status = 2;
        Check(table.Dispatch(game, player, QuestRequest(QuestCommands.MsgRequestD8, 1001)), "0x70D8 on a quest of status 2");
        manager.Find(1001)!.Record.Status = 1;
        Check(table.Dispatch(game, player, QuestRequest(QuestCommands.MsgRequestDB, 1001)) && table.Dispatch(game, player, QuestRequest(QuestCommands.MsgRequestDB, 4242)), "0x70DB");
        manager.Find(1001)!.TimeLimit = 5;
        Check(table.Dispatch(game, player, QuestRequest(QuestCommands.MsgRequestD9, 1001)), "0x70D9");
        player.Talking = true;
        Check(table.Dispatch(game, player, QuestRequest(QuestCommands.MsgRequestD9, 1001)), "0x70D9 while talking");
        player.Talking = false;
        List<(ushort Opcode, byte[] Payload)> sent = SentSince(link, nMark);
        Check(sent.Select(m => m.Opcode).SequenceEqual([(ushort)0xB0D8, (ushort)0xB0D8, (ushort)0xB0DB, (ushort)0xB0DB, (ushort)0xB0D9, (ushort)0xB0D9]), "the answers");
        Check(sent[0].Payload.SequenceEqual(Bytes((byte)2, (byte)2)) && sent[1].Payload.SequenceEqual(Bytes((byte)1, 1001u))
              && sent[2].Payload.SequenceEqual(Bytes((byte)1, 1001u)) && sent[3].Payload.SequenceEqual(Bytes((byte)2, (byte)1))
              && sent[4].Payload.SequenceEqual(Bytes((byte)1, 1001u)) && sent[5].Payload.SequenceEqual(Bytes((byte)2, (byte)5)), "the answer bytes");
        Check(quests[1001].Raised.Select(r => r.Event).SequenceEqual([7, 23, 8]) && manager.Find(1001)!.TimeLimit == QuestEntry.NoTimeLimit,
              "events 7, 23 and 8 raised; 0x70D9 drops the time limit");

        // The event guide: no QEVENT_GUIDE quest, then one.
        nMark = link.Sent.Count;
        Msg guide = new(QuestCommands.MsgEventGuide);
        guide.WriteUInt64(0x10);
        guide.ReadPos = Msg.HeaderSize;
        Check(table.Dispatch(game, player, guide), "0x70EA without the quest");
        Check(manager.PrepareQuestData(game, (uint)EventGuideQuestID) == 0 && manager.PrepareQuestData(game, (uint)EventGuideQuestID) == 1, "the guide quest is prepared once");
        guide.ReadPos = Msg.HeaderSize;
        Check(table.Dispatch(game, player, guide), "0x70EA");
        sent = SentSince(link, nMark);
        Check(sent.Count == 2 && sent[0].Payload.SequenceEqual(Bytes((byte)2, (ushort)0x5C01)) && sent[1].Payload.SequenceEqual(Concat(Bytes((byte)1), BitConverter.GetBytes(0x10UL))),
              "0xB0EA {2, 0x5C01}, then {1, bits}");
        Check(manager.Find((uint)EventGuideQuestID)!.Record.QuestData1 == 0x10 && player.GetEventGuideData(game) == 0x10, "the bits are stored in the record");

        // The answer of the quest's database job raises event 5 with the operation.
        QuestDataJob job = jobs.OfType<QuestDataJob>().Single();
        Check(job.Query == "exec _quest_manage 0,77," + EventGuideQuestID && job.OwnerID == player.GameID, "the job of the prepared quest");
        Check(job.OnComplete() && quests[(uint)EventGuideQuestID].Raised.Count == 0, "a player not in the world (no object of the ID) hears nothing");
        manager.OnQuestDataJobDone(game, job);
        Check(quests[(uint)EventGuideQuestID].Raised.SequenceEqual([(5, 0, (object?)player)]), "event 5 of kind 0 (the operation)");

        // The NPC blocks, the event results and the instance dungeon infos.
        Check(manager.RegisterNpcInteractionBlock("NPC_A", 3) == 1 && manager.RegisterNpcInteractionBlock("NPC_A", 3) == 0 && !manager.IsInteractionAble("NPC_A")
              && manager.UnregisterNpcInteractionBlock("NPC_A", 3) == 1 && manager.IsInteractionAble("NPC_A"), "NPC blocks");
        Check(manager.SetEventResultInfo(20000, 2, 9) && manager.GetEventResultInfo(20000, 2) == 9 && manager.GetEventResultInfo(20000, 1) == 0, "event results");
        Check(manager.SetInsDungeonInfo(4, 11) && manager.GetInsDungeonInfo(4) == 11 && manager.GetInsDungeonInfo(5) == 0, "instance dungeon infos");
        Check(diag.Asserts.SequenceEqual(["CGObjPC_QuestManager::RegisterNPCInteractionBlock: NPC_A"]), "the second block asserts: " + string.Join(" | ", diag.Asserts));
    }

    public static void PlayerQuestMenus()
    {
        using DiagScope diag = new();
        (_, PlayerCharacter player, RecordingLink link, _, _) = QuestPlayer();
        int nMark = link.Sent.Count;
        Check(player.ShowMenu(1001, 4, "SN_TITLE", ["SN_TALK_COMMON_ACCEPT", "SN_NO"], 2, null, null, 0) == 1 && player.Menu.QuestID == 1001, "a menu");
        player.ShowRewardWindow(1001, 3, "SN_REWARD", null);
        List<(ushort Opcode, byte[] Payload)> sent = SentSince(link, nMark);
        Check(sent.Count == 2 && sent[0].Opcode == PlayerCharacter.MsgTalkMenu && sent[1].Opcode == PlayerCharacter.MsgRewardWindow, "0x30D4, 0x3514");
        Check(sent[0].Payload.SequenceEqual(Concat(Bytes((byte)4, (ushort)8), "SN_TITLE"u8.ToArray(), Bytes((byte)2, (ushort)21), "SN_TALK_COMMON_ACCEPT"u8.ToArray(), Bytes((ushort)5), "SN_NO"u8.ToArray())),
              "kind 4: the title and the items");
        Check(sent[1].Payload.SequenceEqual(Concat(Bytes(1001u, (byte)3, (ushort)9), "SN_REWARD"u8.ToArray())), "the reward window");
        Check(diag.Asserts.Count == 0, "no asserts: " + string.Join(" | ", diag.Asserts));
    }
}

