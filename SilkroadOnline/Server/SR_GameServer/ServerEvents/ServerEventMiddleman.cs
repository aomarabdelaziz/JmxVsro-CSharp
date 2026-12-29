using System.Globalization;
using JmxVsro.BSLib.DB;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.GameServer.World;
using JmxVsro.NavMesh;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.ServerEvents;

/// <summary>ServerEventData (vftable 0xB06BFC, 0x14 bytes): the state of one server event; -1 is "not set".</summary>
public sealed class ServerEventData
{
    /// <summary>+08 m_dwServerEventID.</summary>
    public uint ServerEventID { get; internal set; } = uint.MaxValue;
    /// <summary>+0C m_dwValue0C (the progress count).</summary>
    public uint Value0C { get; internal set; } = uint.MaxValue;
    /// <summary>+10 m_dwValue10 (the achievement condition).</summary>
    public uint Value10 { get; internal set; } = uint.MaxValue;
}

/// <summary>RemainServerEventRewardTime (vftable 0xB06C04, 0x14 bytes): the remaining time of a reward.</summary>
public sealed class RemainServerEventRewardTime
{
    /// <summary>+08 m_dwServerEventID.</summary>
    public uint ServerEventID { get; internal set; } = uint.MaxValue;
    /// <summary>+0C m_dwRewardID (the key of the map).</summary>
    public uint RewardID { get; internal set; } = uint.MaxValue;
    /// <summary>+10 m_dwRemainTime.</summary>
    public uint RemainTime { get; internal set; } = uint.MaxValue;
}

/// <summary>
/// CServerEvent_Middleman (ServerEvent_Middleman.cpp; static object 0xD161CC): the game server's
/// side of the shard manager's server events. The shard manager tells the state and the rewards
/// (0x34F2, <see cref="OnMsg34F2"/>); the middleman keeps the states and the remaining reward times,
/// applies the rewards (the exp / SP bonus of <see cref="GameConfig"/>, a buff, monsters) and sends
/// every answer to all players. The quests report their detections to the shard manager (0x3CF1).
/// </summary>
/// <remarks>
/// The pools of the states (CQue_ServerEventData / CQue_RemainServerEventRewardTime) are not kept.
/// A packet that ends early throws in the port's reader (CGame::OnUnhandledMsg logs it); the
/// original reads zeros.
/// Deviation: a monster reward whose reference is not a character counts as "Not found Monster".
/// </remarks>
public sealed class ServerEventMiddleman
{
    /// <summary>The opcode of the shard manager's packets and of the answers to the players.</summary>
    public const ushort MsgServerEvent = 0x34F2;
    /// <summary>MSG_SERVER_EVENT_DETECTING: the detections to the shard manager.</summary>
    public const ushort MsgServerEventDetecting = 0x3CF1;
    /// <summary>The world of the spawned monsters (SpawnMonsters).</summary>
    public const string DefaultWorldCodeName = "INS_DEFAULT";

    private readonly SortedDictionary<uint, ServerEventData> _eventData = [];
    private readonly SortedSet<uint> _finished = [];
    private readonly SortedDictionary<uint, RemainServerEventRewardTime> _remainRewardTimes = [];

    /// <summary>+04 m_mapEventData: by server event ID.</summary>
    public IReadOnlyDictionary<uint, ServerEventData> EventData => _eventData;
    /// <summary>+10 m_setFinished: the finished targets.</summary>
    public IReadOnlySet<uint> FinishedTargets => _finished;
    /// <summary>+1C m_mapRemainRewardTime: by reward ID.</summary>
    public IReadOnlyDictionary<uint, RemainServerEventRewardTime> RemainRewardTimes => _remainRewardTimes;

    /// <summary>
    /// sub_66F220: every state and remaining time goes, the exp / SP bonus becomes 0 and the
    /// finished targets are emptied.
    /// </summary>
    public void Clear(GameConfig config)
    {
        _eventData.Clear();
        _remainRewardTimes.Clear();
        config.ServerEventExpBonus = 0.0f;
        config.ServerEventSPBonus = 0.0f;
        _finished.Clear();
    }

    /// <summary>sub_66F200 (InitializeGame with bServerEventSystem 1): <see cref="LoadSyncData"/>, then <see cref="LoadRemainRewardTimes"/>.</summary>
    public bool Initialize(Game game, IServerEventStore store) =>
        LoadSyncData(game, store) && LoadRemainRewardTimes(game, store);

    // ------------------------------------------------------------------------------------------
    // The detections (0x3CF1)

    /// <summary>sub_66F880: the target is finished.</summary>
    public bool IsTargetFinished(uint dwTarget) => _finished.Contains(dwTarget);

    /// <summary>sub_66EF20: 0 when the target is already finished, else it is added: 1.</summary>
    public int SetTargetFinished(uint dwTarget) => _finished.Add(dwTarget) ? 1 : 0;

    /// <summary>sub_66F8C0: unless the target is finished, 0x3CF1 {DWORD target, BYTE 1, DWORD value} to the shard manager.</summary>
    public void NotifyDetecting(Game game, uint dwTarget, uint dwValue)
    {
        if (IsTargetFinished(dwTarget))
            return;
        Msg msg = new(MsgServerEventDetecting);
        msg.WriteUInt32(dwTarget);
        msg.WriteByte(1);
        msg.WriteUInt32(dwValue);
        game.ShardManagerSender(msg);
    }

    /// <summary>sub_66F940: unless the target is finished, 0x3CF1 {DWORD target, BYTE 2, DWORD value, DWORD count} to the shard manager.</summary>
    public void NotifyDetectingCount(Game game, uint dwTarget, uint dwValue, uint dwCount)
    {
        if (IsTargetFinished(dwTarget))
            return;
        Msg msg = new(MsgServerEventDetecting);
        msg.WriteUInt32(dwTarget);
        msg.WriteByte(2);
        msg.WriteUInt32(dwValue);
        msg.WriteUInt32(dwCount);
        game.ShardManagerSender(msg);
    }

    // ------------------------------------------------------------------------------------------
    // The loads

    /// <summary>
    /// LoadSyncData (0x66F9D0): every row of _ServerEvent whose reference event has begun (Begin not
    /// after now) and has B58 1 becomes SetEventData(ID, ProgressCount, AchievementCondition). A row
    /// without its reference event is logged ("Not found RefServerEvent[%d]. Check service and date
    /// value. progress next data") and skipped. A failed select asserts: false.
    /// </summary>
    public bool LoadSyncData(Game game, IServerEventStore store)
    {
        List<InstanceServerEvent> list = [];
        if (!store.LoadEvents(list))
        {
            Diagnostics.AssertFail("CServerEvent_Middleman::LoadSyncData: select");
            return false;
        }
        DateTime now = game.LocalNow();
        foreach (InstanceServerEvent record in list)
        {
            RefServerEvent? refEvent = game.RefData.FindServerEvent(unchecked((uint)record.ID));
            if (refEvent == null)
            {
                Diagnostics.Log(LogFlags.FatalToFile, $"Not found RefServerEvent[{record.ID}]. Check service and date value. progress next data");
                continue;
            }
            if (BeginSpan(refEvent.Begin, now) <= 0 && refEvent.B58 == 1
                && SetEventData(unchecked((uint)record.ID), unchecked((uint)record.ProgressCount), unchecked((uint)record.AchievementCondition)) == 0)
            {
                Diagnostics.Log(LogFlags.FatalToFile, $"LoadSyncData()!! Failed to UpdateServerEvent[{record.ID}]");
                Diagnostics.AssertFail("CServerEvent_Middleman::LoadSyncData");
                return false;
            }
        }
        return true;
    }

    /// <summary>
    /// sub_66FCE0: every row of _ServerEventReward whose reference reward exists becomes
    /// SetRemainRewardTime(row); one without is logged and skipped. A failed select asserts: false.
    /// </summary>
    public bool LoadRemainRewardTimes(Game game, IServerEventStore store)
    {
        List<InstanceServerEventReward> list = [];
        if (!store.LoadRewards(list))
        {
            Diagnostics.AssertFail("CServerEvent_Middleman::LoadRemainRewardTimes: select");
            return false;
        }
        foreach (InstanceServerEventReward record in list)
        {
            if (game.RefData.FindServerEventReward(unchecked((uint)record.RewardID)) == null)
            {
                Diagnostics.Log(LogFlags.FatalToFile, $"Not found RefServerEvent[{record.RewardID}]. Check service and date value. progress next data");
                continue;
            }
            SetRemainRewardTime(unchecked((uint)record.RewardID), unchecked((uint)record.ServerEventID), unchecked((uint)record.RemainRewardTime));
        }
        return true;
    }

    // CDateTime(begin) - CDateTime(now) in seconds; an invalid begin counts as begun.
    private static double BeginSpan(DBTimestamp begin, DateTime now)
    {
        DateTime tNow = new(now.Year, now.Month, now.Day, now.Hour, now.Minute, now.Second);
        try
        {
            DateTime tBegin = new(begin.Year, begin.Month, begin.Day, begin.Hour, begin.Minute, begin.Second);
            return (tBegin - tNow).TotalSeconds;
        }
        catch (ArgumentOutOfRangeException)
        {
            return 0;
        }
    }

    // ------------------------------------------------------------------------------------------
    // The states

    /// <summary>sub_671500: the state of the event, null without one.</summary>
    public ServerEventData? FindEventData(uint dwServerEventID) => _eventData.GetValueOrDefault(dwServerEventID);

    /// <summary>sub_671400: the state of the event (a new one joins the map); a value of -1 is not set. 1.</summary>
    public int SetEventData(uint dwServerEventID, uint dwValue0C, uint dwValue10)
    {
        if (!_eventData.TryGetValue(dwServerEventID, out ServerEventData? data))
        {
            data = new ServerEventData { ServerEventID = dwServerEventID };
            _eventData.Add(dwServerEventID, data);
        }
        if (dwValue0C != uint.MaxValue)
            data.Value0C = dwValue0C;
        if (dwValue10 != uint.MaxValue)
            data.Value10 = dwValue10;
        return 1;
    }

    /// <summary>sub_671480: the state of the event goes. 1 (also without one).</summary>
    public int RemoveEventData(uint dwServerEventID)
    {
        _eventData.Remove(dwServerEventID);
        return 1;
    }

    /// <summary>sub_671620: the remaining time of the reward, null without one.</summary>
    public RemainServerEventRewardTime? FindRemainRewardTime(uint dwRewardID) => _remainRewardTimes.GetValueOrDefault(dwRewardID);

    /// <summary>sub_671560: the remaining time of the reward (a new entry joins with the event and reward IDs). 1.</summary>
    public int SetRemainRewardTime(uint dwRewardID, uint dwServerEventID, uint dwRemainTime)
    {
        if (!_remainRewardTimes.TryGetValue(dwRewardID, out RemainServerEventRewardTime? time))
        {
            time = new RemainServerEventRewardTime { ServerEventID = dwServerEventID, RewardID = dwRewardID };
            _remainRewardTimes.Add(dwRewardID, time);
        }
        time.RemainTime = dwRemainTime;
        return 1;
    }

    /// <summary>sub_6715F0: the entry goes; 1, 0 without one.</summary>
    public int RemoveRemainRewardTime(uint dwRewardID) => _remainRewardTimes.Remove(dwRewardID) ? 1 : 0;

    // ------------------------------------------------------------------------------------------
    // The entering player

    /// <summary>
    /// SendServerEventDataForEnterGame (0x66F4B0): 0x34F2 {BYTE 2, BYTE 3, DWORD count, every state:
    /// event ID, value 0C, value 10}. Nothing without states; a failed allocation is logged
    /// ("SendServerEventDataForEnterGame()!! Failed to alloc msg for peer!! PC_ID[%d]") and asserted.
    /// </summary>
    public void SendServerEventDataForEnterGame(PlayerObject player)
    {
        if (_eventData.Count == 0)
            return;
        if (player.AllocClientMsg(MsgServerEvent) is not { } msg)
        {
            Diagnostics.Log(LogFlags.FatalToFile, $"SendServerEventDataForEnterGame()!! Failed to alloc msg for peer!! PC_ID[{unchecked((int)player.GameID)}]");
            Diagnostics.AssertFail("SendServerEventDataForEnterGame");
            return;
        }
        msg.WriteByte(2);
        msg.WriteByte(3);
        msg.WriteUInt32((uint)_eventData.Count);
        foreach (ServerEventData data in _eventData.Values)
        {
            msg.WriteUInt32(data.ServerEventID);
            msg.WriteUInt32(data.Value0C);
            msg.WriteUInt32(data.Value10);
        }
        player.SendClientMsg(msg);
    }

    /// <summary>
    /// SendServerEventRemainRewardTimeForEnterGame (0x66F640): 0x34F2 {BYTE 7, DWORD count, every
    /// remaining time: the reward's ServerEventID, ID, BYTE Type, Dw18, Rate1, Rate2 (only Type 1),
    /// the remaining time}. An unknown reward or another Type is logged, the message dropped and
    /// asserted.
    /// </summary>
    public void SendServerEventRemainRewardTimeForEnterGame(Game game, PlayerObject player)
    {
        if (_remainRewardTimes.Count == 0)
            return;
        if (player.AllocClientMsg(MsgServerEvent) is not { } msg)
        {
            Diagnostics.AssertFail("SendServerEventRemainRewardTimeForEnterGame");
            return;
        }
        msg.WriteByte(7);
        msg.WriteUInt32((uint)_remainRewardTimes.Count);
        foreach (RemainServerEventRewardTime time in _remainRewardTimes.Values)
        {
            RefServerEventReward? reward = game.RefData.FindServerEventReward(time.RewardID);
            if (reward == null)
            {
                Diagnostics.Log(LogFlags.FatalToFile,
                    $"SendServerEventRemainRewardTimeForEnterGame()!! Not found RefReward[{time.RewardID}] ServerEventID[{time.ServerEventID}] PC_ID[{unchecked((int)player.GameID)}]");
                Diagnostics.AssertFail("SendServerEventRemainRewardTimeForEnterGame");
                return;
            }
            msg.WriteUInt32(reward.ServerEventID);
            msg.WriteUInt32(reward.ID);
            msg.WriteByte(reward.Type);
            if (reward is not RefServerEventRewardExpUpForPlayers exp)
            {
                Diagnostics.Log(LogFlags.FatalToFile,
                    $"SendServerEventRemainRewardTimeForEnterGame()!! Not supported RegisterRemainRewardTime[{time.RewardID}] RewardClass[{reward.Type}]");
                Diagnostics.AssertFail("SendServerEventRemainRewardTimeForEnterGame");
                return;
            }
            msg.WriteUInt32(exp.Dw18);
            msg.WriteSingle(exp.Rate1);
            msg.WriteSingle(exp.Rate2);
            msg.WriteUInt32(time.RemainTime);
        }
        player.SendClientMsg(msg);
    }

    // ------------------------------------------------------------------------------------------
    // 0x34F2

    /// <summary>
    /// sub_66F3D0 (the shard manager's 0x34F2): the BYTE type: 1 <see cref="OnCompletionAndReward"/>,
    /// 2 <see cref="OnSyncData"/>, 3 <see cref="OnSyncData2"/>, 4 <see cref="OnRollbackReward"/>,
    /// 5 <see cref="OnEventDataChanged"/>, 6 <see cref="OnEventDataDeleted"/>, 7
    /// <see cref="RegisterRemainRewardTime"/>, 9 <see cref="OnUpdateRemainRewardTime"/>. 1 when the
    /// handler succeeded; 0 (asserted) for a failed handler, type 8 or another type.
    /// </summary>
    public int OnMsg34F2(Game game, Msg msg)
    {
        byte byType = msg.ReadByte();
        int nResult = byType switch
        {
            1 => OnCompletionAndReward(game, msg, byType),
            2 => OnSyncData(game, msg, byType),
            3 => OnSyncData2(game, msg, byType),
            4 => OnRollbackReward(game, msg),
            5 => OnEventDataChanged(game, msg, byType),
            6 => OnEventDataDeleted(game, msg),
            7 => RegisterRemainRewardTime(game),
            9 => OnUpdateRemainRewardTime(msg),
            _ => 0,
        };
        if (nResult != 0)
            return 1;
        Diagnostics.AssertFail("CServerEvent_Middleman::OnMsg34F2: type " + byType);
        return 0;
    }

    // The answers go to every player of every world (CGameWorldMgr::Broadcast).
    private static void Broadcast(Game game, Msg msg) => game.Worlds.Broadcast(game.Map.Multicast, msg);

    /// <summary>
    /// ProcessingNotifyMsg_CompletionAndReward (0x66FF00): {DWORD event ID, BYTE target (1 the
    /// players; 2 one player: DWORD JID, string name), BYTE notify type (0 none; 1 DWORD value 0C;
    /// 3 DWORDs value 0C and value 10)}; then every reward of the event: class 1 (exp up, only
    /// without a remaining time: the bonus and the remaining time Dw18), 2 (the buff on the
    /// player), 3 (the monsters), each with its server event log text; a reward with B16 bit 0 goes
    /// into the answer with its values. The answer {1, event ID, target, [name], notify type,
    /// values, rewards} goes to every player. Another target / notify type / class or a failed
    /// reward is logged: 0. A missing reward row is logged and skipped.
    /// </summary>
    public int OnCompletionAndReward(Game game, Msg msg, byte byType)
    {
        uint dwServerEventID = msg.ReadUInt32();
        byte byTarget = msg.ReadByte();
        Msg answer = new(msg.Opcode);
        answer.WriteByte(byType);
        answer.WriteUInt32(dwServerEventID);
        answer.WriteByte(byTarget);
        uint dwJID = 0;
        if (byTarget != 1)
        {
            if (byTarget != 2)
            {
                Diagnostics.Log(LogFlags.FatalToFile, $"ProcessingNotifyMsg_CompletionAndReward()!! Not supported RewardTarget[{byTarget}] ServerEventID[{dwServerEventID}]");
                Diagnostics.AssertFail("ProcessingNotifyMsg_CompletionAndReward");
                return 0;
            }
            dwJID = msg.ReadUInt32();
            answer.WriteString(msg.ReadString());
        }
        byte byNotifyType = msg.ReadByte();
        answer.WriteByte(byNotifyType);
        if (byNotifyType != 0)
        {
            uint dwValue0C = uint.MaxValue;
            uint dwValue10 = uint.MaxValue;
            if (byNotifyType == 1)
            {
                dwValue0C = msg.ReadUInt32();
                answer.WriteUInt32(dwValue0C);
            }
            else
            {
                if (byNotifyType != 3)
                {
                    Diagnostics.Log(LogFlags.FatalToFile,
                        $"ProcessingNotifyMsg_CompletionAndReward()!! Not supported ServerEventDataNotifyType[{byNotifyType}]. ServerEventID[{dwServerEventID}]");
                    Diagnostics.AssertFail("ProcessingNotifyMsg_CompletionAndReward");
                    return 0;
                }
                dwValue0C = msg.ReadUInt32();
                dwValue10 = msg.ReadUInt32();
                answer.WriteUInt32(dwValue0C);
                answer.WriteUInt32(dwValue10);
            }
            SetEventData(dwServerEventID, dwValue0C, dwValue10);
        }

        GameConfig config = game.Config;
        foreach (uint dwRewardID in game.RefData.GetServerEventRewardIDs(dwServerEventID))
        {
            string log = string.Empty;
            RefServerEventReward? reward = game.RefData.FindServerEventReward(dwRewardID);
            if (reward == null)
            {
                Diagnostics.Log(LogFlags.FatalToFile, $"Not found reference reward. ServerEventID[{dwServerEventID}], RewardID[{dwRewardID}]");
                Diagnostics.AssertFail("ProcessingNotifyMsg_CompletionAndReward: reward");
                continue;
            }
            bool bNotify = (reward.B16 & 1) != 0;
            if (bNotify)
            {
                answer.WriteUInt32(dwRewardID);
                answer.WriteByte(reward.Type);
            }
            switch (reward.Type)
            {
                case RefServerEventReward.TypeExpUpForPlayers:
                {
                    var exp = (RefServerEventRewardExpUpForPlayers)reward;
                    if (FindRemainRewardTime(reward.ID) == null)
                    {
                        float fExp = config.ServerEventExpBonus;
                        float fSP = config.ServerEventSPBonus;
                        if (ExpUpForPlayers(byTarget, exp, dwServerEventID, ref fExp, ref fSP) == 0)
                        {
                            Diagnostics.Log(LogFlags.FatalToFile, $"Failed to ExpUPForPlayers!!. ServerEventID[{dwServerEventID}], RewardID[{dwRewardID}]");
                            Diagnostics.AssertFail("ProcessingNotifyMsg_CompletionAndReward: exp");
                            return 0;
                        }
                        SetRemainRewardTime(dwRewardID, dwServerEventID, exp.Dw18);
                        config.ServerEventExpBonus = fExp;
                        config.ServerEventSPBonus = fSP;
                        log = string.Create(CultureInfo.InvariantCulture,
                            $"ExpUPForPlayers-ApplyTime[{unchecked((int)exp.Dw18)}] ExpRatio[{(double)exp.Rate1:F2}] SExpRatio[{(double)exp.Rate2:F2}]");
                    }
                    if (bNotify)
                    {
                        answer.WriteUInt32(exp.Dw18);
                        answer.WriteSingle(exp.Rate1);
                        answer.WriteSingle(exp.Rate2);
                    }
                    break;
                }
                case RefServerEventReward.TypePlain:
                {
                    if (EngageBuffForPlayer(game, byTarget, dwServerEventID, dwJID, reward) == 0)
                    {
                        Diagnostics.Log(LogFlags.FatalToFile, $"Failed to EngageSkill. ServerEventID[{dwServerEventID}]. RewardID[{reward.ID}]");
                        Diagnostics.AssertFail("ProcessingNotifyMsg_CompletionAndReward: buff");
                        return 0;
                    }
                    if (bNotify)
                        answer.WriteUInt32(reward.Dw10);
                    if (game.FindPlayerByJID(dwJID) is { } pc)
                    {
                        if (game.RefData.FindSkill(reward.Dw10) is { } skill)
                        {
                            log = "EngageSkill[" + skill.BasicCode + "]-CharName[" + pc.Name + "]";
                        }
                        else
                        {
                            Diagnostics.Log(LogFlags.FatalToFile, $"Not found Skill!! cannot write ServerEventRewardLog[{dwServerEventID}] SkillID[{reward.Dw10}]");
                            Diagnostics.AssertFail("ProcessingNotifyMsg_CompletionAndReward: skill");
                        }
                    }
                    break;
                }
                case RefServerEventReward.TypeSpawnMonster:
                {
                    var spawn = (RefServerEventRewardSpawnMonster)reward;
                    if (SpawnMonsters(game, dwServerEventID, spawn) == 0)
                    {
                        Diagnostics.Log(LogFlags.FatalToFile, $"Failed to SpawnMonster!!. ServerEventID[{dwServerEventID}], RewardID[{dwRewardID}]");
                        Diagnostics.AssertFail("ProcessingNotifyMsg_CompletionAndReward: spawn");
                        return 0;
                    }
                    if (bNotify)
                        answer.WriteUInt32(reward.Dw10);
                    if (!game.Worlds.WorldsByCodeName.TryGetValue(DefaultWorldCodeName, out GameWorld? world) || world.WorldMap == null)
                        break;
                    if (world.WorldMap.FindRegion(spawn.W18) is not { CanEnterFlag: true })
                        break;
                    if (game.RefData.FindRefObj(unchecked((int)reward.Dw10)) is not { } refObj)
                        break;
                    ushort wRegion = spawn.W18;
                    log = string.Create(CultureInfo.InvariantCulture,
                        $"SpawnMonster[{refObj.CodeName128}]-RegionXZ[{wRegion & 0xFF}, {wRegion >> 8}] PositionXYZ[{(double)spawn.PosX:F2}, {(double)spawn.PosY:F2}, {(double)spawn.PosZ:F2}]");
                    break;
                }
                default:
                    Diagnostics.Log(LogFlags.FatalToFile,
                        $"ProcessingNotifyMsg_CompletionAndReward()!! Not support RewardClass[{reward.Type}] ServerEventID[{dwServerEventID}] RewardID[{dwRewardID}]");
                    Diagnostics.AssertFail("ProcessingNotifyMsg_CompletionAndReward: class");
                    return 0;
            }
            if (log.Length != 0)
                game.Services.Log.LogServerEvent(dwServerEventID, log);
        }
        Broadcast(game, answer);
        return 1;
    }

    /// <summary>
    /// ProcessingNotifyMsg_SyncData (0x670940): {BYTE notify type, BYTE broadcast, DWORD count, count
    /// x {DWORD event ID, DWORD value 0C, notify type 3: DWORD value 10}}: SetEventData for each;
    /// the answer {2, notify type, count, the entries} goes out only for broadcast 1. 1.
    /// </summary>
    public int OnSyncData(Game game, Msg msg, byte byType)
    {
        byte byNotifyType = msg.ReadByte();
        byte byBroadcast = msg.ReadByte();
        uint dwCount = msg.ReadUInt32();
        Msg answer = new(msg.Opcode);
        answer.WriteByte(byType);
        answer.WriteByte(byNotifyType);
        answer.WriteUInt32(dwCount);
        for (uint n = dwCount; n != 0; --n)
        {
            uint dwServerEventID = msg.ReadUInt32();
            uint dwValue0C = msg.ReadUInt32();
            uint dwValue10 = uint.MaxValue;
            answer.WriteUInt32(dwServerEventID);
            answer.WriteUInt32(dwValue0C);
            if (byNotifyType == 3)
            {
                dwValue10 = msg.ReadUInt32();
                answer.WriteUInt32(dwValue10);
            }
            SetEventData(dwServerEventID, dwValue0C, dwValue10);
        }
        if (byBroadcast == 1)
            Broadcast(game, answer);
        return 1;
    }

    /// <summary>
    /// ProcessingNotifyMsg_SyncData_2 (0x670B60): {DWORD event ID, BYTE kind, kind 2: DWORD value
    /// 10}: SetEventData(ID, -1, value) (-1 without the value); the answer {3, event ID, kind,
    /// [value]} to every player. 1.
    /// </summary>
    public int OnSyncData2(Game game, Msg msg, byte byType)
    {
        uint dwServerEventID = msg.ReadUInt32();
        byte byKind = msg.ReadByte();
        Msg answer = new(msg.Opcode);
        answer.WriteByte(byType);
        answer.WriteUInt32(dwServerEventID);
        answer.WriteByte(byKind);
        uint dwValue10 = uint.MaxValue;
        if (byKind == 2)
        {
            dwValue10 = msg.ReadUInt32();
            answer.WriteUInt32(dwValue10);
        }
        SetEventData(dwServerEventID, uint.MaxValue, dwValue10);
        Broadcast(game, answer);
        return 1;
    }

    /// <summary>
    /// ProcessingNotifyMsg_RollbackReward (0x670CC0): {DWORD event ID, DWORD reward ID}: an exp up
    /// reward is rolled back and its remaining time removed (a failure logged "Failed to
    /// DeleteRemainServerEventRewardTime[%d] ServerEventID[%d]": 0); then 0x34F2 {8, event ID,
    /// reward ID} to every player: 1. A missing event / reward row or another class is logged: 0.
    /// </summary>
    public int OnRollbackReward(Game game, Msg msg)
    {
        uint dwServerEventID = msg.ReadUInt32();
        uint dwRewardID = msg.ReadUInt32();
        RefServerEvent? refEvent = game.RefData.FindServerEvent(dwServerEventID);
        RefServerEventReward? reward = game.RefData.FindServerEventReward(dwRewardID);
        if (refEvent != null && reward != null)
        {
            if (reward.Type == RefServerEventReward.TypeExpUpForPlayers)
            {
                if (RollbackExpUpForPlayers(game, dwServerEventID, dwRewardID) == 0)
                {
                    Diagnostics.Log(LogFlags.FatalToFile, $"Failed to DeleteRemainServerEventRewardTime[{dwRewardID}] ServerEventID[{dwServerEventID}]");
                    Diagnostics.AssertFail("ProcessingNotifyMsg_RollbackReward");
                    return 0;
                }
                Msg answer = new(MsgServerEvent);
                answer.WriteByte(8);
                answer.WriteUInt32(dwServerEventID);
                answer.WriteUInt32(dwRewardID);
                Broadcast(game, answer);
                return 1;
            }
            Diagnostics.Log(LogFlags.FatalToFile, $"ProcessingNotifyMsg_RollbackReward()!! Not supported RollbackRewardClass[{reward.Type}]. ServerEvent[{dwServerEventID}]");
        }
        else
        {
            Diagnostics.Log(LogFlags.FatalToFile, $"Abnormal Reference data( ServerEvent or Reward ). ServerEventID[{dwServerEventID}]. RewardID[{dwRewardID}]");
        }
        Diagnostics.AssertFail("ProcessingNotifyMsg_RollbackReward");
        return 0;
    }

    /// <summary>
    /// sub_670E40 (type 5): {DWORD event ID, BYTE set, set 1: DWORD value 10}: SetEventData(ID, 0,
    /// value) (value 0C becomes 0); the answer {5, event ID, set, [value]} to every player. 1.
    /// </summary>
    public int OnEventDataChanged(Game game, Msg msg, byte byType)
    {
        Msg answer = new(msg.Opcode);
        answer.WriteByte(byType);
        uint dwServerEventID = msg.ReadUInt32();
        byte bySet = msg.ReadByte();
        answer.WriteUInt32(dwServerEventID);
        answer.WriteByte(bySet);
        if (bySet == 1)
        {
            uint dwValue10 = msg.ReadUInt32();
            SetEventData(dwServerEventID, 0, dwValue10);
            answer.WriteUInt32(dwValue10);
        }
        Broadcast(game, answer);
        return 1;
    }

    /// <summary>
    /// sub_670F70 (type 6): {DWORD event ID, BYTE finished, finished 0: DWORD target}: the state goes
    /// (RemoveEventData), an unfinished target becomes finished; the answer {6, event ID}. 1.
    /// </summary>
    public int OnEventDataDeleted(Game game, Msg msg)
    {
        uint dwServerEventID = msg.ReadUInt32();
        RemoveEventData(dwServerEventID);
        byte byFinished = msg.ReadByte();
        if (byFinished == 0)
            SetTargetFinished(msg.ReadUInt32());
        Msg answer = new(msg.Opcode);
        answer.WriteByte(6);
        answer.WriteUInt32(dwServerEventID);
        Broadcast(game, answer);
        return 1;
    }

    /// <summary>
    /// ProcessingNotifyMsg_RegisterRemainRewardTime (0x6710B0; type 7): the exp / SP bonus rebuilt
    /// from every reward with a remaining time (except <paramref name="exclude"/>; only class 1),
    /// published only when every entry is valid. 1; 0 at a missing event / reward or another class
    /// (logged, asserted).
    /// </summary>
    public int RegisterRemainRewardTime(Game game, RemainServerEventRewardTime? exclude = null)
    {
        float fExp = 0.0f;
        float fSP = 0.0f;
        foreach (RemainServerEventRewardTime time in _remainRewardTimes.Values)
        {
            if (time == exclude)
                continue;
            RefServerEvent? refEvent = game.RefData.FindServerEvent(time.ServerEventID);
            if (refEvent == null)
            {
                Diagnostics.Log(LogFlags.FatalToFile, $"ProcessingNotifyMsg_RegisterRemainRewardTime()!! Not found RefServerEvent[{time.ServerEventID}]");
                Diagnostics.AssertFail("ProcessingNotifyMsg_RegisterRemainRewardTime");
                return 0;
            }
            RefServerEventReward? reward = game.RefData.FindServerEventReward(time.RewardID);
            if (reward == null)
            {
                Diagnostics.Log(LogFlags.FatalToFile, $"ProcessingNotifyMsg_RegisterRemainRewardTime()!! Not found RefServerEventReward[{time.RewardID}]");
                Diagnostics.AssertFail("ProcessingNotifyMsg_RegisterRemainRewardTime");
                return 0;
            }
            if (reward is RefServerEventRewardExpUpForPlayers exp)
            {
                if (ExpUpForPlayers(refEvent.B50, exp, refEvent.ID, ref fExp, ref fSP) != 0)
                    continue;
                Diagnostics.Log(LogFlags.FatalToFile,
                    $"ProcessingNotifyMsg_RegisterRemainRewardTime()!! Failed to ExpUPForPlayers!!. ServerEventID[{refEvent.ID}], RewardID[{reward.ID}]");
            }
            else
            {
                Diagnostics.Log(LogFlags.FatalToFile,
                    $"ProcessingNotifyMsg_RegisterRemainRewardTime()!! Not support RewardClass[{reward.Type}] ServerEventID[{refEvent.ID}] RewardID[{reward.ID}]");
            }
            Diagnostics.AssertFail("ProcessingNotifyMsg_RegisterRemainRewardTime");
            return 0;
        }
        game.Config.ServerEventExpBonus = fExp;
        game.Config.ServerEventSPBonus = fSP;
        return 1;
    }

    /// <summary>
    /// ProcessingNotifyMsg_UpdateRemainRewardTime (0x671230; type 9): {DWORD count, count x {event
    /// ID, reward ID, time}}: SetRemainRewardTime for each. 1.
    /// </summary>
    public int OnUpdateRemainRewardTime(Msg msg)
    {
        uint dwCount = msg.ReadUInt32();
        for (uint i = 0; i < dwCount; ++i)
        {
            uint dwServerEventID = msg.ReadUInt32();
            uint dwRewardID = msg.ReadUInt32();
            uint dwRemainTime = msg.ReadUInt32();
            SetRemainRewardTime(dwRewardID, dwServerEventID, dwRemainTime);
        }
        return 1;
    }

    // ------------------------------------------------------------------------------------------
    // The rewards

    /// <summary>
    /// sub_671680: target 1 (the players) adds the reward's rates to the totals, each clamped to
    /// 0 .. 1 (1); another target is logged ("Not supported another reward target value. only
    /// supported players!! SeverEventID[%d], RewardID[%d]") and asserted (0).
    /// </summary>
    public static int ExpUpForPlayers(byte byTarget, RefServerEventRewardExpUpForPlayers reward, uint dwServerEventID, ref float fExp, ref float fSP)
    {
        if (byTarget != 1)
        {
            Diagnostics.Log(LogFlags.FatalToFile,
                $"Not supported another reward target value. only supported players!! SeverEventID[{dwServerEventID}], RewardID[{reward.ID}]");
            Diagnostics.AssertFail("CServerEvent_Middleman::ExpUpForPlayers");
            return 0;
        }
        fExp = ClampRate(fExp + reward.Rate1);
        fSP = ClampRate(fSP + reward.Rate2);
        return 1;
    }

    // 0x6716CB / 0x671B6E: below 0 is 0; NaN and 1 or more are 1.
    private static float ClampRate(float fRate)
    {
        if (fRate < 0.0f)
            return 0.0f;
        return fRate < 1.0f ? fRate : 1.0f;
    }

    /// <summary>
    /// sub_671B50: the totals rebuilt without the reward's remaining time, then the entry removed;
    /// 0 without the entry (or another event), or when the rebuild fails.
    /// </summary>
    public int RollbackExpUpForPlayers(Game game, uint dwServerEventID, uint dwRewardID)
    {
        RemainServerEventRewardTime? time = FindRemainRewardTime(dwRewardID);
        if (time == null || time.ServerEventID != dwServerEventID)
            return 0;
        if (RegisterRemainRewardTime(game, time) == 0)
            return 0;
        return RemoveRemainRewardTime(dwRewardID);
    }

    /// <summary>
    /// sub_671740: target 2 (one player): the buff skill (Dw10) of the reward on the player of the
    /// JID; 1 also when the player is offline or has the buff on, else the cast (CGCharSkillBlock::
    /// UseSkill, no item serial). A JID of 0, an unknown skill, a failed cast ("Failed to
    /// EngageBuffSkill!"), another target are logged and asserted: 0. The original's test of the
    /// skill block for null cannot fail (a member of the player) and is not kept.
    /// </summary>
    public static int EngageBuffForPlayer(Game game, byte byTarget, uint dwServerEventID, uint dwJID, RefServerEventReward reward)
    {
        if (byTarget == 2)
        {
            if (dwJID == 0)
            {
                Diagnostics.Log(LogFlags.FatalToFile, $"Abnormal user jid( zero ). ServerEventID[{dwServerEventID}]. RewardID[{reward.ID}]");
                Diagnostics.AssertFail("CServerEvent_Middleman::EngageBuffForPlayer: JID 0");
                return 0;
            }
            if (game.FindPlayerByJID(dwJID) is not { } pc)
                return 1;
            if (game.RefData.FindSkill(reward.Dw10) is not { } skill)
            {
                Diagnostics.Log(LogFlags.FatalToFile, $"Not found RefSkill[{reward.Dw10}]. ServerEventID[{dwServerEventID}]. RewardID[{reward.ID}]");
                Diagnostics.AssertFail("CServerEvent_Middleman::EngageBuffForPlayer: skill");
                return 0;
            }
            if (pc.SkillBlock.FindBuff(unchecked((uint)skill.ID), 0) != null
                || game.SkillEngine.UseSkill(pc, unchecked((uint)skill.ID), 0, 0))
                return 1;
            Diagnostics.Log(LogFlags.FatalToFile, $"Failed to EngageBuffSkill! ServerEvent[{dwServerEventID}], UserJID[{unchecked((int)dwJID)}], RefSkill[{reward.Dw10}]");
            Diagnostics.AssertFail("CServerEvent_Middleman::EngageBuffForPlayer: UseSkill");
            return 0;
        }
        if (byTarget < 2 || byTarget > 4)
        {
            Diagnostics.Log(LogFlags.FatalToFile, $"Not supported reward target for ServerEvent[{dwServerEventID}]. RewardID[{reward.ID}]. RewardClass[{reward.Type}]");
            Diagnostics.AssertFail("CServerEvent_Middleman::EngageBuffForPlayer: target");
            return 0;
        }
        Diagnostics.Log(LogFlags.FatalToFile, $"Not supported reward target for ServerEvent[{dwServerEventID}]. RewardID[{reward.ID}]");
        Diagnostics.AssertFail("CServerEvent_Middleman::EngageBuffForPlayer: target");
        return 0;
    }

    /// <summary>
    /// sub_671900: B14 monsters of the reference Dw10 at the reward's place in the world
    /// "INS_DEFAULT" (world 1, layer 1; no owner or tactics, angle and radius 0, the flags 3, no
    /// notice). 1 when done or the region is not on this server; 0 on a failure (logged, asserted):
    /// the world, the cell ("Failed to resolve cell and height. ServerEventID[%d]. RewardID[%d].
    /// MonsterID[%d]"), the reference ("Not found Monster[%d]. ServerEventID[%d]"), the spawn
    /// ("Failed to SpawnMonster[%d]. ServerEventID[%d]").
    /// </summary>
    public static int SpawnMonsters(Game game, uint dwServerEventID, RefServerEventRewardSpawnMonster reward)
    {
        if (!game.Worlds.WorldsByCodeName.TryGetValue(DefaultWorldCodeName, out GameWorld? world) || world.WorldMap is not { } map)
        {
            Diagnostics.AssertFail("CServerEvent_Middleman::SpawnMonsters: no INS_DEFAULT");
            return 0;
        }
        for (byte byCount = 0; byCount < reward.B14; ++byCount)
        {
            if (map.FindRegion(reward.W18) is not { CanEnterFlag: true })
                return 1;
            NavPlace place = new(new RegionId(reward.W18), new System.Numerics.Vector3(reward.PosX, reward.PosY, reward.PosZ));
            game.Map.Navigation.ResolveCell(ref place);
            if (place.Cell == null)
            {
                Diagnostics.Log(LogFlags.FatalToFile, $"Failed to resolve cell and height. ServerEventID[{dwServerEventID}]. RewardID[{reward.ID}]. MonsterID[{reward.Dw10}]");
                Diagnostics.AssertFail("CServerEvent_Middleman::SpawnMonsters: cell");
                return 0;
            }
            if (game.RefData.FindRefObj(unchecked((int)reward.Dw10)) is not RefObjChar refChar)
            {
                Diagnostics.Log(LogFlags.FatalToFile, $"Not found Monster[{reward.Dw10}]. ServerEventID[{reward.ServerEventID}]");
                Diagnostics.AssertFail("CServerEvent_Middleman::SpawnMonsters: reference");
                return 0;
            }
            if (game.SpawnMonster(place, 1, 1, refChar, null, null, 0.0f, 0.0f, 3, out _, false) == null)
            {
                Diagnostics.Log(LogFlags.FatalToFile, $"Failed to SpawnMonster[{reward.Dw10}]. ServerEventID[{reward.ServerEventID}]");
                Diagnostics.AssertFail("CServerEvent_Middleman::SpawnMonsters: spawn");
                return 0;
            }
        }
        return 1;
    }
}
