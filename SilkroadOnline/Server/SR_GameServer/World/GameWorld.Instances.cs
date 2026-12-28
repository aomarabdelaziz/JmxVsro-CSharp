using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Net;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Shard;

namespace JmxVsro.GameServer.World;

// The instance slots of CGameWorld (GameWorld.cpp): the entry slots 21 and 26 .. 29, the layer
// close (17), the layer update (16), the world layer check (47), the riding (48), the temple
// counting (49), the relay entry (54), the item wear check (56), the party slot (10), the
// layer messages (25) and the empty-layer notice of OnPCLeave.

public partial class GameWorld
{

    /// <summary>
    /// +3C m_dw3C: 1 for a public instance world (CGameWorld_Chins, CGameWorld_RocTop, a data
    /// driven world of Type 1): a layer the shard manager opens (0x3C15 kind 1) becomes a public
    /// instance (CPublicInstanceWorldMgr::Create).
    /// </summary>
    public bool IsPublicInstance { get; protected set; }

    /// <summary>CGameWorld::IsOnThisServer: the world map is served by this server (g_wGameServerIndex).</summary>
    public bool IsOnThisServer(ushort wServerIndex) => WorldMap != null && WorldMap.ServerIndex == wServerIndex;

    /// <summary>The key of a layer of the world: MAKELONG(world, layer).</summary>
    public uint KeyOf(ushort wLayerID) => (uint)ID | (uint)wLayerID << 16;

    /// <summary>
    /// CGameWorld::vf10 (Slot10): the party slot (CGameWorldMgr::Sub5F7400, kind 0 the dismissed
    /// party's master, kind 1 a member that left). The base slots 11 and 12 are null subroutines
    /// (0); another kind asserts. The Chins / RocTop / arena / data driven worlds only assert their
    /// world ID, which is always theirs here.
    /// </summary>
    public virtual int OnPartySlot(ushort wKind, uint dwValue)
    {
        if (wKind <= 1)
            return 0;
        Diagnostics.AssertFail("CGameWorld::Slot10: kind " + wKind);
        return 0;
    }

    /// <summary>
    /// CGameWorld::HasFreeLayerSlot (0x5ECFA0 area): a world one can return to (type 0), or a free
    /// layer slot from 1 up.
    /// </summary>
    public bool HasFreeLayerSlot()
    {
        if (IsReturnable)
            return true;
        for (int i = 1; i < _layers.Count; ++i)
        {
            if (_layers[i] == null)
                return true;
        }
        return false;
    }

    /// <summary>
    /// CGameWorld::vf17 (CloseLayer): the layer leaves its slot (its open time 0); players still in
    /// it assert and are dropped; then every object of the world / layer is expelled
    /// (CGame::ExpelObjectsOfWorld). 1; 0 (asserted) without the layer.
    /// </summary>
    public virtual byte CloseLayer(Game game, ushort wLayerID)
    {
        if (GetLayer(wLayerID) is not { } layer)
        {
            Diagnostics.AssertFail("CGameWorld::CloseLayer: no layer " + wLayerID);
            return 0;
        }
        _layers[wLayerID] = null;
        if (layer.Users.Count != 0)
        {
            Diagnostics.AssertFail("CGameWorld::CloseLayer: users left");
            layer.ClearUsers();
        }
        if (ID == 0xFFFF)
            Diagnostics.AssertFail("CGameWorld::CloseLayer: world 0xFFFF");
        game.ExpelObjectsOfWorld(ID, wLayerID);
        return 1;
    }

    /// <summary>
    /// CGameWorld::vf25 (SendToInstance): the unread payload to the players of the layer as one
    /// agent multicast (a player without a client logged "CGameWorld::SendMsgToGameWorldUser() -
    /// Cant get client context from PC!!!"). The message is consumed; 2 (asserted) without the layer.
    /// </summary>
    public int SendToInstance(AgentMulticast multicast, ushort wLayerID, Msg msg)
    {
        multicast.Reset();
        if (GetLayer(wLayerID) is not { } layer)
        {
            Diagnostics.AssertFail("CGameWorld::SendToInstance: no layer " + wLayerID);
            msg.SkipRemaining();
            return 2;
        }
        int nCount = 0;
        foreach (PlayerObject player in layer.Users.Values)
        {
            if (player.Client is { } client)
            {
                multicast.AddTarget(client);
                ++nCount;
            }
            else
            {
                Diagnostics.Log(LogFlags.FatalToFile, "CGameWorld::SendMsgToGameWorldUser() - Cant get client context from PC!!!");
            }
        }
        if (nCount > 0)
            multicast.Send(msg);
        msg.SkipRemaining();
        return 1;
    }

    /// <summary>CGameWorld::vf21 (CanEnter): the base world lets everybody in (1).</summary>
    public virtual bool CanEnter(Game game, PlayerCharacter pc, out ushort wError)
    {
        wError = 0;
        return true;
    }

    /// <summary>CGameWorld::vf26 (CreateEntry): 1; the layer is left as it is.</summary>
    public virtual ushort CreateEntry(Game game, PlayerCharacter pc, ref ushort wLayerID) => 1;

    /// <summary>CGameWorld::vf27 (GetEntryKind): layer 1, kind 1.</summary>
    public virtual byte GetEntryKind(Game game, PlayerCharacter pc, ref ushort wLayerID)
    {
        wLayerID = 1;
        return 1;
    }

    /// <summary>CGameWorld::vf28 (GetEntryUntouchableTime): 6.0 seconds.</summary>
    public virtual float EntryUntouchableTime => 6.0f;

    /// <summary>CGameWorld::vf29 (GetSquadMax): 6.</summary>
    public virtual uint SquadMax => 6;

    /// <summary>CGameWorld::vf47 (CheckWorldLayer): 1.</summary>
    public virtual byte CheckWorldLayer(Game game, ushort wWorldID, ushort wLayerID) => 1;

    /// <summary>CGameWorld::vf48 (IsCosRidingAllowed): 1.</summary>
    public virtual bool IsCosRidingAllowed => true;

    /// <summary>CGameWorld::vf49 (IsUserCountingOnTemple): 0.</summary>
    public virtual bool IsUserCountingOnTemple => false;

    /// <summary>CGameWorld::vf19 (IsSiegeDungeon): 0.</summary>
    public virtual bool IsSiegeDungeon => false;

    /// <summary>CGameWorld::vf54 (CreateRelayEntry): layer 1, 1.</summary>
    public virtual ushort CreateRelayEntry(Game game, PlayerCharacter pc, ref ushort wLayerID)
    {
        wLayerID = 1;
        return 1;
    }

    /// <summary>CGameWorld::vf56 (CanWearItem): 1 (only the data driven worlds have conditions).</summary>
    public virtual bool CanWearItem(InventoryItem item) => true;

    /// <summary>
    /// The empty-layer notice of CGameWorld::OnPCLeave: the last player of a closing layer
    /// (m_dw6C 1) sends 0x7C14 {BYTE 3, WORD world, WORD layer} to the shard manager.
    /// </summary>
    private void NotifyLayerEmpty(GameWorldLayer layer)
    {
        if (!layer.IsClosing || layer.Users.Count != 0)
            return;
        Manager?.SendLayerClosed(layer.WorldID, layer.LayerID);
    }

    internal static void NoteOnce(ref int nFlag, string what)
    {
        if (Interlocked.Exchange(ref nFlag, 1) == 0)
            Diagnostics.Log(LogFlags.Notify, "Not ported yet: " + what);
    }
}

// The instance part of CGameWorldLayer (GameWorldLayer.cpp): the create parameters, the closing
// flag and the last entered instance check.
public sealed partial class GameWorldLayer
{
    /// <summary>+20 m_Param: the create parameters the shard manager sent with the layer (0x3C15 / 0xBC10).</summary>
    public GameWorldCreateParam Param { get; } = new();

    /// <summary>+6C m_dw6C: the shard manager closes the layer (0x3C15 kind 3); its last player sends 0x7C14.</summary>
    public bool IsClosing { get; internal set; }

    internal void ClearUsers() => _users.Clear();

    /// <summary>CGameWorldLayer::Init's copy of the create parameters (sGameWorldCreateParam::CopyTo).</summary>
    internal void SetParam(GameWorldCreateParam param) => param.CopyTo(Param);

    /// <summary>
    /// CGameWorldLayer::IsLastEnteredInstance (GameWorldLayer.cpp): the player's record entered
    /// last holds the layer's instance as its dungeon key.
    /// </summary>
    public bool IsLastEnteredInstance(PlayerCharacter pc) =>
        pc.FindLastEnteredInstanceData() is { } data && unchecked((uint)data.DungeonKeyID) == InstanceID;
}
