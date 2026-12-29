using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Login;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.GameServer.Objects;

public sealed partial class PlayerCharacter
{
    /// <summary>The gold of the guild chest (MSG_GUILD_CHEST_GOLD).</summary>
    public const ushort MsgGuildChestGold = 0x3253;
    /// <summary>The items of the guild chest, split (MSG_GUILD_CHEST_DATA).</summary>
    public const ushort MsgGuildChestData = 0x3255;
    /// <summary>The end of the guild chest data (MSG_GUILD_CHEST_END).</summary>
    public const ushort MsgGuildChestEnd = 0x3254;
    /// <summary>The capacity of the guild chest (CGStorage::Init's 210).</summary>
    public const int GuildChestCapacity = 210;

    /// <summary>+0x1FD8 m_GuildChest: the guild chest (type 4) the guild's lock member opened at a guild NPC.</summary>
    public ItemStorage GuildChest { get; } = new(StorageType.GuildChest);
    /// <summary>+m_nGuildChestGold: the gold of the guild chest.</summary>
    public long GuildChestGold { get; internal set; }

    /// <summary>The guild chest was loaded (m_GuildChest.m_pOwner set and m_nType not -1).</summary>
    public bool IsGuildChestLoaded => GuildChest.HasOwner;

    /// <summary>
    /// CGObjPC::OnAvatarInventoryLoaded (GObjPC.cpp:3322, sub_4E1AD0; the original's name, it loads
    /// the guild chest): the guild's chest size (below 30 asserts); a guild chest already there
    /// logs "Guild Chest was Already Created!" and fails; else the guild chest of that size and 210
    /// slots with the loaded items, the COS of its summoner items (from slot 0), the guild gold,
    /// then <see cref="SendGuildChest"/>. False when the storage is not set up.
    /// </summary>
    /// <remarks>
    /// Not in the original (fix of the C++ OpenVSRO): the guild or its lock can be gone since the
    /// request. The chest stays closed then (true); another member may have it open already.
    /// </remarks>
    public bool OnGuildChestLoaded(Game game, CharacterData data, long nGold)
    {
        if (Guild is not { LockMember: { } locker } guild || locker.CharID != CharID)
            return true;
        int nSize = guild.GetChestSize();
        if (nSize < 30)
            Diagnostics.AssertFail("CGObjPC::OnAvatarInventoryLoaded: guild chest size");
        if (GuildChest.HasOwner)
        {
            Diagnostics.Log(LogFlags.Warning, "Guild Chest was Already Created!");
            return false;
        }
        StorageOwner owner = new(Name, CharID, true, TypeID);
        if (!GuildChest.Load(nSize, GuildChestCapacity, data.Items, data.InventorySlots, data.BindingOptions, data.RentItemInfos,
                             game.Services.RefData, owner))
            return false;
        RefreshEngagedCos(GuildChest, 0, data.Cos, game.LocalNow());
        GuildChestGold = nGold;
        SendGuildChest(game.PlayerDataBuffer);
        return true;
    }

    /// <summary>
    /// CGObjPC::SendGuildChest (sub_4E1CB0) with SendStorage (GObjPC.cpp:468): nothing for a guild
    /// chest that is not loaded; else 0x3253 {gold int64}, the guild chest (WriteToStream mode 1)
    /// split into 0x3255, then an empty 0x3254.
    /// </summary>
    public bool SendGuildChest(ByteStream buffer)
    {
        if (!GuildChest.HasOwner)
            return false;
        if (AllocClientMsg(MsgGuildChestGold) is { } gold)
        {
            gold.WriteUInt64(unchecked((ulong)GuildChestGold));
            SendClientMsg(gold);
        }
        buffer.ReadPos = 0;
        buffer.WritePos = 0;
        GuildChest.Write(buffer, 1);
        SendSplit(buffer.Data, MsgGuildChestData);
        if (AllocClientMsg(MsgGuildChestEnd) is { } end)
            SendClientMsg(end);
        return true;
    }

    /// <summary>
    /// The release of the guild lock (CGuild::OnLockChanged kind 2, Guild.cpp:2311): the guild chest
    /// is cleared (CGStorage::Clear) and its gold becomes 0.
    /// </summary>
    public void ClearGuildChest()
    {
        GuildChest.Clear();
        GuildChestGold = 0;
    }
}
