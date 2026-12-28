using JmxVsro.GameServer.Quests.Engine;
using JmxVsro.Lua;

namespace JmxVsro.GameServer.Quests.Scripting;

/// <summary>
/// The event script functions (NormalEvent.cpp, 0x930A30 .. 0x933010): what the event scripts call
/// while they run. They fill the event block of the event script data
/// (<see cref="QuestScriptHost.EventData"/>) or act on its player and object.
/// </summary>
/// <remarks>
/// The table is in EventScriptFunctions.Table.cs (the original's order), the functions not ported
/// yet in EventScriptFunctions.Pending.cs.
/// </remarks>
internal sealed partial class EventScriptFunctions(QuestManager manager)
{
    private readonly QuestManager _manager = manager;

    private QuestScriptData Data => _manager.Scripts.EventData;

    /// <summary>
    /// EventScript_RegisterFunctions (sub_933210): every function registered into the state under
    /// its script names, in the original's order.
    /// </summary>
    public void Register(LuaState state)
    {
        foreach ((string name, LuaHostFunction function) in CreateTable())
            state.Register(name, function);
    }

    /// <summary>EvNum: the number argument, 0 when missing.</summary>
    private static double EvNum(LuaArgs args, int n) => args.OptNumber(n);

    /// <summary>EvStr: the string argument, null when missing.</summary>
    private static string? EvStr(LuaArgs args, int n) => args.OptString(n);

    /// <summary>PushEventName: as the quest scripts' PushName (a missing string is pushed as "").</summary>
    private static void PushEventName(List<string> list, string? text) => list.Add(text ?? string.Empty);

    /// <summary>A function not ported yet: its name is noted once; no results.</summary>
    private static int NotPorted(LuaArgs args)
    {
        QuestNotes.NotPorted("the event script function " + args.FunctionName);
        return 0;
    }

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
