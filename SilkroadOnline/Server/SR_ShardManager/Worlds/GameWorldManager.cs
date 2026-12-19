using OpenVSRO.BSLib.DB;
using OpenVSRO.ServerCommon.Records;
using OpenVSRO.ServerCommon.Reference;
using OpenVSRO.ServerCommon.Shard;
using OpenVSRO.ShardManager.Protocol;
using OpenVSRO.ShardManager.Users;

namespace OpenVSRO.ShardManager.Worlds;

/// <summary>
/// The game worlds of the shard (CGameWorldMgr, GameWorld.cpp; g_pGameWorldMgr): the worlds, the
/// (world, layer) -> instance registry and the enter reservations of the characters.
/// </summary>
public sealed class GameWorldManager(ShardServices services)
{
    private readonly SortedDictionary<uint, GameWorld> _worlds = [];            // +4
    private readonly SortedDictionary<uint, uint> _instances = [];              // +10 world | layer << 16
    private readonly SortedDictionary<uint, GameWorldReservation> _reservations = [];  // +20 by CharID

    /// <summary>The services (the main process for the broadcasts).</summary>
    public ShardServices Services => services;
    /// <summary>The reference data.</summary>
    public ReferenceData RefData => services.RefData;
    /// <summary>+1C the instance counter.</summary>
    public uint InstanceCounter { get; private set; }
    /// <summary>The worlds by ID.</summary>
    public IReadOnlyDictionary<uint, GameWorld> Worlds => _worlds;
    /// <summary>The instance registry.</summary>
    public IReadOnlyDictionary<uint, uint> Instances => _instances;

    /// <summary>GetTickCount.</summary>
    public Func<uint> Now { get; init; } = static () => (uint)Environment.TickCount64;

    /// <summary>CGameWorldMgr::TickAll (0x65bfe0).</summary>
    public void TickAll()
    {
        uint dwNow = Now();
        foreach (GameWorld world in _worlds.Values)
            world.Tick(dwNow);
    }

    /// <summary>
    /// DB_GameWorldInitialize (0x65bd60, CShardManager::OnLocalDataInitialized):
    /// "exec _GameWorldInitialize 0" (connection 0), then <see cref="CreateWorlds"/>.
    /// </summary>
    public bool DBInitialize()
    {
        int nResult = Database.ExecDirectWithReturnValue(services.Db.Session, 0, "exec _GameWorldInitialize 0", false, false, out _);
        if ((nResult & ~1) != 0 && nResult != 100)
        {
            Log.Printf(LogFlags.Fatal, "Execute _GameWorldInitialize failed!!");
            return false;
        }
        return CreateWorlds();
    }

    /// <summary>
    /// A world per _RefGame_World row; a world of Type 0 gets its default layer. False when a
    /// default layer fails.
    /// </summary>
    public bool CreateWorlds()
    {
        GameWorldCreateParam param = new();
        foreach (RefGameWorld refWorld in RefData.GameWorlds.Values.OrderBy(w => (uint)w.ID))
        {
            GameWorld world = new(this, refWorld);
            world.Init(RefData);
            _worlds.TryAdd((uint)refWorld.ID, world);
            if (refWorld.Type != 0)
                continue;
            byte byResult = 1;
            param.Dw0 = 0;
            param.B4 = 1;
            param.Dw8 = 0;
            param.B12 = 1;
            param.B13 = 0;
            param.Duration = 0;
            param.EmptyRemainTime = 0;
            param.B24 = 0;
            if (OpenLayer(ref byResult, (ushort)refWorld.ID, param) == null)
            {
                Log.Printf(LogFlags.Fatal, $"Open Default GameWorld[WorldID : {refWorld.ID}] Failed!! error[{byResult}]");
                return false;
            }
        }
        Log.Printf(LogFlags.Notify, "GameWorld Initialized!!");
        return true;
    }

    /// <summary>CGameWorldMgr::FindWorld (0x65c050).</summary>
    public GameWorld? FindWorld(ushort wWorldID) => _worlds.GetValueOrDefault(wWorldID);

    /// <summary>CGameWorldMgr::Clear (0x65c0b0).</summary>
    public void Clear()
    {
        foreach (GameWorld world in _worlds.Values)
            world.CloseAllLayers();
        _worlds.Clear();
        _instances.Clear();
        _reservations.Clear();
    }

    /// <summary>CGameWorldMgr::IsCharInLayer (0x65c170): the layer the character was in still exists with the same create time.</summary>
    public bool IsCharInLayer(CharInstanceGameWorldData pos)
    {
        ushort wWorldID = (ushort)pos.WorldID;
        if (wWorldID >= 0xFFFF)
            Diagnostics.AssertFail("CGameWorldMgr::IsCharInLayer: world ID");
        GameWorldLayer? layer = FindWorld(wWorldID)?.LayerAt((ushort)pos.LayerID);
        return layer != null && layer.CreateTime == GameWorldContext.PackTime(0, pos.OpenedTime);
    }

    /// <summary>
    /// CGameWorldMgr::OpenLayer (0x65c200): result 1, 2 (registry) or 6 (no world) and the
    /// results of <see cref="GameWorld.CreateLayer"/>.
    /// </summary>
    public GameWorldLayer? OpenLayer(ref byte byResult, ushort wWorldID, GameWorldCreateParam param)
    {
        GameWorld? world = FindWorld(wWorldID);
        if (world == null)
        {
            byResult = 6;
            return null;
        }
        byResult = 1;
        // The permanent layer is not registered twice (that would close it on the rollback).
        if (world.Ref.Type == 0 && world.LayerAt(1) is { } permanent)
            return permanent;
        ++InstanceCounter;
        GameWorldLayer? layer = world.CreateLayer(param, InstanceCounter, ref byResult);
        if (byResult != 1 || layer == null)
            return null;
        if (wWorldID >= 0xFFFF)
            Diagnostics.AssertFail("CGameWorldMgr::OpenLayer: world ID");
        if (RegisterInstance(wWorldID | ((uint)layer.LayerID << 16), layer.InstanceID))
            return layer;
        Log.Printf(LogFlags.Fatal, "Register Instance World Failed!!");
        byResult = 2;
        world.CloseLayer(layer.LayerID);
        return null;
    }

    /// <summary>CGameWorldMgr::RegisterInstance (0x65c3f0): false (asserted) for a registered key.</summary>
    public bool RegisterInstance(uint dwKey, uint dwInstanceID)
    {
        if (_instances.TryAdd(dwKey, dwInstanceID))
            return true;
        Diagnostics.AssertFail("CGameWorldMgr::RegisterInstance: registered");
        return false;
    }

    /// <summary>CGameWorldMgr::UnregisterInstance (0x65c460).</summary>
    public void UnregisterInstance(uint dwKey)
    {
        if (!_instances.Remove(dwKey))
            Diagnostics.AssertFail("CGameWorldMgr::UnregisterInstance: unknown");
    }

    /// <summary>CGameWorldMgr::OnCharLeaveWorld (0x65c4b0): drops the reservation and enters the layer.</summary>
    public byte EnterWorld(User user, uint dwWorldLayer)
    {
        GameWorld? world = FindWorld((ushort)dwWorldLayer);
        if (world == null)
            return 6;
        CancelReservation(user);
        return world.EnterLayer((ushort)(dwWorldLayer >> 16), user);
    }

    /// <summary>CGameWorldMgr::OnUserLogout (0x65c4f0): 2 (not in a world), 6 or the result of LeaveLayer.</summary>
    public byte OnUserLogout(User user)
    {
        if (user.GameWorld.World == null)
            return 2;
        GameWorld? world = FindWorld(user.GameWorld.WorldID);
        if (world == null)
            return 6;
        return world.LeaveLayer(user, user.GameWorld.LayerID);
    }

    /// <summary>CGameWorldMgr::ReserveEnter (0x65ca70): a reservation of the user's character for the world and layer.</summary>
    public void ReserveEnter(uint dwWorldLayer, User user)
    {
        ushort wWorldID = (ushort)dwWorldLayer;
        ushort wLayerID = (ushort)(dwWorldLayer >> 16);
        GameWorld? world = FindWorld(wWorldID);
        if (world?.LayerAt(wLayerID) == null)
            return;
        if (_reservations.ContainsKey(user.CharID))
            CancelReservation(user);
        GameWorldReservation r = new(user.CharID, wWorldID, wLayerID, Now());
        _reservations.TryAdd(r.CharID, r);
        world.AddReservation(wLayerID, r);
    }

    /// <summary>CGameWorldMgr::CancelReservation (0x65cb40).</summary>
    public void CancelReservation(User? user)
    {
        if (user == null || !_reservations.TryGetValue(user.CharID, out GameWorldReservation r))
            return;
        GameWorld? world = FindWorld(r.WorldID);
        if (world == null)
            return;
        _reservations.Remove(user.CharID);
        world.RemoveReservation(r.LayerID, r.CharID);
    }

    /// <summary>CGameWorldMgr::EraseReservation (0x65cbe0).</summary>
    public void EraseReservation(uint dwCharID) => _reservations.Remove(dwCharID);

    // ---------------------------------------------------------------------------------------
    // Requests of the game servers

    /// <summary>CGameWorldMgr::OnMsg_7C14 (0x65c890): 1 opens a world, 3 bans and closes a layer.</summary>
    public void OnMsg_7C14(Msg msg)
    {
        switch (msg.ReadByte())
        {
            case 1:
                OnOpenWorldRequest(msg);
                break;
            case 3:
                OnBanCloseWorld(msg);
                break;
            default:
                Diagnostics.AssertFail("CGameWorldMgr::OnMsg_7C14");
                break;
        }
    }

    /// <summary>CGameWorldMgr::OnMsg_7C16 (0x65c8c0): 2 closes a world.</summary>
    public void OnMsg_7C16(Msg msg)
    {
        if (msg.ReadByte() == 2)
        {
            OnCloseWorldRequest(msg);
            return;
        }
        Diagnostics.AssertFail("CGameWorldMgr::OnMsg_7C16");
        msg.SkipRemaining();
    }

    /// <summary>
    /// CGameWorldMgr::OnOpenWorldRequest (0x65c530): {DWORD request, DWORD JID, WORD world,
    /// create param}; 0xBC14 {request, 1, layer, instance, create time} after 0x3C15 1, or
    /// {request, 2, result}.
    /// </summary>
    public void OnOpenWorldRequest(Msg msg)
    {
        uint dwSessionID = msg.SessionId;
        uint dwRequestID = msg.ReadUInt32();
        uint dwJID = msg.ReadUInt32();
        ushort wWorldID = msg.ReadUInt16();
        GameWorldCreateParam param = new();
        param.ReadFromMsg(msg);

        byte byResult = 1;
        GameWorldLayer? layer = null;
        if (services.Users.FindUserByJID(dwJID) != null && wWorldID != 1)
        {
            layer = OpenLayer(ref byResult, wWorldID, param);
            if (byResult == 1 && layer == null)
            {
                Diagnostics.AssertFail("CGameWorldMgr::OnOpenWorldRequest: no layer");
                byResult = 2;
            }
        }
        else
        {
            byResult = 2;
        }

        Msg reply;
        if (byResult == 1 && layer != null)
        {
            BroadcastOpened(wWorldID, layer);
            reply = AllocReply_BC14(dwRequestID).WriteByte(1).WriteUInt16(layer.LayerID).WriteUInt32(layer.InstanceID)
                .WriteUInt32(layer.CreateTime);
        }
        else
        {
            msg.SkipRemaining();
            reply = AllocReply_BC14(dwRequestID).WriteByte(2).WriteByte(byResult);
        }
        services.Main.SendToSession(dwSessionID, reply);
    }

    /// <summary>CGameWorldMgr::OnBanCloseWorld (0x65c2d0): {WORD world, WORD layer}: the layer is closed (0x3C15 2).</summary>
    public void OnBanCloseWorld(Msg msg)
    {
        ushort wWorldID = msg.ReadUInt16();
        ushort wLayerID = msg.ReadUInt16();
        if (wWorldID == 0 || wLayerID == 0)
            return;
        GameWorld? world = FindWorld(wWorldID);
        if (world == null)
        {
            Log.Printf(LogFlags.FatalToFile, "Banned Completely!! But Failed CloseWorld Because pGameWorld is NULL ");
            return;
        }
        ushort wID = (ushort)world.Ref.ID;
        if (world.LayerAt(wLayerID) == null)
        {
            Log.Printf(LogFlags.FatalToFile, $"Banned Completely!! But LayerID is NULL ==> WorldID = {wID}, LayerID = {wLayerID}");
            return;
        }
        if (world.CloseLayer(wLayerID) == 1)
            BroadcastBanned(wID, wLayerID);
        else
            Log.Printf(LogFlags.FatalToFile, $"Banned Completely!! But Failed CloseWorld ==> WorldID = {wID}, LayerID = {wLayerID}");
    }

    /// <summary>CGameWorldMgr::OnCloseWorldRequest (0x65c720): {DWORD world | layer &lt;&lt; 16}: 0x3C15 3 for an open layer.</summary>
    public void OnCloseWorldRequest(Msg msg)
    {
        uint dwWorldLayer = msg.ReadUInt32();
        ushort wWorldID = (ushort)dwWorldLayer;
        ushort wLayerID = (ushort)(dwWorldLayer >> 16);
        GameWorld? world = FindWorld(wWorldID);
        if (world == null)
        {
            Diagnostics.AssertFail("CGameWorldMgr::OnCloseWorldRequest: no world");
            return;
        }
        if (world.LayerAt(wLayerID) != null)
        {
            BroadcastClosed(wWorldID, wLayerID);
            return;
        }
        Log.Printf(LogFlags.Fatal, $"Already Closed World ( World ID = {wWorldID} , Layer ID = {wLayerID} ) ");
    }

    /// <summary>CGameWorldMgr::OnWorldListRequest (0x65c7c0): 0xBC10 {WORD count, the layer list of every world}.</summary>
    public void OnWorldListRequest(Msg msg)
    {
        Msg reply = new Msg(ShardOpcodes.GameWorldListAck).WriteUInt16((ushort)_worlds.Count);
        foreach (GameWorld world in _worlds.Values)
            world.WriteLayerList(reply);
        services.Main.SendToSession(msg.SessionId, reply);
    }

    private static Msg AllocStateMsg(byte byState, ushort wWorldID) =>
        new Msg(ShardOpcodes.GameWorldState).WriteByte(byState).WriteUInt16(wWorldID);

    /// <summary>GameWorld_BroadcastOpened (0x65c900): 0x3C15 {1, world, layer} to the running game servers.</summary>
    public void BroadcastOpened(ushort wWorldID, GameWorldLayer layer)
    {
        Msg msg = AllocStateMsg(1, wWorldID);
        layer.WriteToMsg(msg);
        services.Main.BroadcastToGameServers(msg, 0);
    }

    /// <summary>GameWorld_BroadcastBanned (0x65c970): 0x3C15 {2, world, layer ID}.</summary>
    public void BroadcastBanned(ushort wWorldID, ushort wLayerID) =>
        services.Main.BroadcastToGameServers(AllocStateMsg(2, wWorldID).WriteUInt16(wLayerID), 0);

    /// <summary>GameWorld_BroadcastClosed (0x65c9f0): 0x3C15 {3, world, layer ID}.</summary>
    public void BroadcastClosed(ushort wWorldID, ushort wLayerID) =>
        services.Main.BroadcastToGameServers(AllocStateMsg(3, wWorldID).WriteUInt16(wLayerID), 0);

    /// <summary>CGameWorldMgr::AllocReply_BC14 (0x65bd20).</summary>
    public static Msg AllocReply_BC14(uint dwRequestID) => new Msg(ShardOpcodes.GameWorldOpenAck).WriteUInt32(dwRequestID);
}
