using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Engine;
using JmxVsro.Lua;

namespace JmxVsro.GameServer.Quests.Scripting;

/// <summary>
/// The quest script functions (QuestBase.cpp, 0x869D70 .. 0x870530, "Lua..."): what the quest
/// scripts call while they run. They fill the script block of the quest script data
/// (<see cref="QuestScriptHost.QuestData"/>) or act on its player.
/// </summary>
/// <remarks>
/// The table is in QuestScriptFunctions.Table.cs (the original's order); the functions are in
/// QuestScriptFunctions.Setup.cs (the set-up of the block), .Player.cs (the player and its quests)
/// and .World.cs (the world layer values, the spawns and the event handlers of the scripts).
/// Deviations: where the original writes past an array of the block for a bad script index, or
/// calls through a missing player of the block, the script call fails with a Lua error instead
/// (<see cref="Register"/>, <see cref="Pc"/>).
/// </remarks>
internal sealed partial class QuestScriptFunctions(QuestManager manager)
{
    private readonly QuestManager _manager = manager;

    private QuestScriptData Data => _manager.Scripts.QuestData;
    private QuestScriptBlock Block => Data.Block;
    private Game Game => _manager.Game;
    private LuaState State => _manager.Scripts.QuestState;

    /// <summary>
    /// QuestScript_RegisterFunctions (sub_8706B0): every function registered into the state under
    /// its script names, in the original's order (a later name replaces an earlier one).
    /// </summary>
    /// <remarks>
    /// Deviation: an index of a script argument outside an array of the block (the original writes
    /// past it) fails the call with a Lua error.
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

    /// <summary>
    /// The player of the block (m_pPlayer). Deviation: without a player (the original calls
    /// through NULL) the call fails with a Lua error.
    /// </summary>
    private PlayerCharacter Pc(LuaArgs args) =>
        Block.Player as PlayerCharacter ?? throw args.Error(args.FunctionName + ": no player");

    /// <summary>
    /// FindQuestByID: the quest of the ID in g_vecBasicQuest. A quest object that is not a
    /// CBasicQuest (an event) counts as not found (the original uses it as a quest).
    /// </summary>
    private BasicQuest? FindQuestByID(uint dwID) => _manager.Registry.FindByID(dwID) as BasicQuest;

    /// <summary>IsKey: the NAME == key test of the string lists (CompareStringA, locale 0x400, flags 0).</summary>
    private static bool IsKey(string? name, string? key) => QuestServer.CompareText(name ?? string.Empty, key ?? string.Empty) == 0;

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
