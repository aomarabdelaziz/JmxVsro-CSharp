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
    private static int s_nEventZoneNoted, s_nSiegeWicketNoted, s_nRaiseEventNoted,
        s_nTempleGateNoted, s_nTempleTeleportNoted, s_nStructTeleportNoted, s_nFloorActorsNoted;

    /// <summary>+30 m_BoxOffice: the wickets of the open layers.</summary>
    public BoxOffice BoxOffice { get; } = new();

    /// <summary>g_PublicInstanceWorldMgr: the public instances (an object of the manager here).</summary>
    public PublicInstanceManager PublicInstances { get; } = new();

    /// <summary>The temple association users (CAssociationReputationMgr's lists).</summary>
    public TempleUsers TempleUsers { get; } = new();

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

    /// <summary>The layer's event zone objects (CGameWorldLayer::CreateEventZoneObjects): not ported yet, noted (layer 0 has none).</summary>
    private static void CreateEventZoneObjects(GameWorldLayer layer)
    {
        if (layer.LayerID != 0)
            GameWorld.NoteOnce(ref s_nEventZoneNoted, "the event zone objects of a new layer (CGameWorldLayer::CreateEventZoneObjects, the event zones)");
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
    /// The new layer's triggers get event 0x10101 {key, the parameters' +0 DWORD, instance}.
    /// Not ported yet (noted): the siege fortress of a kind 8 wicket (CSiegeFortressMgr::CloseDungeon, the siege).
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
                    GameWorld.NoteOnce(ref s_nSiegeWicketNoted, "the siege dungeon close (CSiegeFortressMgr::CloseDungeon, the siege)");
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
            GameWorld.NoteOnce(ref s_nSiegeWicketNoted, "the siege dungeon close (CSiegeFortressMgr::CloseDungeon, the siege)");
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
    /// <remarks>Not ported yet: the event 27 of the player's event handlers (RaiseEvent2, the event handlers), noted.</remarks>
    public ushort LeaveWorld(PlayerCharacter? pc)
    {
        if (pc == null || Game is not { } game)
            return 2;
        uint dwKey = MakeKey(1, 1);
        if (Social.Parties.PlayerParty.WorldKey(pc) == dwKey)
            return 6;
        GameWorld.NoteOnce(ref s_nRaiseEventNoted, "the events 24 / 27 / 0x26 of a player entering or leaving an instance (RaiseEvent2, the event handlers)");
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
    /// <remarks>Not ported yet: the event m_b24 of the parameters raised on the player (RaiseEvent2, the event handlers), noted.</remarks>
    private void OnCreateWorldResult(Game game, GameWorldJob job, Msg msg)
    {
        ushort wLayerID = msg.ReadUInt16();
        msg.ReadUInt32();
        msg.ReadUInt32();
        if (game.FindPlayerByJID(job.Requester) == null)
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
            GameWorld.NoteOnce(ref s_nRaiseEventNoted, "the events 24 / 27 / 0x26 of a player entering or leaving an instance (RaiseEvent2, the event handlers)");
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
    /// chin's tomb instance!! reference data is not exists!!" and asserted.
    /// </summary>
    /// <remarks>
    /// Not ported yet (noted): the teleport of the snake gate structure STORE_TQ_SNAKEGATE in world
    /// 1 (CGObjStruct::AttachTeleportByCodeName / DetachTeleportByCodeNameAlways): no structure is
    /// spawned yet, which the original answers as an attach without a structure (1).
    /// </remarks>
    public void OnChinsTombGate(Game game, Msg msg)
    {
        byte byOpen = msg.ReadByte();
        ushort wInstance5 = msg.ReadUInt16();
        ushort wInstance6 = msg.ReadUInt16();
        ReferenceData refData = game.Services.RefData;
        RefGameWorld? floor5 = refData.FindGameWorldByCodeName("INS_QINSHI_FLOOR_5");
        RefGameWorld? floor6 = refData.FindGameWorldByCodeName("INS_QINSHI_FLOOR_6");
        if (floor5 == null || floor6 == null)
        {
            Diagnostics.Log(LogFlags.Fatal, "Can't open chin's tomb instance!! reference data is not exists!!");
            Diagnostics.AssertFail("GameMsg_3C92_ChinsTombGate: reference");
            return;
        }
        ushort wWorld5 = unchecked((ushort)floor5.ID);
        ushort wWorld6 = unchecked((ushort)floor6.ID);
        if (wWorld5 == 0xFFFF || wWorld6 == 0xFFFF)
            Diagnostics.AssertFail("GameMsg_3C92_ChinsTombGate: world 0xFFFF");
        uint dwKey5 = MakeKey(wWorld5, wInstance5);
        uint dwKey6 = MakeKey(wWorld6, wInstance6);
        Msg notice = new(0x300C);
        if (byOpen == 1)
        {
            if (PublicInstances.Find(dwKey5) is not { } inst5)
            {
                Diagnostics.AssertFail("GameMsg_3C92_ChinsTombGate: floor 5 instance");
                return;
            }
            if (inst5 != PublicInstances.BindWorldLayer(wWorld5, wInstance5))
                Diagnostics.AssertFail("GameMsg_3C92_ChinsTombGate: bind floor 5");
            GameWorld.NoteOnce(ref s_nStructTeleportNoted, "the teleports of world structures (CGObjStruct::AttachTeleportByCodeName / DetachTeleportByCodeNameAlways, the world structures)");
            if (PublicInstances.Find(dwKey6) is not { } inst6)
            {
                Diagnostics.AssertFail("GameMsg_3C92_ChinsTombGate: floor 6 instance");
                return;
            }
            if (inst6 != PublicInstances.BindWorldLayer(wWorld6, wInstance6))
                Diagnostics.AssertFail("GameMsg_3C92_ChinsTombGate: bind floor 6");
            inst5.LinkFloor6(inst6);
            inst5.World?.CheckWorldLayer(game, wWorld5, wInstance5);
            inst6.World?.CheckWorldLayer(game, wWorld6, wInstance6);
            Diagnostics.Log(LogFlags.Notify, "Chin's tomb gate is now opened!!");
            notice.WriteUInt16(0xC10);
        }
        else
        {
            if (PublicInstances.Find(dwKey5) != null)
            {
                GameWorld.NoteOnce(ref s_nStructTeleportNoted, "the teleports of world structures (CGObjStruct::AttachTeleportByCodeName / DetachTeleportByCodeNameAlways, the world structures)");
                PublicInstances.UnbindWorldLayer(wWorld5, wInstance5);
            }
            if (PublicInstances.Find(dwKey6) != null)
                PublicInstances.UnbindWorldLayer(wWorld6, wInstance6);
            notice.WriteUInt16(0xC11);
            Diagnostics.Log(LogFlags.Notify, "Chin's tomb gate is now closed!!");
        }
        Broadcast(game.Map.Multicast, notice);
    }

    /// <summary>
    /// GameMsg_3CDE_TempleGate (sub_419900): {BYTE kind}; without INS_TEMPLE_DEFAULT nothing.
    /// 1 {BYTE temple 0 .. 2, BYTE state}: 0x300C {0xC17, temple, state} to layer 1 of
    /// INS_TEMPLE_DEFAULT (a temple above 2 asserts). 3 {WORD world A, WORD layer A} (and, but for
    /// INS_TEMPLE_HARO, {WORD world B, WORD layer B}), {BYTE temple, BYTE state}: the layers are
    /// unbound; temples 0 ("Anubis And Isis") and 1 ("Haroeris") send {0xC19, temple, state} to
    /// every player, 2 ("Selkis And Neith") nothing; logged "[%s] Temple gate is now closed!!".
    /// </summary>
    /// <remarks>
    /// Not ported yet (noted, the rest of the packet skipped): kind 2, the opening of the gates
    /// (TempleGate_ReadGates / Bind / AddTeleports, the gate teleports CreateTeleport and the wave
    /// spawner of Haroeris: the world structures and triggered actors).
    /// </remarks>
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
                GameWorld.NoteOnce(ref s_nTempleGateNoted, "the opening of the temple gates (0x3CDE kind 2: the gate teleports and the Haroeris wave spawner, the world structures)");
                msg.SkipRemaining();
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
    /// Not ported yet (noted, the rest skipped): type 2, the gates INS_TEMPLE_SETH_TELEPORT /
    /// INS_TEMPLE_TELEPORT between a temple and its target (CGameWorldMgr::CreateTeleport, the world
    /// structures).
    /// </remarks>
    public void OnTempleTeleport(Game game, Msg msg)
    {
        byte byType = msg.ReadByte();
        if (FindByCodeName("INS_TEMPLE_DEFAULT") == null)
        {
            msg.SkipRemaining();
            return;
        }
        switch (byType)
        {
            case 2:
                GameWorld.NoteOnce(ref s_nTempleTeleportNoted, "the temple teleport gates (0xBCE6 type 2: CGameWorldMgr::CreateTeleport, the world structures)");
                msg.SkipRemaining();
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

    /// <summary>The note of the floors' triggered actors (CGameWorld_Chins_Floor5 / Floor6::CheckWorldLayer).</summary>
    internal static void NoteFloorActors() =>
        GameWorld.NoteOnce(ref s_nFloorActorsNoted, "the triggered actors of the Qin-Shi floors 5 / 6 (CGameWorld_Chins_Floor5 / Floor6::CheckWorldLayer: wave / portal spawners, the triggers)");
}
