using JmxVsro.BSNet;
using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Objects.Player;

// The quest requests of the player (0x70D8, 0x70D9, 0x70DB), the quest blocks, the NPC interaction
// blocks of the quests (CGObjPC slots 165 .. 168), the instance dungeon and the event result infos
// (slots 126 .. 129).
public sealed partial class PlayerQuestManager
{
    /// <summary>The answers of the quest requests.</summary>
    public const ushort MsgRequestB0D8 = 0xB0D8, MsgRequestB0D9 = 0xB0D9, MsgRequestB0DB = 0xB0DB;
    /// <summary>The event of the global handlers around the 0x70D9 request {player, quest}.</summary>
    public const int EventRequestB0D9 = 18;

    // RaiseQuestEvent (inlined): the quest manager raises the event of the quest (no argument, kind 0, the player).
    private static int RaiseQuestEvent(Game game, PlayerCharacter owner, uint dwQuestID, int nEvent) =>
        game.Quests.OnQuestDataJob(dwQuestID, null, 0, owner, nEvent, false);

    // SendAnswer (inlined): {by1, by2}.
    private int SendAnswer(Msg msg, byte by1, byte by2)
    {
        msg.WriteByte(by1).WriteByte(by2);
        _owner.SendClientMsg(msg);
        return 1;
    }

    // AnswerAndRaise (inlined in sub_571970 / sub_571A80): {2, 1} without the quest, {2, 2} when its
    // status is not allowed; else {1, ID} and the event of the quest raised (its result).
    private int AnswerAndRaise(Game game, uint dwQuestID, ushort wOpcode, Func<byte, bool> allowed, int nEvent)
    {
        QuestEntry? entry = Find(dwQuestID);
        if (_owner.AllocClientMsg(wOpcode) is not { } msg)
            return 0;
        if (entry == null)
            return SendAnswer(msg, 2, 1);
        if (!allowed(entry.Status))
            return SendAnswer(msg, 2, 2);
        msg.WriteByte(1).WriteUInt32(dwQuestID);
        _owner.SendClientMsg(msg);
        return RaiseQuestEvent(game, _owner, dwQuestID, nEvent);
    }

    /// <summary>sub_571970 (0x70DB): an active quest (1 / 7 / 8) answers {1, ID} and raises event 23.</summary>
    public int RequestB0DB(Game game, uint dwQuestID) => AnswerAndRaise(game, dwQuestID, MsgRequestB0DB, IsActiveStatus, 23);

    /// <summary>sub_571A80 (0x70D8): a quest of status 2 answers {1, ID} and raises event 7.</summary>
    public int RequestB0D8(Game game, uint dwQuestID) => AnswerAndRaise(game, dwQuestID, MsgRequestB0D8, static s => s == 2, 7);

    /// <summary>
    /// sub_571B80 (0x70D9): 0 without the quest. The time limit of the quest goes; event 18 of kind 0
    /// {player, ID} to the global handlers (3 takes the request: 3). Then 0xB0D9: {2, 2} for a quest
    /// that is not active, {2, 5} while the player talks; else {1, ID}, event 18 of kind 2 (3: 3) and
    /// event 8 of the quest raised (its result).
    /// </summary>
    public int RequestB0D9(Game game, uint dwQuestID)
    {
        if (Find(dwQuestID) is not { } entry)
            return 0;
        entry.TimeLimit = QuestEntry.NoTimeLimit;

        EventHandlers handlers = game.Worlds.GlobalEventHandlers;
        GameEventArg before = new();
        before.WriteObject(_owner).WriteUInt32(dwQuestID);
        int nResult = handlers.FireChecked(GameEvents.KindBefore, EventRequestB0D9, before);
        if (nResult == 3)
            return nResult;

        if (_owner.AllocClientMsg(MsgRequestB0D9) is not { } msg)
            return 0;
        if (!IsActiveStatus(entry.Status))
            return SendAnswer(msg, 2, 2);
        if (_owner.Talking)
            return SendAnswer(msg, 2, 5);
        msg.WriteByte(1).WriteUInt32(dwQuestID);
        _owner.SendClientMsg(msg);

        GameEventArg after = new();
        after.WriteObject(_owner).WriteUInt32(dwQuestID);
        nResult = handlers.FireChecked(GameEvents.KindAfter, EventRequestB0D9, after);
        if (nResult == 3)
            return nResult;
        return RaiseQuestEvent(game, _owner, dwQuestID, 8);
    }

    /// <summary>
    /// sub_571F10 (ResetQuestBlock; CGObjPC slot 165): the player's quest blocks (+0x217C) 0, then every
    /// active quest (1 / 7 / 8) raises event 20 (which sets its blocks again). Without a game only the
    /// blocks are cleared.
    /// </summary>
    public void ResetQuestBlock(Game? game)
    {
        _owner.QuestBlocks = 0;
        if (game == null)
            return;
        foreach (QuestEntry entry in _inLoadOrder.ToArray())
        {
            if (IsActiveStatus(entry.Status))
                RaiseQuestEvent(game, _owner, entry.QuestID, 20);
        }
    }

    /// <summary>sub_571FB0 (RegisterNPCInteractionBlock; slot 166): the block of the name with its value; one there already asserts (0), else 1.</summary>
    public byte RegisterNpcInteractionBlock(string name, uint dwValue)
    {
        if (!_npcBlocks.TryAdd(name, dwValue))
        {
            Diagnostics.AssertFail("CGObjPC_QuestManager::RegisterNPCInteractionBlock: " + name);
            return 0;
        }
        return 1;
    }

    /// <summary>sub_572080 (UnregisterNPCInteractionBlock; slot 167): the block of the name goes (another value asserts); none asserts (0), else 1.</summary>
    public byte UnregisterNpcInteractionBlock(string name, uint dwValue)
    {
        if (!_npcBlocks.TryGetValue(name, out uint dwHeld))
        {
            Diagnostics.AssertFail("CGObjPC_QuestManager::UnregisterNPCInteractionBlock: " + name);
            return 0;
        }
        if (dwHeld != dwValue)
            Diagnostics.AssertFail("CGObjPC_QuestManager::UnregisterNPCInteractionBlock: value");
        _npcBlocks.Remove(name);
        return 1;
    }

    /// <summary>sub_572100 (IsInteractionAble; slot 168): true when the name has no block.</summary>
    public bool IsInteractionAble(string name) => !_npcBlocks.ContainsKey(name);

    /// <summary>sub_572150 (SetInsDungeonInfo; slot 126): the instance dungeon info of the key. True.</summary>
    public bool SetInsDungeonInfo(uint dwKey, uint dwValue)
    {
        _insDungeonInfos[dwKey] = dwValue;
        return true;
    }

    /// <summary>sub_5721D0 (GetInsDungeonInfo; slot 127): the info of the key, 0 without one.</summary>
    public int GetInsDungeonInfo(uint dwKey) => _insDungeonInfos.TryGetValue(dwKey, out uint dwValue) ? unchecked((int)dwValue) : 0;

    /// <summary>sub_572230 (SetEventResultInfo; slot 128): the result info of the event (its kind and result). True.</summary>
    public bool SetEventResultInfo(uint dwEventID, byte byKind, byte byResult)
    {
        _eventResults[dwEventID] = (byKind, byResult);
        return true;
    }

    /// <summary>sub_5722D0 (GetEventResultInfo; slot 129): the result of the event when its kind matches, else 0.</summary>
    public byte GetEventResultInfo(uint dwEventID, byte byKind) =>
        _eventResults.TryGetValue(dwEventID, out (byte Kind, byte Result) info) && info.Kind == byKind ? info.Result : (byte)0;
}
