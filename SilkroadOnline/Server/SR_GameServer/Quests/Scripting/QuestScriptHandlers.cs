using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Engine;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Scripting;

/// <summary>
/// The base of the quest script event handlers of QuestBase.cpp (COnDead, COnUpdate, ...): the
/// quest manager whose script state they run, and the quest of their handler texts (346, the one
/// quest of the Hwan instance scripts).
/// </summary>
public abstract class QuestScriptHandler(QuestManager manager) : GameEventHandler
{
    /// <summary>The quest whose name the handler texts carry and whose data COnLeaveWorld clears.</summary>
    public const uint ScriptQuestID = 346;

    /// <summary>The text buffer of the handlers: StringCchPrintfA gets 0x100 (255 characters and the terminator).</summary>
    private const int MaxText = 0x100 - 1;

    /// <summary>The quest manager of the handler.</summary>
    protected QuestManager Manager { get; } = manager;

    /// <summary>The script block of the quest script data.</summary>
    protected QuestScriptBlock Block => Manager.Scripts.QuestData.Block;

    /// <summary>The text as StringCchPrintfA leaves it in the 0x100 buffer (cut to 255 characters).</summary>
    protected static string Cut(string text) => text.Length > MaxText ? text[..MaxText] : text;

    /// <summary>The search of g_vecBasicQuest for the quest 346 the handlers run (its result has no use).</summary>
    protected void FindScriptQuest() => Manager.Registry.FindByID(ScriptQuestID);

    /// <summary>The text run in the quest scripts' state; false when it fails.</summary>
    protected bool Run(string text) => Manager.Scripts.QuestState.DoString(Cut(text));
}

/// <summary>
/// COnDead (vftable, QuestBase.h; vf01 0x869640): the handler LuaMobSpawn adds to a spawned
/// monster (kind 0, event 2): the object and the player of the event into the quest script block,
/// then "HandlerOnDead_&lt;quest 346's name&gt;()" run in the quest scripts' state (a failure
/// asserts). 0.
/// </summary>
public sealed class COnDead(QuestManager manager) : QuestScriptHandler(manager)
{
    /// <inheritdoc/>
    public override int Handle(GameEventArg arg)
    {
        object? obj = arg.ReadObject();
        object? player = arg.ReadObject();
        string text = $"HandlerOnDead_{Manager.Server.GetQuestName(ScriptQuestID)}()";
        Block.Player = player as GameObject;
        Block.Object = obj as GameObject;
        FindScriptQuest();
        if (!Run(text))
            Diagnostics.AssertFail("COnDead: " + Manager.Scripts.QuestState.LastError);
        return 0;
    }
}

/// <summary>
/// COnUpdate (vf01 0x869740; C136): the world layer handler of event 19 (LuaFixEventRegister kind
/// 3): without a player 2; else the player into the block and "HandlerOnUpdate_&lt;quest 346's
/// name&gt;()" run (a failure asserts). 0.
/// </summary>
public sealed class COnUpdate(QuestManager manager) : QuestScriptHandler(manager)
{
    /// <inheritdoc/>
    public override int Handle(GameEventArg arg)
    {
        if (arg.ReadObject() is not GameObject player)
            return 2;
        string text = $"HandlerOnUpdate_{Manager.Server.GetQuestName(ScriptQuestID)}()";
        Block.Player = player;
        FindScriptQuest();
        if (!Run(text))
            Diagnostics.AssertFail("COnUpdate: " + Manager.Scripts.QuestState.LastError);
        return 0;
    }
}

/// <summary>
/// COnLeaveWorld (vf01 0x869840; C136): the player's handler of event 4 (LuaFixEventRegister kind
/// 4): when the low DWORD of the world layer value "QNO_CH_HWAN_1_1_Step" is 4 or less, m_bStarted
/// of the quest 346's data is cleared (with quest data; saved); the handler unlinks itself. 0.
/// </summary>
public sealed class COnLeaveWorld(QuestManager manager) : QuestScriptHandler(manager)
{
    /// <summary>The world layer value the handler reads.</summary>
    public const string StepName = "QNO_CH_HWAN_1_1_Step";

    /// <inheritdoc/>
    public override int Handle(GameEventArg arg)
    {
        if (arg.ReadObject() is PlayerCharacter pc && pc.GetWorldLayerDataLow(StepName) <= 4)
        {
            if (pc.GetQuestData(ScriptQuestID) is { } entry)
            {
                new BasicQuestData(entry.Data).Started = 0;
                pc.SaveQuestNow(Manager.Game, ScriptQuestID);
            }
        }
        Unlink();
        return 0;
    }
}

/// <summary>
/// COnEnterWorld (vf01 0x8698C0; C136): the player's handler of event 3 (LuaFixEventRegister kind
/// 1): "HandlerOnEnterWorld_&lt;quest 346's name&gt;(&lt;world ID&gt;)" run with the player and the
/// handler's event handlers in the block (the result is not checked); the handler unlinks itself. 0.
/// </summary>
public sealed class COnEnterWorld(QuestManager manager) : QuestScriptHandler(manager)
{
    /// <inheritdoc/>
    public override int Handle(GameEventArg arg)
    {
        GameObject? player = arg.ReadObject() as GameObject;
        string name = Manager.Server.GetQuestName(ScriptQuestID);
        ushort wWorld = player?.WorldID ?? 0;
        string text = $"HandlerOnEnterWorld_{name}({wWorld})";
        Block.Player = player;
        Block.Handlers = Handlers;
        Run(text);
        Unlink();
        return 0;
    }
}

/// <summary>
/// COnInstanceInvitaionAnswered (slot 1 ReturnConst_0_4 0x537ED0; C136): the player's handler of
/// event 24 (LuaFixEventRegister kind 2): 0, the argument is not read.
/// </summary>
public sealed class COnInstanceInvitaionAnswered(QuestManager manager) : QuestScriptHandler(manager)
{
    /// <inheritdoc/>
    public override int Handle(GameEventArg arg) => 0;
}

/// <summary>
/// COnEventZoneEntered (vftable 0xB13950; slot 1 ReturnConst_3 0x8DBAA0): the player's handler
/// of event 25 (LuaFixEventRegister kind 5): 3, the argument is not read. The Hwan quests derive
/// their OnEventZoneEntered from it.
/// </summary>
public class COnEventZoneEntered(QuestManager manager) : QuestScriptHandler(manager)
{
    /// <inheritdoc/>
    public override int Handle(GameEventArg arg) => 3;
}

/// <summary>
/// COnSetupQuest (vftable 0xB1398C; vf01 0x8699A0; C129): the handler LuaEventRegister adds to the
/// global event 17: for the quest 346 (else 2) "HandlerSetupQuest_&lt;quest 346's name&gt;(&lt;world
/// ID&gt;)" run with the quest ID 346 and the object in the block (a failure asserts). 0.
/// </summary>
public sealed class COnSetupQuest(QuestManager manager) : QuestScriptHandler(manager)
{
    /// <inheritdoc/>
    public override int Handle(GameEventArg arg)
    {
        GameObject? obj = arg.ReadObject() as GameObject;
        uint dwQuestID = arg.ReadUInt32();
        if (dwQuestID != ScriptQuestID)
            return 2;
        string name = Manager.Server.GetQuestName(ScriptQuestID);
        ushort wWorld = obj?.WorldID ?? 0;
        string text = $"HandlerSetupQuest_{name}({wWorld})";
        FindScriptQuest();
        Block.QuestID = ScriptQuestID;
        Block.Player = obj;
        if (!Run(text))
            Diagnostics.AssertFail("COnSetupQuest: " + Manager.Scripts.QuestState.LastError);
        return 0;
    }
}
