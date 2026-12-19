using OpenVSRO.BSLib.DB;
using OpenVSRO.ServerCommon.Db;
using OpenVSRO.ServerCommon.Records;
using OpenVSRO.ShardManager.Maintenance;
using OpenVSRO.ShardManager.Util;

namespace OpenVSRO.ShardManager.Characters;

/// <summary>
/// A character of a user with its DB records (CCharacter, Character.cpp; 0x68 bytes): the _Char
/// row, the _CharInstanceWorldData rows, the lobby inventory and avatar items and the binding
/// options of the items. The records belong to the tables of the shard DB.
/// </summary>
public sealed class Character(ShardServices services)
{
    private const int MaxLobbyInventory = 9;
    private const int MaxLobbyAvatar = 5;

    /// <summary>+04 the _Char row (table 1).</summary>
    public InstancePC? Record { get; private set; }
    /// <summary>+08 the _CharInstanceWorldData rows (table 0x1A).</summary>
    public List<CharInstanceGameWorldData> WorldData { get; } = [];
    /// <summary>+18 the activated world position (IsActivated 1), null without one.</summary>
    public CharInstanceGameWorldData? WorldPos { get; private set; }
    /// <summary>+1C at most 9 items (the inventory slots 0..8).</summary>
    public List<InstanceItem> Inventory { get; } = [];
    /// <summary>+28 at most 5 items (the avatar slots 0..4).</summary>
    public List<InstanceItem> Avatar { get; } = [];
    /// <summary>+34 the deletion time; null when not deleted.</summary>
    public DateTime? DeleteTime { get; private set; }
    /// <summary>+5C the binding options of type 2 by item ID64 (table 0x33).</summary>
    public Dictionary<long, InstanceBindingOptionWithItem> BindingOptions { get; } = [];

    /// <summary>CharSlot_GetNameCStr_429390.</summary>
    public string Name => Record?.CharName16 ?? string.Empty;
    /// <summary>The CharID of the record.</summary>
    public uint CharID => (uint)(Record?.CharID ?? 0);
    /// <summary>The deleted flag of the record.</summary>
    public bool IsDeleted => Record is { Deleted: not 0 };

    private ShardDb Db => services.Db;

    /// <summary>CCharacter::ReleaseDBRecords (0x42af90): every record back to its table (the world position record is only dropped).</summary>
    public void ReleaseDBRecords()
    {
        if (Record != null)
        {
            Db.GetTable(ShardTableSlot.PC)?.FreeRecord(Record);
            Record = null;
        }
        if (WorldData.Count != 0)
        {
            DBTable? table = Db.GetTable(ShardTableSlot.CharInstanceGameWorldData);
            if (table == null)
                Diagnostics.AssertFail("CCharacter::ReleaseDBRecords: world table");
            else
                table.FreeRecords(WorldData);
            WorldData.Clear();
        }
        WorldPos = null;
        FreeItems(Inventory);
        FreeItems(Avatar);
        if (BindingOptions.Count != 0)
        {
            DBTable? table = Db.GetTable(ShardTableSlot.BindingOptionWithItem);
            if (table != null)
            {
                foreach (InstanceBindingOptionWithItem option in BindingOptions.Values)
                    table.FreeRecord(option);
            }
            else
            {
                Diagnostics.AssertFail("CCharacter::ReleaseDBRecords: binding option table");
            }
            BindingOptions.Clear();
        }
    }

    private void FreeItems(List<InstanceItem> items)
    {
        if (items.Count == 0)
            return;
        DBTable? table = Db.GetTable(ShardTableSlot.Item);
        if (table != null)
            table.FreeRecords(items);
        else
            Diagnostics.AssertFail("CCharacter::ReleaseDBRecords: item table");
        items.Clear();
    }

    /// <summary>
    /// CCharacter::SetDeleteState (0x4293b0): the deleted flag (stored without marking an update
    /// group); 1 stamps the deletion time, anything else clears it.
    /// </summary>
    public void SetDeleteState(byte byState)
    {
        if (Record == null)
            return;
        ulong dirty = Record.Dirty;
        Record.Deleted = byState;
        Record.Dirty = dirty;
        DeleteTime = byState == 1 ? DateTime.Now : null;
    }

    /// <summary>
    /// CCharacter::DBLoad (0x42b270): the _Char row of the CharID, its _CharInstanceWorldData
    /// rows (the activated one is also the world position), the lobby inventories and, for a
    /// deleted character, the deletion time of its _DeletedChar row. False when a query fails or
    /// the deleted character has no _DeletedChar row (the records loaded so far stay bound).
    /// </summary>
    public bool DBLoad(uint dwCharID)
    {
        if (Record != null)
            Diagnostics.AssertFail("CCharacter::DBLoad: record bound");
        DBTable? pcTable = Db.GetTable(ShardTableSlot.PC);
        List<InstancePC> pcs = [];
        if (pcTable == null || pcTable.SelectByKey(1, pcs, 1, (int)dwCharID) == 0 || pcs.Count == 0)
            return false;
        if (pcs.Count != 1)
            Diagnostics.AssertFail("CCharacter::DBLoad: one row");
        Record = pcs[0];
        Record.ResolveRefObj(services.RefData);

        DBTable? worldTable = Db.GetTable(ShardTableSlot.CharInstanceGameWorldData);
        List<CharInstanceGameWorldData> rows = [];
        if (worldTable == null || worldTable.SelectWhere($"WHERE CharID = {(int)dwCharID}", 1, rows, 0) == 0)
        {
            Diagnostics.AssertFail("CCharacter::DBLoad: world data");
            return false;
        }
        foreach (CharInstanceGameWorldData row in rows)
        {
            if (row.IsActivated == 1)
            {
                if (WorldPos != null)
                    Diagnostics.AssertFail("CCharacter::DBLoad: two activated worlds");
                WorldPos = row;
            }
            WorldData.Add(row);
        }

        if (!SelectInventory() || !SelectInventoryForAvatar())
            return false;
        if (Record.Deleted != 0)
        {
            DBTable? deletedTable = Db.GetTable(ShardTableSlot.DeletedChar);
            List<InstanceDeletedChar> deleted = [];
            deletedTable?.SelectByKey(1, deleted, 0, (int)dwCharID);
            if (deleted.Count == 0)
            {
                Log.Printf(LogFlags.FatalToFile, $"{Record.CharID}\tINVALID CHARACTER EXISTS!");
                return false;
            }
            DBTimestamp ts = deleted[0].DeletedDate;
            DeleteTime = new DateTime(ts.Year, ts.Month, ts.Day, ts.Hour, ts.Minute, ts.Second);
            deletedTable!.FreeRecords(deleted);
        }
        return true;
    }

    /// <summary>
    /// DB_Select_Inventory (0x42b630): the items of inventory slots 0..8, then the binding
    /// options of every inventory item; only the first option of type 2 per item is kept.
    /// </summary>
    private bool SelectInventory()
    {
        if (Inventory.Count != 0)
            Diagnostics.AssertFail("DB_Select_Inventory: list not empty");
        DBTable? itemTable = Db.GetTable(ShardTableSlot.Item);
        if (itemTable == null)
        {
            Diagnostics.AssertFail("DB_Select_Inventory: item table");
            return false;
        }
        string query = "SELECT ITEM.* FROM _Inventory AS INV JOIN _ITEMS AS ITEM WITH (NOLOCK) ON INV.ItemID = ITEM.ID64 "
                       + $"WHERE INV.CharID={Record!.CharID} AND INV.Slot>={0} AND INV.Slot<{MaxLobbyInventory} AND INV.ItemID<>0 ORDER BY INV.Slot ASC";
        if (itemTable.SelectCustom(query, 1, Inventory, 0) == 0)
            return false;
        if (Inventory.Count > MaxLobbyInventory)
            Diagnostics.AssertFail("DB_Select_Inventory: too many items");

        DBTable? optionTable = Db.GetTable(ShardTableSlot.BindingOptionWithItem);
        if (optionTable == null)
            return false;
        query = "SELECT BIND.* FROM _Inventory INV JOIN _ITEMS IT ON INV.ItemID=IT.ID64 JOIN _BindingOptionWithItem BIND ON IT.ID64=BIND.nItemDBID "
                + $"\t\t\t\t\t\t\t\t\t\t\t\t\t\t  WHERE INV.CharID={Record.CharID} AND INV.ItemID<>0 ORDER BY INV.Slot ASC";
        List<InstanceBindingOptionWithItem> options = [];
        if (optionTable.SelectCustom(query, 1, options, 0) == 0)
        {
            optionTable.FreeRecords(options);
            return false;
        }
        foreach (InstanceBindingOptionWithItem option in options)
        {
            if (option.bOptType != 2 || !BindingOptions.TryAdd(option.nItemDBID, option))
                optionTable.FreeRecord(option);
        }
        return true;
    }

    /// <summary>DB_Select_InventoryForAvatar (0x42b980): the items of avatar slots 0..4.</summary>
    private bool SelectInventoryForAvatar()
    {
        if (Avatar.Count != 0)
            Diagnostics.AssertFail("DB_Select_InventoryForAvatar: list not empty");
        DBTable? table = Db.GetTable(ShardTableSlot.Item);
        if (table == null)
        {
            Diagnostics.AssertFail("DB_Select_InventoryForAvatar: item table");
            return false;
        }
        string query = "SELECT ITEM.* FROM _InventoryForAvatar AS INVAVA JOIN _ITEMS AS ITEM WITH (NOLOCK) ON INVAVA.ItemID = ITEM.ID64 \t\t\t\t\t\t\t\t\t\t\t\t  "
                       + $"WHERE INVAVA.CharID={Record!.CharID} AND INVAVA.Slot>={0} AND INVAVA.Slot<{MaxLobbyAvatar} AND INVAVA.ItemID<>0 ORDER BY INVAVA.Slot ASC";
        if (table.SelectCustom(query, 1, Avatar, 0) == 0)
            return false;
        if (Avatar.Count > MaxLobbyAvatar)
            Diagnostics.AssertFail("DB_Select_InventoryForAvatar: too many items");
        return true;
    }

    /// <summary>
    /// CCharacter::WriteLobbyInfo (0x42bcb0): object, name, scale, level, experience, strength,
    /// intellect, stat points, HP, MP, the deleted flag (and the minutes until the permanent
    /// deletion), the guild (1 member, 2 master; the name of a renamed guild of a master), the
    /// training camp, the inventory items (RefItemID and plus with the binding option) and the
    /// avatar items.
    /// </summary>
    public void WriteLobbyInfo(Msg msg)
    {
        InstancePC rec = Record!;
        msg.WriteInt32(rec.RefObjID);
        msg.WriteString(rec.CharName16);
        msg.WriteByte(rec.Scale);
        msg.WriteByte(rec.CurLevel);
        msg.WriteUInt64((ulong)rec.ExpOffset);
        msg.WriteUInt16((ushort)rec.Strength);
        msg.WriteUInt16((ushort)rec.Intellect);
        msg.WriteUInt16((ushort)rec.RemainStatPoint);
        msg.WriteInt32(rec.HP);
        msg.WriteInt32(rec.MP);
        msg.WriteByte(rec.Deleted);
        if (rec.Deleted != 0)
        {
            if (DeleteTime == null)
                Diagnostics.AssertFail("CCharacter::WriteLobbyInfo: no deletion time");
            TimeSpan remain = ShardMaintainer.GetRemainUntilPermanentDelete(DateTime.Now, DeleteTime ?? DateTime.Now);
            double fMinutes = Math.Floor(remain.TotalMinutes);
            uint dwMinutes = fMinutes < 1 ? 1 : fMinutes >= 0x7FFFFFFF ? 0x7FFFFFFF : (uint)fMinutes;
            msg.WriteUInt32(dwMinutes);
        }

        Guilds.Guild? guild = null;
        byte byGuild = 0;
        if (rec.GuildID != 0)
        {
            guild = services.Guilds.FindGuildT((uint)rec.GuildID);
            if (guild != null)
                byGuild = guild.IsMemberMaster((uint)rec.CharID) ? (byte)2 : (byte)1;
        }
        msg.WriteByte(byGuild);
        string guildName = string.Empty;
        byte byRenamed = 0;
        if (byGuild == 2 && guild != null)
        {
            guild.GetName(ref guildName);
            byRenamed = ShardText.ContainsAtSign(guildName) ? (byte)1 : (byte)0;
        }
        msg.WriteByte(byRenamed);
        if (byRenamed != 0)
            msg.WriteString(guildName);

        byte byCamp = 0;
        if (services.TrainingCamps.FindCampByChar((uint)rec.CharID) is { } camp)
            byCamp = (byte)((camp.IsMemberLeader((uint)rec.CharID) ? 1 : 0) + 1);
        msg.WriteByte(byCamp);

        if (Inventory.Count > MaxLobbyInventory)
            Diagnostics.AssertFail("CCharacter::WriteLobbyInfo: inventory");
        msg.WriteByte((byte)Inventory.Count);
        foreach (InstanceItem item in Inventory)
        {
            byte byPlus = item.OptLevel;
            if (BindingOptions.TryGetValue(item.ID64, out InstanceBindingOptionWithItem? option))
                byPlus += (byte)option.nOptValue;
            msg.WriteInt32(item.RefItemID);
            msg.WriteByte(byPlus);
        }

        if (Avatar.Count > MaxLobbyAvatar)
            Diagnostics.AssertFail("CCharacter::WriteLobbyInfo: avatar");
        msg.WriteByte((byte)Avatar.Count);
        foreach (InstanceItem item in Avatar)
        {
            msg.WriteInt32(item.RefItemID);
            msg.WriteByte(item.OptLevel);
        }
    }

    /// <summary>
    /// CCharacter::ApplyRename (0x42c1a0): the new name of a shard integration rename (no update
    /// group stays marked: the rename is stored by the integration query); the guild renames the
    /// member.
    /// </summary>
    public void ApplyRename(string name)
    {
        if (Record == null || name.Length == 0)
            return;
        Record.CharName16 = name;
        Record.Dirty = 0;
        if (Record.GuildID == 0)
            return;
        services.Guilds.FindGuildT((uint)Record.GuildID)?.MemberRename((uint)Record.CharID, name);
    }

    /// <summary>CCharacter::GetTrainingCampID (0x42c270): the training camp of the character, 0 without one.</summary>
    public uint GetTrainingCampID() => services.TrainingCamps.FindCampByChar(CharID)?.GetID() ?? 0;
}
