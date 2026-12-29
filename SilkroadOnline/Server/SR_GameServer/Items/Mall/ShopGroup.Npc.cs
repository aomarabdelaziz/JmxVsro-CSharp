using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Items.Mall;

public sealed partial class ShopFactory
{
    /// <summary>
    /// CReferenceData::FindShopGroupByNPC (sub_4CCAA0): the first shop group row (in the order of
    /// the reference map) whose RefNPCID is the NPC's reference object, null without one.
    /// </summary>
    public RefShopGroup? FindShopGroupRefByNPC(uint dwRefObjID)
    {
        foreach (RefShopGroup refGroup in Context.RefData.ShopGroups.Values)
        {
            if (refGroup.RefNPCID == dwRefObjID)
                return refGroup;
        }
        return null;
    }
}

public sealed partial class ShopGroup
{
    /// <summary>CGShopAppGroup +m_pNPC: the town NPC of an NPC shop's group (null for the item mall's groups).</summary>
    public NpcNpcObject? Npc { get; internal set; }

    /// <summary>
    /// CShopAppGroup::HasRefItem (ShopApp.cpp): a scrap item of a package item of the group's shops
    /// is of the reference item.
    /// </summary>
    public bool HasRefItem(uint dwRefItemID)
    {
        foreach (Shop shop in _shops)
        {
            foreach (PackageItem package in shop.EnumerateGoods())
            {
                foreach (RefScrapOfPackageItem scrap in package.Ref.ScrapItems)
                {
                    if (scrap.RefItemID == dwRefItemID)
                        return true;
                }
            }
        }
        return false;
    }

    /// <summary>
    /// CShopAppGroup::HasGoodsOfKey (sub_867850): the key is a TypeID mask (TID1 bits 2-4, TID2
    /// 5-6, TID3 7-10, TID4 11-15; a 0 field matches every value) compared with the TypeID of the
    /// reference object of each scrap item of the group's goods.
    /// </summary>
    public bool HasGoodsOfKey(ushort wKey)
    {
        foreach (Shop shop in _shops)
        {
            foreach (PackageItem package in shop.EnumerateGoods())
            {
                foreach (RefScrapOfPackageItem scrap in package.Ref.ScrapItems)
                {
                    ushort wTypeID = scrap.RefObjItem?.TypeID ?? 0;
                    if (Matches((wKey >> 2) & 7, (wTypeID >> 2) & 7) && Matches((wKey >> 5) & 3, (wTypeID >> 5) & 3)
                        && Matches((wKey >> 7) & 0x0F, (wTypeID >> 7) & 0x0F) && Matches(wKey >> 11, wTypeID >> 11))
                        return true;
                }
            }
        }
        return false;

        static bool Matches(int nKey, int nValue) => nKey == 0 || nKey == nValue;
    }
}

public sealed partial class Shop
{
    /// <summary>The package items of every tab and slot of the goods (CShopApp's goods walked by tab, the empty slots skipped).</summary>
    internal IEnumerable<PackageItem> EnumerateGoods()
    {
        if (_goods == null)
            yield break;
        foreach (PackageItem?[] tab in _goods)
        {
            foreach (PackageItem? package in tab)
            {
                if (package != null)
                    yield return package;
            }
        }
    }
}
