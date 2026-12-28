using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Engine;
using JmxVsro.GameServer.Quests.Events;
using JmxVsro.Lua;

namespace JmxVsro.GameServer.Quests.Scripting;

/// <summary>
/// The event script functions (NormalEvent.cpp, 0x930A30 .. 0x933010): what the event scripts call
/// while they run. They fill the event block of the event script data
/// (<see cref="QuestScriptHost.EventData"/>) or act on its player and object.
/// </summary>
/// <remarks>
/// The table is in EventScriptFunctions.Table.cs (the original's order), the functions in
/// EventScriptFunctions.Functions.cs. Deviations: where the original writes past an array of the
/// event data for a bad script index, or calls through a missing player / object of the data, the
/// script call fails with a Lua error instead (<see cref="Register"/>, <see cref="Pc"/>).
/// </remarks>
internal sealed partial class EventScriptFunctions(QuestManager manager)
{
    private readonly QuestManager _manager = manager;

    private QuestScriptData Data => _manager.Scripts.EventData;
    private Game Game => _manager.Game;

    /// <summary>
    /// EventScript_RegisterFunctions (sub_933210): every function registered into the state under
    /// its script names, in the original's order.
    /// </summary>
    /// <remarks>
    /// Deviation: an index of a script argument outside an array of the event data (the original
    /// writes past it) fails the call with a Lua error.
    /// </remarks>
    public void Register(LuaState state)
    {
        foreach ((string name, LuaHostFunction function) in CreateTable())
        {
            LuaHostFunction fn = function;
            state.Register(name, args =>
            {
                try
                {
                    return fn(args);
                }
                catch (IndexOutOfRangeException)
                {
                    throw args.Error(args.FunctionName + ": an index outside the script data");
                }
            });
        }
    }

    /// <summary>EvInt: the number argument truncated to an int.</summary>
    private static int EvInt(LuaArgs args, int n) => (int)args.OptNumber(n);

    /// <summary>
    /// The player of the event data (+0x770). Deviation: without a player (the original calls
    /// through NULL) the call fails with a Lua error.
    /// </summary>
    private PlayerCharacter Pc(LuaArgs args) =>
        Data.Player as PlayerCharacter ?? throw args.Error(args.FunctionName + ": no player");

    /// <summary>
    /// FindEventByID: the event of the ID in g_vecEventObject (slot 6 GetID); an object that is not
    /// a CNormalEvent counts as not found.
    /// </summary>
    private NormalEvent? FindEventByID(uint dwID)
    {
        IReadOnlyList<QuestObject> events = _manager.EventObjects;
        for (int i = 0; i < events.Count; ++i)
        {
            if (events[i].ID == dwID)
                return events[i] as NormalEvent;
        }
        return null;
    }

    /// <summary>IsEventKey: the key test of the string lists (CompareStringA, locale 0x400, flags 0; the key first).</summary>
    private static bool IsEventKey(string key, string? name) => QuestServer.CompareText(key, name ?? string.Empty) == 0;

    /// <summary>EvNum: the number argument, 0 when missing.</summary>
    private static double EvNum(LuaArgs args, int n) => args.OptNumber(n);

    /// <summary>EvStr: the string argument, null when missing.</summary>
    private static string? EvStr(LuaArgs args, int n) => args.OptString(n);

    /// <summary>PushEventName: as the quest scripts' PushName (a missing string is pushed as "").</summary>
    private static void PushEventName(List<string> list, string? text) => list.Add(text ?? string.Empty);

    /// <summary>ReturnConst_0_6 (0x559C70, folded): "LuaHisilkroadUpdate" and "LuaChkRevItem" do nothing. No results.</summary>
    private static int LuaReturnZero(LuaArgs args) => 0;

    /// <summary>sub_9322E0 "LuaNpcSpownCount": the NPC spawn count of the event script data goes up. No results.</summary>
    private int LuaNpcSpownCount(LuaArgs args)
    {
        ++Data.NpcSpawnCount;
        return 0;
    }

    /// <summary>sub_9322F0 "LuaInsertEvent" (value, kind, name): one entry of the event list (ListA). No results.</summary>
    private int LuaInsertEvent(LuaArgs args)
    {
        double dValue = EvNum(args, 1);
        QuestScriptNameList list = Data.ListA;
        int nCount = list.Count;
        list.Value = unchecked((uint)(int)dValue);
        PushEventName(list.Kinds, EvStr(args, 2));
        PushEventName(list.Names, EvStr(args, 3));
        list.Count = nCount + 1;
        return 0;
    }
}
