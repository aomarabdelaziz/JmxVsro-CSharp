using JmxVsro.GameServer.Net;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;

namespace JmxVsro.GameServer.World;

/// <summary>
/// The objects of one layer of a message block (WORLD_LAYER_OBJS, 0x1C bytes): the players by game
/// ID, every other object by game ID, and the player count the blocks keep.
/// </summary>
public sealed class LayerObjects
{
    /// <summary>
    /// +00 wPCCount: the players of this block plus those announced to it by the blocks it sees
    /// (AddObject and NotifyEnter both count, as in the original; the AI asks for it).
    /// </summary>
    public ushort PlayerCount { get; internal set; }
    /// <summary>+04 the players in the block, in game ID order.</summary>
    public SortedDictionary<uint, PlayerObject> Players { get; } = [];
    /// <summary>+10 the other objects in the block, in game ID order.</summary>
    public SortedDictionary<uint, GameObject> Objects { get; } = [];
}

/// <summary>
/// A message block of a region (CMsgBlock, WorldLayerObjContainer.cpp / MsgBlockTerrain.cpp): a
/// part of a region that keeps its objects by world layer. A block knows the blocks that see it
/// (<see cref="Linked"/>) and, for each of them, the blocks it sees that the other does not
/// (<see cref="Diffs"/>). Objects entering or leaving are announced to the players of the same
/// layer in the blocks that see them (0x3015 / 0x3016), and a player entering gets the objects
/// around it (0x3017, 0x3019 pieces, 0x3018).
/// </summary>
public abstract class MessageBlock
{
    /// <summary>0x3015: an object came into sight (its spawn data, the reason).</summary>
    public const ushort MsgObjectEnter = 0x3015;
    /// <summary>0x3016: an object went out of sight (its game ID).</summary>
    public const ushort MsgObjectLeave = 0x3016;
    /// <summary>0x3017: the objects in sight follow (BYTE mode, WORD count).</summary>
    public const ushort MsgObjectListBegin = 0x3017;
    /// <summary>0x3018: the end of the object list.</summary>
    public const ushort MsgObjectListEnd = 0x3018;
    /// <summary>0x3019: a piece of the object list data.</summary>
    public const ushort MsgObjectListData = 0x3019;

    private readonly List<MessageBlock> _linked = [];
    private readonly Dictionary<MessageBlock, List<MessageBlock>> _diffs = [];
    private readonly LayerObjects _layer0 = new();
    // The stand-in of a layer not made yet (see Initialize); nothing is ever added to it.
    private static readonly LayerObjects EmptyLayer = new();
    // The layers from 1, made when first used (see Initialize); null until one is.
    private LayerObjects?[]? _layers;
    private int _layerCount;

    /// <summary>+04 the region of the block.</summary>
    public Region Region { get; private set; } = null!;
    /// <summary>+08 the block ID: the cell index of a dungeon, (x cell &lt;&lt; 16) | z cell of a terrain block.</summary>
    public uint ID { get; private set; }
    /// <summary>+0C the blocks that see this one (and that it sees).</summary>
    public IReadOnlyList<MessageBlock> Linked => _linked;
    /// <summary>+1C linked block → the linked blocks of this one it does not see.</summary>
    public IReadOnlyDictionary<MessageBlock, List<MessageBlock>> Diffs => _diffs;
    /// <summary>The layers from 1 (the layer count of the world).</summary>
    public int LayerCount => _layerCount;

    /// <summary>CMsgBlock::vf01 (0x5336A0): the region, the ID and the layers from 1.</summary>
    /// <remarks>
    /// Deviation (memory): the original makes every layer of every block at once (the world's
    /// WorldMaxCount layers per block, ~76 bytes each in the 32-bit server; about 250 bytes of
    /// objects each here, gigabytes over the regions of the instance worlds). Here the layer array
    /// of a block is made when its first layer is used and a layer when an object enters it
    /// (<see cref="GetOrCreateLayer"/>); a layer never used reads as null, which every reader
    /// already takes as an empty layer.
    /// </remarks>
    public virtual bool Initialize(Region region, uint dwID, int nLayerCount)
    {
        Region = region;
        ID = dwID;
        _layerCount = nLayerCount;
        _layers = null;
        return true;
    }

    /// <summary>CMsgBlock::vf04: the place is in the block.</summary>
    public abstract bool Contains(in NavPlace place);

    /// <summary>
    /// CWorldLayerObjContainer::GetLayer (sub_533340): layer 0, or layer n of the layers from 1. A
    /// layer above the count asserts (null); a layer nothing entered yet is null (empty).
    /// </summary>
    public LayerObjects? GetLayer(ushort wLayerID)
    {
        if (wLayerID == 0)
            return _layer0;
        if (wLayerID > _layerCount)
        {
            Diagnostics.AssertFail("CWorldLayerObjContainer::GetLayer " + wLayerID);
            return null;
        }
        return _layers?[wLayerID - 1];
    }

    /// <summary>
    /// <see cref="GetLayer"/> for a write: the layer is made (and the block's layer array) when it
    /// does not exist yet; null (asserted) above the count.
    /// </summary>
    private LayerObjects? GetOrCreateLayer(ushort wLayerID)
    {
        if (wLayerID == 0)
            return _layer0;
        if (wLayerID > _layerCount)
        {
            Diagnostics.AssertFail("CWorldLayerObjContainer::GetLayer " + wLayerID);
            return null;
        }
        LayerObjects?[] layers = _layers ??= new LayerObjects?[_layerCount];
        return layers[wLayerID - 1] ??= new LayerObjects();
    }

    /// <summary>
    /// CMsgBlock::vf05 (0x5336E0): <paramref name="block"/> sees this block (once, with an empty
    /// difference list). Null or this block asserts.
    /// </summary>
    public void Link(MessageBlock? block)
    {
        if (block == null || block == this)
        {
            Diagnostics.AssertFail("CMsgBlock::Link");
            return;
        }
        if (_linked.Contains(block))
        {
            if (!_diffs.ContainsKey(block))
                Diagnostics.AssertFail("CMsgBlock::Link: no difference list");
            return;
        }
        _linked.Add(block);
        if (!_diffs.TryAdd(block, []))
            Diagnostics.AssertFail("CMsgBlock::Link: difference list twice");
    }

    /// <summary>
    /// sub_534610: the difference list of every linked block: the blocks this one sees that the
    /// linked block does not (sub_534680, in link order).
    /// </summary>
    public void BuildDiffs()
    {
        foreach ((MessageBlock key, List<MessageBlock> diff) in _diffs)
        {
            if (diff.Count != 0)
                Diagnostics.AssertFail("CMsgBlock::CollectDiff: not empty");
            foreach (MessageBlock block in _linked)
            {
                if (block != key && !key._linked.Contains(block))
                    diff.Add(block);
            }
        }
    }

    /// <summary>
    /// CMsgBlock::vf02 (0x534340): the object enters the block from <paramref name="from"/> (null:
    /// from nowhere). The blocks that come into its sight (all linked blocks and this one when it
    /// comes from nowhere or from a block this one does not see; else the difference list of
    /// <paramref name="from"/>) send it their objects and tell their players about it; then it
    /// joins the block. False when its game ID is already there.
    /// </summary>
    public bool AddObject(GameObject obj, MessageBlock? from, byte byReason)
    {
        LayerObjects? layer = GetOrCreateLayer(obj.LayerID);
        if (from == null || !_diffs.TryGetValue(from, out List<MessageBlock>? newBlocks))
        {
            foreach (MessageBlock block in _linked)
            {
                block.SendObjectsTo(obj, 1);
                block.NotifyEnter(obj, byReason);
            }
            SendObjectsTo(obj, 1);
            NotifyEnter(obj, byReason);
        }
        else
        {
            foreach (MessageBlock block in newBlocks)
            {
                block.SendObjectsTo(obj, 1);
                block.NotifyEnter(obj, byReason);
            }
        }
        if (obj.IsPlayer && layer != null)
            ++layer.PlayerCount;
        return InsertObject(obj, layer);
    }

    /// <summary>
    /// CMsgBlock::vf03 (0x5344B0): the object leaves the block towards <paramref name="to"/> (null:
    /// it leaves the world). The blocks that go out of its sight (the difference list of
    /// <paramref name="to"/>, or all linked blocks and this one) take their objects away at its
    /// client and tell their players it left. The count of blocks told.
    /// </summary>
    public int RemoveObject(GameObject obj, MessageBlock? to)
    {
        LayerObjects? layer = GetLayer(obj.LayerID);
        bool bFound;
        if (obj.IsPlayer)
        {
            bFound = layer != null && layer.Players.Remove(obj.GameID);
            if (layer != null)
                --layer.PlayerCount;
        }
        else
        {
            bFound = layer != null && layer.Objects.Remove(obj.GameID);
        }
        if (!bFound)
            Diagnostics.AssertFail("CMsgBlock::RemoveObject: not in the block");

        if (to != null && _diffs.TryGetValue(to, out List<MessageBlock>? goneBlocks))
        {
            foreach (MessageBlock block in goneBlocks)
            {
                block.SendObjectsTo(obj, 2);
                block.NotifyLeave(obj);
            }
            return goneBlocks.Count;
        }
        foreach (MessageBlock block in _linked)
        {
            block.SendObjectsTo(obj, 2);
            block.NotifyLeave(obj);
        }
        SendObjectsTo(obj, 2);
        NotifyLeave(obj);
        return _linked.Count + 1;
    }

    /// <summary>
    /// CMsgBlock::vf06 (0x534150): the message to the players of the layer (0xFFFF: the layers from
    /// 1) in this block and in the linked blocks of regions that may be entered; marked read.
    /// </summary>
    public virtual void SendToLayer(ushort wLayerID, Msg msg)
    {
        SendToLayerPlayers(wLayerID, msg);
        foreach (MessageBlock block in _linked)
        {
            if (block.Region.CanEnterFlag)
                block.SendToLayerPlayers(wLayerID, msg);
        }
        msg.SkipRemaining();
    }

    /// <summary>
    /// sub_5341E0: the message to the players of the layer in this block (0xFFFF: each layer from 1
    /// that has players), one agent multicast per layer.
    /// </summary>
    public void SendToLayerPlayers(ushort wLayerID, Msg msg)
    {
        if (wLayerID == 0xFFFF)
        {
            if (_layerCount == 0)
                Diagnostics.AssertFail("CMsgBlock::SendToLayerPCs: no layers");
            if (_layers == null)
                return;
            foreach (LayerObjects? layer in _layers)
            {
                if (layer is { Players.Count: > 0 })
                    SendToPlayers(layer, msg);
            }
            return;
        }
        if (GetLayer(wLayerID) is { Players.Count: > 0 } one)
            SendToPlayers(one, msg);
    }

    /// <summary>sub_5342A0: every player of the layer is a target of the multicast, then it is sent.</summary>
    private void SendToPlayers(LayerObjects layer, Msg msg)
    {
        AgentMulticast multicast = Region.Map.Multicast;
        multicast.Reset();
        foreach (PlayerObject player in layer.Players.Values)
        {
            if (player.Client is { } client)
                multicast.AddTarget(client);
        }
        multicast.Send(msg);
    }

    /// <summary>The player count of the object's layer (0x5347A0).</summary>
    public ushort GetPlayerCount(ushort wLayerID) => GetLayer(wLayerID)?.PlayerCount ?? 0;

    /// <summary>
    /// sub_533E70: the objects of the block for a player entering (mode 1: their spawn data) or
    /// leaving (mode 2: their game IDs, only for a player spawned for its client): 0x3017 (mode,
    /// count), the data in 0x3019 pieces, then 0x3018. Nothing for another object or an empty block.
    /// </summary>
    private void SendObjectsTo(GameObject obj, byte byMode)
    {
        if (obj is not PlayerObject player)
            return;
        if (byMode == 2)
        {
            if (!player.IsSpawnedForClient || player.Client == null)
                return;
        }
        else if (byMode != 1)
        {
            Diagnostics.AssertFail("CMsgBlock::SendObjectsTo: mode");
            return;
        }
        SpawnWriter writer = Region.Map.SpawnWriter;
        int nCount = byMode == 1 ? WriteSpawnData(player, writer) : WriteGameIDs(player, writer);
        if (nCount == 0)
            return;
        Msg? begin = player.AllocClientMsg(MsgObjectListBegin);
        if (begin == null)
            return;
        begin.WriteByte(byMode).WriteUInt16(unchecked((ushort)nCount));
        player.SendClientMsg(begin);
        player.SendSplit(writer.Data, MsgObjectListData);
        if (player.AllocClientMsg(MsgObjectListEnd) is { } end)
            player.SendClientMsg(end);
    }

    /// <summary>
    /// sub_533910: the spawn data of the players and objects of the player's layer, then of the
    /// objects of layer 0 (for a player of layer 0 they come twice, as in the original). A plain NPC
    /// learns that the player sees it. The count written.
    /// </summary>
    private int WriteSpawnData(PlayerObject player, SpawnWriter writer)
    {
        // A layer not made yet is empty: the objects of layer 0 still come (as in the original,
        // where every layer exists).
        LayerObjects layer = GetLayer(player.LayerID) ?? EmptyLayer;
        int nCount = layer.Players.Count + layer.Objects.Count + _layer0.Objects.Count;
        if (nCount == 0)
            return 0;
        writer.Clear();
        foreach (PlayerObject other in layer.Players.Values)
            other.WriteSpawn(writer);
        foreach (GameObject other in layer.Objects.Values)
        {
            other.WriteSpawn(writer);
            if (other.IsNpcNpc)
                other.OnSeenBy(player);
        }
        foreach (GameObject other in _layer0.Objects.Values)
        {
            other.WriteSpawn(writer);
            if (other.IsNpcNpc)
                other.OnSeenBy(player);
        }
        return nCount;
    }

    /// <summary>sub_533B90: the game IDs of the same objects. The count written.</summary>
    private int WriteGameIDs(PlayerObject player, SpawnWriter writer)
    {
        LayerObjects layer = GetLayer(player.LayerID) ?? EmptyLayer;
        int nCount = layer.Players.Count + layer.Objects.Count + _layer0.Objects.Count;
        if (nCount == 0)
            return 0;
        writer.Clear();
        foreach (uint dwID in layer.Players.Keys)
            writer.WriteUInt32(dwID);
        foreach (uint dwID in layer.Objects.Keys)
            writer.WriteUInt32(dwID);
        foreach (uint dwID in _layer0.Objects.Keys)
            writer.WriteUInt32(dwID);
        return nCount;
    }

    /// <summary>
    /// sub_533F70: the object came into sight of the players of its layer in this block (0x3015:
    /// spawn data, reason, for a dropped item its extra DWORD). A player counts in the block.
    /// </summary>
    private void NotifyEnter(GameObject obj, byte byReason)
    {
        // A player is counted in the layer (made for it); another object only tells the players.
        LayerObjects? layer = obj.IsPlayer ? GetOrCreateLayer(obj.LayerID) : GetLayer(obj.LayerID);
        if (layer == null)
            return;
        if (obj.IsPlayer)
            ++layer.PlayerCount;
        if (layer.Players.Count == 0)
            return;
        SpawnWriter writer = Region.Map.SpawnWriter;
        writer.Clear();
        obj.WriteSpawn(writer);
        Msg msg = new(MsgObjectEnter);
        msg.WriteBytes(writer.Data);
        msg.WriteByte(byReason);
        if (byReason is PlaceReason.ItemDrop or PlaceReason.ItemDropByMonster)
        {
            if (!obj.IsItem)
                Diagnostics.AssertFail("CMsgBlock::NotifyEnter: a drop that is not an item");
            msg.WriteUInt32(obj.DropOwnerData);
        }
        SendToLayerPlayers(obj.LayerID, msg);
    }

    /// <summary>sub_534050: the object went out of sight of the players of its layer in this block (0x3016: its game ID).</summary>
    private void NotifyLeave(GameObject obj)
    {
        LayerObjects? layer = GetLayer(obj.LayerID);
        if (layer == null)
            return;
        if (obj.IsPlayer)
            --layer.PlayerCount;
        if (layer.Players.Count == 0)
            return;
        Msg msg = new(MsgObjectLeave);
        msg.WriteUInt32(obj.GameID);
        SendToLayerPlayers(obj.LayerID, msg);
    }

    /// <summary>sub_5340E0: the object joins the map of its layer (a game ID already there asserts, false).</summary>
    private static bool InsertObject(GameObject obj, LayerObjects? layer)
    {
        if (layer == null)
            return false;
        bool bAdded = obj is PlayerObject player
            ? layer.Players.TryAdd(obj.GameID, player)
            : layer.Objects.TryAdd(obj.GameID, obj);
        if (!bAdded)
            Diagnostics.AssertFail("CMsgBlock::InsertObject: game ID twice");
        return bAdded;
    }

    /// <inheritdoc/>
    public override string ToString() => $"{Region.RegionID}:{ID:X}";
}

/// <summary>
/// A block of a terrain region (CMsgBlockTerrain, 0x98 bytes): a square of 320 × 320 of the 6 × 6
/// of a region; the ID keeps the x cell in the high WORD and the z cell in the low WORD.
/// </summary>
/// <remarks>
/// The plane and corners of the square (TERRAIN_QUAD) and LinkObjectBlock are not kept: nothing
/// reads the plane, and a dungeon cell never links to the terrain (IDungeon slot 8 is 0 in the
/// server, see <see cref="DungeonRegion"/>).
/// </remarks>
public sealed class TerrainBlock : MessageBlock
{
    /// <summary>The edge of a terrain block.</summary>
    public const float Size = 320f;

    /// <summary>The x cell (0 .. 5).</summary>
    public int CellX => (int)(ID >> 16);
    /// <summary>The z cell (0 .. 5).</summary>
    public int CellZ => (int)(ID & 0xFFFF);

    /// <summary>The block ID of a cell (MAKELONG(z, x)).</summary>
    public static uint MakeID(int nCellX, int nCellZ) => (uint)((nCellX << 16) | (nCellZ & 0xFFFF));

    /// <summary>
    /// CMsgBlockTerrain::vf04 (0x5376C0): the cells of the place's x / 320 and z / 320 are the
    /// block's (the region is not compared, as in the original).
    /// </summary>
    public override bool Contains(in NavPlace place) =>
        (int)(place.Position.X / 320.0) == CellX && (int)(place.Position.Z / 320.0) == CellZ;
}

/// <summary>A block of a dungeon region (CMsgBlockObject): one cell of the dungeon's navigation data.</summary>
public sealed class DungeonBlock : MessageBlock
{
    /// <summary>CMsgBlockObject::vf04 (0x5374A0): a dungeon place whose cell index is this block's.</summary>
    public override bool Contains(in NavPlace place) =>
        place.Region.IsDungeon && place.Cell != null && place.Cell.GetDungeonCellIndex(place) == ID;
}
