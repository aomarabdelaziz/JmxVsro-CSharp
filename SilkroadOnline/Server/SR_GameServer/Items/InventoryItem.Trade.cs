using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Items;

/// <summary>The item checks of the exchange and the stalls (CGItem / CGObj predicates).</summary>
public partial class InventoryItem
{
    /// <summary>
    /// CGItem +0x15C m_dwItemLock (CGItem::SetItemLock, slot 322): 1 while the item is protected
    /// from the penalty drop or offered in a trade.
    /// </summary>
    public int ItemLock { get; set; }

    /// <summary>CGObj::CanTrade (slot 49): the reference object has REFOBJ_CAN_TRADE.</summary>
    public bool CanTrade => Record.RefObj is { } refObj && (refObj.Flags & RefObjFlags.CanTrade) != 0;

    /// <summary>CGObj::IsContainerSummonerItem (slot 21, 0x483A00): TypeID 3-2-1, not bionic.</summary>
    public bool IsContainerSummoner => RefTypeID.Is(TypeID, 0, 3, 2, 1);

    /// <summary>CGObj::IsQuest_n_EventItem (slot 46, 0x483850): TypeID 3-3-9, not bionic.</summary>
    public bool IsQuestOrEventItem => RefTypeID.Is(TypeID, 0, 3, 3, 9);

    /// <summary>
    /// IsSummonerCOSOut (GObjPC_StorageManipulator.cpp) and IsSlot303Flag2 (FleaMarket.cpp): the
    /// state of the COS record of a summoner item has bit 1 (the COS is out).
    /// </summary>
    public bool IsSummonerCosOut => this is CosSummonerItem { Cos: { } cos } && (cos.Record.State & 2) != 0;

    /// <summary>
    /// CGItem::IsAvatarPeriodValid (sub_498610): true for every item but a 3-1-14 one (not bionic),
    /// which is valid until its end time (Data, a 32-bit time) is before
    /// <paramref name="nNow"/> (CDateTime::GetCurrent, _time32).
    /// </summary>
    public bool IsAvatarPeriodValid(long nNow) => !IsDevilSpirit || !(Record.Data < nNow);
}
