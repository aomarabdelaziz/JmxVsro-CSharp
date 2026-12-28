using JmxVsro.BSLib.DB;
using JmxVsro.GameServer.Quests.Engine;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.GameServer.Objects.Player;

/// <summary>
/// CGObjPC_QuestManager (GObjPC_QuestManager.cpp; CGObjPC::m_QuestManager, +0x1D98): the quests of
/// a player (their records, quest data, contents lines, NPC marks and time limits), the volatile data
/// of the events, the NPC interaction blocks of the quests, the result infos of the events and the
/// instance dungeon infos. The quest scripts reach it through the player's quest slots.
/// </summary>
/// <remarks>
/// <para>
/// The original keeps the quests in a map by ID and a list in load order; the port keeps both
/// (<see cref="Quests"/> by ID, ordered as the std::map, and <see cref="InLoadOrder"/>). The pooled
/// records of the original (sQuestManagerData, sQuestContents, sEventData, sEventResult) are plain
/// objects here.
/// </para>
/// <para>
/// The partials: this file (the load, the release, the save, the stream, the lookups),
/// PlayerQuestManager.Status.cs (the quest updates of the scripts), PlayerQuestManager.Records.cs
/// (the new quests, the achievement counts, the accepted / completed IDs) and
/// PlayerQuestManager.Requests.cs (the quest requests, the NPC blocks, the event result and instance
/// dungeon infos).
/// </para>
/// </remarks>
public sealed partial class PlayerQuestManager
{
    /// <summary>The bytes of an event's volatile data (sEventData +05, 0x3C).</summary>
    public const int EventDataSlots = 0x3C / 4;

    private readonly PlayerCharacter _owner;
    private readonly SortedDictionary<uint, QuestEntry> _quests = [];
    private readonly List<QuestEntry> _inLoadOrder = [];
    private readonly SortedDictionary<uint, object?[]> _eventData = [];
    private readonly SortedDictionary<string, uint> _npcBlocks = new(StringComparer.Ordinal);
    private readonly SortedDictionary<uint, (byte Kind, byte Result)> _eventResults = [];
    private readonly SortedDictionary<uint, uint> _insDungeonInfos = [];
    private bool _bInitialized;

    /// <summary>sub_56F290 (CGObjPC::ctor): the containers of the player's quest manager.</summary>
    public PlayerQuestManager(PlayerCharacter owner)
    {
        ArgumentNullException.ThrowIfNull(owner);
        _owner = owner;
    }

    /// <summary>The statuses of a finished quest (4, 5, 6).</summary>
    public static bool IsFinished(byte byStatus) => byStatus is 4 or 5 or 6;

    /// <summary>The statuses of an active quest (1, 7, 8).</summary>
    public static bool IsActiveStatus(byte byStatus) => byStatus is 1 or 7 or 8;

    /// <summary>+04 m_mapQuest: the quests by ID.</summary>
    public IReadOnlyDictionary<uint, QuestEntry> Quests => _quests;
    /// <summary>+10 m_listQuest: the quests in load order.</summary>
    public IReadOnlyList<QuestEntry> InLoadOrder => _inLoadOrder;
    /// <summary>+1C m_mapEventData: the volatile data of the events by ID (IGObj::GetVolatileEventData).</summary>
    public IReadOnlyDictionary<uint, object?[]> EventData => _eventData;
    /// <summary>+2C m_mapNpcBlock: the NPC interaction blocks of the quests (name, value).</summary>
    public IReadOnlyDictionary<string, uint> NpcBlocks => _npcBlocks;

    /// <summary>
    /// CGObjPC_QuestManager::Init (sub_56F4F0; CGObjPC::vf212): every record whose quest the
    /// reference data has becomes a quest of the player; a record of status 0 is set to 4 with its
    /// quest data 0. The active quests (1 / 7 / 8) and status 4 are announced to the quest manager
    /// (OnQuestAdded). The list is emptied, the quest blocks reset (slot 165).
    /// </summary>
    /// <remarks>
    /// A record whose quest the reference data does not know is dropped from the list (the original
    /// leaks it); the port gives it back to its table. Without a game (a test load) nothing is
    /// announced and the quest blocks are only cleared.
    /// </remarks>
    public bool Load(Game? game, List<InstanceQuest> rows, ReferenceData refData)
    {
        foreach (InstanceQuest record in rows)
        {
            record.ClearAllDirty();
            if (refData.FindQuest(unchecked((uint)record.QuestID)) is not { } refQuest)
            {
                record.Owner?.FreeRecord(record);
                continue;
            }
            if (record.Status == 0)
            {
                record.Status = 4;
                record.QuestData1 = 0;
                record.QuestData2 = 0;
            }
            QuestEntry entry = new(refQuest, record);
            _quests[unchecked((uint)record.QuestID)] = entry;
            _inLoadOrder.Add(entry);
            if (game != null && record.Status is 1 or 7 or 8 or 4)
                game.Quests.OnQuestAdded(entry.QuestID, _owner);
        }
        rows.Clear();
        _bInitialized = true;
        ResetQuestBlock(game);
        return true;
    }

    /// <summary>
    /// sub_56F770 (AddAutoQuests; WriteToStream): the automatic quests the player has not got and
    /// whose minimum level he has are added (PrepareQuestData, status 1, saved, announced); the event
    /// objects he has no data for get their data (zeroed) and are announced (OnEventAdded). False
    /// (asserted) when a quest cannot be prepared.
    /// </summary>
    public bool AddAutoQuests(Game game)
    {
        QuestManager manager = game.Quests;
        foreach (QuestObject quest in manager.AutoQuests)
        {
            if (_quests.ContainsKey(quest.ID))
                continue;
            if (_owner.Level < quest.MinLevel)
                continue;
            if (PrepareQuestData(game, quest.ID) != 0)
            {
                Diagnostics.AssertFail("CGObjPC_QuestManager::AddAutoQuests: PrepareQuestData");
                return false;
            }
            UpdateQuestStatus(game, quest.ID, 1, true, false);
            SaveQuestNow(game, quest.ID);
            manager.OnQuestAdded(quest.ID, _owner);
        }
        foreach (QuestObject evt in manager.EventObjects)
        {
            if (_eventData.ContainsKey(evt.ID))
                continue;
            _eventData.Add(evt.ID, new object?[EventDataSlots]);
            manager.OnEventAdded(evt.ID, _owner);
        }
        return true;
    }

    /// <summary>
    /// CGObjPC_QuestManager::Clear (sub_56F9A0; CGObjPC::vf214): the event data, the quests (their
    /// records back to the _CHARQUEST table), the instance dungeon infos, the event results and the
    /// NPC blocks go.
    /// </summary>
    public void Clear()
    {
        _eventData.Clear();
        foreach (QuestEntry entry in _quests.Values)
        {
            entry.Contents.Clear();
            entry.NpcIDs.Clear();
            entry.Record.Owner?.FreeRecord(entry.Record);
        }
        _inLoadOrder.Clear();
        _quests.Clear();
        _insDungeonInfos.Clear();
        _eventResults.Clear();
        _npcBlocks.Clear();
        _bInitialized = false;
    }

    /// <summary>
    /// CGObjPC_QuestManager::CollectUpdateQueries (sub_56FDF0; CGObjPC::vf320): per quest, in the order
    /// of the IDs, the quest data into the record, then the UPDATE of its dirty group 2 when one was
    /// built.
    /// </summary>
    public void CollectUpdateQueries(List<string> queries)
    {
        foreach (QuestEntry entry in _quests.Values)
        {
            entry.StoreQuestData();
            entry.Record.BuildUpdate(out string sql, 2);
            if (sql.Length != 0)
                queries.Add(sql);
        }
    }

    /// <summary>sub_56FF50 (FindQuestData): the quest of the ID, null without one.</summary>
    public QuestEntry? Find(uint dwQuestID) => _quests.GetValueOrDefault(dwQuestID);

    /// <summary>sub_56FFB0 (FindVolatileEventData): the volatile data of the event, null without one.</summary>
    public object?[]? FindEventData(uint dwID) => _eventData.GetValueOrDefault(dwID);

    /// <summary>
    /// CGObjPC_QuestManager::WriteToStream (sub_570010; CGObjPC::vf294): the automatic quests added
    /// (a failure asserts), then the WORD count and the IDs of the finished quests (4 / 5 / 6), then
    /// the BYTE count and per other quest {ID, the maximum (of the composite item quest service, else
    /// the achievement limit) &lt;&lt; 4 | the achievement count, the divide type, the parts of its mask};
    /// then the accepted / completed IDs of the player are filled again.
    /// </summary>
    /// <remarks>Without a game (a test stream) no automatic quest is added and the limits and divide types are 0.</remarks>
    public void Write(Game? game, ByteStream stream)
    {
        if (game != null && !AddAutoQuests(game))
            Diagnostics.AssertFail("CGObjPC_QuestManager::WriteToStream: AddAutoQuests");

        int nDonePos = stream.WritePos;
        stream.WriteWord(0);
        ushort wDone = 0;
        foreach (QuestEntry entry in _inLoadOrder)
        {
            if (!IsFinished(entry.Status))
                continue;
            ++wDone;
            stream.WriteDword(entry.QuestID);
        }
        BitConverter.TryWriteBytes(stream.Buffer.AsSpan(nDonePos, 2), wDone);

        int nActivePos = stream.WritePos;
        stream.WriteByte(0);
        byte byActive = 0;
        foreach (QuestEntry entry in _inLoadOrder)
        {
            if (IsFinished(entry.Status))
                continue;
            ++byActive;
            byte byMask = entry.FullMask();
            stream.WriteDword(entry.QuestID);
            byte byMax;
            if (_owner.IsQuestByCompositeItem(entry.QuestID))
                byMax = _owner.GetMaxCountOfQuestByCompositeItem(entry.QuestID);
            else
                byMax = game?.Quests.GetAchievementLimit(entry.QuestID) ?? 0;
            stream.WriteByte(unchecked((byte)(GetAchievementCount(entry.QuestID) | (byMax << 4))));
            stream.WriteByte(game?.Quests.GetDivideType(entry.QuestID) ?? 0);
            entry.Write(stream, byMask);
        }
        stream.Buffer[nActivePos] = byActive;
        FillQuestIDVectors();
    }

    /// <summary>sub_570C90 (GetQuestStatus): the status of the record, 4 without the quest.</summary>
    public byte GetQuestStatus(uint dwQuestID) => Find(dwQuestID)?.Status ?? 4;

    /// <summary>Status 1, 7 or 8 (the original reads the status three times).</summary>
    public bool IsActiveQuest(uint dwQuestID) => IsActiveStatus(GetQuestStatus(dwQuestID));

    // The quest table of the shard DB (table 10); null in a test without the database.
    private static DBTable? QuestTable(Game game) => game.QuestTable;
}
