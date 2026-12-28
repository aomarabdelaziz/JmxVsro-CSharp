using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Objects.Player;

/// <summary>
/// CSetMagicOptionOP (BattleArenaInfoFlag.cpp:1733; CGObjChar::m_apBindingOptionOP[2]): the set
/// item bonuses of a player. Every equipped set item counts for its SetID
/// (<see cref="PutOn"/> / <see cref="PutOut"/>); <see cref="PlayerCharacter.ApplySetOptions"/>
/// gives the owner the magic options of the _RefSetItemGroup group that the count selects.
/// </summary>
public sealed class SetMagicOptionOp
{
    /// <summary>CSetOptionStatus (0x10 bytes): the state of one item set of the player.</summary>
    public sealed class SetStatus
    {
        /// <summary>+04 m_byCount: the equipped items of the set (a new set starts with 1).</summary>
        public byte Count = 1;
        /// <summary>+08 m_bDirty: the count changed since the last Apply.</summary>
        public bool Dirty = true;
        /// <summary>+0C m_dwMagicOptGroup: the magic option group applied for the count.</summary>
        public uint MagicOptGroup;
    }

    /// <summary>
    /// The source of the set's resistances in the skill block (the original passes the SetID as
    /// the pointer): one object per SetID, kept for the player's life so that the resistances put
    /// on with it can be taken off again.
    /// </summary>
    public sealed class SetSource(uint dwSetID)
    {
        /// <summary>The SetID (also the key of the set's parameter modifiers).</summary>
        public uint SetID { get; } = dwSetID;
    }

    // m_mapStatus: std::map, walked in SetID order by Apply.
    private readonly SortedDictionary<uint, SetStatus> _status = [];
    private readonly Dictionary<uint, SetSource> _sources = [];

    /// <summary>m_mapStatus: the counted sets by SetID.</summary>
    public SortedDictionary<uint, SetStatus> Status => _status;

    /// <summary>The resistance source of a set (made once).</summary>
    public SetSource GetSource(uint dwSetID)
    {
        if (!_sources.TryGetValue(dwSetID, out SetSource? source))
        {
            source = new SetSource(dwSetID);
            _sources.Add(dwSetID, source);
        }
        return source;
    }

    /// <summary>CSetMagicOptionOP::vf01 Reset: the map is emptied.</summary>
    public void Reset() => _status.Clear();

    /// <summary>CSetMagicOptionOP::vf06 PutOnTheBindingItem: a set item counts (a new set starts with 1).</summary>
    public void PutOn(InventoryItem item)
    {
        if (!IsSetItem(item))
            return;
        uint dwSetID = GetSetID(item);
        if (!_status.TryGetValue(dwSetID, out SetStatus? status))
        {
            _status.Add(dwSetID, new SetStatus());
            return;
        }
        ++status.Count;
        status.Dirty = true;
    }

    /// <summary>
    /// CSetMagicOptionOP::vf07 PutoutTheBindingItem: a set item no longer counts; a set that is not
    /// counted is logged; a count of 0 drops the set (its options stay until the next change, as
    /// in the original).
    /// </summary>
    public void PutOut(InventoryItem item)
    {
        if (!IsSetItem(item))
            return;
        uint dwSetID = GetSetID(item);
        if (!_status.TryGetValue(dwSetID, out SetStatus? status))
        {
            Diagnostics.Log(LogFlags.FatalToFile, $"## CSetMagicOptionOP::PutoutTheBindingItem 373 ## Invalid data is used! [SetID:{unchecked((int)dwSetID)}]");
            return;
        }
        --status.Count;
        status.Dirty = true;
        if (status.Count == 0)
            _status.Remove(dwSetID);
    }

    /// <summary>CGItemEquip::IsSetItem (vf323, 0x495960): equipment whose reference item has a SetID.</summary>
    public static bool IsSetItem(InventoryItem item) => item.IsEquip && item.RefItem is { SetID: not 0 };

    /// <summary>The SetID of the reference item (RefObjItem +0x1AC).</summary>
    public static uint GetSetID(InventoryItem item) => unchecked((uint)(item.RefItem?.SetID ?? 0));

    /// <summary>CSetMagicOptionOP::GetSetMaskBit (sub_66C3D0): 0 below 2 items, else 1 &lt;&lt; (count - 2).</summary>
    public static uint GetSetMaskBit(byte byCount)
    {
        if (byCount < 2)
            return 0;
        uint dwBit = 1;
        if (byCount > 2)
        {
            int nCount = (byte)(byCount - 2);
            do
            {
                dwBit *= 2;
                --nCount;
            }
            while (nCount != 0);
        }
        return dwBit;
    }

    /// <summary>
    /// CSetMagicOptionOP::GetSetMagicOptGroup (sub_66C360): the group of the set for the count (0
    /// below two items); a set that is not in _RefSetItemGroup is logged and asserted (2). 1.
    /// </summary>
    public static ushort GetSetMagicOptGroup(ReferenceData refData, uint dwSetID, byte byCount, ref uint dwGroup)
    {
        uint dwMask = GetSetMaskBit(byCount);
        if (dwMask != 0)
        {
            if (!refData.SetItemGroups.TryGetValue(dwSetID, out RefSetItemGroup? group))
            {
                Diagnostics.Log(LogFlags.FatalToFile, $"This SetID[{unchecked((int)dwSetID)}] is not registered in _RefSetItemGroup table!!");
                Diagnostics.AssertFail("CSetMagicOptionOP::GetSetMagicOptGroup");
                return 2;
            }
            dwGroup = group.GetMagicOptGroup(dwMask);
        }
        return 1;
    }
}
