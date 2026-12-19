namespace OpenVSRO.ServerCommon.Db;

/// <summary>
/// The slots of the instance tables of the shard DB (CShardDB +0x10, 0x39 slots; GetTable /
/// CDBConnPool_GetConnAt). The names are the record classes of RegisterInstanceTables without the
/// "CInstance" prefix. Only the tables of mode 1 (the shard manager) are registered: the common
/// list and DeletedChar, AssociatedReputation, ServerEvent, ServerEventReward and CollectionBook;
/// the other slots are those of the game server (mode 2) and stay empty.
/// </summary>
public enum ShardTableSlot
{
    /// <summary>_USER (CInstanceUser).</summary>
    User = 0x00,
    /// <summary>_CHAR (CInstancePC).</summary>
    PC = 0x01,
    /// <summary>_INVENTORY (CInstanceInventory).</summary>
    Inventory = 0x02,
    /// <summary>_CHEST (CInstanceChest).</summary>
    Chest = 0x03,
    /// <summary>_ITEMS (CInstanceItem).</summary>
    Item = 0x04,
    /// <summary>_CHARSKILL (CInstanceSkill).</summary>
    Skill = 0x05,
    /// <summary>_CHARSKILLMASTERY (CInstanceSkillMastery).</summary>
    SkillMastery = 0x06,
    /// <summary>_CHARCOS (CInstanceCOS).</summary>
    COS = 0x07,
    /// <summary>_INVCOS (CInstanceInvCOS).</summary>
    InvCOS = 0x08,
    /// <summary>_ITEMQUOTATION (CInstanceQuot).</summary>
    Quot = 0x09,
    /// <summary>_CHARQUEST (CInstanceQuest).</summary>
    Quest = 0x0A,
    /// <summary>_GUILD (CInstanceGuild).</summary>
    Guild = 0x0B,
    /// <summary>_GUILDMEMBER (CInstanceGuildMember).</summary>
    GuildMember = 0x0C,
    /// <summary>_ALLIEDCLANS (CInstanceAlliedClan).</summary>
    AlliedClan = 0x0D,
    /// <summary>_GUILDWAR (CInstanceGuildWar).</summary>
    GuildWar = 0x0E,
    /// <summary>_GPHistory (CInstanceGPHistory).</summary>
    GPHistory = 0x0F,
    /// <summary>_DELETEDCHAR (CInstanceDeletedChar).</summary>
    DeletedChar = 0x10,
    /// <summary>_TIMEDJOB (CInstanceTimedJob).</summary>
    TimedJob = 0x11,
    /// <summary>_TIMEDJOBFORPET (CInstanceTimedJobForPet).</summary>
    TimedJobForPet = 0x12,
    /// <summary>_STATICAVATAR (CInstanceStaticAvatar).</summary>
    StaticAvatar = 0x13,
    /// <summary>_Friend (CInstanceFriend).</summary>
    Friend = 0x14,
    /// <summary>_Memo (CInstanceMemo).</summary>
    Memo = 0x15,
    /// <summary>_TRAININGCAMP (CInstanceTrainingCamp).</summary>
    TrainingCamp = 0x16,
    /// <summary>_TRAININGCAMPMEMBER (CInstanceTrainingCampMember).</summary>
    TrainingCampMember = 0x17,
    /// <summary>_TRAININGCAMPHONORRANK (CInstanceTrainingCampHonorRank).</summary>
    TrainingCampHonorRank = 0x18,
    /// <summary>_TRAININGCAMPBUFFSTATUS (CInstanceTrainingCampBuffStatus).</summary>
    TrainingCampBuffStatus = 0x19,
    /// <summary>_CharInstanceWorldData (CCharInstanceGameWorldData).</summary>
    CharInstanceGameWorldData = 0x1A,
    /// <summary>_STRUCT (CInstanceStruct).</summary>
    Struct = 0x1B,
    /// <summary>_DUMMY (CInstanceDummy).</summary>
    Dummy = 0x1C,
    /// <summary>_EVENTDAEMON (CInstanceEventDaemon).</summary>
    EventDaemon = 0x1D,
    /// <summary>_CharTrijob (CInstanceCharTrijob).</summary>
    CharTrijob = 0x1F,
    /// <summary>_GUILDCHEST (CInstanceGuildChest).</summary>
    GuildChest = 0x20,
    /// <summary>_ClientConfig (CInstanceClientConfig).</summary>
    ClientConfig = 0x21,
    /// <summary>_FleaMarketNetwork (CInstanceFleaMarketNetwork).</summary>
    FleaMarketNetwork = 0x22,
    /// <summary>_ShopItemStockQuantity (CInstanceShopItemStockQuantity).</summary>
    ShopItemStockQuantity = 0x23,
    /// <summary>_BlockedWhisperers (CInstanceBlockedWhispererEntity).</summary>
    BlockedWhispererEntity = 0x24,
    /// <summary>_SiegeFortress (CInstanceSiegeFortress).</summary>
    SiegeFortress = 0x25,
    /// <summary>_SiegeFortressObject (CInstanceSiegeFortressObject).</summary>
    SiegeFortressObject = 0x26,
    /// <summary>_SiegeFortressItemForge (CInstanceSiegeFortressItemForge).</summary>
    SiegeFortressItemForge = 0x27,
    /// <summary>_SiegeFortressRequest (CInstanceSiegeFortressRequest).</summary>
    SiegeFortressRequest = 0x28,
    /// <summary>_SiegeFortressBattleRecord (CInstanceSiegeFortressBattleRecord).</summary>
    SiegeFortressBattleRecord = 0x29,
    /// <summary>_SIEGEFORTRESSSTRUCT (CInstanceSiegeFortressStruct).</summary>
    SiegeFortressStruct = 0x2A,
    /// <summary>_SiegeFortressStoneState (CInstanceSiegeFortressStoneState).</summary>
    SiegeFortressStoneState = 0x2B,
    /// <summary>_INVENTORYFORAVATAR (CInstanceInventoryForAvatar).</summary>
    InventoryForAvatar = 0x2E,
    /// <summary>_ChestInfo (CInstanceChestInfo).</summary>
    ChestInfo = 0x2F,
    /// <summary>_INVENTORYFORLINKEDSTORAGE (CInstanceInventoryForLinkedStorage).</summary>
    InventoryForLinkedStorage = 0x30,
    /// <summary>_CharTrijobSafeTrade (CInstanceCharTrijobSafeTrade).</summary>
    CharTrijobSafeTrade = 0x31,
    /// <summary>_AssociationReputation (CInstanceAssociatedReputation).</summary>
    AssociatedReputation = 0x32,
    /// <summary>_BindingOptionWithItem (CInstanceBindingOptionWithItem).</summary>
    BindingOptionWithItem = 0x33,
    /// <summary>_RentItemInfo (CInstanceRentItemInfo).</summary>
    RentItemInfo = 0x34,
    /// <summary>_ServerEvent (CInstanceServerEvent).</summary>
    ServerEvent = 0x35,
    /// <summary>_ServerEventReward (CInstanceServerEventReward).</summary>
    ServerEventReward = 0x36,
    /// <summary>_CharCollectionBook (CInstanceCollectionBook).</summary>
    CollectionBook = 0x37,
    /// <summary>_OpenMarket (CInstanceOpenMarket).</summary>
    OpenMarket = 0x38,
}

/// <summary>The slots of the log tables of the shard DB in mode 1 (CShardDB +0x28, 7 slots; GetLogTable).</summary>
public enum ShardLogTableSlot
{
    /// <summary>_LOGEVENTCHAR (CInstanceLogChar).</summary>
    LogChar = 0x00,
    /// <summary>_LOGEVENTITEM (CInstanceLogItem).</summary>
    LogItem = 0x01,
    /// <summary>_LOGEVENTSIEGEFORTRESS (CInstanceLogSiegeFortress).</summary>
    LogSiegeFortress = 0x03,
    /// <summary>_LOGSERVEREVENT (CInstanceLogServerEvent).</summary>
    LogServerEvent = 0x05,
    /// <summary>_LogSchedule (CInstanceLogSchedule).</summary>
    LogSchedule = 0x06,
}
