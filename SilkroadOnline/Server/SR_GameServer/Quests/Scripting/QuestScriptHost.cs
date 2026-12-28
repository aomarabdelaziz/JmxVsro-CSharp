using JmxVsro.GameServer.Quests.Engine;
using JmxVsro.GameServer.Util;
using JmxVsro.Lua;

namespace JmxVsro.GameServer.Quests.Scripting;

/// <summary>
/// The two script states of the quest system and their script data: CQuestScriptHost (sub_869AE0:
/// the quest scripts' state 0xD23718 and data 0xC826F4) and CEventScriptHost (sub_9307A0: the
/// event scripts' state 0xD67548 and data 0xC82780).
/// </summary>
/// <remarks>
/// The original opens each state the first time a host is made (the quest manager's member, every
/// event's member, the local hosts of the list passes) and keeps one state and one data object for
/// the process. Here the quest manager owns one host, made with it; every user shares it.
/// </remarks>
public sealed class QuestScriptHost
{
    /// <summary>The folder of the script files ("./Script/VIETNAM/" in the original).</summary>
    public const string DefaultScriptFolder = "./Script/VIETNAM/";

    /// <summary>The script states and data are made and the functions registered.</summary>
    internal QuestScriptHost(QuestManager manager)
    {
        new QuestScriptFunctions(manager).Register(QuestState);
        new EventScriptFunctions(manager).Register(EventState);
    }

    /// <summary>g_QuestScriptState (0xD23718): the quest scripts' state.</summary>
    public LuaState QuestState { get; } = new();
    /// <summary>g_EventScriptState (0xD67548): the event scripts' state.</summary>
    public LuaState EventState { get; } = new();
    /// <summary>g_pQuestScriptData (0xC826F4).</summary>
    public QuestScriptData QuestData { get; } = new();
    /// <summary>g_pEventScriptData (0xC82780).</summary>
    public QuestScriptData EventData { get; } = new();

    /// <summary>
    /// The folder the script files are loaded from. Deviation: the original has the folder fixed
    /// (<see cref="DefaultScriptFolder"/>, relative to the working folder); here it can be set
    /// (tests, a server started from another folder).
    /// </summary>
    public string ScriptFolder { get; set; } = DefaultScriptFolder;

    /// <summary>QuestScript_LoadFiles (sub_869B60): every "*.sct" file of the folder run in the quest scripts' state.</summary>
    public bool LoadQuestFiles() => LoadFiles(QuestState);

    /// <summary>EventScript_LoadFiles (sub_930820): the same into the event scripts' state.</summary>
    public bool LoadEventFiles() => LoadFiles(EventState);

    /// <summary>
    /// The script files of the folder ("*.sct") run in the state one after another; a file that
    /// fails asserts and stops the load (false). True otherwise, also without a file or a folder.
    /// </summary>
    /// <remarks>
    /// The files run in the order of their names, ignoring case: the order FindFirstFileA /
    /// FindNextFileA give on NTFS, on every file system here.
    /// </remarks>
    private bool LoadFiles(LuaState state)
    {
        string[] files;
        try
        {
            files = Directory.GetFiles(ScriptFolder, "*.sct");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return true;
        }
        Array.Sort(files, StringComparer.OrdinalIgnoreCase);
        foreach (string file in files)
        {
            string path = Path.Combine(ScriptFolder, Path.GetFileName(file));
            if (!state.DoFile(path))
            {
                Diagnostics.AssertFail("QuestScript_LoadFiles: " + path + ": " + state.LastError);
                return false;
            }
        }
        return true;
    }
}
