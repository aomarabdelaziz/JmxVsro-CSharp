using OpenVSRO.BSLib.DB;

namespace OpenVSRO.ServerCommon.Records;

/// <summary>
/// _INVENTORY (CInstanceInventory: ctor 0x52f6f0, dtor 0x52f750, slots 2 / 3 0x523750 / 0x523770,
/// table description 0x634170). Flags 0x4.
/// </summary>
public sealed class InstanceInventory : InstanceSlot
{
    /// <summary>The table description: Slot (group 2).</summary>
    public static readonly DBRecordDescription Table = new("_INVENTORY", DBTableFlags.Flag04, () => new InstanceInventory(),
        [DBColumnDef.Byte("Slot", 2)]);

    /// <summary>An empty record.</summary>
    public InstanceInventory()
        : base(Table)
    {
    }
}

/// <summary>
/// _INVENTORYFORAVATAR (CInstanceInventoryForAvatar: ctor 0x530a20, dtor 0x530a80, slots 2 / 3
/// 0x523790 / 0x5237b0, table description 0x6344e0). Flags 0x4.
/// </summary>
public sealed class InstanceInventoryForAvatar : InstanceSlot
{
    /// <summary>The table description: Slot (group 2).</summary>
    public static readonly DBRecordDescription Table = new("_INVENTORYFORAVATAR", DBTableFlags.Flag04, () => new InstanceInventoryForAvatar(),
        [DBColumnDef.Byte("Slot", 2)]);

    /// <summary>An empty record.</summary>
    public InstanceInventoryForAvatar()
        : base(Table)
    {
    }
}

/// <summary>
/// _INVENTORYFORLINKEDSTORAGE (CInstanceInventoryForLinkedStorage: ctor 0x530ad0, dtor 0x530b30,
/// slots 2 / 3 0x5237d0 / 0x5237f0, table description 0x634850). Flags 0x4.
/// </summary>
public sealed class InstanceInventoryForLinkedStorage : InstanceSlot
{
    /// <summary>The table description: Slot (group 2).</summary>
    public static readonly DBRecordDescription Table = new("_INVENTORYFORLINKEDSTORAGE", DBTableFlags.Flag04,
        () => new InstanceInventoryForLinkedStorage(), [DBColumnDef.Byte("Slot", 2)]);

    /// <summary>An empty record.</summary>
    public InstanceInventoryForLinkedStorage()
        : base(Table)
    {
    }
}

/// <summary>
/// _CHEST (CInstanceChest: ctor 0x52ffd0, dtor 0x530030, slots 2 / 3 0x523800 / 0x523820, table
/// description 0x634bc0). Flags 0x4.
/// </summary>
public sealed class InstanceChest : InstanceSlot
{
    /// <summary>The table description: Slot (group 2).</summary>
    public static readonly DBRecordDescription Table = new("_CHEST", DBTableFlags.Flag04, () => new InstanceChest(),
        [DBColumnDef.Byte("Slot", 2)]);

    /// <summary>An empty record.</summary>
    public InstanceChest()
        : base(Table)
    {
    }
}

/// <summary>
/// _INVCOS (CInstanceInvCOS: ctor 0x530340, dtor 0x5303a0, slots 2 / 3 0x523830 / 0x523850, table
/// description 0x634f30). Flags 0x4.
/// </summary>
public sealed class InstanceInvCOS : InstanceSlot
{
    /// <summary>The table description: Slot (group 2).</summary>
    public static readonly DBRecordDescription Table = new("_INVCOS", DBTableFlags.Flag04, () => new InstanceInvCOS(),
        [DBColumnDef.Byte("Slot", 2)]);

    /// <summary>An empty record.</summary>
    public InstanceInvCOS()
        : base(Table)
    {
    }
}

/// <summary>
/// _GUILDCHEST (CInstanceGuildChest: ctor 0x5303f0, dtor 0x530450, slots 2 / 3 0x5245c0 / 0x5245e0,
/// table description 0x6401f0). Flags 0x4.
/// </summary>
public sealed class InstanceGuildChest : InstanceSlot
{
    /// <summary>The table description: Slot (group 2).</summary>
    public static readonly DBRecordDescription Table = new("_GUILDCHEST", DBTableFlags.Flag04, () => new InstanceGuildChest(),
        [DBColumnDef.Byte("Slot", 2)]);

    /// <summary>An empty record.</summary>
    public InstanceGuildChest()
        : base(Table)
    {
    }
}
