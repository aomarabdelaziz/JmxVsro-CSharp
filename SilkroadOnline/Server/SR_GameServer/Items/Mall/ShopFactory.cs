using JmxVsro.BSNet;
using JmxVsro.GameServer.Login;
using JmxVsro.GameServer.Logging;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Items.Mall;

/// <summary>
/// What the shops read and call outside themselves (the original's globals: the reference data,
/// the shard database, the main process's shard flags, the clock, the shard manager link, the log
/// builder and the service condition manager). One context belongs to one factory.
/// </summary>
public sealed class ShopContext
{
    /// <summary>The reference data (g_pGameReferenceData).</summary>
    public required ReferenceData RefData { get; init; }
    /// <summary>The shard database's queries (g_pShardDB; the stock quantity records, table 0x23).</summary>
    public required Func<IShardQueries> Db { get; init; }
    /// <summary>The shard runs as a teenage shard (CMainProcess::m_ShardInfo.bTeenage).</summary>
    public Func<bool> IsTeenage { get; set; } = static () => false;
    /// <summary>The local time (CDateTime::GetCurrent).</summary>
    public Func<DateTime> LocalNow { get; set; } = static () => DateTime.Now;
    /// <summary>CMainProcess::SendToShardManager.</summary>
    public Func<Msg, bool> SendToShardManager { get; set; } = static _ => false;
    /// <summary>
    /// A new record of the rent info table (g_pShardDB->GetTable(0x34)->CreateRecord); null for no
    /// table (a rented item then cannot be bought, 0x1842).
    /// </summary>
    public Func<InstanceRentItemInfo?>? CreateRentRecord { get; set; }
    /// <summary>
    /// A new record of the item table (g_pShardDB-&gt;GetTable(TABLE_ITEM)->CreateRecord, see
    /// <see cref="ItemRecords"/>); null makes detached records (tests).
    /// </summary>
    public Func<InstanceItem>? CreateItemRecord { get; set; }
    /// <summary>The log builder (CLogBuilder, the gold log of CGObjPC::OffsetGold); null: no log.</summary>
    public LogBuilder? Log { get; set; }
    /// <summary>g_pServiceConditionMgr.</summary>
    public ServiceConditions Conditions { get; } = new();
    /// <summary>CGObj::GetFortressTax of a shop's NPC: (NPC, guild ID, amount) to the tax (0 without a game).</summary>
    public Func<GameObject, uint, long, long> GetFortressTax { get; set; } = static (_, _, _) => 0;
    /// <summary>CGObj::AddFortressTax of a shop's NPC.</summary>
    public Action<GameObject, long> AddFortressTax { get; set; } = static (_, _) => { };
}

/// <summary>
/// The shop factory of the game server (CShopAppFactory with CGShopFactory, ShopAppFactory.h,
/// the static object 0xD15604, g_pShopFactory 0xD6A9E4): the shop groups by their ID.
/// </summary>
/// <remarks>
/// <see cref="Build"/> makes the groups of the item mall (the shop groups without an NPC). The
/// groups of the NPC shops are made with the NPCs (CGObjNPCNPC::InitShop: <see cref="FindShopGroupRefByNPC"/>,
/// <see cref="AddGroup"/>).
/// </remarks>
public sealed partial class ShopFactory(ShopContext context)
{
    private readonly SortedDictionary<uint, ShopGroup> _groups = [];

    /// <summary>The context of the shops.</summary>
    public ShopContext Context { get; } = context;

    /// <summary>m_mapGroup: the groups by ID.</summary>
    public IReadOnlyDictionary<uint, ShopGroup> Groups => _groups;

    /// <summary>
    /// CShopAppFactory::Build (sub_411B30): a group of every shop group row without an NPC
    /// (RefNPCID 0), in the order of the reference map; a group that cannot be made asserts and
    /// stops the build.
    /// </summary>
    public void Build()
    {
        foreach (RefShopGroup refGroup in Context.RefData.ShopGroups.Values)
        {
            if (refGroup.RefNPCID == 0 && AddGroup(refGroup) == null)
            {
                Diagnostics.AssertFail("CShopAppFactory::Build");
                return;
            }
        }
    }

    /// <summary>
    /// CShopAppFactory::AddGroup (sub_411BC0): a new group (CGShopFactory::CreateShopAppGroup, a
    /// CGShopAppGroup) of the row: its shops (Build), their goods (LoadShopGoods), then the map (a
    /// group of the ID there already asserts; the insert keeps the old one).
    /// </summary>
    public ShopGroup? AddGroup(RefShopGroup refGroup)
    {
        if (_groups.ContainsKey(refGroup.ID))
            Diagnostics.AssertFail("CShopAppFactory::AddGroup: group " + refGroup.ID);
        ShopGroup group = new(Context);
        group.Build(refGroup);
        group.LoadShopGoods();
        _groups.TryAdd(refGroup.ID, group);
        return group;
    }

    /// <summary>CShopAppFactory::FindGroup: the group of the ID, null without one.</summary>
    public ShopGroup? FindGroup(ushort wGroupID) => _groups.GetValueOrDefault(wGroupID);

    /// <summary>CShopAppFactory::FindShopApp (sub_523740): the shop at the index of the group, null without either.</summary>
    public Shop? FindShopApp(ushort wGroupID, byte byIndex) => FindGroup(wGroupID)?.GetShopApp(byIndex);
}

/// <summary>
/// A shop group (CShopAppGroup, ServerCommon\ShopApp.h, with the game server's CGShopAppGroup): the
/// shops of a shop group row and the package items of its shops that have a stock quantity or a
/// stock period, by their package ID.
/// </summary>
/// <remarks>
/// The NPC of an NPC shop's group (m_pNPC, <see cref="Npc"/>) is set by CGObjNPCNPC::InitShop; the
/// item mall's groups have none, as in the original.
/// </remarks>
public sealed partial class ShopGroup
{
    private readonly ShopContext _context;
    private readonly List<Shop> _shops = [];
    private readonly SortedDictionary<uint, PackageItem> _stockQuantity = [];
    private readonly SortedDictionary<uint, PackageItem> _stockPeriod = [];

    internal ShopGroup(ShopContext context) => _context = context;

    /// <summary>MSG_SILKMALL_SHOP_ACK: the stock of a group.</summary>
    public const ushort MsgStockInfo = 0xB121;

    /// <summary>m_pRef: the shop group row.</summary>
    public RefShopGroup Ref { get; private set; } = null!;
    /// <summary>m_vecShopApp: the shops.</summary>
    public IReadOnlyList<Shop> Shops => _shops;
    /// <summary>m_mapStockQuantity: the package items with a stock quantity record.</summary>
    public IReadOnlyDictionary<uint, PackageItem> StockQuantityItems => _stockQuantity;
    /// <summary>m_mapStockPeriod: the package items with a stock period.</summary>
    public IReadOnlyDictionary<uint, PackageItem> StockPeriodItems => _stockPeriod;

    /// <summary>CShopAppGroup::Build (sub_4119E0): a shop (CGShopAppGroup::CreateShopApp, a CGShop) of each shop row.</summary>
    internal void Build(RefShopGroup refGroup)
    {
        Ref = refGroup;
        foreach (RefShop refShop in refGroup.Shops)
        {
            Shop shop = new(_context);
            _shops.Add(shop);
            shop.Initialize(this, refShop);
        }
    }

    /// <summary>CShopAppGroup::LoadShopGoods (sub_411A80): the goods of every shop.</summary>
    internal void LoadShopGoods()
    {
        foreach (Shop shop in _shops)
            shop.LoadGoods();
    }

    /// <summary>CShopAppGroup::GetShopApp (sub_5236F0): the shop at the index, null past the end.</summary>
    public Shop? GetShopApp(byte byIndex) => byIndex < _shops.Count ? _shops[byIndex] : null;

    /// <summary>CShopAppGroup::AddStockQuantityItem (sub_867540): the package item joins the stock map (the first of an ID stays).</summary>
    internal void AddStockQuantityItem(PackageItem package) => _stockQuantity.TryAdd(package.Ref.ID, package);

    /// <summary>CShopAppGroup::AddStockPeriodItem (sub_8675D0): the package item joins the stock period map (the first of an ID stays).</summary>
    internal void AddStockPeriodItem(PackageItem package) => _stockPeriod.TryAdd(package.Ref.ID, package);

    /// <summary>
    /// The handler of the shard manager's 0x3167 (CGame::OnUnhandledMsg, sub_411AD0): the stock
    /// quantity package item of the ID loses the count; nothing without one.
    /// </summary>
    public void ReduceStockQuantity(uint dwPackageItemID, byte byCount)
    {
        if (_stockQuantity.TryGetValue(dwPackageItemID, out PackageItem? package))
            package.ReduceStockQuantity(byCount);
    }

    /// <summary>
    /// CGShopAppGroup::SendStockInfo (sub_6199A0): 0xB121 {BYTE 1, WORD group ID, BYTE count, per
    /// stock package by ID: DWORD ID, WORD quantity} to the player. 0 without a player, without
    /// stock packages or without a message; 1 when it is sent.
    /// </summary>
    public int SendStockInfo(PlayerCharacter? player)
    {
        if (player == null)
            return 0;
        byte byCount = unchecked((byte)_stockQuantity.Count);
        if (byCount == 0)
            return 0;
        if (player.AllocClientMsg(MsgStockInfo) is not { } msg)
            return 0;
        msg.WriteByte(1);
        msg.WriteUInt16(Ref.ID);
        msg.WriteByte(byCount);
        foreach (PackageItem package in _stockQuantity.Values)
        {
            ushort wQuantity = package.StockRecord != null ? unchecked((ushort)package.StockRecord.StockQuantity) : (ushort)0;
            msg.WriteUInt32(package.Ref.ID);
            msg.WriteUInt16(wQuantity);
        }
        player.SendClientMsg(msg);
        return 1;
    }
}
