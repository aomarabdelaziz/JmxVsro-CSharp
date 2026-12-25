using JmxVsro.BSLib.DB;

namespace JmxVsro.ServerCommon.Db;

/// <summary>One table of a registration list of ShardDB.cpp (SHARD_TABLE: record class, slot, bMT, bDescribe).</summary>
public sealed record ShardTableDef(DBRecordDescription Description, int Slot, bool MultiThreaded, bool Describe);

/// <summary>
/// The registration lists of CShardDB (ShardDB.cpp), in the original order: the climate table, the
/// reference tables of mode 2 (the game server) and mode 1 (the shard manager), the common and
/// per-mode instance tables and the mode-1 log tables.
/// </summary>
public static partial class ShardTableLists
{
    private static ShardTableDef Ref(RefTableSlot slot) => new(RefTables.Get(slot)!, (int)slot, false, true);

    /// <summary>s_aRefClimate: RegisterRefTables, always first.</summary>
    public static readonly ShardTableDef[] RefClimate = [Ref(RefTableSlot.Climate)];

    /// <summary>s_aRefAll: RegisterRefTables in mode 2 (the game server): every _Ref table.</summary>
    public static readonly ShardTableDef[] RefAll =
    [
        Ref(RefTableSlot.Level),                                  // 0x532e60
        Ref(RefTableSlot.RegionBindAssocServer),                  // 0x533060
        Ref(RefTableSlot.Region),                                 // 0x533240
        Ref(RefTableSlot.Skill),                                  // 0x533440
        Ref(RefTableSlot.SkillMastery),                           // 0x533620
        Ref(RefTableSlot.ObjCommon),                              // 0x533800
        Ref(RefTableSlot.ObjItem),                                // 0x533a00
        Ref(RefTableSlot.ObjChar),                                // 0x533c00
        Ref(RefTableSlot.ObjStruct),                              // 0x533e00
        Ref(RefTableSlot.MagicOpt),                               // 0x534000
        Ref(RefTableSlot.MagicOptAssign),                         // 0x5341e0
        Ref(RefTableSlot.Teleport),                               // 0x5343c0
        Ref(RefTableSlot.TeleLink),                               // 0x5345c0
        Ref(RefTableSlot.EventZone),                              // 0x5347c0
        Ref(RefTableSlot.MappingShopWithTab),                     // 0x5349c0
        Ref(RefTableSlot.ScrapOfPackageItem),                     // 0x534bc0
        Ref(RefTableSlot.PackageItem),                            // 0x534dc0
        Ref(RefTableSlot.PricePolicyOfItem),                      // 0x534fc0
        Ref(RefTableSlot.AccessPermissionOfShop),                 // 0x5351c0
        Ref(RefTableSlot.TreatItemOfShop),                        // 0x5353c0
        Ref(RefTableSlot.RewardPolicyToSellPackageItem),          // 0x5355c0
        Ref(RefTableSlot.RewardPolicyToBuyScrapItem),             // 0x5357c0
        Ref(RefTableSlot.ConditionToSellPackageItem),             // 0x5359c0
        Ref(RefTableSlot.RewardPolicyToSellScrapItem),            // 0x535bc0
        Ref(RefTableSlot.ConditionToSellScrapItem),               // 0x535dc0
        Ref(RefTableSlot.ConditionToBuyScrapItem),                // 0x535fc0
        Ref(RefTableSlot.ShopGroup),                              // 0x5361c0
        Ref(RefTableSlot.MappingShopGroup),                       // 0x5363c0
        Ref(RefTableSlot.ShopTabGroup),                           // 0x5365c0
        Ref(RefTableSlot.ShopGoods),                              // 0x5367c0
        Ref(RefTableSlot.ShopTab),                                // 0x5369c0
        Ref(RefTableSlot.Shop),                                   // 0x536bc0
        Ref(RefTableSlot.DropGold),                               // 0x536dc0
        Ref(RefTableSlot.DropOptLevelSel),                        // 0x536fc0
        Ref(RefTableSlot.DropClassSel_Equip),                     // 0x5371c0
        Ref(RefTableSlot.DropClassSel_RareEquip),                 // 0x5373c0
        Ref(RefTableSlot.DropClassSel_Recover),                   // 0x5375c0
        Ref(RefTableSlot.DropClassSel_Cure),                      // 0x5377c0
        Ref(RefTableSlot.DropClassSel_Ammo),                      // 0x5379c0
        Ref(RefTableSlot.DropClassSel_Scroll),                    // 0x537bc0
        Ref(RefTableSlot.DropClassSel_Reinforce),                 // 0x537dc0
        Ref(RefTableSlot.DropClassSel_AlchemyTablet),             // 0x537fc0
        Ref(RefTableSlot.DropClassSel_AlchemyMagicStone),         // 0x5381c0
        Ref(RefTableSlot.DropClassSel_AlchemyATTRStone),          // 0x5383c0
        Ref(RefTableSlot.DropItemAssign),                         // 0x5385c0
        Ref(RefTableSlot.CharGenData),                            // 0x5387c0
        Ref(RefTableSlot.Hive),                                   // 0x5389c0
        Ref(RefTableSlot.Tactics),                                // 0x538bc0
        Ref(RefTableSlot.Nest),                                   // 0x538dc0
        Ref(RefTableSlot.AISkill),                                // 0x538fc0
        Ref(RefTableSlot.Quest),                                  // 0x5391c0
        Ref(RefTableSlot.GameWorld),                              // 0x5393a0
        Ref(RefTableSlot.InstanceWorldRegion),                    // 0x539580
        Ref(RefTableSlot.InstanceWorldStartPos),                  // 0x539790
        Ref(RefTableSlot.RankingTraderActivity),                  // 0x5399a0
        Ref(RefTableSlot.RankingRobberActivity),                  // 0x539ba0
        Ref(RefTableSlot.RankingHunterActivity),                  // 0x539da0
        Ref(RefTableSlot.RankingTraderContribution),              // 0x539fa0
        Ref(RefTableSlot.RankingRobberContribution),              // 0x53a1a0
        Ref(RefTableSlot.RankingHunterContribution),              // 0x53a3a0
        Ref(RefTableSlot.GachaCode),                              // 0x53a5a0
        Ref(RefTableSlot.GachaItemSet),                           // 0x53a780
        Ref(RefTableSlot.GachaNpcMap),                            // 0x53a980
        Ref(RefTableSlot.SiegeFortress),                          // 0x53ab80
        Ref(RefTableSlot.SiegeFortressGuard),                     // 0x53ad60
        Ref(RefTableSlot.SiegeFortressItemForge),                 // 0x53af70
        Ref(RefTableSlot.SiegeFortressBattleRank),                // 0x53b180
        Ref(RefTableSlot.SiegeStructUpgrade),                     // 0x53b360
        Ref(RefTableSlot.SiegeLvlSummonMonster),                  // 0x53b540
        Ref(RefTableSlot.SiegeFortressRewards),                   // 0x53b750
        Ref(RefTableSlot.SiegeBlessBuff),                         // 0x53b960
        Ref(RefTableSlot.SiegeDungeon),                           // 0x53bb70
        Ref(RefTableSlot.SiegeQuest),                             // 0x53bd80
        Ref(RefTableSlot.SiegeQuestReward),                       // 0x53bf60
        Ref(RefTableSlot.HWANLevel),                              // 0x53c170
        Ref(RefTableSlot.Event),                                  // 0x53c370
        Ref(RefTableSlot.Monster_AssignedItemDrop),               // 0x53c570
        Ref(RefTableSlot.CustomizingReservedItemDropForMonster),  // 0x53c770
        Ref(RefTableSlot.MagicOptGroup),                          // 0x53c970
        Ref(RefTableSlot.DropItemGroup),                          // 0x53cb70
        Ref(RefTableSlot.Monster_AssignedItemRndDrop),            // 0x53cd70
        Ref(RefTableSlot.DefaultQuest),                           // 0x53cf70
        Ref(RefTableSlot.SkillByItemOptLevel),                    // 0x53d170
        Ref(RefTableSlot.MagicOptByItemOptLevel),                 // 0x53d370
        Ref(RefTableSlot.AbilityByItemOptLevel),                  // 0x53d570
        Ref(RefTableSlot.OptionalTeleport),                       // 0x53d770
        Ref(RefTableSlot.ShardContentConfig),                     // 0x53d950
        Ref(RefTableSlot.SetItemGroup),                           // 0x53db30
        Ref(RefTableSlot.ShopItemStockPeriod),                    // 0x53dd30
        Ref(RefTableSlot.GameWorldNPC),                           // 0x53df30
        Ref(RefTableSlot.ObjCharExtraSkill),                      // 0x53e130
        Ref(RefTableSlot.GameWorldConfig),                        // 0x53e330
        Ref(RefTableSlot.AlchemyMerit),                           // 0x53e530
        Ref(RefTableSlot.ServerEvent),                            // 0x53e730
        Ref(RefTableSlot.ServerEventReward),                      // 0x53e930
        Ref(RefTableSlot.ServerEventReward_ExpUPForPlayers),      // 0x53eb30
        Ref(RefTableSlot.ServerEventReward_SpawnMonster),         // 0x53ed30
        Ref(RefTableSlot.RentItem),                               // 0x53ef30
        Ref(RefTableSlot.QuestReward),                            // 0x53f130
        Ref(RefTableSlot.QuestRewardItems),                       // 0x53f330
        Ref(RefTableSlot.EventReward),                            // 0x53f530
        Ref(RefTableSlot.EventRewardItems),                       // 0x53f730
        Ref(RefTableSlot.CollectionBook_Theme),                   // 0x53f930
        Ref(RefTableSlot.CollectionBook_Item),                    // 0x53fb30
        Ref(RefTableSlot.UIString),                               // 0x53fd30
        Ref(RefTableSlot.GameWorldBindTriggerCategory),           // 0x53ff10
        Ref(RefTableSlot.TriggerCategory),                        // 0x540110
        Ref(RefTableSlot.TriggerCategoryBindTrigger),             // 0x5402f0
        Ref(RefTableSlot.Trigger),                                // 0x5404f0
        Ref(RefTableSlot.TriggerVariable),                        // 0x5406d0
        Ref(RefTableSlot.TriggerBindEvent),                       // 0x5408b0
        Ref(RefTableSlot.TriggerBindCondition),                   // 0x540ab0
        Ref(RefTableSlot.TriggerBindAction),                      // 0x540cb0
        Ref(RefTableSlot.TriggerCommon),                          // 0x540eb0
        Ref(RefTableSlot.TriggerEvent),                           // 0x541090
        Ref(RefTableSlot.TriggerCondition),                       // 0x541290
        Ref(RefTableSlot.TriggerAction),                          // 0x541470
        Ref(RefTableSlot.TriggerConditionParam),                  // 0x541650
        Ref(RefTableSlot.TriggerActionParam),                     // 0x541830
        Ref(RefTableSlot.GameWorldBindGameWorldGroup),            // 0x541a10
        Ref(RefTableSlot.GameWorldGroup),                         // 0x541c10
        Ref(RefTableSlot.GameWorldGroup_Config),                  // 0x541df0
    ];

    /// <summary>s_aRefMode1: RegisterRefTables in mode 1 (the mode Connect sets).</summary>
    public static readonly ShardTableDef[] RefMode1 =
    [
        Ref(RefTableSlot.RegionBindAssocServer),                 // 0x533060
        Ref(RefTableSlot.Region),                                // 0x533240
        Ref(RefTableSlot.Skill),                                 // 0x533440
        Ref(RefTableSlot.SkillMastery),                          // 0x533620
        Ref(RefTableSlot.ObjCommon),                             // 0x533800
        Ref(RefTableSlot.ObjItem),                               // 0x533a00
        Ref(RefTableSlot.ObjChar),                               // 0x533c00
        Ref(RefTableSlot.ObjStruct),                             // 0x533e00
        Ref(RefTableSlot.MagicOpt),                              // 0x534000
        Ref(RefTableSlot.Teleport),                              // 0x5343c0
        Ref(RefTableSlot.TeleLink),                              // 0x5345c0
        Ref(RefTableSlot.CharGenData),                           // 0x5387c0
        Ref(RefTableSlot.Quest),                                 // 0x5391c0
        Ref(RefTableSlot.GameWorld),                             // 0x5393a0
        Ref(RefTableSlot.InstanceWorldRegion),                   // 0x539580
        Ref(RefTableSlot.InstanceWorldStartPos),                 // 0x539790
        Ref(RefTableSlot.SiegeFortress),                         // 0x53ab80
        Ref(RefTableSlot.Event),                                 // 0x53c370
        Ref(RefTableSlot.Monster_AssignedItemDrop),              // 0x53c570
        Ref(RefTableSlot.CustomizingReservedItemDropForMonster), // 0x53c770
        Ref(RefTableSlot.GameWorldConfig),                       // 0x53e330
        Ref(RefTableSlot.ServerEvent),                           // 0x53e730
        Ref(RefTableSlot.ServerEventReward),                     // 0x53e930
        Ref(RefTableSlot.ServerEventReward_ExpUPForPlayers),     // 0x53eb30
        Ref(RefTableSlot.ServerEventReward_SpawnMonster),        // 0x53ed30
        Ref(RefTableSlot.RentItem),                              // 0x53ef30
    ];
}
