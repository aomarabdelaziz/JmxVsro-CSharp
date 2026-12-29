using JmxVsro.ServerCommon.Records;

namespace JmxVsro.GameServer.Login;

/// <summary>
/// The records of a character's items (CharData, GameTime.h; 0x6C bytes): the slots and items of its
/// inventory and avatar inventory, their binding options and rent infos, its timed jobs. A player
/// (<see cref="CharacterData"/>) and each of its COS (<see cref="CosData"/>) have one.
/// </summary>
/// <remarks>
/// The original sends the records back to the pools of their tables when the data is released; the
/// port leaves them to the garbage collector (the records of a load become the player's, the rest is
/// dropped).
/// </remarks>
public class CharRecords
{
    /// <summary>+08 the slot of each inventory item, in the order of <see cref="Items"/>.</summary>
    public List<byte> InventorySlots { get; } = [];
    /// <summary>+18 the inventory items (slot 4, CInstanceItem).</summary>
    public List<InstanceItem> Items { get; } = [];
    /// <summary>+24 the slot of each avatar item.</summary>
    public List<byte> AvatarSlots { get; } = [];
    /// <summary>+34 the avatar inventory items.</summary>
    public List<InstanceItem> AvatarItems { get; } = [];
    /// <summary>+54 the binding options of the items of both inventories (slot 0x33).</summary>
    public List<InstanceBindingOptionWithItem> BindingOptions { get; } = [];
    /// <summary>+60 the rent infos of the items of both inventories (slot 0x34).</summary>
    public List<InstanceRentItemInfo> RentItemInfos { get; } = [];

    /// <summary>CharData::Clear (vf01): every list is emptied.</summary>
    public virtual void Clear()
    {
        InventorySlots.Clear();
        Items.Clear();
        AvatarSlots.Clear();
        AvatarItems.Clear();
        BindingOptions.Clear();
        RentItemInfos.Clear();
    }
}

/// <summary>A COS of a player with its records (an entry of PCData::m_vecCharData).</summary>
public sealed class CosData(InstanceCOS record) : CharRecords
{
    /// <summary>+04 the COS record (slot 7).</summary>
    public InstanceCOS Record { get; } = record;
    /// <summary>+40 its timed jobs (slot 0x12, CInstanceTimedJobForPet).</summary>
    public List<InstanceTimedJobForPet> TimedJobs { get; } = [];
    /// <summary>+4C m_dw4C: the game ID of the owner a spawn gives the COS (CGameWorld::SpawnObject).</summary>
    public uint OwnerGameID { get; set; }
    /// <summary>
    /// +50 m_dwSummonerGameID: the summon item of the COS (CGItemCOSSummoner::RefreshEngagedCOS). The
    /// C# items have no game IDs, so the item itself is kept.
    /// </summary>
    public Items.CosSummonerItem? Summoner { get; set; }
}

/// <summary>The storage linked to an item, a magic cube (PCDATA_ITEM_ENTRY): its slots and items.</summary>
public sealed class LinkedStorageData
{
    /// <summary>+00 the slot of each item.</summary>
    public List<byte> Slots { get; } = [];
    /// <summary>+10 the items (slot 4).</summary>
    public List<InstanceItem> Items { get; } = [];
}

/// <summary>
/// The loaded data of a player character (PCData, InstanceCOS.h; 0xF0 bytes): what the character
/// data loader read for the lobby, taken over by the player when it is made.
/// </summary>
public sealed class CharacterData : CharRecords
{
    /// <summary>+04 the <c>_Char</c> row, null until the load read it.</summary>
    public InstancePC? Record { get; set; }
    /// <summary>+40 the timed jobs of the character and of its account (slot 0x11).</summary>
    public List<InstanceTimedJob> TimedJobs { get; } = [];
    /// <summary>+6C the skills (slot 5).</summary>
    public List<InstanceSkill> Skills { get; } = [];
    /// <summary>+78 the masteries (slot 6).</summary>
    public List<InstanceSkillMastery> Masteries { get; } = [];
    /// <summary>+84 the quests (slot 0x0A).</summary>
    public List<InstanceQuest> Quests { get; } = [];
    /// <summary>+90 the static avatar rows (slot 0x13; a load without one fails).</summary>
    public List<InstanceStaticAvatar> StaticAvatars { get; } = [];
    /// <summary>+9C the game world data (slot 0x1A).</summary>
    public List<CharInstanceGameWorldData> GameWorldData { get; } = [];
    /// <summary>+A8 the COS of the character and of its summon items.</summary>
    public List<CosData> Cos { get; } = [];
    /// <summary>+C0 the trijob record (slot 0x1F; a load without one fails).</summary>
    public InstanceCharTrijob? Trijob { get; set; }
    /// <summary>+C4 the client configuration, by ConfigType and SlotSeq (slot 0x21).</summary>
    public List<InstanceClientConfig> ClientConfigs { get; } = [];
    /// <summary>+D0 the chest information of the account (slot 0x2F).</summary>
    public InstanceChestInfo? ChestInfo { get; set; }
    /// <summary>+D4 the storages linked to the magic cubes of the inventory, by the item's ID64.</summary>
    public Dictionary<long, LinkedStorageData> LinkedStorages { get; } = [];
    /// <summary>+E0 the safe trade record of a trader (trijob type 1; slot 0x31).</summary>
    public InstanceCharTrijobSafeTrade? SafeTrade { get; set; }
    /// <summary>+E4 the collection book (slot 0x37).</summary>
    public List<InstanceCollectionBook> CollectionBook { get; } = [];
    /// <summary>
    /// AQ_CharDataLoader +13C: the names the character blocks from whispering (slot 0x24); the loader
    /// hands them to the player once it is made.
    /// </summary>
    public List<InstanceBlockedWhispererEntity> BlockedWhisperers { get; } = [];

    /// <summary>
    /// PCData::Clear (vf01): the player took the data. The record goes, and so does everything but
    /// the static avatar, the client configuration, the trijob and safe trade records (as in the
    /// original, which leaves them to the release).
    /// </summary>
    public override void Clear()
    {
        base.Clear();
        Record = null;
        TimedJobs.Clear();
        Skills.Clear();
        Masteries.Clear();
        Quests.Clear();
        GameWorldData.Clear();
        Cos.Clear();
        ChestInfo = null;
        LinkedStorages.Clear();
        CollectionBook.Clear();
    }
}
