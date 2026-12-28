using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Content;
using JmxVsro.GameServer.Quests.Events;
using JmxVsro.GameServer.Quests.Scripting;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Engine;

/// <summary>
/// The quest script registry (BasicQuest.cpp, 0x915470 .. 0x916A30): g_vecBasicQuest (0xD6750C),
/// every quest and event object of the scripts, and QuestScripts_Initialize, which fills it, sets
/// every object up and registers it at the quest manager.
/// </summary>
public sealed class QuestRegistry
{
    private readonly Game _game;
    private readonly QuestManager _manager;
    private readonly List<QuestObject> _objects = [];

    internal QuestRegistry(Game game, QuestManager manager)
    {
        _game = game;
        _manager = manager;
    }

    /// <summary>g_vecBasicQuest: the objects, sorted by the level of their quest after the set-up.</summary>
    public IReadOnlyList<QuestObject> Objects => _objects;

    /// <summary>sub_9186A0 (BasicQuest_GetCount): the objects.</summary>
    public int Count => _objects.Count;

    /// <summary>
    /// The object of the ID (the search over g_vecBasicQuest the script functions inline, slot 6),
    /// null without one.
    /// </summary>
    public QuestObject? FindByID(uint dwID)
    {
        foreach (QuestObject quest in _objects)
        {
            if (quest.ID == dwID)
                return quest;
        }
        return null;
    }

    /// <summary>
    /// sub_915470 (QuestScripts_Initialize): the events and the objects of the content
    /// (<see cref="QuestContent"/>), the objects of the script lists, the set-up of every one,
    /// the sort by the level of the quest, then the scripts' event handler.
    /// </summary>
    /// <remarks>
    /// Deviation: the sort is stable (the original's std::sort is not: the order of objects of one
    /// level is the one they were added in here).
    /// </remarks>
    public byte Initialize()
    {
        QuestServer server = _manager.Server;
        _objects.AddRange(QuestContent.CreateEvents(_game, server));
        _objects.AddRange(QuestContent.CreateObjects(_game));
        LoadLists();
        InitializeAll(server);
        QuestObject[] sorted = [.. _objects.OrderBy(q => (byte)server.GetQuestLevelByCodeName(q.CodeName))];
        _objects.Clear();
        _objects.AddRange(sorted);
        server.SetQuestEventHandler(QuestContent.CreateEventHandler(_game, _manager));
        return 1;
    }

    /// <summary>
    /// sub_916430 (QuestScripts_LoadLists): the event list of the event scripts ("EVENT_LIST()")
    /// makes a CEventAType per name, the quest list of the quest scripts ("QUEST_LIST()") a
    /// CQuestAType per name.
    /// </summary>
    private void LoadLists()
    {
        QuestScriptHost scripts = _manager.Scripts;
        foreach (string name in RunEventList(scripts))
            _objects.Add(new EventAType(name));
        foreach (string name in RunQuestList(scripts))
            _objects.Add(new QuestAType(name));
    }

    // The event list pass: the list emptied, the script files run, "EVENT_LIST()" called; the
    // names it listed (copied: a set-up may run the scripts again).
    private static string[] RunEventList(QuestScriptHost scripts)
    {
        QuestScriptData data = scripts.EventData.ResetListCounts();
        scripts.LoadEventFiles();
        scripts.EventState.DoString("EVENT_LIST()");
        return [.. data.ListA.Names.Take(data.ListA.Count)];
    }

    // The quest list pass: the block reset, the script files run, "QUEST_LIST()" called.
    private static string[] RunQuestList(QuestScriptHost scripts)
    {
        QuestScriptData data = scripts.QuestData;
        data.ResetQuestBlock();
        scripts.LoadQuestFiles();
        scripts.QuestState.DoString("QUEST_LIST()");
        return [.. data.ListB.Names.Take(data.ListB.Count)];
    }

    /// <summary>
    /// sub_916710 (QuestScripts_InitializeAll): every object is set up and registered. The first
    /// gets slot 15 first. An object the event list names gets slot 18 for every entry of its name;
    /// one the quest list names slot 19; another slot 17, logged when it fails. An object set up by
    /// a list or by slot 17 is registered (RegisterQuest) and logged.
    /// </summary>
    private void InitializeAll(QuestServer server)
    {
        bool bRegister = false;
        QuestScriptHost scripts = _manager.Scripts;
        string[] events = RunEventList(scripts);
        string[] quests = RunQuestList(scripts);
        for (int n = 0; n < _objects.Count; ++n)
        {
            QuestObject quest = _objects[n];
            if (n == 0)
                quest.Slot15(_game);
            bool bEvent = false;
            foreach (string name in events)
            {
                if (string.Equals(name, quest.CodeName, StringComparison.Ordinal))
                {
                    quest.InitializeFromEventList(_game, quest.CodeName);
                    bEvent = true;
                    bRegister = true;
                }
            }
            bool bQuestList = Array.Exists(quests, name => string.Equals(name, quest.CodeName, StringComparison.Ordinal));
            bool bDoRegister;
            if (bQuestList)
            {
                quest.InitializeFromQuestList(_game);
                bDoRegister = true;
            }
            else if (bEvent)
            {
                bDoRegister = bRegister;
            }
            else if (quest.Initialize(_game) != 0)
            {
                bDoRegister = true;
            }
            else
            {
                server.Log(LogFlags.Warning, $"quest initialize fail [{(int)quest.ID}][{quest.CodeName}] : basic skill play");
                bDoRegister = bRegister;
            }
            if (bDoRegister)
            {
                server.RegisterQuest(quest.ID, quest);
                server.Log(LogFlags.Notify, $"quest initialize [{(int)quest.ID}][{quest.CodeName}]");
                bRegister = false;
            }
        }
    }
}
