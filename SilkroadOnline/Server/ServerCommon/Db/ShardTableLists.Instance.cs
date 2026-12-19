using OpenVSRO.ServerCommon.Records;

namespace OpenVSRO.ServerCommon.Db;

// The instance and log table lists of RegisterInstanceTables (ShardDB.cpp), in the original order
// with the original slots and flags (bMT TRUE, bDescribe TRUE for every one of them).
public static partial class ShardTableLists
{
    /// <summary>s_aInstanceCommon: RegisterInstanceTables, every mode (31 tables).</summary>
    public static readonly ShardTableDef[] InstanceCommon =
    [
        new(InstanceUser.Table, (int)ShardTableSlot.User, true, true),                                           // 0x541fd0
        new(InstancePC.Table, (int)ShardTableSlot.PC, true, true),                                               // 0x5421d0
        new(InstanceInventory.Table, (int)ShardTableSlot.Inventory, true, true),                                 // 0x5423b0
        new(InstanceItem.Table, (int)ShardTableSlot.Item, true, true),                                           // 0x5425b0
        new(InstanceCOS.Table, (int)ShardTableSlot.COS, true, true),                                              // 0x542790
        new(InstanceGuild.Table, (int)ShardTableSlot.Guild, true, true),                                         // 0x542970
        new(InstanceGPHistory.Table, (int)ShardTableSlot.GPHistory, true, true),                                 // 0x542b50
        new(InstanceGuildMember.Table, (int)ShardTableSlot.GuildMember, true, true),                             // 0x542d30
        new(InstanceAlliedClan.Table, (int)ShardTableSlot.AlliedClan, true, true),                               // 0x542f10
        new(InstanceGuildWar.Table, (int)ShardTableSlot.GuildWar, true, true),                                   // 0x543110
        new(InstanceSkill.Table, (int)ShardTableSlot.Skill, true, true),                                         // 0x543310
        new(InstanceSkillMastery.Table, (int)ShardTableSlot.SkillMastery, true, true),                           // 0x543510
        new(InstanceChest.Table, (int)ShardTableSlot.Chest, true, true),                                          // 0x543710
        new(InstanceFriend.Table, (int)ShardTableSlot.Friend, true, true),                                       // 0x543910
        new(InstanceMemo.Table, (int)ShardTableSlot.Memo, true, true),                                           // 0x543af0
        new(InstanceQuest.Table, (int)ShardTableSlot.Quest, true, true),                                         // 0x543cd0
        new(InstanceInvCOS.Table, (int)ShardTableSlot.InvCOS, true, true),                                       // 0x543ed0
        new(InstanceGuildChest.Table, (int)ShardTableSlot.GuildChest, true, true),                               // 0x5440d0
        new(CharInstanceGameWorldData.Table, (int)ShardTableSlot.CharInstanceGameWorldData, true, true),         // 0x5442e0
        new(InstanceCharTrijob.Table, (int)ShardTableSlot.CharTrijob, true, true),                                // 0x5444e0
        new(InstanceTrainingCamp.Table, (int)ShardTableSlot.TrainingCamp, true, true),                           // 0x5446e0
        new(InstanceTrainingCampMember.Table, (int)ShardTableSlot.TrainingCampMember, true, true),               // 0x5448c0
        new(InstanceTrainingCampBuffStatus.Table, (int)ShardTableSlot.TrainingCampBuffStatus, true, true),       // 0x544aa0
        new(InstanceSiegeFortress.Table, (int)ShardTableSlot.SiegeFortress, true, true),                         // 0x544ca0
        new(InstanceSiegeFortressRequest.Table, (int)ShardTableSlot.SiegeFortressRequest, true, true),           // 0x544e80
        new(InstanceSiegeFortressStruct.Table, (int)ShardTableSlot.SiegeFortressStruct, true, true),             // 0x545090
        new(InstanceInventoryForAvatar.Table, (int)ShardTableSlot.InventoryForAvatar, true, true),               // 0x545290
        new(InstanceInventoryForLinkedStorage.Table, (int)ShardTableSlot.InventoryForLinkedStorage, true, true), // 0x5454a0
        new(InstanceBindingOptionWithItem.Table, (int)ShardTableSlot.BindingOptionWithItem, true, true),         // 0x5456b0
        new(InstanceRentItemInfo.Table, (int)ShardTableSlot.RentItemInfo, true, true),                           // 0x5458c0
        new(InstanceOpenMarket.Table, (int)ShardTableSlot.OpenMarket, true, true),                               // 0x545ad0
    ];

    /// <summary>s_aInstanceMode1: RegisterInstanceTables, mode 1.</summary>
    public static readonly ShardTableDef[] InstanceMode1 =
    [
        new(InstanceDeletedChar.Table, (int)ShardTableSlot.DeletedChar, true, true),                             // 0x548710
        new(InstanceAssociatedReputation.Table, (int)ShardTableSlot.AssociatedReputation, true, true),           // 0x548910
        new(InstanceServerEvent.Table, (int)ShardTableSlot.ServerEvent, true, true),                             // 0x5480e0
        new(InstanceServerEventReward.Table, (int)ShardTableSlot.ServerEventReward, true, true),                 // 0x5482f0
        new(InstanceCollectionBook.Table, (int)ShardTableSlot.CollectionBook, true, true),                        // 0x548500
    ];

    /// <summary>s_aLogMode1: the log tables (mode 1 only).</summary>
    public static readonly ShardTableDef[] LogMode1 =
    [
        new(InstanceLogChar.Table, (int)ShardLogTableSlot.LogChar, true, true),                                  // 0x548af0
        new(InstanceLogItem.Table, (int)ShardLogTableSlot.LogItem, true, true),                                  // 0x548cc0
        new(InstanceLogSiegeFortress.Table, (int)ShardLogTableSlot.LogSiegeFortress, true, true),                // 0x548ea0
        new(InstanceLogServerEvent.Table, (int)ShardLogTableSlot.LogServerEvent, true, true),                    // 0x549080
        new(InstanceLogSchedule.Table, (int)ShardLogTableSlot.LogSchedule, true, true),                          // 0x549260
    ];
}
