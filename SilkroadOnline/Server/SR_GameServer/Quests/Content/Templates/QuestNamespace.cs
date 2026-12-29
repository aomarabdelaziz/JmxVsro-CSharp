using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Engine;
using JmxVsro.GameServer.Quests.Scripting;
using JmxVsro.GameServer.Util;
using JmxVsro.GameServer.World;

namespace JmxVsro.GameServer.Quests.Content.Templates;

/// <summary>
/// The globals of a quest's RTTI namespace in QuestTemplates.h (e.g. <c>QNO_CH_HWAN_2_1::</c>):
/// NS::g_dwQuestID (the quest ID, 0 until a handler looks it up), NS::g_pQuestServer (the quest
/// server, set by the quest's set-up) and NS::g_InstanceWorld (the GOBJ_POSITION of the quest's
/// instance world, .data {1, 1}, set by SetupConfig), plus the handlers of the namespace the
/// shapes make (<c>new NS::OnEnterWorld</c> ...) as virtual factories.
/// </summary>
/// <remarks>
/// <para>
/// One object per quest class, owned by the quest object (no statics): a quest with handlers
/// declares a nested <c>sealed class Ns : QuestNamespace</c> that overrides the factories of the
/// handlers its namespace has, keeps one instance (<c>public Ns Handlers { get; } = new();</c>) and
/// passes it to the handlers it makes. A factory the namespace does not override asserts and
/// answers null (the shapes then skip the registration).
/// </para>
/// <para>
/// The layer value names ("&lt;NS&gt;_Step" ...) are built once per name (<see cref="Layer"/>) so the
/// per-tick handlers do not allocate.
/// </para>
/// </remarks>
public class QuestNamespace
{
    private readonly Dictionary<string, string> _layerNames = new(StringComparer.Ordinal);

    /// <param name="name">The namespace name (#NS): the prefix of the world layer values.</param>
    /// <param name="questCodeName">
    /// The code name GetQuestIDByCodeName looks up (QUEST_ON_SETUP_INSTANCE_NAMED: the namespace
    /// QNO_TQ_BAEKRYEOUNG_10 looks up QNO_TQ_BAEKRYOUNG_10); null: <paramref name="name"/>.
    /// </param>
    public QuestNamespace(string name, string? questCodeName = null)
    {
        Name = name;
        QuestCodeName = questCodeName ?? name;
    }

    /// <summary>#NS: the namespace name, the prefix of the world layer values.</summary>
    public string Name { get; }

    /// <summary>The code name the quest ID is looked up by (usually <see cref="Name"/>).</summary>
    public string QuestCodeName { get; }

    /// <summary>NS::g_dwQuestID: the quest ID, 0 until a handler looks it up.</summary>
    public uint QuestID { get; set; }

    /// <summary>NS::g_pQuestServer: the quest server, set by the quest's set-up (null before).</summary>
    public QuestServer? Server { get; set; }

    /// <summary>NS::g_InstanceWorld.wGameWorldID: the game world of the quest's instance world (1 before the set-up).</summary>
    public ushort InstanceWorldID { get; set; } = 1;

    /// <summary>NS::g_InstanceWorld.wRegionID (the second WORD; 1).</summary>
    public ushort InstanceRegionID { get; set; } = 1;

    /// <summary>
    /// The "looked up once" pattern of the shapes: with a server (<c>if (server &amp;&amp;
    /// !NS::g_dwQuestID)</c>) and no ID yet the ID of <see cref="QuestCodeName"/> is looked up and
    /// kept. Returns the (possibly still 0) ID.
    /// </summary>
    public uint LookUpQuestID(QuestServer? server)
    {
        if (server != null && QuestID == 0)
            QuestID = server.GetQuestIDByCodeName(QuestCodeName);
        return QuestID;
    }

    /// <summary>The world layer value name "&lt;NS&gt;_&lt;name&gt;" (built once per name).</summary>
    public string Layer(string name)
    {
        if (!_layerNames.TryGetValue(name, out string? full))
            _layerNames.Add(name, full = Name + "_" + name);
        return full;
    }

    /// <summary>The object is in the quest's instance world (GetWorldID(&amp;pos)-&gt;wGameWorldID == g_InstanceWorld.wGameWorldID).</summary>
    public bool InInstanceWorld(GameObject obj) => obj.WorldID == InstanceWorldID;

    /// <summary>The handler named <paramref name="what"/> is not declared by this namespace: asserted, null.</summary>
    protected GameEventHandler? Missing(string what)
    {
        Diagnostics.AssertFail($"{Name}::{what}: no handler of the namespace");
        return null;
    }

    /// <summary>new NS::OnEnterWorld.</summary>
    public virtual GameEventHandler? NewOnEnterWorld(Game game) => Missing("OnEnterWorld");

    /// <summary>new NS::OnLeaveWorld (the timer variants implement <see cref="IQuestTimerHolder"/>).</summary>
    public virtual GameEventHandler? NewOnLeaveWorld(Game game) => Missing("OnLeaveWorld");

    /// <summary>new NS::OnInstanceInvitaionAnswered (sic).</summary>
    public virtual GameEventHandler? NewOnInstanceInvitaionAnswered(Game game) => Missing("OnInstanceInvitaionAnswered");

    /// <summary>
    /// new NS::OnEventZoneEntered: by default the folded COnEventZoneEntered (ReturnConst_3
    /// 0x8DBAA0), which every namespace of the area derives from without a body of its own.
    /// </summary>
    public virtual GameEventHandler? NewOnEventZoneEntered(Game game) => new COnEventZoneEntered(game.Quests);

    /// <summary>new NS::OnUpdate (the layer's event 19).</summary>
    public virtual GameEventHandler? NewOnUpdate(Game game) => Missing("OnUpdate");

    /// <summary>new NS::OnDead (the unique monster's event 2).</summary>
    public virtual GameEventHandler? NewOnDead(Game game) => Missing("OnDead");

    /// <summary>new NS::OnDeadForGhost (the ghost's event 2).</summary>
    public virtual GameEventHandler? NewOnDeadForGhost(Game game) => Missing("OnDeadForGhost");

    /// <summary>
    /// The Dead1 / Dead2 handler names of QUEST_ON_UPDATE_HWAN_SOLDIER (<paramref name="nSoldier"/>
    /// 1 / 2; e.g. QNO_CH_HWAN_2_1::OnDeadForSoldier_2_1 / _2_2, QNO_CH_HWAN_1_1::OnDeadForSoldier_1_1
    /// for both).
    /// </summary>
    public virtual GameEventHandler? NewOnDeadForSoldier(Game game, int nSoldier) => Missing("OnDeadForSoldier " + nSoldier);

    /// <summary>new NS::OnDeadForGeneral1 .. 4 (<paramref name="nGeneral"/> 1 .. 4).</summary>
    public virtual GameEventHandler? NewOnDeadForGeneral(Game game, int nGeneral) => Missing("OnDeadForGeneral" + nGeneral);

    /// <summary>new NS::OnPreUseItem.</summary>
    public virtual GameEventHandler? NewOnPreUseItem(Game game) => Missing("OnPreUseItem");

    /// <summary>new NS::OnAfterActivated.</summary>
    public virtual GameEventHandler? NewOnAfterActivated(Game game) => Missing("OnAfterActivated");

    /// <summary>new NS::OnPartyStatusChanged.</summary>
    public virtual GameEventHandler? NewOnPartyStatusChanged(Game game) => Missing("OnPartyStatusChanged");
}

/// <summary>
/// QUEST_EVENT_HANDLER_1(OnLeaveWorld, CEVENTHandler*, m_pTimer): an OnLeaveWorld that holds the
/// handler (+0x24 m_pTimer) it removes when the player leaves.
/// </summary>
public interface IQuestTimerHolder
{
    /// <summary>+24 m_pTimer.</summary>
    GameEventHandler? Timer { get; set; }
}

/// <summary>
/// The base of the handler shapes of QuestTemplates.h: the game (given when the handler is made,
/// GameEventHandler.Handle has none) and the quest's namespace, with the shared fragments
/// (QUEST_FOR_INSTANCE_USERS, QUEST_CLOSE_INSTANCE_WORLD, QUEST_MOB_TALK, the layer DWORDs).
/// </summary>
/// <remarks>
/// The C++ reads the player / dead object of the argument and calls through it without a NULL
/// test in most shapes (a crash); the ports answer 2 (not handled) when the object is missing or
/// is not the expected kind, unless the shape documents another value.
/// </remarks>
public abstract class QuestNsHandler(Game game, QuestNamespace ns) : GameEventHandler
{
    /// <summary>The game.</summary>
    protected Game Game { get; } = game;

    /// <summary>The quest's namespace.</summary>
    protected QuestNamespace Ns { get; } = ns;

    /// <summary>g_pEventGameServer.</summary>
    protected QuestServer Server => Game.Quests.Server;

    /// <summary>The low DWORD of the layer value &lt;NS&gt;_&lt;name&gt; (*QUEST_LAYER_DWORD).</summary>
    protected uint GetLayer(GameObject obj, string name) => obj.GetWorldLayerDataLow(Ns.Layer(name));

    /// <summary>The low DWORD of the layer value &lt;NS&gt;_&lt;name&gt; set (a store through QUEST_LAYER_DWORD; the high DWORD kept).</summary>
    protected void SetLayer(GameObject obj, string name, uint dwValue) => obj.SetWorldLayerDataLow(Ns.Layer(name), dwValue);

    /// <summary>
    /// The 8-byte layer value set (SetWorldLayerData with an __int64 whose high DWORD the binary
    /// leaves unwritten: 0 here).
    /// </summary>
    protected void SetLayer64(GameObject obj, string name, uint dwValue) => obj.SetWorldLayerData(Ns.Layer(name), dwValue);

    /// <summary>
    /// QUEST_LAYER_OBJ: the object a layer value keeps. Deviation: the value keeps the object's
    /// game ID (the original its address), looked up here.
    /// </summary>
    protected GameObject? GetLayerObject(GameObject obj, string name) =>
        GetLayer(obj, name) is var dwID and not 0 ? Game.FindObject(dwID) : null;

    private readonly List<PlayerCharacter> _users = [];

    /// <summary>
    /// The users of the object's instance world (GetInstanceWorldUsers), copied into the handler's
    /// buffer before the walk (QUEST_FOR_INSTANCE_USERS walks the live map; its calls may change
    /// the layer's users). Each walk asks again, as each C++ loop sees the map as it is then. Do
    /// not nest two walks.
    /// </summary>
    protected List<PlayerCharacter> Users(GameObject obj)
    {
        _users.Clear();
        foreach (PlayerObject user in obj.GetInstanceWorldUsers().Values)
        {
            if (user is PlayerCharacter pc)
                _users.Add(pc);
        }
        return _users;
    }

    /// <summary>QUEST_CLOSE_INSTANCE_WORLD: Quest::CGameServer slot 30 with the player's world / layer.</summary>
    protected void CloseInstanceWorld(GameObject obj) =>
        Server.GameWorldMgrSub5F75F0(GameWorldManager.MakeKey(obj.WorldID, obj.LayerID));

    /// <summary>
    /// QUEST_MOB_TALK: the object says the text (CGObj::ChattingByProxy, slot 169). Not ported (the
    /// NPC proxy chat is not ported): noted.
    /// </summary>
    protected static void MobTalk(GameObject? obj, string text)
    {
        _ = obj;
        _ = text;
        QuestNotes.NotPorted("CGObj::ChattingByProxy (slot 169, QUEST_MOB_TALK of the quest handlers)");
    }

    /// <summary>
    /// GetPartyInfo with byFlags bits 1 and 2: the player is in a party that shares the experience
    /// and the items (slot 76).
    /// </summary>
    protected static bool InSharedParty(PlayerCharacter pc) =>
        pc.GetPartyType(out byte byType, out _) && (byType & 1) != 0 && (byType & 2) != 0;

    /// <summary>(float)((double)rand() / 32767.0): a random unit.</summary>
    protected float RandUnit() => (float)(Server.Rand() / 32767.0);
}
