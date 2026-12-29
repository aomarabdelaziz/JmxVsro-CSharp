namespace JmxVsro.GameServer.Quests.Basic;

/// <summary>
/// sQuestRewardItem (QEV_WINTER_EVENT_2009.h, 0x28 bytes; ctor sub_871BF0): a reward item of a
/// quest, filled from a _RefQuestRewardItems row (ItemObjID, dw2C, 1, str30).
/// </summary>
public sealed class QuestRewardItem
{
    /// <summary>+00 m_dwItemObjID.</summary>
    public uint ItemObjID;
    /// <summary>+04 m_dw04: the count.</summary>
    public uint Count;
    /// <summary>+08 m_dw08: 1 when filled.</summary>
    public uint Filled;
    /// <summary>+0C m_strRentCodeName.</summary>
    public string RentCodeName = string.Empty;
}

/// <summary>
/// sQuestRewardGroupItem (0x44 bytes; ctor sub_871C60): a reward item of a reward group, filled
/// from a _RefQuestRewardItems row (str0C, dw28, dw2C, ItemObjID, str30).
/// </summary>
public sealed class QuestRewardGroupItem
{
    /// <summary>+00 m_str00.</summary>
    public string Str00 = string.Empty;
    /// <summary>+1C m_dw1C.</summary>
    public uint Dw1C;
    /// <summary>+20 m_dw20.</summary>
    public uint Dw20;
    /// <summary>+24 m_dwItemObjID.</summary>
    public uint ItemObjID;
    /// <summary>+28 m_strRentCodeName.</summary>
    public string RentCodeName = string.Empty;
}

/// <summary>
/// sQuestReward (QEV_WINTER_EVENT_2009.h, 0x3DC bytes, packed; ctor sub_869410, dtor sub_871CF0):
/// the reward of a quest. The scalars come from the quest's _RefQuestReward row (CBasicQuest slot
/// 95, LoadReward); the quests key their rewards by the reward key (CBasicQuest::m_mapReward).
/// </summary>
public sealed class QuestReward
{
    /// <summary>The reward slots of the reward window.</summary>
    public const int Slots = 10;
    /// <summary>The item code names of a reward slot.</summary>
    public const int SlotItems = 20;

    /// <summary>+000 m_adw00: the mission indexes of the reward (CBasicQuest slot 57 makes the reward key of them).</summary>
    public readonly uint[] Indexes = new uint[8];
    /// <summary>+020 m_nGold: dw08 of the row, at most 10000000 when given.</summary>
    public int Gold;
    /// <summary>+024 m_nExp: dw0C.</summary>
    public int Exp;
    /// <summary>+028 m_nSPExp: dw10.</summary>
    public int SPExp;
    /// <summary>+02C m_dwSkillPoint: dw14.</summary>
    public uint SkillPoint;
    /// <summary>+030 m_n30: n18.</summary>
    public int N30;
    /// <summary>+034 m_strQuestCodeName.</summary>
    public string QuestCodeName = string.Empty;
    /// <summary>+050 m_by50: b38.</summary>
    public byte By50;
    /// <summary>+051 m_byItemCount: b05.</summary>
    public byte ItemCount;
    /// <summary>+052 m_byType: b04; 1 the player's choice (event 60).</summary>
    public byte Type;
    /// <summary>+053 m_mapItem: the reward items by ItemObjID.</summary>
    public SortedDictionary<uint, QuestRewardItem> Items { get; } = [];
    /// <summary>+05F m_mapGroup: the reward groups by key.</summary>
    public SortedDictionary<uint, List<QuestRewardGroupItem>> Groups { get; } = [];
    /// <summary>+06B m_aadwSlotItem: the item code names of the reward slots.</summary>
    public readonly string?[,] SlotItemCodeNames = new string?[Slots, SlotItems];
    /// <summary>+38B m_adw38B: the counts of the reward slots.</summary>
    public readonly uint[] SlotCounts = new uint[Slots];
    /// <summary>+3B3 m_adw3B3: the slot kinds: 1 entry 0, 2 by the weapon type.</summary>
    public readonly uint[] SlotKinds = new uint[Slots];
    /// <summary>+3DB m_by3DB: b39.</summary>
    public byte By3DB;
}
