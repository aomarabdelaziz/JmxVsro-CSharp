using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Triggers;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.World;

// The events and triggers of the game worlds (EventArg.cpp: CGameWorldMgr::FindTrigger,
// FindTriggerVariable, FireTriggerEvent, RunTriggerByCodeName, SendNoticeToUsers, ToTargetMode,
// SpawnMonstersAroundUsers, SpawnMonsterAt, Update; EventHandlers.cpp: the global table 0xD15908).
public sealed partial class GameWorldManager
{
    /// <summary>
    /// The global event handlers (0xD15908, a static CEventHandlers of the original): every
    /// IsEventBlocked of an object or a layer tests them too. Held by the world manager of the game.
    /// </summary>
    public EventHandlers GlobalEventHandlers { get; } = new();

    /// <summary>
    /// The quest manager that takes the objects' quest events (Quest::CQuestManager, Phase 8); null
    /// until the quests set it (a raised event then reaches nobody, logged once).
    /// </summary>
    public IQuestEventSink? QuestEvents { get; set; }

    /// <summary>
    /// The game of the manager (set by the game's constructor). The original reaches the game
    /// through its singletons; the trigger events fired from the worlds (a player entering a layer)
    /// reach it here. Null for a manager made alone (the events then fire nothing).
    /// </summary>
    public Game? Game { get; internal set; }

    /// <summary>
    /// sub_5F7390 (Update, every 300 ms): every world's update (<see cref="GameWorld.Update"/>);
    /// nothing without the game.
    /// </summary>
    private void UpdateWorlds()
    {
        if (Game is not { } game)
            return;
        foreach (GameWorld world in _worlds.Values.ToArray())
            world.Update(game);
    }

    /// <summary>sub_5F98D0: the trigger of the ID in the layer, null without the world, the layer or the trigger.</summary>
    public GameTrigger? FindTrigger(uint dwWorldLayer, uint dwTriggerID) =>
        FindWorld((ushort)dwWorldLayer)?.GetLayer((ushort)(dwWorldLayer >> 16))?.FindTrigger(dwTriggerID);

    /// <summary>sub_5F9860: the variable of the scope (<see cref="GameWorld.FindTriggerVariable"/>), null without the world.</summary>
    public GameTriggerVariable? FindTriggerVariable(uint dwWorldLayer, string name, string scope, uint dwTriggerID) =>
        FindWorld((ushort)dwWorldLayer)?.FindTriggerVariable((ushort)(dwWorldLayer >> 16), name, scope, dwTriggerID);

    /// <summary>
    /// sub_5F9890 (FireTriggerEvent): the trigger events of the type in the layer
    /// (<see cref="GameWorldLayer.FireTriggerEvents"/>); nothing without the world, the layer or
    /// the game.
    /// </summary>
    public void FireTriggerEvent(uint dwWorldLayer, uint dwType, GameEventArg arg)
    {
        if (Game is not { } game)
            return;
        GameWorldLayer? layer = FindWorld((ushort)dwWorldLayer)?.GetLayer((ushort)(dwWorldLayer >> 16));
        layer?.FireTriggerEvents(game, dwType, arg);
    }

    /// <summary>
    /// sub_5F9A20 (RunTriggerByCodeName): the trigger of the code name in the layer runs its actions
    /// with type 3 and {world / layer, JID}. False without the world, the layer, the trigger (or the
    /// game).
    /// </summary>
    public bool RunTriggerByCodeName(string name, uint dwWorldLayer, uint dwJID)
    {
        GameTrigger? trigger = FindWorld((ushort)dwWorldLayer)?.GetLayer((ushort)(dwWorldLayer >> 16))?.FindTriggerByCodeName(name);
        if (trigger == null || Game is not { } game)
            return false;
        GameEventArg arg = new();
        arg.WriteUInt32(dwWorldLayer);
        arg.WriteUInt32(dwJID);
        trigger.RunActions(game, GameTriggerEventTypes.RunByCodeName, arg);
        return true;
    }

    /// <summary>
    /// sub_5F9750 (ToTargetMode): "TARGET_PLAYER_ALL" 1, "TARGET_PLAYER_PARTY_MASTER" 2,
    /// "TARGET_PLAYER_RANDOM" 3, "TARGET_PLAYER_EVENT_USER" 4; another text asserts (0).
    /// </summary>
    public static int ToTargetMode(string target)
    {
        string[] targets = ["TARGET_PLAYER_ALL", "TARGET_PLAYER_PARTY_MASTER", "TARGET_PLAYER_RANDOM", "TARGET_PLAYER_EVENT_USER"];
        for (int i = 0; i < targets.Length; ++i)
        {
            if (TriggerText.Equals(target, targets[i]))
                return i + 1;
        }
        Diagnostics.AssertFail("CGameWorldMgr::ToTargetMode: " + target);
        return 0;
    }

    /// <summary>
    /// The players of the mode in the layer of <paramref name="dwWorldLayer"/> (SendNoticeToUsers /
    /// SpawnMonstersAroundUsers): 1 all, 2 the party masters, 3 one by rand() % count, 4 the user of
    /// the ID. Null when the world, the layer or a user is missing (0 of the callers); an empty list
    /// when mode 4 finds no user (1 of the callers). Another mode asserts (null).
    /// </summary>
    private List<PlayerObject>? SelectUsers(uint dwWorldLayer, int nMode, uint dwID)
    {
        GameWorldLayer? layer = FindWorld((ushort)dwWorldLayer)?.GetLayer((ushort)(dwWorldLayer >> 16));
        if (layer == null || layer.Users.Count == 0)
            return null;
        IReadOnlyDictionary<uint, PlayerObject> users = layer.Users;
        switch (nMode)
        {
            case 1:
                return [.. users.Values];
            case 2:
                return [.. users.Values.Where(static p => p is PlayerCharacter { IsPartyMaster: true })];
            case 3:
            {
                int nPick = Random.Shared.Next(0x8000) % users.Count;
                return [users.Values.ElementAt(nPick)];
            }
            case 4:
                return users.TryGetValue(dwID, out PlayerObject? user) ? [user] : [];
            default:
                Diagnostics.AssertFail("CGameWorldMgr: target mode " + nMode);
                return null;
        }
    }

    /// <summary>
    /// sub_5F9450 (SendNoticeToUsers): the notice 0x300C {WORD 0x0C1C, BYTE type, string text} to
    /// the players of the mode in the layer. 1, or 0 without the world, the layer or a user (or an
    /// unknown mode, asserted); a mode 4 ID not in the layer gives 1.
    /// </summary>
    public int SendNoticeToUsers(uint dwWorldLayer, uint dwID, string text, int nMode, byte byType)
    {
        List<PlayerObject>? users = SelectUsers(dwWorldLayer, nMode, dwID);
        if (users == null)
            return 0;
        foreach (PlayerObject user in users)
        {
            if (user.AllocClientMsg(0x300C) is not { } msg)
                continue;
            msg.WriteUInt16(0x0C1C);
            msg.WriteByte(byType);
            msg.WriteString(text);
            user.SendClientMsg(msg);
        }
        return 1;
    }

    /// <summary>
    /// sub_5F9150 (SpawnMonstersAroundUsers): <paramref name="byCount"/> (0 counts 1, at most 250)
    /// monsters of the code name around each player of the mode (<see cref="SpawnMonsterAt"/>).
    /// 1, or 0 without the world, the layer or a user (or an unknown mode, asserted).
    /// </summary>
    public int SpawnMonstersAroundUsers(Game game, int nMode, uint dwID, string codeName, byte byFlags, byte byCount,
                                        uint dwWorldLayer, float fRadius)
    {
        GameWorldLayer? layer = FindWorld((ushort)dwWorldLayer)?.GetLayer((ushort)(dwWorldLayer >> 16));
        if (layer == null || layer.Users.Count == 0)
            return 0;
        if (byCount == 0)
            byCount = 1;
        else if (byCount >= 250)
            byCount = 250;
        List<PlayerObject>? users = SelectUsers(dwWorldLayer, nMode, dwID);
        if (users == null)
            return 0;
        foreach (PlayerObject user in users)
        {
            for (int n = byCount; n > 0; --n)
                SpawnMonsterAt(game, codeName, user.Place, byFlags, dwWorldLayer, fRadius);
        }
        return 1;
    }

    /// <summary>
    /// sub_5F8FA0 (SpawnMonsterAt): a monster of the code name (unknown: asserted, null) at the
    /// place of a loaded, enterable region of the world (unknown world: asserted), the cell resolved
    /// when none, a random angle, the tactics of the flags, the kind the flags' low nibble, the
    /// unique notice on.
    /// </summary>
    public Objects.Npc.NpcObject? SpawnMonsterAt(Game game, string codeName, NavPlace place, byte byFlags, uint dwWorldLayer, float fRadius)
    {
        RefObjCommon? refObj = game.RefData.FindRefObjByCodeName(codeName);
        if (refObj is not RefObjChar refChar)
        {
            Diagnostics.AssertFail("CGameWorldMgr::SpawnMonsterAt: no reference " + codeName);
            return null;
        }
        GameWorld? world = FindWorld((ushort)dwWorldLayer);
        if (world == null)
        {
            Diagnostics.AssertFail("CGameWorldMgr::SpawnMonsterAt: no world " + (ushort)dwWorldLayer);
            return null;
        }
        if (world.WorldMap?.FindRegion(place.Region.Value) is not { CanEnterFlag: true })
            return null;
        if (place.Cell == null)
        {
            game.Map.Navigation.ResolveCell(ref place);
            if (place.Cell == null)
                return null;
        }
        float fRandom = (float)(Random.Shared.Next(0x8000) / 32767.0);
        double dDegrees = fRandom * 360.0;
        float fAngle = (float)((dDegrees + 0.0) * RadiansPerDegree);
        RefTactics? tactics = game.AI.FindForRef(refChar, byFlags != 0);
        return game.SpawnMonster(place, (ushort)dwWorldLayer, (ushort)(dwWorldLayer >> 16), refChar, null, tactics, fAngle, fRadius,
                                 (byte)(byFlags & 0x0F), out _, true);
    }

    private const double RadiansPerDegree = (double)(float)(Math.PI / 180.0);
}
