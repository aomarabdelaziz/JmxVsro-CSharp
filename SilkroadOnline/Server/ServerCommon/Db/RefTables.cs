using OpenVSRO.BSLib.DB;

namespace OpenVSRO.ServerCommon.Db;

/// <summary>
/// The slots of the reference tables (the local CTableKeeper of CShardDB::RegisterRefTables, 124
/// slots; the slot number is also the builder index of CRefInstanceGenerator::BuildFromTable).
/// The names are the record classes of ShardDB.cpp without the "CRef" prefix.
/// </summary>
public enum RefTableSlot
{
    /// <summary>_REFLEVEL (CRefLevel).</summary>
    Level = 0x00,
    /// <summary>_REFCLIMATE (CRefClimate).</summary>
    Climate = 0x01,
    /// <summary>_REFREGIONBINDASSOCSERVER (CRefRegionBindAssocServer).</summary>
    RegionBindAssocServer = 0x02,
    /// <summary>_REFREGION (CRefRegion).</summary>
    Region = 0x03,
    /// <summary>_REFSKILLMASTERY (CRefSkillMastery).</summary>
    SkillMastery = 0x04,
    /// <summary>_REFSKILL (CRefSkill).</summary>
    Skill = 0x05,
    /// <summary>_REFGACHANPCMAP (CRefGachaNpcMap).</summary>
    GachaNpcMap = 0x06,
    /// <summary>_REFMAGICOPT (CRefMagicOpt).</summary>
    MagicOpt = 0x07,
    /// <summary>_REFMAGICOPTASSIGN (CRefMagicOptAssign).</summary>
    MagicOptAssign = 0x08,
    /// <summary>_REFMAGICOPTGROUP (CRefMagicOptGroup).</summary>
    MagicOptGroup = 0x09,
    /// <summary>_REFSETITEMGROUP (CRefSetItemGroup).</summary>
    SetItemGroup = 0x0A,
    /// <summary>_REFOBJCOMMON (CRefObjCommon).</summary>
    ObjCommon = 0x0B,
    /// <summary>_REFOBJITEM (CRefObjItem).</summary>
    ObjItem = 0x0C,
    /// <summary>_REFOBJCHAR (CRefObjChar).</summary>
    ObjChar = 0x0D,
    /// <summary>_REFOBJSTRUCT (CRefObjStruct).</summary>
    ObjStruct = 0x0E,
    /// <summary>_REFMAGICOPTBYITEMOPTLEVEL (CRefMagicOptByItemOptLevel).</summary>
    MagicOptByItemOptLevel = 0x0F,
    /// <summary>_REFSKILLBYITEMOPTLEVEL (CRefSkillByItemOptLevel).</summary>
    SkillByItemOptLevel = 0x10,
    /// <summary>_REFABILITYBYITEMOPTLEVEL (CRefAbilityByItemOptLevel).</summary>
    AbilityByItemOptLevel = 0x11,
    /// <summary>_REFTELEPORT (CRefTeleport).</summary>
    Teleport = 0x12,
    /// <summary>_REFTELELINK (CRefTeleLink).</summary>
    TeleLink = 0x13,
    /// <summary>_REFEVENTZONE (CRefEventZone).</summary>
    EventZone = 0x14,
    /// <summary>_REFMAPPINGSHOPWITHTAB (CRefMappingShopWithTab).</summary>
    MappingShopWithTab = 0x15,
    /// <summary>_REFSCRAPOFPACKAGEITEM (CRefScrapOfPackageItem).</summary>
    ScrapOfPackageItem = 0x16,
    /// <summary>_REFPACKAGEITEM (CRefPackageItem).</summary>
    PackageItem = 0x17,
    /// <summary>_REFPRICEPOLICYOFITEM (CRefPricePolicyOfItem).</summary>
    PricePolicyOfItem = 0x18,
    /// <summary>_REFACCESSPERMISSIONOFSHOP (CRefAccessPermissionOfShop).</summary>
    AccessPermissionOfShop = 0x19,
    /// <summary>_REFTREATITEMOFSHOP (CRefTreatItemOfShop).</summary>
    TreatItemOfShop = 0x1A,
    /// <summary>_REFREWARDPOLICYTOSELLPACKAGEITEM (CRefRewardPolicyToSellPackageItem).</summary>
    RewardPolicyToSellPackageItem = 0x1B,
    /// <summary>_REFREWARDPOLICYTOBUYSCRAPITEM (CRefRewardPolicyToBuyScrapItem).</summary>
    RewardPolicyToBuyScrapItem = 0x1C,
    /// <summary>_REFCONDITIONTOBUYSCRAPITEM (CRefConditionToBuyScrapItem).</summary>
    ConditionToBuyScrapItem = 0x1D,
    /// <summary>_REFREWARDPOLICYTOSELLSCRAPITEM (CRefRewardPolicyToSellScrapItem).</summary>
    RewardPolicyToSellScrapItem = 0x1E,
    /// <summary>_REFCONDITIONTOSELLSCRAPITEM (CRefConditionToSellScrapItem).</summary>
    ConditionToSellScrapItem = 0x1F,
    /// <summary>_REFCONDITIONTOSELLPACKAGEITEM (CRefConditionToSellPackageItem).</summary>
    ConditionToSellPackageItem = 0x20,
    /// <summary>_REFSHOPGROUP (CRefShopGroup).</summary>
    ShopGroup = 0x21,
    /// <summary>_REFMAPPINGSHOPGROUP (CRefMappingShopGroup).</summary>
    MappingShopGroup = 0x22,
    /// <summary>_REFSHOPTABGROUP (CRefShopTabGroup).</summary>
    ShopTabGroup = 0x23,
    /// <summary>_REFSHOPGOODS (CRefShopGoods).</summary>
    ShopGoods = 0x25,
    /// <summary>_REFSHOPTAB (CRefShopTab).</summary>
    ShopTab = 0x26,
    /// <summary>_REFSHOP (CRefShop).</summary>
    Shop = 0x27,
    /// <summary>_REFDROPGOLD (CRefDropGold).</summary>
    DropGold = 0x28,
    /// <summary>_REFDROPOPTLVLSEL (CRefDropOptLevelSel).</summary>
    DropOptLevelSel = 0x29,
    /// <summary>_REFDROPCLASSSEL_EQUIP (CRefDropClassSel_Equip).</summary>
    DropClassSel_Equip = 0x2A,
    /// <summary>_REFDROPCLASSSEL_RAREEQUIP (CRefDropClassSel_RareEquip).</summary>
    DropClassSel_RareEquip = 0x2B,
    /// <summary>_REFDROPCLASSSEL_RECOVER (CRefDropClassSel_Recover).</summary>
    DropClassSel_Recover = 0x2C,
    /// <summary>_REFDROPCLASSSEL_CURE (CRefDropClassSel_Cure).</summary>
    DropClassSel_Cure = 0x2D,
    /// <summary>_REFDROPCLASSSEL_AMMO (CRefDropClassSel_Ammo).</summary>
    DropClassSel_Ammo = 0x2E,
    /// <summary>_REFDROPCLASSSEL_SCROLL (CRefDropClassSel_Scroll).</summary>
    DropClassSel_Scroll = 0x2F,
    /// <summary>_REFDROPCLASSSEL_REINFORCE (CRefDropClassSel_Reinforce).</summary>
    DropClassSel_Reinforce = 0x30,
    /// <summary>_REFDROPCLASSSEL_ALCHEMY_TABLET (CRefDropClassSel_AlchemyTablet).</summary>
    DropClassSel_AlchemyTablet = 0x31,
    /// <summary>_REFDROPCLASSSEL_ALCHEMY_MAGICSTONE (CRefDropClassSel_AlchemyMagicStone).</summary>
    DropClassSel_AlchemyMagicStone = 0x32,
    /// <summary>_REFDROPCLASSSEL_ALCHEMY_ATTRSTONE (CRefDropClassSel_AlchemyATTRStone).</summary>
    DropClassSel_AlchemyATTRStone = 0x33,
    /// <summary>_REFDROPITEMASSIGN (CRefDropItemAssign).</summary>
    DropItemAssign = 0x34,
    /// <summary>_REFDROPITEMGROUP (CRefDropItemGroup).</summary>
    DropItemGroup = 0x35,
    /// <summary>_REFMONSTER_ASSIGNEDITEMRNDDROP (CRefMonster_AssignedItemRndDrop).</summary>
    Monster_AssignedItemRndDrop = 0x36,
    /// <summary>_REFCHARGEN (CRefCharGenData).</summary>
    CharGenData = 0x37,
    /// <summary>TAB_REFHIVE (CRefHive).</summary>
    Hive = 0x38,
    /// <summary>TAB_REFAISKILL (CRefAISkill).</summary>
    AISkill = 0x39,
    /// <summary>TAB_REFTACTICS (CRefTactics).</summary>
    Tactics = 0x3A,
    /// <summary>TAB_REFNEST (CRefNest).</summary>
    Nest = 0x3B,
    /// <summary>_REFQUEST (CRefQuest).</summary>
    Quest = 0x3C,
    /// <summary>_REFGAME_WORLD (CRefGameWorld).</summary>
    GameWorld = 0x3D,
    /// <summary>_REFINSTANCE_WORLD_REGION (CRefInstanceWorldRegion).</summary>
    InstanceWorldRegion = 0x3E,
    /// <summary>_REFINSTANCE_WORLD_START_POS (CRefInstanceWorldStartPos).</summary>
    InstanceWorldStartPos = 0x3F,
    /// <summary>TAB_REFRANKING_TRADERACTIVITY (CRefRankingTraderActivity).</summary>
    RankingTraderActivity = 0x40,
    /// <summary>TAB_REFRANKING_TRADERCONTRIBUTION (CRefRankingTraderContribution).</summary>
    RankingTraderContribution = 0x41,
    /// <summary>TAB_REFRANKING_ROBBERACTIVITY (CRefRankingRobberActivity).</summary>
    RankingRobberActivity = 0x42,
    /// <summary>TAB_REFRANKING_ROBBERCONTRIBUTION (CRefRankingRobberContribution).</summary>
    RankingRobberContribution = 0x43,
    /// <summary>TAB_REFRANKING_HUNTERACTIVITY (CRefRankingHunterActivity).</summary>
    RankingHunterActivity = 0x44,
    /// <summary>TAB_REFRANKING_HUNTERCONTRIBUTION (CRefRankingHunterContribution).</summary>
    RankingHunterContribution = 0x45,
    /// <summary>_REFGACHACODE (CRefGachaCode).</summary>
    GachaCode = 0x46,
    /// <summary>_REFGACHAITEMSET (CRefGachaItemSet).</summary>
    GachaItemSet = 0x47,
    /// <summary>_REFSIEGEFORTRESS (CRefSiegeFortress).</summary>
    SiegeFortress = 0x48,
    /// <summary>_REFSIEGEFORTRESSGUARD (CRefSiegeFortressGuard).</summary>
    SiegeFortressGuard = 0x49,
    /// <summary>_REFSIEGEFORTRESSITEMFORGE (CRefSiegeFortressItemForge).</summary>
    SiegeFortressItemForge = 0x4A,
    /// <summary>_REFSIEGEFORTRESSBATTLERANK (CRefSiegeFortressBattleRank).</summary>
    SiegeFortressBattleRank = 0x4B,
    /// <summary>_REFSIEGESTRUCTUPGRADE (CRefSiegeStructUpgrade).</summary>
    SiegeStructUpgrade = 0x4C,
    /// <summary>_REFSIEGELVLSUMMONMONSTER (CRefSiegeLvlSummonMonster).</summary>
    SiegeLvlSummonMonster = 0x4D,
    /// <summary>_REFSIEGEFORTRESSREWARDS (CRefSiegeFortressRewards).</summary>
    SiegeFortressRewards = 0x4E,
    /// <summary>_REFSIEGEBLESSBUFF (CRefSiegeBlessBuff).</summary>
    SiegeBlessBuff = 0x4F,
    /// <summary>_REFSIEGEDUNGEON (CRefSiegeDungeon).</summary>
    SiegeDungeon = 0x50,
    /// <summary>_REFSIEGEQUEST (CRefSiegeQuest).</summary>
    SiegeQuest = 0x51,
    /// <summary>_REFSIEGEQUESTREWARD (CRefSiegeQuestReward).</summary>
    SiegeQuestReward = 0x52,
    /// <summary>_REFHWANLEVEL (CRefHWANLevel).</summary>
    HWANLevel = 0x53,
    /// <summary>_REFEVENT (CRefEvent).</summary>
    Event = 0x54,
    /// <summary>_RefRentItem (CRefRentItem).</summary>
    RentItem = 0x55,
    /// <summary>_REFMONSTER_ASSIGNEDITEMDROP (CRefMonster_AssignedItemDrop).</summary>
    Monster_AssignedItemDrop = 0x56,
    /// <summary>_REFCUSTOMIZINGRESERVEDITEMDROPFORMONSTER (CRefCustomizingReservedItemDropForMonster).</summary>
    CustomizingReservedItemDropForMonster = 0x57,
    /// <summary>_REFCHARDEFAULT_QUEST (CRefDefaultQuest).</summary>
    DefaultQuest = 0x58,
    /// <summary>_REFOPTIONALTELEPORT (CRefOptionalTeleport).</summary>
    OptionalTeleport = 0x59,
    /// <summary>_REFSHARDCONTENTCONFIG (CRefShardContentConfig).</summary>
    ShardContentConfig = 0x5A,
    /// <summary>_REFSHOPITEMSTOCKPERIOD (CRefShopItemStockPeriod).</summary>
    ShopItemStockPeriod = 0x5B,
    /// <summary>_REFGAMEWORLDNPC (CRefGameWorldNPC).</summary>
    GameWorldNPC = 0x5C,
    /// <summary>_REFOBJCHAREXTRASKILL (CRefObjCharExtraSkill).</summary>
    ObjCharExtraSkill = 0x5D,
    /// <summary>_REFGAME_WORLD_CONFIG (CRefGameWorldConfig).</summary>
    GameWorldConfig = 0x5E,
    /// <summary>_REFALCHEMYMERIT (CRefAlchemyMerit).</summary>
    AlchemyMerit = 0x5F,
    /// <summary>_RefServerEvent (CRefServerEvent).</summary>
    ServerEvent = 0x60,
    /// <summary>_RefServerEventReward (CRefServerEventReward).</summary>
    ServerEventReward = 0x61,
    /// <summary>_RefServerEventReward_ExpUPForPlayers (CRefServerEventReward_ExpUPForPlayers).</summary>
    ServerEventReward_ExpUPForPlayers = 0x62,
    /// <summary>_RefServerEventReward_SpawnMonster (CRefServerEventReward_SpawnMonster).</summary>
    ServerEventReward_SpawnMonster = 0x63,
    /// <summary>_RefQuestReward (CRefQuestReward).</summary>
    QuestReward = 0x64,
    /// <summary>_RefQuestRewardItems (CRefQuestRewardItems).</summary>
    QuestRewardItems = 0x65,
    /// <summary>_RefEventReward (CRefEventReward).</summary>
    EventReward = 0x66,
    /// <summary>_RefEventRewardItems (CRefEventRewardItems).</summary>
    EventRewardItems = 0x67,
    /// <summary>_RefCollectionBook_Theme (CRefCollectionBook_Theme).</summary>
    CollectionBook_Theme = 0x68,
    /// <summary>_RefCollectionBook_Item (CRefCollectionBook_Item).</summary>
    CollectionBook_Item = 0x69,
    /// <summary>_RefUIString_Mt (CRefUIString).</summary>
    UIString = 0x6A,
    /// <summary>_RefGameWorldBindTriggerCategory (CRefGameWorldBindTriggerCategory).</summary>
    GameWorldBindTriggerCategory = 0x6B,
    /// <summary>_RefTriggerCategory (CRefTriggerCategory).</summary>
    TriggerCategory = 0x6C,
    /// <summary>_RefTriggerCategoryBindTrigger (CRefTriggerCategoryBindTrigger).</summary>
    TriggerCategoryBindTrigger = 0x6D,
    /// <summary>_RefTrigger (CRefTrigger).</summary>
    Trigger = 0x6E,
    /// <summary>_RefTriggerVariable (CRefTriggerVariable).</summary>
    TriggerVariable = 0x6F,
    /// <summary>_RefTriggerBindEvent (CRefTriggerBindEvent).</summary>
    TriggerBindEvent = 0x70,
    /// <summary>_RefTriggerBindCondition (CRefTriggerBindCondition).</summary>
    TriggerBindCondition = 0x71,
    /// <summary>_RefTriggerBindAction (CRefTriggerBindAction).</summary>
    TriggerBindAction = 0x72,
    /// <summary>_RefTriggerCommon (CRefTriggerCommon).</summary>
    TriggerCommon = 0x73,
    /// <summary>_RefTriggerEvent (CRefTriggerEvent).</summary>
    TriggerEvent = 0x74,
    /// <summary>_RefTriggerCondition (CRefTriggerCondition).</summary>
    TriggerCondition = 0x75,
    /// <summary>_RefTriggerAction (CRefTriggerAction).</summary>
    TriggerAction = 0x76,
    /// <summary>_RefTriggerConditionParam (CRefTriggerConditionParam).</summary>
    TriggerConditionParam = 0x77,
    /// <summary>_RefTriggerActionParam (CRefTriggerActionParam).</summary>
    TriggerActionParam = 0x78,
    /// <summary>_RefGameWorldBindGameWorldGroup (CRefGameWorldBindGameWorldGroup).</summary>
    GameWorldBindGameWorldGroup = 0x79,
    /// <summary>_RefGameWorldGroup (CRefGameWorldGroup).</summary>
    GameWorldGroup = 0x7A,
    /// <summary>_RefGameWorldGroup_Config (CRefGameWorldGroup_Config).</summary>
    GameWorldGroup_Config = 0x7B,
}

/// <summary>
/// The table descriptions of the reference records (RefRecords.cpp): every one has flags
/// DBTABLE_04 and no declared column, so all columns of the table are described into group 1
/// in table order. The CDBRecStream records cut their strings to the column size - 4 bytes.
/// </summary>
public static class RefTables
{
    /// <summary>REF_TABLE_SLOT_COUNT: the slots of the reference table keeper.</summary>
    public const int SlotCount = 124;

    private static readonly DBRecordDescription?[] s_bySlot = Build();

    /// <summary>The description of a slot, null for the unused slot 0x24.</summary>
    public static DBRecordDescription? Get(RefTableSlot slot) => (uint)slot < SlotCount ? s_bySlot[(int)slot] : null;

    private static DBRecordDescription?[] Build()
    {
        DBRecordDescription?[] tables = new DBRecordDescription?[SlotCount];
        tables[(int)RefTableSlot.Level] = DBRecordDescription.Auto("_REFLEVEL", DBTableFlags.Flag04, false);
        tables[(int)RefTableSlot.Climate] = DBRecordDescription.Auto("_REFCLIMATE", DBTableFlags.Flag04, false);
        tables[(int)RefTableSlot.RegionBindAssocServer] = DBRecordDescription.Auto("_REFREGIONBINDASSOCSERVER", DBTableFlags.Flag04, false);
        tables[(int)RefTableSlot.Region] = DBRecordDescription.Auto("_REFREGION", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.SkillMastery] = DBRecordDescription.Auto("_REFSKILLMASTERY", DBTableFlags.Flag04, false);
        tables[(int)RefTableSlot.Skill] = DBRecordDescription.Auto("_REFSKILL", DBTableFlags.Flag04, false);
        tables[(int)RefTableSlot.GachaNpcMap] = DBRecordDescription.Auto("_REFGACHANPCMAP", DBTableFlags.Flag04, false);
        tables[(int)RefTableSlot.MagicOpt] = DBRecordDescription.Auto("_REFMAGICOPT", DBTableFlags.Flag04, false);
        tables[(int)RefTableSlot.MagicOptAssign] = DBRecordDescription.Auto("_REFMAGICOPTASSIGN", DBTableFlags.Flag04, false);
        tables[(int)RefTableSlot.MagicOptGroup] = DBRecordDescription.Auto("_REFMAGICOPTGROUP", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.SetItemGroup] = DBRecordDescription.Auto("_REFSETITEMGROUP", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.ObjCommon] = DBRecordDescription.Auto("_REFOBJCOMMON", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.ObjItem] = DBRecordDescription.Auto("_REFOBJITEM", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.ObjChar] = DBRecordDescription.Auto("_REFOBJCHAR", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.ObjStruct] = DBRecordDescription.Auto("_REFOBJSTRUCT", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.MagicOptByItemOptLevel] = DBRecordDescription.Auto("_REFMAGICOPTBYITEMOPTLEVEL", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.SkillByItemOptLevel] = DBRecordDescription.Auto("_REFSKILLBYITEMOPTLEVEL", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.AbilityByItemOptLevel] = DBRecordDescription.Auto("_REFABILITYBYITEMOPTLEVEL", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.Teleport] = DBRecordDescription.Auto("_REFTELEPORT", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.TeleLink] = DBRecordDescription.Auto("_REFTELELINK", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.EventZone] = DBRecordDescription.Auto("_REFEVENTZONE", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.MappingShopWithTab] = DBRecordDescription.Auto("_REFMAPPINGSHOPWITHTAB", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.ScrapOfPackageItem] = DBRecordDescription.Auto("_REFSCRAPOFPACKAGEITEM", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.PackageItem] = DBRecordDescription.Auto("_REFPACKAGEITEM", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.PricePolicyOfItem] = DBRecordDescription.Auto("_REFPRICEPOLICYOFITEM", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.AccessPermissionOfShop] = DBRecordDescription.Auto("_REFACCESSPERMISSIONOFSHOP", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.TreatItemOfShop] = DBRecordDescription.Auto("_REFTREATITEMOFSHOP", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.RewardPolicyToSellPackageItem] = DBRecordDescription.Auto("_REFREWARDPOLICYTOSELLPACKAGEITEM", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.RewardPolicyToBuyScrapItem] = DBRecordDescription.Auto("_REFREWARDPOLICYTOBUYSCRAPITEM", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.ConditionToBuyScrapItem] = DBRecordDescription.Auto("_REFCONDITIONTOBUYSCRAPITEM", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.RewardPolicyToSellScrapItem] = DBRecordDescription.Auto("_REFREWARDPOLICYTOSELLSCRAPITEM", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.ConditionToSellScrapItem] = DBRecordDescription.Auto("_REFCONDITIONTOSELLSCRAPITEM", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.ConditionToSellPackageItem] = DBRecordDescription.Auto("_REFCONDITIONTOSELLPACKAGEITEM", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.ShopGroup] = DBRecordDescription.Auto("_REFSHOPGROUP", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.MappingShopGroup] = DBRecordDescription.Auto("_REFMAPPINGSHOPGROUP", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.ShopTabGroup] = DBRecordDescription.Auto("_REFSHOPTABGROUP", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.ShopGoods] = DBRecordDescription.Auto("_REFSHOPGOODS", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.ShopTab] = DBRecordDescription.Auto("_REFSHOPTAB", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.Shop] = DBRecordDescription.Auto("_REFSHOP", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.DropGold] = DBRecordDescription.Auto("_REFDROPGOLD", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.DropOptLevelSel] = DBRecordDescription.Auto("_REFDROPOPTLVLSEL", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.DropClassSel_Equip] = DBRecordDescription.Auto("_REFDROPCLASSSEL_EQUIP", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.DropClassSel_RareEquip] = DBRecordDescription.Auto("_REFDROPCLASSSEL_RAREEQUIP", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.DropClassSel_Recover] = DBRecordDescription.Auto("_REFDROPCLASSSEL_RECOVER", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.DropClassSel_Cure] = DBRecordDescription.Auto("_REFDROPCLASSSEL_CURE", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.DropClassSel_Ammo] = DBRecordDescription.Auto("_REFDROPCLASSSEL_AMMO", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.DropClassSel_Scroll] = DBRecordDescription.Auto("_REFDROPCLASSSEL_SCROLL", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.DropClassSel_Reinforce] = DBRecordDescription.Auto("_REFDROPCLASSSEL_REINFORCE", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.DropClassSel_AlchemyTablet] = DBRecordDescription.Auto("_REFDROPCLASSSEL_ALCHEMY_TABLET", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.DropClassSel_AlchemyMagicStone] = DBRecordDescription.Auto("_REFDROPCLASSSEL_ALCHEMY_MAGICSTONE", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.DropClassSel_AlchemyATTRStone] = DBRecordDescription.Auto("_REFDROPCLASSSEL_ALCHEMY_ATTRSTONE", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.DropItemAssign] = DBRecordDescription.Auto("_REFDROPITEMASSIGN", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.DropItemGroup] = DBRecordDescription.Auto("_REFDROPITEMGROUP", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.Monster_AssignedItemRndDrop] = DBRecordDescription.Auto("_REFMONSTER_ASSIGNEDITEMRNDDROP", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.CharGenData] = DBRecordDescription.Auto("_REFCHARGEN", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.Hive] = DBRecordDescription.Auto("TAB_REFHIVE", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.AISkill] = DBRecordDescription.Auto("TAB_REFAISKILL", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.Tactics] = DBRecordDescription.Auto("TAB_REFTACTICS", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.Nest] = DBRecordDescription.Auto("TAB_REFNEST", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.Quest] = DBRecordDescription.Auto("_REFQUEST", DBTableFlags.Flag04, false);
        tables[(int)RefTableSlot.GameWorld] = DBRecordDescription.Auto("_REFGAME_WORLD", DBTableFlags.Flag04, false);
        tables[(int)RefTableSlot.InstanceWorldRegion] = DBRecordDescription.Auto("_REFINSTANCE_WORLD_REGION", DBTableFlags.Flag04, false);
        tables[(int)RefTableSlot.InstanceWorldStartPos] = DBRecordDescription.Auto("_REFINSTANCE_WORLD_START_POS", DBTableFlags.Flag04, false);
        tables[(int)RefTableSlot.RankingTraderActivity] = DBRecordDescription.Auto("TAB_REFRANKING_TRADERACTIVITY", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.RankingTraderContribution] = DBRecordDescription.Auto("TAB_REFRANKING_TRADERCONTRIBUTION", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.RankingRobberActivity] = DBRecordDescription.Auto("TAB_REFRANKING_ROBBERACTIVITY", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.RankingRobberContribution] = DBRecordDescription.Auto("TAB_REFRANKING_ROBBERCONTRIBUTION", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.RankingHunterActivity] = DBRecordDescription.Auto("TAB_REFRANKING_HUNTERACTIVITY", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.RankingHunterContribution] = DBRecordDescription.Auto("TAB_REFRANKING_HUNTERCONTRIBUTION", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.GachaCode] = DBRecordDescription.Auto("_REFGACHACODE", DBTableFlags.Flag04, false);
        tables[(int)RefTableSlot.GachaItemSet] = DBRecordDescription.Auto("_REFGACHAITEMSET", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.SiegeFortress] = DBRecordDescription.Auto("_REFSIEGEFORTRESS", DBTableFlags.Flag04, false);
        tables[(int)RefTableSlot.SiegeFortressGuard] = DBRecordDescription.Auto("_REFSIEGEFORTRESSGUARD", DBTableFlags.Flag04, false);
        tables[(int)RefTableSlot.SiegeFortressItemForge] = DBRecordDescription.Auto("_REFSIEGEFORTRESSITEMFORGE", DBTableFlags.Flag04, false);
        tables[(int)RefTableSlot.SiegeFortressBattleRank] = DBRecordDescription.Auto("_REFSIEGEFORTRESSBATTLERANK", DBTableFlags.Flag04, false);
        tables[(int)RefTableSlot.SiegeStructUpgrade] = DBRecordDescription.Auto("_REFSIEGESTRUCTUPGRADE", DBTableFlags.Flag04, false);
        tables[(int)RefTableSlot.SiegeLvlSummonMonster] = DBRecordDescription.Auto("_REFSIEGELVLSUMMONMONSTER", DBTableFlags.Flag04, false);
        tables[(int)RefTableSlot.SiegeFortressRewards] = DBRecordDescription.Auto("_REFSIEGEFORTRESSREWARDS", DBTableFlags.Flag04, false);
        tables[(int)RefTableSlot.SiegeBlessBuff] = DBRecordDescription.Auto("_REFSIEGEBLESSBUFF", DBTableFlags.Flag04, false);
        tables[(int)RefTableSlot.SiegeDungeon] = DBRecordDescription.Auto("_REFSIEGEDUNGEON", DBTableFlags.Flag04, false);
        tables[(int)RefTableSlot.SiegeQuest] = DBRecordDescription.Auto("_REFSIEGEQUEST", DBTableFlags.Flag04, false);
        tables[(int)RefTableSlot.SiegeQuestReward] = DBRecordDescription.Auto("_REFSIEGEQUESTREWARD", DBTableFlags.Flag04, false);
        tables[(int)RefTableSlot.HWANLevel] = DBRecordDescription.Auto("_REFHWANLEVEL", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.Event] = DBRecordDescription.Auto("_REFEVENT", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.RentItem] = DBRecordDescription.Auto("_RefRentItem", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.Monster_AssignedItemDrop] = DBRecordDescription.Auto("_REFMONSTER_ASSIGNEDITEMDROP", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.CustomizingReservedItemDropForMonster] = DBRecordDescription.Auto("_REFCUSTOMIZINGRESERVEDITEMDROPFORMONSTER", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.DefaultQuest] = DBRecordDescription.Auto("_REFCHARDEFAULT_QUEST", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.OptionalTeleport] = DBRecordDescription.Auto("_REFOPTIONALTELEPORT", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.ShardContentConfig] = DBRecordDescription.Auto("_REFSHARDCONTENTCONFIG", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.ShopItemStockPeriod] = DBRecordDescription.Auto("_REFSHOPITEMSTOCKPERIOD", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.GameWorldNPC] = DBRecordDescription.Auto("_REFGAMEWORLDNPC", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.ObjCharExtraSkill] = DBRecordDescription.Auto("_REFOBJCHAREXTRASKILL", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.GameWorldConfig] = DBRecordDescription.Auto("_REFGAME_WORLD_CONFIG", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.AlchemyMerit] = DBRecordDescription.Auto("_REFALCHEMYMERIT", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.ServerEvent] = DBRecordDescription.Auto("_RefServerEvent", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.ServerEventReward] = DBRecordDescription.Auto("_RefServerEventReward", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.ServerEventReward_ExpUPForPlayers] = DBRecordDescription.Auto("_RefServerEventReward_ExpUPForPlayers", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.ServerEventReward_SpawnMonster] = DBRecordDescription.Auto("_RefServerEventReward_SpawnMonster", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.QuestReward] = DBRecordDescription.Auto("_RefQuestReward", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.QuestRewardItems] = DBRecordDescription.Auto("_RefQuestRewardItems", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.EventReward] = DBRecordDescription.Auto("_RefEventReward", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.EventRewardItems] = DBRecordDescription.Auto("_RefEventRewardItems", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.CollectionBook_Theme] = DBRecordDescription.Auto("_RefCollectionBook_Theme", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.CollectionBook_Item] = DBRecordDescription.Auto("_RefCollectionBook_Item", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.UIString] = DBRecordDescription.Auto("_RefUIString_Mt", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.GameWorldBindTriggerCategory] = DBRecordDescription.Auto("_RefGameWorldBindTriggerCategory", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.TriggerCategory] = DBRecordDescription.Auto("_RefTriggerCategory", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.TriggerCategoryBindTrigger] = DBRecordDescription.Auto("_RefTriggerCategoryBindTrigger", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.Trigger] = DBRecordDescription.Auto("_RefTrigger", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.TriggerVariable] = DBRecordDescription.Auto("_RefTriggerVariable", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.TriggerBindEvent] = DBRecordDescription.Auto("_RefTriggerBindEvent", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.TriggerBindCondition] = DBRecordDescription.Auto("_RefTriggerBindCondition", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.TriggerBindAction] = DBRecordDescription.Auto("_RefTriggerBindAction", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.TriggerCommon] = DBRecordDescription.Auto("_RefTriggerCommon", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.TriggerEvent] = DBRecordDescription.Auto("_RefTriggerEvent", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.TriggerCondition] = DBRecordDescription.Auto("_RefTriggerCondition", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.TriggerAction] = DBRecordDescription.Auto("_RefTriggerAction", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.TriggerConditionParam] = DBRecordDescription.Auto("_RefTriggerConditionParam", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.TriggerActionParam] = DBRecordDescription.Auto("_RefTriggerActionParam", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.GameWorldBindGameWorldGroup] = DBRecordDescription.Auto("_RefGameWorldBindGameWorldGroup", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.GameWorldGroup] = DBRecordDescription.Auto("_RefGameWorldGroup", DBTableFlags.Flag04, true);
        tables[(int)RefTableSlot.GameWorldGroup_Config] = DBRecordDescription.Auto("_RefGameWorldGroup_Config", DBTableFlags.Flag04, true);
        return tables;
    }
}
