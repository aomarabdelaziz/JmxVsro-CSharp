using OpenVSRO.BSLib.DB;

namespace OpenVSRO.ServerCommon.Db;

/// <summary>One table of a registration list of ShardDB.cpp (SHARD_TABLE: record class, slot, bMT, bDescribe).</summary>
public sealed record ShardTableDef(DBRecordDescription Description, int Slot, bool MultiThreaded, bool Describe);

/// <summary>
/// The registration lists of CShardDB (ShardDB.cpp) the shard manager uses, in the original order:
/// the climate table, the mode-1 reference tables, the common and mode-1 instance tables and the
/// mode-1 log tables.
/// </summary>
public static partial class ShardTableLists
{
    private static ShardTableDef Ref(RefTableSlot slot) => new(RefTables.Get(slot)!, (int)slot, false, true);

    /// <summary>s_aRefClimate: RegisterRefTables, always first.</summary>
    public static readonly ShardTableDef[] RefClimate = [Ref(RefTableSlot.Climate)];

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
