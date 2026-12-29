using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Net;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Trade;
using JmxVsro.GameServer.Triggers;
using JmxVsro.GameServer.Util;
using JmxVsro.GameServer.World.Instances;
using JmxVsro.ServerCommon.Reference;
using JmxVsro.ServerCommon.Shard;

namespace JmxVsro.GameServer.World;

// The instance part of CGameWorldMgr (EventArg.cpp): the box office, the public instances, the
// layer jobs of the shard manager (0x3C15), the layer requests (trs_sm_gameworldjob), the relay
// entries (Sub5F7520 / LeaveWorld), the error codes, and the shard notices of the instance worlds
// (Game.cpp: 0x3C92, 0x3CDE, 0x3CE8, 0xBCE6, 0xBD1B).

public sealed partial class GameWorldManager
{

    /// <summary>+30 m_BoxOffice: the wickets of the open layers.</summary>
    public BoxOffice BoxOffice { get; } = new();

    /// <summary>g_PublicInstanceWorldMgr: the public instances (an object of the manager here).</summary>
    public PublicInstanceManager PublicInstances { get; } = new();

    /// <summary>The temple association users (CAssociationReputationMgr's lists).</summary>
    public TempleUsers TempleUsers { get; } = new();

    /// <summary>The association reputations (CAssociationReputationMgr's m_aReputation).</summary>
    public AssociationReputations Reputations { get; } = new();

    /// <summary>The key of a world / layer: MAKELONG(world, layer).</summary>
    public static uint MakeKey(ushort wWorldID, ushort wLayerID) => wWorldID | (uint)wLayerID << 16;

    /// <summary>
    /// CGameWorldMgr::ToErrorCode (sub_5F9950): the client error of a world result: 2 / 6 3, 7
    /// 0x1C29, 0x0E 0x1C25, 0x10 / 0x19 / 0x1B 0x1C2F, 0x11 0x1C27, 0x12 0x1C28, 0x13 0x1C2A, 0x14
    /// 0x1C2C, 0x15 0x1C2D, 0x16 / 0x1C 0x1C2B, 0x17 / 0x1D 0x1C2E, 0x18 0x1C10, 0x1A 0x1C30, 0x1F
    /// 0x1C32, anything else 2 (the result compares as a WORD).
    /// </summary>
    public static ushort ToErrorCode(uint dwResult) => unchecked((ushort)dwResult) switch
    {
        2 or 6 => 3,
        7 => 0x1C29,
        0x0E => 0x1C25,
        0x10 or 0x19 or 0x1B => 0x1C2F,
        0x11 => 0x1C27,
        0x12 => 0x1C28,
        0x13 => 0x1C2A,
        0x14 => 0x1C2C,
        0x15 => 0x1C2D,
        0x16 or 0x1C => 0x1C2B,
        0x17 or 0x1D => 0x1C2E,
        0x18 => 0x1C10,
        0x1A => 0x1C30,
        0x1F => 0x1C32,
        _ => 2,
    };

    /// <summary>The world of a code name (CGameWorldMgr::FindByCodeName), null without one.</summary>
    public GameWorld? FindByCodeName(string codeName) => _worldsByCodeName.GetValueOrDefault(codeName);

    /// <summary>
    /// The layer close notice of CGameWorld::OnPCLeave / CGameWorldMgr::OnCloseLayer: 0x7C14 {BYTE 3,
    /// WORD world, WORD layer} to the shard manager.
    /// </summary>
    internal void SendLayerClosed(ushort wWorldID, ushort wLayerID)
    {
        if (Game is not { } game)
            return;
        Msg msg = new(GameWorldJob.RequestOpcode);
        msg.WriteByte(3).WriteUInt16(wWorldID).WriteUInt16(wLayerID);
        game.ShardManagerSender(msg);
    }

    /// <summary>
    /// CGameWorldMgr::Sub5F7400: the party slot of the world of <paramref name="wWorldID"/>
    /// (<see cref="GameWorld.OnPartySlot"/>); an unknown world asserts (0).
    /// </summary>
    public int OnPartyChange(ushort wWorldID, ushort wKind, uint dwValue)
    {
        if (FindWorld(wWorldID) is not { } world)
        {
            Diagnostics.AssertFail("CGameWorldMgr::Sub5F7400: world " + wWorldID);
            return 0;
        }
        return world.OnPartySlot(wKind, dwValue);
    }

    /// <summary>
    /// The layer's event zone objects (CGameWorldLayer::CreateEventZoneObjects,
    /// <see cref="Game.CreateEventZoneObjects"/>; layer 0 has none). Nothing without a game (a
    /// manager made alone).
    /// </summary>
    private void CreateEventZoneObjects(GameWorldLayer layer)
    {
        if (Game is { } game && FindWorld(layer.WorldID) is { } world)
            game.CreateEventZoneObjects(world, layer.LayerID);
    }

    /// <summary>CBoxOffice::CreateWicket through the manager: nothing without a game (a manager made alone).</summary>
    private bool CreateWicket(uint dwKey, uint dwDungeonKey, GameWorldCreateParam param) =>
        Game is { } game && BoxOffice.CreateWicket(game, dwKey, dwDungeonKey, param);

    /// <summary>
    /// CGameWorldMgr::OnMsg3C15 (0x3C15): the layer jobs of the shard manager by kind: 1 a new
    /// layer {WORD world, WORD layer, DWORD instance, DWORD open time, the create parameters}: the
    /// world creates it, the objects of the world / layer are expelled, the box office gets its
    /// wicket ("Create Wicket Failed!!! WORDID(%d,%d)"), its event zones, and a public instance
    /// world its public instance ("New instance failed!! that the.. world_id(%d, %d)"); 2 the layer
    /// closes {WORD world, WORD layer}: the public instance and the wicket go; 3 the layer is
    /// closing (<see cref="OnCloseLayer"/>); another kind is logged "Unknow GameWorldJobNM [%d]".
    /// </summary>
    /// <remarks>
    /// The new layer's triggers get event 0x10101 {key, the parameters' +0 DWORD, instance}. The
    /// layer of a kind 8 wicket closes the siege dungeon of its fortress (CSiegeFortressMgr::CloseDungeon).
    /// </remarks>
    public void OnGameWorldJob(Game game, Msg msg)
    {
        byte byKind = msg.ReadByte();
        switch (byKind)
        {
            case 1:
            {
                ushort wWorldID = msg.ReadUInt16();
                ushort wLayerID = msg.ReadUInt16();
                uint dwInstanceID = msg.ReadUInt32();
                uint dwOpenTime = msg.ReadUInt32();
                GameWorldCreateParam param = new();
                param.ReadFromMsg(msg);
                if (FindWorld(wWorldID) is not { } world)
                {
                    Diagnostics.AssertFail("CGameWorldMgr::OnMsg3C15: world " + wWorldID);
                    return;
                }
                if (world.CreateLayer(wLayerID, dwInstanceID, dwOpenTime) is not { } layer)
                {
                    Diagnostics.AssertFail("CGameWorldMgr::OnMsg3C15: CreateLayer");
                    return;
                }
                layer.SetParam(param);
                if (wWorldID == 0xFFFF)
                    Diagnostics.AssertFail("CGameWorldMgr::OnMsg3C15: world 0xFFFF");
                game.ExpelObjectsOfWorld(wWorldID, wLayerID);
                uint dwKey = MakeKey(wWorldID, wLayerID);
                if (!BoxOffice.CreateWicket(game, dwKey, dwInstanceID, param))
                {
                    Diagnostics.AssertFail("CGameWorldMgr::OnMsg3C15: CreateWicket");
                    Diagnostics.Log(LogFlags.FatalToFile, $"Create Wicket Failed!!! WORDID({wWorldID},{wLayerID})");
                    return;
                }
                CreateEventZoneObjects(layer);
                if (world.IsPublicInstance)
                {
                    PublicInstance instance = PublicInstances.Create(dwKey);
                    instance.World = world;
                    instance.Layer = layer;
                }
                GameEventArg arg = new();
                arg.WriteUInt32(dwKey);
                arg.WriteUInt32(param.Dw0);
                arg.WriteUInt32(dwInstanceID);
                FireTriggerEvent(dwKey, GameTriggerEventTypes.WorldCreate, arg);
                break;
            }
            case 2:
            {
                ushort wWorldID = msg.ReadUInt16();
                ushort wLayerID = msg.ReadUInt16();
                if (wWorldID == 0xFFFF)
                    Diagnostics.AssertFail("CGameWorldMgr::OnMsg3C15: world 0xFFFF");
                uint dwKey = MakeKey(wWorldID, wLayerID);
                if (FindWorld(wWorldID) is not { } world)
                {
                    Diagnostics.AssertFail("CGameWorldMgr::OnMsg3C15: world " + wWorldID);
                    return;
                }
                if (world.IsPublicInstance)
                    PublicInstances.Remove(dwKey);
                if (BoxOffice.FindWicket(dwKey, false) is not { } wicket)
                    return;
                if (wicket.Param.B4 == 8)
                    game.Siege.CloseDungeon(wicket.Param.Dw8);
                if (world.CloseLayer(game, wLayerID) != 1)
                {
                    Diagnostics.AssertFail("CGameWorldMgr::OnMsg3C15: CloseLayer");
                    return;
                }
                BoxOffice.DeleteWicket(dwKey);
                break;
            }
            case 3:
                OnCloseLayer(game, msg);
                break;
            default:
                Diagnostics.AssertFail("CGameWorldMgr::OnMsg3C15: kind " + byKind);
                Diagnostics.Log(LogFlags.FatalToFile, $"Unknow GameWorldJobNM [{byKind}]");
                break;
        }
    }

    /// <summary>
    /// CGameWorldMgr::OnCloseLayer (0x3C15 kind 3) {WORD world, WORD layer}: the layer is closing
    /// (its wicket must exist, else asserted): an empty layer of this server sends 0x7C14 {3, world,
    /// layer} at once; otherwise every player of it goes back to layer 1 of his record's world
    /// (<see cref="EnterRelay"/>); the last one to leave sends the notice.
    /// </summary>
    public void OnCloseLayer(Game game, Msg msg)
    {
        ushort wWorldID = msg.ReadUInt16();
        ushort wLayerID = msg.ReadUInt16();
        if (wWorldID == 0xFFFF)
            Diagnostics.AssertFail("CGameWorldMgr::OnCloseLayer: world 0xFFFF");
        GameWorld? world = FindWorld(wWorldID);
        GameWorldLayer? layer = world?.GetLayer(wLayerID);
        Wicket? wicket = layer != null ? BoxOffice.FindWicket(MakeKey(wWorldID, wLayerID), false) : null;
        if (world == null || layer == null || wicket == null)
        {
            Diagnostics.AssertFail("CGameWorldMgr::OnCloseLayer");
            return;
        }
        if (wicket.Param.B4 == 8)
            game.Siege.CloseDungeon(wicket.Param.Dw8);
        layer.IsClosing = true;
        if (layer.Users.Count == 0)
        {
            if (!world.IsOnThisServer(game.SelfServerIndex))
                return;
            SendLayerClosed(layer.WorldID, layer.LayerID);
            return;
        }
        foreach (PlayerObject player in layer.Users.Values.ToArray())
        {
            if (player.WorldID != wWorldID || player.LayerID != wLayerID || player is not PlayerCharacter pc)
                continue;
            EnterRelay(game, pc, MakeKey(unchecked((ushort)pc.Record.WorldID), 1));
        }
    }

    /// <summary>
    /// CGameWorldMgr::Sub5F7520: the player goes into the world / layer of the key through the box
    /// office: 8 for a world or layer 0, 6 for an unknown world, the world's CheckEnter result, then
    /// 1 when the wicket takes him (<see cref="BoxOffice.EnterWicket"/>, key -1), else 9.
    /// </summary>
    public ushort EnterRelay(Game game, PlayerCharacter pc, uint dwKey)
    {
        ushort wWorldID = unchecked((ushort)dwKey);
        ushort wLayerID = (ushort)(dwKey >> 16);
        if (wWorldID == 0 || wLayerID == 0)
            return 8;
        if (FindWorld(wWorldID) is not { } world)
            return 6;
        ushort wResult = world.CheckEnter(pc, wLayerID);
        if (wResult != 1)
            return wResult;
        return BoxOffice.EnterWicket(game, pc, dwKey, -1) ? (ushort)1 : (ushort)9;
    }

    /// <summary>
    /// CGameWorldMgr::LeaveWorld (sub_5F7580; CGObj::LeaveWorldReq): a player outside {1, 1} goes to
    /// layer 1 of world 1 (<see cref="EnterRelay"/>); 6 when he is there, 2 without him.
    /// </summary>
    /// <remarks>The leave raises the quest event 27 first (RaiseEvent2, no parameter).</remarks>
    public ushort LeaveWorld(PlayerCharacter? pc)
    {
        if (pc == null || Game is not { } game)
            return 2;
        uint dwKey = MakeKey(1, 1);
        if (Social.Parties.PlayerParty.WorldKey(pc) == dwKey)
            return 6;
        pc.RaiseEvent2(27, 0, null);
        return EnterRelay(game, pc, dwKey);
    }

    /// <summary>
    /// CGameWorldMgr::Sub5F75F0: 0x7C16 {BYTE 2, DWORD key} to the shard manager for an existing
    /// world / layer (1); 6 otherwise.
    /// </summary>
    public byte RequestLayerJob(Game game, uint dwKey)
    {
        if (FindWorld(unchecked((ushort)dwKey))?.GetLayer((ushort)(dwKey >> 16)) == null)
            return 6;
        Msg msg = new(0x7C16);
        msg.WriteByte(2).WriteUInt32(dwKey);
        game.ShardManagerSender(msg);
        return 1;
    }

    /// <summary>
    /// CGameWorldMgr::CreateInstanceWorld (EventArg.cpp:1562): 2 without the player, 6 for an unknown
    /// world; the key {1, 1} enters the default world (<see cref="EnterRelay"/>); 7 when the world
    /// has no free layer; else the layer request to the shard manager (<see cref="RequestCreateWorld"/>), 1 / 2.
    /// </summary>
    public ushort CreateInstanceWorld(Game game, PlayerCharacter? pc, uint dwKey, GameWorldCreateParam param)
    {
        if (pc == null)
            return 2;
        if (FindWorld(unchecked((ushort)dwKey)) is not { } world)
            return 6;
        if (dwKey == MakeKey(1, 1))
            return EnterRelay(game, pc, dwKey);
        if (!world.HasFreeLayerSlot())
            return 7;
        return RequestCreateWorld(game, pc, world.ID, param) ? (ushort)1 : (ushort)2;
    }

    /// <summary>
    /// CGameWorldMgr::RequestCreateWorld (sub_5F82D0): a trs_sm_gameworldjob of query type 1 owned by
    /// the player's game ID (requester his JID, the world, the parameters), started.
    /// </summary>
    public bool RequestCreateWorld(Game game, PlayerCharacter pc, ushort wWorldID, GameWorldCreateParam param)
    {
        GameWorldJob job = new(game, pc.GameID)
        {
            QueryType = GameWorldJob.QueryCreateWorld,
            Requester = pc.JID,
            WorldID = wWorldID,
        };
        param.CopyTo(job.Param);
        return job.Start();
    }

    /// <summary>CGameWorldMgr::OnJobResult (sub_5F83B0): the answer of query type 1 (another asserts).</summary>
    internal void OnJobResult(Game game, GameWorldJob job, Msg msg)
    {
        if (job.QueryType != GameWorldJob.QueryCreateWorld)
        {
            Diagnostics.AssertFail("CGameWorldMgr::OnJobResult: query type " + job.QueryType);
            msg.SkipRemaining();
            return;
        }
        OnCreateWorldResult(game, job, msg);
    }

    /// <summary>
    /// CGameWorldMgr::OnCreateWorldResult (sub_5F83D0): {WORD layer, DWORD, DWORD}: the layer the
    /// shard manager opened for the requester must be here (logs "Confirmed GameWorld is not
    /// exists!! what's going on!! GAMEWORLDID[%d]" / "Confirmed GameWorld Layer is not exists!!
    /// what's going on!! GAMEWORLDID[%d] LAYER[%d]").
    /// </summary>
    /// <remarks>
    /// Then the event of the parameters (m_Param.m_b24), when set, is raised on the player with the
    /// world and layer (MAKELONG(world, layer)).
    /// </remarks>
    private void OnCreateWorldResult(Game game, GameWorldJob job, Msg msg)
    {
        ushort wLayerID = msg.ReadUInt16();
        msg.ReadUInt32();
        msg.ReadUInt32();
        if (game.FindPlayerByJID(job.Requester) is not { } pc)
            return;
        ushort wWorldID = job.WorldID;
        if (wWorldID == 0xFFFF)
            Diagnostics.AssertFail("CGameWorldMgr::OnCreateWorldResult: world 0xFFFF");
        if (FindWorld(wWorldID) is not { } world)
        {
            Diagnostics.Log(LogFlags.FatalToFile, $"Confirmed GameWorld is not exists!! what's going on!! GAMEWORLDID[{wWorldID}]");
            return;
        }
        if (world.GetLayer(wLayerID) == null)
        {
            Diagnostics.Log(LogFlags.FatalToFile, $"Confirmed GameWorld Layer is not exists!! what's going on!! GAMEWORLDID[{wWorldID}] LAYER[{wLayerID}]");
            Diagnostics.AssertFail("CGameWorldMgr::OnCreateWorldResult: layer");
            return;
        }
        if (job.Param.B24 != 0)
            pc.RaiseEvent2(job.Param.B24, 0, (uint)wWorldID | ((uint)wLayerID << 16));
    }

    /// <summary>CGameWorldMgr::OnTrsFailed (sub_5F8510) / OnCreateWorldFailed: only the opcode and the query type are checked.</summary>
    internal static void OnTrsFailed(GameWorldJob job)
    {
        if (job.Opcode != GameWorldJob.AnswerOpcode)
            Diagnostics.AssertFail("CGameWorldMgr::OnTrsFailed: opcode");
        if (job.QueryType != GameWorldJob.QueryCreateWorld)
            Diagnostics.AssertFail("CGameWorldMgr::OnTrsFailed: query type");
    }

    /// <summary>
    /// CGameWorldMgr::OnQueryDone (sub_5F7660): a written ticket (kind 0) goes to the box office
    /// (<see cref="BoxOffice.OnTicketCreated"/>), a marked last world (kind 1) moves the player
    /// (<see cref="BoxOffice.MoveToInstance"/>); a failure asserts and is logged "Async
    /// GameWorldQuery failed!!! TYPE[%d] RequestorJID[%d]".
    /// </summary>
    internal void OnQueryDone(Game game, GameWorldQueryJob job, bool bSucceeded)
    {
        if (!bSucceeded)
        {
            if (unchecked((uint)job.Kind) > 1)
            {
                Diagnostics.AssertFail("CGameWorldMgr::OnGameWorldQueryFailed: kind " + job.Kind);
                return;
            }
            Diagnostics.AssertFail("CGameWorldMgr::OnGameWorldQueryFailed");
            Diagnostics.Log(LogFlags.FatalToFile, $"Async GameWorldQuery failed!!! TYPE[{job.Kind}] RequestorJID[{job.JID}]");
            return;
        }
        if (job.Kind == GameWorldQueryJob.KindUpdate)
        {
            BoxOffice.OnTicketCreated(game, job.JID, job.Record);
            return;
        }
        if (job.Kind != GameWorldQueryJob.KindMarkLast)
        {
            Diagnostics.AssertFail("CGameWorldMgr::OnGameWorldQueryDone: kind " + job.Kind);
            return;
        }
        ushort wWorldID = unchecked((ushort)job.Record.WorldID);
        if (wWorldID == 0xFFFF)
            Diagnostics.AssertFail("CGameWorldMgr::OnGameWorldQueryDone: world 0xFFFF");
        BoxOffice.MoveToInstance(game, job.JID, MakeKey(wWorldID, unchecked((ushort)job.Record.LayerID)));
    }

    // -----------------------------------------------------------------------------------------
    // The shard notices of the instance worlds (Game.cpp)

    /// <summary>
    /// The instance world messages of the shard manager (CGame::ProcessMessage): 0x3C15 the layer
    /// jobs, 0x3C92 the gate of Chin's tomb, 0x3CDE the temple gates, 0x3CE8 the remain time,
    /// 0xBCE6 the temple teleports, 0xBD1B the instance enter check answer. False for another opcode.
    /// </summary>
    public bool OnShardMsg(Game game, Msg msg)
    {
        switch (msg.Opcode)
        {
            case 0x3C15:
                OnGameWorldJob(game, msg);
                return true;
            case 0x3C92:
                OnChinsTombGate(game, msg);
                return true;
            case 0x3CDE:
                OnTempleGate(game, msg);
                return true;
            case 0x3CE8:
                OnGameWorldRemainTime(game, msg);
                return true;
            case 0xBCE6:
                OnTempleTeleport(game, msg);
                return true;
            case 0xBD1B:
                OnInstanceEnterCheckAck(game, msg);
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// GameMsg_3C92_ChinsTombGate (sub_4188E0): {BYTE 1 open / other close, WORD instance of floor 5,
    /// WORD instance of floor 6}. Open: both public instances are bound to their layers, floor 5
    /// links floor 6, both worlds check their layers, logged "Chin's tomb gate is now opened!!" and
    /// the notice 0x300C {0xC10} to every player. Close: the bindings go, logged "Chin's tomb gate
    /// is now closed!!", the notice {0xC11}. Without INS_QINSHI_FLOOR_5 / 6 logged "Can't open
    /// chin's tomb instance!! reference data is not exists!!" and asserted. The open gives the
    /// snake gate structure STORE_TQ_SNAKEGATE of world 1 the custom teleport into floor 5
    /// (GOBJ_SPAWN_NOT_IN_SET, one point 0x8003 (-1335, -42, 642) of the floor 5 instance; an
    /// attach that fails asserts and ends); the close takes it away.
    /// </summary>
    public void OnChinsTombGate(Game game, Msg msg)
    {
        byte byOpen = msg.ReadByte();
        ushort wInstance5 = msg.ReadUInt16();
        ushort wInstance6 = msg.ReadUInt16();
        if (byOpen == 1)
            OpenChinsTomb(game, wInstance5, wInstance6, LogFlags.Notify, "Chin's tomb gate is now opened!!");
        else
            CloseChinsTomb(game, wInstance5, wInstance6, LogFlags.Notify, "Chin's tomb gate is now closed!!");
    }

    /// <summary>
    /// The opening of Chin's tomb (GameMsg_3C92_ChinsTombGate's open, CGameSJ_ChinsTomb::OnBegin):
    /// both public instances are bound to their layers, the snake gate structure STORE_TQ_SNAKEGATE
    /// of world 1 gets the custom teleport into floor 5 (GOBJ_SPAWN_NOT_IN_SET, one point 0x8003
    /// (-1335, -42, 642) of the floor 5 instance), floor 5 links floor 6, both worlds check their
    /// layers, <paramref name="opened"/> is logged at <paramref name="dwLogLevel"/> and the notice
    /// 0x300C {0xC10} goes to every player. False (asserted) without INS_QINSHI_FLOOR_5 / 6 (also
    /// logged "Can't open chin's tomb instance!! reference data is not exists!!"), an instance or
    /// the attach.
    /// </summary>
    public bool OpenChinsTomb(Game game, ushort wInstance5, ushort wInstance6, uint dwLogLevel, string opened)
    {
        if (!FindChinsTombWorlds(game, out ushort wWorld5, out ushort wWorld6))
            return false;
        if (PublicInstances.Find(MakeKey(wWorld5, wInstance5)) is not { } inst5)
        {
            Diagnostics.AssertFail("ChinsTomb: floor 5 instance");
            return false;
        }
        if (inst5 != PublicInstances.BindWorldLayer(wWorld5, wInstance5))
            Diagnostics.AssertFail("ChinsTomb: bind floor 5");
        SpawnInfo info = new();
        info.Condition.Kind = SpawnCondition.NotInSet;
        info.Points.Add(GamePoint.Place(inst5.Key, 0x8003, new System.Numerics.Vector3(-1335.0f, -42.0f, 642.0f)));
        int nAttach = game.AttachTeleportByCodeName(1, "STORE_TQ_SNAKEGATE", info);
        if (nAttach == 0 || PublicInstances.Find(MakeKey(wWorld6, wInstance6)) is not { } inst6)
        {
            Diagnostics.AssertFail("ChinsTomb: floor 6 instance");
            return false;
        }
        if (inst6 != PublicInstances.BindWorldLayer(wWorld6, wInstance6))
            Diagnostics.AssertFail("ChinsTomb: bind floor 6");
        inst5.LinkFloor6(inst6);
        inst5.World?.CheckWorldLayer(game, wWorld5, wInstance5);
        inst6.World?.CheckWorldLayer(game, wWorld6, wInstance6);
        Broadcast(game.Map.Multicast, new Msg(0x300C).WriteUInt16(0xC10));
        Diagnostics.Log(dwLogLevel, opened);
        return true;
    }

    /// <summary>
    /// The closing of Chin's tomb (GameMsg_3C92_ChinsTombGate's close, CGameSJ_ChinsTomb::OnEnd):
    /// with the floor 5 instance the snake gate's teleport goes and floor 5 is unbound, with the
    /// floor 6 instance floor 6 is unbound; the notice 0x300C {0xC11} to every player and
    /// <paramref name="closed"/> at <paramref name="dwLogLevel"/>. Nothing (asserted) without the
    /// floor references.
    /// </summary>
    public void CloseChinsTomb(Game game, ushort wInstance5, ushort wInstance6, uint dwLogLevel, string closed)
    {
        if (!FindChinsTombWorlds(game, out ushort wWorld5, out ushort wWorld6))
            return;
        if (PublicInstances.Find(MakeKey(wWorld5, wInstance5)) != null)
        {
            game.DetachTeleportByCodeNameAlways(1, "STORE_TQ_SNAKEGATE");
            PublicInstances.UnbindWorldLayer(wWorld5, wInstance5);
        }
        if (PublicInstances.Find(MakeKey(wWorld6, wInstance6)) != null)
            PublicInstances.UnbindWorldLayer(wWorld6, wInstance6);
        Broadcast(game.Map.Multicast, new Msg(0x300C).WriteUInt16(0xC11));
        Diagnostics.Log(dwLogLevel, closed);
    }

    // The worlds of INS_QINSHI_FLOOR_5 / 6; false (logged and asserted) without their references.
    private static bool FindChinsTombWorlds(Game game, out ushort wWorld5, out ushort wWorld6)
    {
        ReferenceData refData = game.Services.RefData;
        RefGameWorld? floor5 = refData.FindGameWorldByCodeName("INS_QINSHI_FLOOR_5");
        RefGameWorld? floor6 = refData.FindGameWorldByCodeName("INS_QINSHI_FLOOR_6");
        if (floor5 == null || floor6 == null)
        {
            wWorld5 = wWorld6 = 0;
            Diagnostics.Log(LogFlags.Fatal, "Can't open chin's tomb instance!! reference data is not exists!!");
            Diagnostics.AssertFail("ChinsTomb: reference");
            return false;
        }
        wWorld5 = unchecked((ushort)floor5.ID);
        wWorld6 = unchecked((ushort)floor6.ID);
        if (wWorld5 == 0xFFFF || wWorld6 == 0xFFFF)
            Diagnostics.AssertFail("ChinsTomb: world 0xFFFF");
        return true;
    }

    /// <summary>
    /// GameMsg_3CDE_TempleGate (sub_419900): {BYTE kind}; without INS_TEMPLE_DEFAULT nothing.
    /// 1 {BYTE temple 0 .. 2, BYTE state}: 0x300C {0xC17, temple, state} to layer 1 of
    /// INS_TEMPLE_DEFAULT (a temple above 2 asserts). 3 {WORD world A, WORD layer A} (and, but for
    /// INS_TEMPLE_HARO, {WORD world B, WORD layer B}), {BYTE temple, BYTE state}: the layers are
    /// unbound; temples 0 ("Anubis And Isis") and 1 ("Haroeris") send {0xC19, temple, state} to
    /// every player, 2 ("Selkis And Neith") nothing; logged "[%s] Temple gate is now closed!!".
    /// 2 opens the gates (<see cref="OpenTempleGates"/>).
    /// </summary>
    public void OnTempleGate(Game game, Msg msg)
    {
        byte byKind = msg.ReadByte();
        if (FindByCodeName("INS_TEMPLE_DEFAULT") is not { } template)
        {
            msg.SkipRemaining();
            return;
        }
        Msg notice = new(0x300C);
        switch (byKind)
        {
            case 1:
            {
                byte byTemple = msg.ReadByte();
                byte byState = msg.ReadByte();
                if (byTemple > 2)
                {
                    Diagnostics.AssertFail("GameMsg_3CDE_TempleGate: temple " + byTemple);
                    return;
                }
                notice.WriteUInt16(0xC17).WriteByte(byTemple).WriteByte(byState);
                template.SendToInstance(game.Map.Multicast, 1, notice);
                return;
            }
            case 2:
                OpenTempleGates(game, template.ID, msg);
                return;
            case 3:
            {
                ushort wWorldA = msg.ReadUInt16();
                ushort wLayerA = msg.ReadUInt16();
                if (game.Services.RefData.FindGameWorld(wWorldA) is not { } refA)
                {
                    Diagnostics.AssertFail("GameMsg_3CDE_TempleGate: world " + wWorldA);
                    msg.SkipRemaining();
                    return;
                }
                PublicInstances.UnbindWorldLayer(wWorldA, wLayerA);
                if (refA.WorldCodeName128 != "INS_TEMPLE_HARO")
                {
                    ushort wWorldB = msg.ReadUInt16();
                    ushort wLayerB = msg.ReadUInt16();
                    PublicInstances.UnbindWorldLayer(wWorldB, wLayerB);
                }
                byte byTemple = msg.ReadByte();
                byte byState = msg.ReadByte();
                switch (byTemple)
                {
                    case 0:
                    case 1:
                        notice.WriteUInt16(0xC19).WriteByte(byTemple).WriteByte(byState);
                        Diagnostics.Log(LogFlags.Notify, $"[{(byTemple == 0 ? "Anubis And Isis" : "Haroeris")}] Temple gate is now closed!!");
                        Broadcast(game.Map.Multicast, notice);
                        break;
                    case 2:
                        Diagnostics.Log(LogFlags.Notify, "[Selkis And Neith] Temple gate is now closed!!");
                        break;
                    default:
                        Diagnostics.AssertFail("GameMsg_3CDE_TempleGate: temple " + byTemple);
                        break;
                }
                return;
            }
            default:
                Diagnostics.AssertFail("GameMsg_3CDE_TempleGate: kind " + byKind);
                msg.SkipRemaining();
                return;
        }
    }

    /// <summary>
    /// GameMsg_3CE8_GameWorldRemainTime (sub_41B220): {WORD world, WORD instance, BYTE}: 0x300C
    /// {0xC1A, BYTE} to the players of the instance; nothing for an unknown world or layer.
    /// </summary>
    public void OnGameWorldRemainTime(Game game, Msg msg)
    {
        ushort wWorldID = msg.ReadUInt16();
        ushort wInstanceID = msg.ReadUInt16();
        byte byValue = msg.ReadByte();
        if (FindWorld(wWorldID) is not { } world || world.GetLayer(wInstanceID) == null)
            return;
        Msg notice = new(0x300C);
        notice.WriteUInt16(0xC1A).WriteByte(byValue);
        world.SendToInstance(game.Map.Multicast, wInstanceID, notice);
    }

    /// <summary>
    /// GameMsg_BCE6_TempleTeleport (sub_41A9C0): {BYTE type}; without INS_TEMPLE_DEFAULT nothing.
    /// 5 {BYTE result, DWORD JID}: a result other than 1 answers 0xB05A with its error
    /// (<see cref="ToErrorCode"/>, the rest skipped); 1 lets the player's teleport request go on
    /// (CGObjPC::OnTeleportRequest with the rest of the packet). Another type asserts.
    /// </summary>
    /// <remarks>
    /// Type 2 {WORD world, WORD instance, WORD target world, WORD target instance}: the enter gate of
    /// the target's reference leads from the world / instance into the target (INS_TEMPLE_SETH_TELEPORT),
    /// the leave gate from the target back to layer 1 of INS_TEMPLE_DEFAULT (INS_TEMPLE_TELEPORT),
    /// both GOBJ_SPAWN_NOT_IN_SET; made only when the target's public instance has its world, which
    /// then checks its layer. A missing reference, gate parameter, world, layer or instance asserts.
    /// </remarks>
    public void OnTempleTeleport(Game game, Msg msg)
    {
        byte byType = msg.ReadByte();
        if (FindByCodeName("INS_TEMPLE_DEFAULT") is not { } template)
        {
            msg.SkipRemaining();
            return;
        }
        switch (byType)
        {
            case 2:
                OnTempleTeleportGates(game, template.ID, msg);
                return;
            case 5:
            {
                byte byResult = msg.ReadByte();
                uint dwJID = msg.ReadUInt32();
                if (game.FindPlayerByJID(dwJID) is not { } pc)
                {
                    msg.SkipRemaining();
                    return;
                }
                if (byResult != 1)
                {
                    msg.SkipRemaining();
                    pc.SendError(Commands.TeleportCommands.MsgTeleportAnswer, ToErrorCode(byResult));
                    return;
                }
                Commands.TeleportCommands.OnTeleportRequest(game, pc, msg);
                return;
            }
            default:
                Diagnostics.AssertFail("GameMsg_BCE6_TempleTeleport: type " + byType);
                msg.SkipRemaining();
                return;
        }
    }

    /// <summary>
    /// GameMsg_BD1B_InstanceEnterCheckAck (sub_41B3C0): {DWORD JID}: the packet itself goes to the
    /// player's client (0xBD1B with the JID and the rest).
    /// </summary>
    /// <remarks>Deviation: the original sends the received message; the port sends a copy of it.</remarks>
    public void OnInstanceEnterCheckAck(Game game, Msg msg)
    {
        uint dwJID = msg.ReadUInt32();
        if (game.FindPlayerByJID(dwJID) is not { } pc || pc.AllocClientMsg(msg.Opcode) is not { } outMsg)
        {
            msg.SkipRemaining();
            return;
        }
        outMsg.WriteUInt32(dwJID).WriteBytes(msg.UnreadSpan);
        msg.SkipRemaining();
        pc.SendClientMsg(outMsg);
    }

    // GameMsg_BCE6_TempleTeleport type 2 (sub_41A9C0).
    private void OnTempleTeleportGates(Game game, ushort wTemplateWorld, Msg msg)
    {
        ushort wWorldID = msg.ReadUInt16();
        ushort wInstanceID = msg.ReadUInt16();
        ushort wTargetWorld = msg.ReadUInt16();
        ushort wTargetInstance = msg.ReadUInt16();
        if (wWorldID == 0xFFFF)
            Diagnostics.AssertFail("GameMsg_BCE6_TempleTeleport: world 0xFFFF");
        if (wTargetWorld == 0xFFFF)
            Diagnostics.AssertFail("GameMsg_BCE6_TempleTeleport: target world 0xFFFF");
        uint dwTargetKey = MakeKey(wTargetWorld, wTargetInstance);
        ReferenceData refData = game.Services.RefData;
        RefGameWorld? worldRef = refData.FindGameWorld(wWorldID);
        RefGameWorld? targetRef = refData.FindGameWorld(wTargetWorld);
        if (worldRef == null || targetRef == null)
        {
            Diagnostics.AssertFail("GameMsg_BCE6_TempleTeleport: reference");
            return;
        }
        GameGate enter = new(), leave = new();
        enter.Info.Condition.Kind = SpawnCondition.NotInSet;
        leave.Info.Condition.Kind = SpawnCondition.NotInSet;
        GamePoint target = default;
        target.InitTarget();
        if (!enter.ReadEnterGate(refData, ref target, targetRef))
        {
            Diagnostics.AssertFail("GameMsg_BCE6_TempleTeleport: enter gate");
            return;
        }
        enter.WorldKey = MakeKey(wWorldID, wInstanceID);
        target.Kind = GamePoint.KindPlace;
        target.WorldKey = MakeKey(wTargetWorld, wTargetInstance);
        enter.Info.Points.Add(target);
        GamePoint back = default;
        back.InitTarget();
        if (!leave.ReadLeaveGate(refData, ref back, targetRef))
        {
            Diagnostics.AssertFail("GameMsg_BCE6_TempleTeleport: leave gate");
            return;
        }
        leave.WorldKey = MakeKey(wTargetWorld, wTargetInstance);
        back.Kind = GamePoint.KindPlace;
        back.WorldKey = MakeKey(wTemplateWorld, 1);
        leave.Info.Points.Add(back);
        if (FindWorld(wWorldID) is not { } world)
        {
            Diagnostics.AssertFail("GameMsg_BCE6_TempleTeleport: world");
            return;
        }
        if (world.GetLayer(wInstanceID) == null)
        {
            Diagnostics.AssertFail("GameMsg_BCE6_TempleTeleport: layer");
            return;
        }
        if (PublicInstances.Find(dwTargetKey) is not { } instance)
        {
            Diagnostics.AssertFail("GameMsg_BCE6_TempleTeleport: target instance");
            return;
        }
        if (instance.World is { } targetWorld)
        {
            game.CreateTeleport("INS_TEMPLE_SETH_TELEPORT", enter);
            game.CreateTeleport("INS_TEMPLE_TELEPORT", leave);
            targetWorld.CheckWorldLayer(game, wTargetWorld, wTargetInstance);
        }
    }

    /// <summary>
    /// GameMsg_3CDE_TempleGate kind 2 (sub_419900): {DWORD world A, WORD layer A}; INS_TEMPLE_HARO
    /// then {BYTE gate kind (1 trader / thief, 2 hunter, 3 everybody: only on a teenage shard, else
    /// asserted), 8 state BYTEs} and its gates when the kind is not 0; the other temples {DWORD world
    /// B, WORD layer B, BYTE gate kind (not 0)} and the gates of both worlds; INS_TEMPLE_SELK /
    /// INS_TEMPLE_NEIT notify kind 2, INS_TEMPLE_ANUB / INS_TEMPLE_ISIS kind 0 with 8 state BYTEs. The
    /// notice 0x300C {0xC18, kind, gate kind[, states]} goes to every player after the public
    /// instances are bound and given their gate teleports (<see cref="AddTempleTeleports"/>;
    /// Haroeris also its wave spawner, <see cref="StartHaroeris"/>), logged "[%s] Temple gate is
    /// now Opened!!" / "[%s] And [%s] Temple gate is now Opened!!". A failure asserts and ends.
    /// </summary>
    private void OpenTempleGates(Game game, ushort wTemplateWorld, Msg msg)
    {
        ReferenceData refData = game.Services.RefData;
        uint dwWorldA = msg.ReadUInt32();
        ushort wLayerA = msg.ReadUInt16();
        if (refData.FindGameWorld(dwWorldA) is not { } refA)
        {
            Diagnostics.AssertFail("GameMsg_3CDE_TempleGate: world A");
            return;
        }
        Span<byte> states = stackalloc byte[TempleGateStates];
        if (refA.WorldCodeName128 == "INS_TEMPLE_HARO")
        {
            byte byKind = msg.ReadByte();
            for (int i = 0; i < states.Length; ++i)
                states[i] = msg.ReadByte();
            OpenHaroerisGate(game, wTemplateWorld, dwWorldA, wLayerA, byKind, states, LogFlags.Notify, "[{0}] Temple gate is now Opened!!");
            return;
        }
        uint dwWorldB = msg.ReadUInt32();
        ushort wLayerB = msg.ReadUInt16();
        byte byGateKind = msg.ReadByte();
        RefGameWorld? refB = refData.FindGameWorld(dwWorldB);
        if (byGateKind == 0 || refB == null)
        {
            Diagnostics.AssertFail("GameMsg_3CDE_TempleGate: world B");
            return;
        }
        if (refA.WorldCodeName128 == "INS_TEMPLE_SELK" && refB.WorldCodeName128 == "INS_TEMPLE_NEIT")
        {
            OpenTempleGatePair(game, wTemplateWorld, dwWorldA, wLayerA, dwWorldB, wLayerB, byGateKind, 2, [], LogFlags.Notify);
        }
        else if (refA.WorldCodeName128 == "INS_TEMPLE_ANUB" && refB.WorldCodeName128 == "INS_TEMPLE_ISIS")
        {
            for (int i = 0; i < states.Length; ++i)
                states[i] = msg.ReadByte();
            OpenTempleGatePair(game, wTemplateWorld, dwWorldA, wLayerA, dwWorldB, wLayerB, byGateKind, 0, states, LogFlags.Notify);
        }
        else
        {
            Diagnostics.AssertFail("GameMsg_3CDE_TempleGate: temples");
        }
    }

    /// <summary>The gate state bytes of the Anubis / Haroeris notices (two rows of four).</summary>
    public const int TempleGateStates = 8;

    /// <summary>
    /// The opening of a temple of two instances (TEMPLE_GATE_WORLDS::OpenGates sub_67A820 /
    /// sub_67B7E0, and GameMsg_3CDE_TempleGate kind 2): the gate condition of every gate by
    /// <paramref name="byGateKind"/> (1 trader or thief, 2 hunter, 3 everybody; 0 asserts and ends);
    /// the enter / leave gates of both worlds between the template (layer 1) and the instance; the
    /// notice 0x300C {0xC18, notify kind, gate kind, the gate states}; both public instances are
    /// bound and given their gate teleports (the first only for a gate kind other than 0); then
    /// "[%s] And [%s] Temple gate is now Opened!!" at <paramref name="dwLogLevel"/> and the notice to
    /// every player. False (asserted) on a failure.
    /// </summary>
    public bool OpenTempleGatePair(Game game, ushort wTemplateWorld, uint dwWorldA, ushort wLayerA, uint dwWorldB, ushort wLayerB,
                                   byte byGateKind, byte byNotifyKind, ReadOnlySpan<byte> states, uint dwLogLevel)
    {
        ReferenceData refData = game.Services.RefData;
        int nKind = byGateKind switch
        {
            1 => SpawnCondition.TraderThief,
            2 => SpawnCondition.Hunter,
            3 => SpawnCondition.NotInSet,
            _ => -1,
        };
        if (byGateKind == 0)
        {
            Diagnostics.AssertFail("TEMPLE_GATE_WORLDS::OpenGates: gate kind 0");
            return false;
        }
        GameGate[] gates = [new(), new(), new(), new()];
        if (nKind != -1)
        {
            foreach (GameGate gate in gates)
                gate.Info.Condition.Kind = nKind;
        }
        RefGameWorld? refA = refData.FindGameWorld(dwWorldA);
        RefGameWorld? refB = refData.FindGameWorld(dwWorldB);
        if (refA == null || refB == null
            || ReadTempleGates(refData, gates, 0, refA, wTemplateWorld, dwWorldA, wLayerA) != 0
            || ReadTempleGates(refData, gates, 2, refB, wTemplateWorld, dwWorldB, wLayerB) != 0)
        {
            Diagnostics.AssertFail("TEMPLE_GATE_WORLDS::OpenGates: gates");
            return false;
        }
        Msg notice = new Msg(0x300C).WriteUInt16(0xC18).WriteByte(byNotifyKind).WriteByte(byGateKind);
        foreach (byte byState in states)
            notice.WriteByte(byState);
        uint dwKeyA = MakeKey(unchecked((ushort)dwWorldA), wLayerA);
        if (BindTempleGate(dwKeyA) is not { } instA)
        {
            Diagnostics.AssertFail("TEMPLE_GATE_WORLDS::OpenGates: instance A");
            return false;
        }
        AddTempleTeleports(game, instA, gates, 0, dwKeyA, wTemplateWorld, byGateKind != 0);
        uint dwKeyB = MakeKey(unchecked((ushort)dwWorldB), wLayerB);
        if (BindTempleGate(dwKeyB) is not { } instB)
        {
            Diagnostics.AssertFail("TEMPLE_GATE_WORLDS::OpenGates: instance B");
            return false;
        }
        AddTempleTeleports(game, instB, gates, 2, dwKeyB, wTemplateWorld, true);
        Diagnostics.Log(dwLogLevel, $"[{refA.WorldCodeName128}] And [{refB.WorldCodeName128}] Temple gate is now Opened!!");
        Broadcast(game.Map.Multicast, notice);
        return true;
    }

    /// <summary>
    /// The opening of the temple of Haroeris (CGameSJ_TempleOfHaroerisGate::OpenGates sub_67C800,
    /// and GameMsg_3CDE_TempleGate kind 2 of INS_TEMPLE_HARO): the gate kind sets the condition of
    /// both gates (1 trader or thief, 2 hunter, 3 everybody only on a teenage shard, else asserted
    /// and ended); kind 0 reads no gates. The notice 0x300C {0xC18, 1, gate kind, the gate states};
    /// the public instance is bound and given its teleports (none for kind 0); a layer of its world
    /// gets the Haroeris wave spawner (<see cref="StartHaroeris"/>); then
    /// <paramref name="openedFormat"/> with the world's code name at <paramref name="dwLogLevel"/>
    /// and the notice to every player. False (asserted) on a failure.
    /// </summary>
    public bool OpenHaroerisGate(Game game, ushort wTemplateWorld, uint dwWorld, ushort wLayer, byte byGateKind,
                                 ReadOnlySpan<byte> states, uint dwLogLevel, string openedFormat)
    {
        ReferenceData refData = game.Services.RefData;
        if (refData.FindGameWorld(dwWorld) is not { } worldRef)
        {
            Diagnostics.AssertFail("CGameSJ_TempleOfHaroerisGate::OpenGates: world " + dwWorld);
            return false;
        }
        GameGate[] gates = [new(), new()];
        int nKind = -1;
        switch (byGateKind)
        {
            case 1:
                nKind = SpawnCondition.TraderThief;
                break;
            case 2:
                nKind = SpawnCondition.Hunter;
                break;
            case 3:
                if (!(game.Services.HasMain && game.Services.Main.ShardInfo.Teenage == 1))
                {
                    Diagnostics.AssertFail("CGameSJ_TempleOfHaroerisGate::OpenGates: gate kind 3 without a teenage shard");
                    return false;
                }
                nKind = SpawnCondition.NotInSet;
                break;
        }
        if (nKind != -1)
        {
            gates[0].Info.Condition.Kind = nKind;
            gates[1].Info.Condition.Kind = nKind;
        }
        if (byGateKind != 0 && ReadTempleGates(refData, gates, 0, worldRef, wTemplateWorld, dwWorld, wLayer) != 0)
        {
            Diagnostics.AssertFail("CGameSJ_TempleOfHaroerisGate::OpenGates: gates");
            return false;
        }
        Msg notice = new Msg(0x300C).WriteUInt16(0xC18).WriteByte(1).WriteByte(byGateKind);
        foreach (byte byState in states)
            notice.WriteByte(byState);
        uint dwKey = MakeKey(unchecked((ushort)dwWorld), wLayer);
        if (BindTempleGate(dwKey) is not { } instance)
        {
            Diagnostics.AssertFail("CGameSJ_TempleOfHaroerisGate::OpenGates: instance");
            return false;
        }
        AddTempleTeleports(game, instance, gates, 0, dwKey, wTemplateWorld, byGateKind != 0);
        if (instance.World?.GetLayer(wLayer) is { } layer && !StartHaroeris(layer, dwKey, dwWorld, wLayer))
        {
            Diagnostics.AssertFail("CGameSJ_TempleOfHaroerisGate::OpenGates: Haroeris");
            return false;
        }
        Diagnostics.Log(dwLogLevel, string.Format(System.Globalization.CultureInfo.InvariantCulture, openedFormat, worldRef.WorldCodeName128));
        Broadcast(game.Map.Multicast, notice);
        return true;
    }

    // TempleGate_Bind (Game.cpp): the public instance of the key bound to its layer, null without it.
    private PublicInstance? BindTempleGate(uint dwKey)
    {
        if (PublicInstances.Find(dwKey) is not { } instance)
            return null;
        if (instance != PublicInstances.BindWorldLayer(unchecked((ushort)dwKey), (ushort)(dwKey >> 16)))
            Diagnostics.AssertFail("TempleGate_Bind: bind");
        return instance;
    }

    /// <summary>
    /// TempleGate_AddTeleports (Game.cpp): with <paramref name="bTeleports"/> each of the two gates
    /// whose place resolves gets an INS_TEMPLE_TELEPORT structure (<see cref="Game.CreateTeleport"/>);
    /// the one in layer 1 of the template joins the objects of the instance's layer. A world on this
    /// server then checks its layer.
    /// </summary>
    private void AddTempleTeleports(Game game, PublicInstance instance, GameGate[] gates, int nFirst, uint dwKey, ushort wTemplateWorld,
                                    bool bTeleports)
    {
        if (instance.World is not DataDrivenGameWorld world)
            return;
        if (bTeleports)
        {
            for (int i = nFirst; i < nFirst + 2; ++i)
            {
                JmxVsro.NavMesh.NavPlace place = default;
                place.Region = new JmxVsro.NavMesh.RegionId(gates[i].RegionID);
                place.Position = gates[i].Position;
                if (!game.Map.Navigation.ResolveCell(ref place, null))
                    continue;
                StructObject? teleport = game.CreateTeleport("INS_TEMPLE_TELEPORT", gates[i]);
                if (MakeKey(wTemplateWorld, 1) == gates[i].WorldKey && teleport != null)
                    world.AddLayerObject((ushort)(dwKey >> 16), teleport);
            }
        }
        if (world.IsOnThisServer(game.SelfServerIndex))
            world.CheckWorldLayer(game, unchecked((ushort)dwKey), (ushort)(dwKey >> 16));
    }

    // TempleGate_ReadGates (Game.cpp): the enter gate (template layer 1 into the instance) and the
    // leave gate (back) of one temple world; 1 when the enter gate fails, 2 the leave gate, 0 done.
    private static int ReadTempleGates(ReferenceData refData, GameGate[] gates, int nFirst, RefGameWorld worldRef, ushort wTemplateWorld,
                                       uint dwWorld, ushort wLayer)
    {
        GamePoint target = default;
        target.InitTarget();
        if (!gates[nFirst].ReadEnterGate(refData, ref target, worldRef))
            return 1;
        gates[nFirst].WorldKey = MakeKey(wTemplateWorld, 1);
        target.Kind = GamePoint.KindPlace;
        target.WorldKey = MakeKey(unchecked((ushort)dwWorld), wLayer);
        gates[nFirst].Info.Points.Add(target);
        GamePoint back = default;
        back.InitTarget();
        if (!gates[nFirst + 1].ReadLeaveGate(refData, ref back, worldRef))
            return 2;
        gates[nFirst + 1].WorldKey = MakeKey(unchecked((ushort)dwWorld), wLayer);
        back.Kind = GamePoint.KindPlace;
        back.WorldKey = MakeKey(wTemplateWorld, 1);
        gates[nFirst + 1].Info.Points.Add(back);
        return 0;
    }

    /// <summary>
    /// TempleGate_StartHaroeris (Game.cpp): the wave spawner "Temple_Of_Haroeris" (one MobShower of
    /// MOB_SD_HAROERIS at region -32754 (9919, 100, 24), then the trigger "Temple_Of_Seth_Create_Msg")
    /// and the message sender of that name (0x7CE6 {1, WORD world, WORD layer} to the shard manager)
    /// in the layer's actor manager, then the "Initialize" command of the spawner. False when an
    /// actor cannot be made.
    /// </summary>
    private static bool StartHaroeris(GameWorldLayer layer, uint dwKey, uint dwWorld, ushort wLayer)
    {
        TriggeredActorManager manager = layer.ActorManager;
        if (manager.CreateActor(dwKey, "WaveSpawner", "Temple_Of_Haroeris") is not { } spawner)
            return false;
        spawner.AddStep()
               .SetParam("MobShower", "Type")
               .SetParam("MOB_SD_HAROERIS", "CodeName")
               .SetParam("1", "Count")
               .SetParam("-32754", "Pos_RegionID")
               .SetParam("9919.0", "Pos_X")
               .SetParam("100.0", "Pos_Y")
               .SetParam("24.0", "Pos_Z")
               .SetParam("Temple_Of_Seth_Create_Msg", "Trigger");
        if (manager.CreateActor(dwKey, "MsgSender", "Temple_Of_Seth_Create_Msg") is not { } sender)
            return false;
        Msg create = new(0x7CE6);
        create.WriteByte(1).WriteUInt16(unchecked((ushort)dwWorld)).WriteUInt16(wLayer);
        TriggeredActorStep sendStep = sender.AddStep();
        sendStep.SetParam("SendMsg", "Type").SetParam("ShardManager", "Target");
        sendStep.SetMsg(create);
        manager.PushCommand(new TriggeredActorCommand("Initialize", "Temple_Of_Haroeris"));
        return true;
    }
}
