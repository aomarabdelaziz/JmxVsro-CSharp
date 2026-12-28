using JmxVsro.GameServer.Quests.Engine;
using JmxVsro.Lua;

namespace JmxVsro.GameServer.Quests.Scripting;

/// <summary>
/// The quest script functions (QuestBase.cpp, 0x869D70 .. 0x870530, "Lua..."): what the quest
/// scripts call while they run. They fill the script block of the quest script data
/// (<see cref="QuestScriptHost.QuestData"/>) or act on its player.
/// </summary>
/// <remarks>
/// The table is in QuestScriptFunctions.Table.cs (the original's order), the functions not ported
/// yet in QuestScriptFunctions.Pending.cs.
/// </remarks>
internal sealed partial class QuestScriptFunctions(QuestManager manager)
{
    private readonly QuestManager _manager = manager;

    private QuestScriptData Data => _manager.Scripts.QuestData;
    private QuestScriptBlock Block => Data.Block;

    /// <summary>
    /// QuestScript_RegisterFunctions (sub_8706B0): every function registered into the state under
    /// its script names, in the original's order (a later name replaces an earlier one).
    /// </summary>
    public void Register(LuaState state)
    {
        foreach ((string name, LuaHostFunction function) in CreateTable())
            state.Register(name, function);
    }

    // The argument helpers of QuestBase.cpp (CScriptState::OptNumber / OptString).

    /// <summary>ArgNum: the number argument, 0 when missing.</summary>
    private static double ArgNum(LuaArgs args, int n) => args.OptNumber(n);

    /// <summary>ArgInt: the number argument truncated to an int.</summary>
    private static int ArgInt(LuaArgs args, int n) => (int)args.OptNumber(n);

    /// <summary>ArgI64: the number argument stored with a 64-bit fistp; only the low DWORD is used.</summary>
    private static uint ArgI64(LuaArgs args, int n) => unchecked((uint)(long)args.OptNumber(n));

    /// <summary>ArgStr: the string argument, null when missing.</summary>
    private static string? ArgStr(LuaArgs args, int n) => args.OptString(n);

    /// <summary>
    /// PushName: a string pushed onto a name list of the block. Deviation: a missing string is
    /// pushed as "" (the original takes strlen of NULL and crashes).
    /// </summary>
    private static void PushName(List<string> list, string? text) => list.Add(text ?? string.Empty);

    /// <summary>A function not ported yet: its name is noted once; no results.</summary>
    private static int NotPorted(LuaArgs args)
    {
        QuestNotes.NotPorted("the quest script function " + args.FunctionName);
        return 0;
    }

    /// <summary>sub_86BA00 "LuaSetRealTime": flag 0x100000 of the quest. No results.</summary>
    private int LuaSetRealTime(LuaArgs args)
    {
        Block.Flags |= 0x100000;
        return 0;
    }

    /// <summary>sub_86C9B0 "LuaInsertQuest" (value, kind, name): one entry of the quest list (ListB). No results.</summary>
    private int LuaInsertQuest(LuaArgs args)
    {
        double dValue = ArgNum(args, 1);
        QuestScriptNameList list = Data.ListB;
        int nCount = list.Count;
        list.Value = unchecked((uint)(int)dValue);
        PushName(list.Kinds, ArgStr(args, 2));
        PushName(list.Names, ArgStr(args, 3));
        list.Count = nCount + 1;
        return 0;
    }
}
