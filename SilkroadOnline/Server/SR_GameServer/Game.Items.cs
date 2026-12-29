using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Items.Drops;
using JmxVsro.GameServer.Items.Ground;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Records;

namespace JmxVsro.GameServer;

// The items on the ground (CGame m_mapItem: AddItem, RemoveItem, UpdateItems of the slow pass),
// the ground objects of the drops (CGObjFactory::CreateItem) and the random source of the drops.
public sealed partial class Game
{
    private readonly SortedDictionary<uint, GroundItem> _groundItems = [];
    private MonsterDropGenerator? _dropGenerator;

    /// <summary>
    /// rand() of the drops (0 .. 0x7FFF): the drop places, the monster drops and their chances, the
    /// death drop. The framework's generator (<see cref="ServerGlobals.Rand"/>) unless replaced
    /// (tests); the values differ from the original's CRT sequence.
    /// </summary>
    public Func<int> Rand { get; set; } = ServerGlobals.Rand;

    /// <summary>The items on the ground by game ID (m_mapItem).</summary>
    public IReadOnlyDictionary<uint, GroundItem> GroundItems => _groundItems;

    /// <summary>The monster drop generator on the reference data and <see cref="Rand"/>.</summary>
    public MonsterDropGenerator DropGenerator => _dropGenerator ??= new MonsterDropGenerator(_services.RefData, () => Rand()) { RecordFactory = () => NewItemRecord() };

    /// <summary>The rent info table of the shard database (table 0x34), null without one.</summary>
    internal JmxVsro.BSLib.DB.DBTable? RentItemTable => _services.Db.GetTable(ShardTableSlot.RentItemInfo);

    /// <summary>The item table of the shard database (_ITEMS), null without one (no assert: tests run without it).</summary>
    internal JmxVsro.BSLib.DB.DBTable? ItemTable =>
        _services.Db.FindTable(ShardTableSlot.Item);

    /// <summary>A new item record of <see cref="ItemTable"/> (CDBTable::CreateRecord + InitData).</summary>
    internal InstanceItem NewItemRecord() => ItemRecords.Create(ItemTable);

    /// <summary>
    /// CGObjFactory::CreateItem for an item that leaves a storage: the ground object of the item
    /// with a new game ID, initialised in the world / layer with the owner it comes from, in the
    /// object index; null (the ID released) when it fails.
    /// </summary>
    public GroundItem? CreateGroundItem(InventoryItem item, ushort wWorldID, ushort wLayerID, GameObject? owner)
    {
        GroundItem ground = new(item);
        uint dwGameID = ObjectIds.Allocate();
        if (!ground.Initialize(Map, dwGameID, wWorldID, wLayerID, owner))
        {
            ground.Release(ObjectIds);
            return null;
        }
        _objects.TryAdd(dwGameID, ground);
        return ground;
    }

    /// <summary>
    /// CGObjFactory::CreateItem of a new item record (CDBTable record, InitData and its columns):
    /// the storage item of the record (<see cref="InventoryItem.Create"/>) on the ground object;
    /// null for an unknown reference object (logged).
    /// </summary>
    public GroundItem? CreateGroundItem(InstanceItem record, ushort wWorldID, ushort wLayerID, GameObject? owner)
    {
        InventoryItem? item = InventoryItem.Create(record, _services.RefData);
        return item == null ? null : CreateGroundItem(item, wWorldID, wLayerID, owner);
    }

    /// <summary>CGame::AddItem (sub_417D40): the item joins the update (asserted when it is there or has no cell).</summary>
    internal void AddItem(GroundItem item)
    {
        if (_groundItems.ContainsKey(item.GameID))
            Diagnostics.AssertFail("CGame::AddItem: duplicate");
        if (item.Place.Cell == null)
            Diagnostics.AssertFail("CGame::AddItem: no place");
        _groundItems.TryAdd(item.GameID, item);
    }

    /// <summary>CGame::RemoveItem (sub_417DB0): the item leaves the update.</summary>
    internal void RemoveItem(GroundItem item) => _groundItems.Remove(item.GameID);

    /// <summary>
    /// CGame::UpdateItems (of the slow pass): every item updates (<see cref="GroundItem.Update"/>);
    /// one in life state 3 leaves the list and the game (<see cref="RemoveObject(GameObject)"/>).
    /// An exception erases the item (logged).
    /// </summary>
    internal void UpdateItems(float fElapsed)
    {
        if (_groundItems.Count == 0)
            return;
        foreach (GroundItem item in _groundItems.Values.ToList())
        {
            try
            {
                item.Update(fElapsed);
                byte byState = item.LifeState;
                if (byState != 2 && byState != 3)
                    Diagnostics.AssertFail("CGame::UpdateItems: life state " + byState);
                if (byState == 3)
                {
                    _groundItems.Remove(item.GameID);
                    if (item.Owner != null)
                        Diagnostics.AssertFail("CGame::UpdateItems: owned");
                    RemoveObject(item);
                }
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                _groundItems.Remove(item.GameID);
                Diagnostics.Log(LogFlags.FatalToFile, "exception occured while updating Item (now erased)");
            }
        }
    }
}
