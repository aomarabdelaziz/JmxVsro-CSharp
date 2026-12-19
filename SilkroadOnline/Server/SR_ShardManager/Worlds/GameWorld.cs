using OpenVSRO.ServerCommon.Reference;
using OpenVSRO.ServerCommon.Shard;
using OpenVSRO.ShardManager.Users;
using OpenVSRO.ShardManager.Util;

namespace OpenVSRO.ShardManager.Worlds;

/// <summary>An enter reservation (GameWorldReservation, GameWorld.h; 12 bytes).</summary>
public readonly record struct GameWorldReservation(uint CharID, ushort WorldID, ushort LayerID, uint Tick);

/// <summary>
/// A layer (instance) of a game world (GameWorldLayer, GameWorld.cpp; 0x70 bytes).
/// </summary>
public sealed class GameWorldLayer(ushort wLayerID)
{
    /// <summary>+4 the layer ID (the slot of the world).</summary>
    public ushort LayerID { get; } = wLayerID;
    /// <summary>+8 the instance ID.</summary>
    public uint InstanceID { get; private set; }
    /// <summary>+C the members by CharID.</summary>
    public SortedDictionary<uint, User> Members { get; } = [];
    /// <summary>+18 the reservations by CharID.</summary>
    public SortedDictionary<uint, GameWorldReservation> Reservations { get; } = [];
    /// <summary>+24 the packed create time (PackedDateTime_GetLocal).</summary>
    public uint CreateTime { get; set; }
    /// <summary>+28 the create parameters.</summary>
    public GameWorldCreateParam Param { get; } = new();
    /// <summary>+54 the tick since the layer is empty; 0 while a member entered.</summary>
    public uint EmptySince { get; set; }
    /// <summary>+58 the close tick; 0: no close time.</summary>
    public uint CloseTick { get; set; }
    /// <summary>+5C the remaining ms of the 0x3CE8 notices, largest first.</summary>
    public List<uint> Notify { get; } = [];
    /// <summary>+6C the world.</summary>
    public uint WorldID { get; private set; }

    /// <summary>
    /// GameWorldLayer::Init (0x6582d0): instance ID, create time, parameters, the open and close
    /// ticks and the remaining-time notices (largest first).
    /// </summary>
    public void Init(uint dwWorldID, GameWorldCreateParam param, uint dwInstanceID, IReadOnlyList<int> notify, uint dwNow, uint dwPackedNow)
    {
        InstanceID = dwInstanceID;
        CreateTime = dwPackedNow;
        param.CopyTo(Param);
        EmptySince = dwNow;
        CloseTick = dwNow + Param.Duration;
        WorldID = dwWorldID;
        Notify.Clear();
        foreach (int n in notify)
            Notify.Add((uint)n);
        Notify.Sort((a, b) => b.CompareTo(a));
    }

    /// <summary>GameWorldLayer::WriteToMsg (0x658360): layer, instance, create time, parameters.</summary>
    public void WriteToMsg(Msg msg)
    {
        msg.WriteUInt16(LayerID);
        msg.WriteUInt32(InstanceID);
        msg.WriteUInt32(CreateTime);
        Param.WriteToMsg(msg);
    }

    /// <summary>GameWorldLayer::CountRecentEntries (0x6583b0): reservations younger than 10 seconds.</summary>
    public ushort CountRecentReservations(uint dwNow)
    {
        ushort wCount = 0;
        foreach (GameWorldReservation r in Reservations.Values)
        {
            if (dwNow - r.Tick < 10000)
                ++wCount;
        }
        return wCount;
    }
}

/// <summary>
/// A game world (CGameWorld, GameWorld.cpp; 0x34 bytes): a slot list of layers (index = layer
/// ID, slot 0 unused). Worlds of a Type other than 0 open and close layers on request; the
/// others use layer 1 only.
/// </summary>
public sealed class GameWorld(GameWorldManager manager, RefGameWorld refWorld)
{
    /// <summary>+4 the row.</summary>
    public RefGameWorld Ref { get; } = refWorld;
    /// <summary>+8 the start positions of the world.</summary>
    public List<RefInstanceWorldStartPos> StartPositions { get; } = [];
    /// <summary>+18 the layer slots.</summary>
    public List<GameWorldLayer?> Layers { get; } = [];
    /// <summary>+28 the free layers.</summary>
    public LinkedList<GameWorldLayer> FreeLayers { get; } = new();

    private ushort ID => (ushort)Ref.ID;

    /// <summary>A layer slot; null for a missing layer or an ID past the slots.</summary>
    public GameWorldLayer? LayerAt(ushort wLayerID) => wLayerID < Layers.Count ? Layers[wLayerID] : null;

    /// <summary>CGameWorld::vf01 (0x658590): the slots and the start positions.</summary>
    public void Init(ReferenceData refData)
    {
        ResizeLayers();
        foreach (RefInstanceWorldStartPos pos in refData.InstanceWorldStartPositions)
        {
            if (pos.WorldID == Ref.ID)
                StartPositions.Add(pos);
        }
    }

    /// <summary>CGameWorld::vf03 (0x658760): WorldMaxCount + 1 slots.</summary>
    public void ResizeLayers() => Resize((ushort)Ref.WorldMaxCount + 1);

    private void Resize(int nCount)
    {
        while (Layers.Count < nCount)
            Layers.Add(null);
        if (Layers.Count > nCount)
            Layers.RemoveRange(nCount, Layers.Count - nCount);
    }

    /// <summary>
    /// CGameWorld::Tick (0x658810): remaining-time notices, the close of expired layers (0x3C15
    /// 3) and of the layers that stayed empty too long (0x3C15 2).
    /// </summary>
    public void Tick(uint dwNow)
    {
        if (Ref.Type == 0)
            return;
        for (int i = 0; i < Layers.Count; ++i)
        {
            GameWorldLayer? layer = Layers[i];
            if (layer == null)
                continue;
            if (layer.Notify.Count != 0 && layer.CloseTick != 0)
            {
                uint dwRemain = layer.Notify[0];
                if (dwRemain >= layer.CloseTick - dwNow)
                {
                    layer.Notify.RemoveAt(0);
                    NotifyLayerRemainTime(ID, (ushort)i, dwRemain);
                }
            }
            if (layer.CloseTick != 0 && layer.CloseTick <= dwNow)
            {
                manager.BroadcastClosed(ID, layer.LayerID);
                layer.CloseTick = 0;
            }
            else if (layer.Members.Count == 0 && dwNow - layer.EmptySince >= layer.Param.EmptyRemainTime)
            {
                CloseLayer((ushort)i);
                manager.BroadcastBanned(ID, layer.LayerID);
            }
        }
    }

    /// <summary>CGameWorld::CloseAllLayers (0x6589a0).</summary>
    public void CloseAllLayers()
    {
        Layers.Clear();
        FreeLayers.Clear();
    }

    /// <summary>
    /// CGameWorld::CreateLayer (0x658b50): layer 1 of a world of Type 0, else a free layer; null
    /// with result 7 when every slot is taken.
    /// </summary>
    public GameWorldLayer? CreateLayer(GameWorldCreateParam param, uint dwInstanceID, ref byte byResult)
    {
        if (Ref.Type == 0 && LayerAt(1) is { } permanent)
            return permanent;
        if (FreeLayers.Count == 0)
        {
            if (Ref.WorldMaxCount == 0)
            {
                // Slot zero is reserved; the next ID is never truncated to a live slot.
                if (Layers.Count > 0xFFFF)
                {
                    byResult = 7;
                    return null;
                }
                FreeLayers.AddLast(new GameWorldLayer((ushort)Layers.Count));
            }
            else
            {
                for (int i = 1; i < Layers.Count; ++i)
                {
                    if (Layers[i] == null)
                    {
                        FreeLayers.AddLast(new GameWorldLayer((ushort)i));
                        break;
                    }
                }
                if (FreeLayers.Count == 0)
                {
                    byResult = 7;
                    return null;
                }
            }
        }

        GameWorldLayer layer = FreeLayers.First!.Value;
        FreeLayers.RemoveFirst();
        // A world with WorldMaxCount 0 numbers its layers past the slots, which grow.
        if (layer.LayerID >= Layers.Count)
            Resize(layer.LayerID + 1);
        if (LayerAt(layer.LayerID) != null || layer.Members.Count != 0)
            Diagnostics.AssertFail("CGameWorld::CreateLayer: slot taken");

        List<int> notify = [];
        manager.RefData.GetShardContentConfigInt32(Ref.ConfigGroupCodeName128, "GAMEWORLD_DISAPPEARANCE_TIME", notify);
        layer.Init((uint)Ref.ID, param, dwInstanceID, notify, manager.Now(), PackedDateTime.GetLocal());
        Layers[layer.LayerID] = layer;
        return layer;
    }

    /// <summary>CGameWorld::EnterLayer (0x658e30): 1, 2 (already a member) or 6 (no layer).</summary>
    public byte EnterLayer(ushort wLayerID, User user)
    {
        GameWorldLayer? layer = LayerAt(wLayerID);
        if (layer == null)
        {
            Diagnostics.AssertFail("CGameWorld::EnterLayer: no layer");
            return 6;
        }
        if (layer.Members.ContainsKey(user.CharID))
        {
            Diagnostics.AssertFail("CGameWorld::EnterLayer: member");
            return 2;
        }
        user.GameWorld.WorldID = ID;
        user.GameWorld.LayerID = layer.LayerID;
        user.GameWorld.World = this;
        layer.EmptySince = 0;
        layer.Members.Add(user.CharID, user);
        return 1;
    }

    /// <summary>CGameWorld::LeaveLayer (0x658f10): 1 or 6.</summary>
    public byte LeaveLayer(User user, ushort wLayerID)
    {
        GameWorldLayer? layer = LayerAt(wLayerID);
        if (layer == null || !layer.Members.Remove(user.CharID))
            return 6;
        if (layer.Members.Count == 0)
            layer.EmptySince = manager.Now();
        return 1;
    }

    /// <summary>CGameWorld::AddReservation (0x659220): replaces a reservation of the character.</summary>
    public void AddReservation(ushort wLayerID, GameWorldReservation reservation)
    {
        GameWorldLayer? layer = LayerAt(wLayerID);
        if (layer == null)
        {
            Diagnostics.AssertFail("CGameWorld::AddReservation: no layer");
            return;
        }
        layer.Reservations[reservation.CharID] = reservation;
    }

    /// <summary>CGameWorld::RemoveReservation (0x6592d0).</summary>
    public void RemoveReservation(ushort wLayerID, uint dwCharID) => LayerAt(wLayerID)?.Reservations.Remove(dwCharID);

    /// <summary>
    /// CGameWorld::CloseLayer (0x6585b0): 1, 0 (no layer) or 3 (bad layer ID). The instance is
    /// unregistered, the members and reservations dropped and the layer freed.
    /// </summary>
    public byte CloseLayer(ushort wLayerID)
    {
        if (wLayerID == 0 || wLayerID >= Layers.Count)
            return 3;
        GameWorldLayer? layer = LayerAt(wLayerID);
        if (layer == null)
        {
            Diagnostics.AssertFail("CGameWorld::CloseLayer: no layer");
            return 0;
        }
        if (ID >= 0xFFFF)
            Diagnostics.AssertFail("CGameWorld::CloseLayer: world ID");
        manager.UnregisterInstance(ID | ((uint)layer.LayerID << 16));
        Layers[wLayerID] = null;
        layer.CreateTime = 0;
        layer.Members.Clear();
        foreach (GameWorldReservation r in layer.Reservations.Values)
            manager.EraseReservation(r.CharID);
        layer.Reservations.Clear();
        FreeLayers.AddLast(layer);
        return 1;
    }

    /// <summary>CGameWorld::WriteLayerList (0x658fb0): world, open layer count, the open layers.</summary>
    public void WriteLayerList(Msg msg)
    {
        msg.WriteUInt16(ID);
        ushort wOpen = 0;
        for (int i = 1; i < Layers.Count; ++i)
        {
            if (Layers[i] != null)
                ++wOpen;
        }
        msg.WriteUInt16(wOpen);
        for (int i = 1; i < Layers.Count; ++i)
            Layers[i]?.WriteToMsg(msg);
    }

    /// <summary>CGameWorld::SetLayerCloseTime (0x659090): 1, 6 (no layer) or 8 (world of Type 0).</summary>
    public byte SetLayerCloseTime(ushort wLayerID, uint dwRemain)
    {
        if (Ref.Type == 0)
            return 8;
        GameWorldLayer? layer = LayerAt(wLayerID);
        if (layer == null)
        {
            Diagnostics.AssertFail("CGameWorld::SetLayerCloseTime: no layer");
            return 6;
        }
        layer.CloseTick = dwRemain + manager.Now();
        return 1;
    }

    /// <summary>CGameWorld::CheckLayerCapacity (0x6591a0): 1, 2 (no user), 6 (no layer) or 14 (full).</summary>
    public byte CheckLayerCapacity(ushort wLayerID, User? user)
    {
        if (wLayerID == 0)
            return 1;
        if (user == null)
            return 2;
        GameWorldLayer? layer = LayerAt(wLayerID);
        if (layer == null)
        {
            Diagnostics.AssertFail("CGameWorld::CheckLayerCapacity: no layer");
            return 6;
        }
        if (Ref.WorldMaxUserCount == 0)
            return 1;
        if (user.HasGMLevelForIP())
            return 1;
        ushort wMembers = (ushort)layer.Members.Count;
        ushort wRecent = layer.CountRecentReservations(manager.Now());
        return (ushort)Ref.WorldMaxUserCount <= wRecent + wMembers ? (byte)14 : (byte)1;
    }

    /// <summary>
    /// CGameWorld::NotifyLayerRemainTime_3CE8 (0x6590f0): {world, layer, BYTE minutes} to every
    /// game server, only while every game server is ready.
    /// </summary>
    public void NotifyLayerRemainTime(ushort wWorldID, ushort wLayerID, uint dwRemain)
    {
        ShardMainProcess main = manager.Services.Main;
        if (!ShardMainProcess.AreAllGameServersReady())
            return;
        Msg msg = new Msg(Protocol.ShardOpcodes.GameWorldRemainTime).WriteUInt16(wWorldID).WriteUInt16(wLayerID)
            .WriteByte((byte)(dwRemain / 1000 / 60));
        main.BroadcastToAllGameServers(msg);
    }
}
