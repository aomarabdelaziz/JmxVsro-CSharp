using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Login;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.GameServer.Objects;

public sealed partial class PlayerCharacter
{
    /// <summary>The gold of the chest (MSG_CHEST_GOLD).</summary>
    public const ushort MsgChestGold = 0x3047;
    /// <summary>The items of the chest, split (MSG_CHEST_DATA).</summary>
    public const ushort MsgChestData = 0x3049;
    /// <summary>The end of the chest data (MSG_CHEST_END).</summary>
    public const ushort MsgChestEnd = 0x3048;

    /// <summary>+m_Chest: the chest of the account (type 3, ChestSize slots), loaded by a storage NPC.</summary>
    public ItemStorage Chest { get; } = new(StorageType.Chest);
    /// <summary>+m_nChestGold: the gold of the chest.</summary>
    public long ChestGold { get; internal set; }

    /// <summary>The chest was loaded (+0x1D88 m_pOwner set and +0x1D8C m_nType not -1).</summary>
    public bool IsChestLoaded => Chest.HasOwner;

    /// <summary>
    /// CGObjPC::OnChestLoaded (GObjPC.cpp:3299, sub_4E1A30): the chest of ChestSize slots (more
    /// loaded slots than that assert) with the loaded items, the COS of its summoner items
    /// (RefreshEngagedCOSItem from slot 0) and the storages of its magic cubes (from slot 0; the
    /// result is not checked), the chest gold, then <see cref="SendChest"/>. False when the storage
    /// is not set up.
    /// </summary>
    public bool OnChestLoaded(Game game, CharacterData data, long nGold)
    {
        ReferenceData refData = game.Services.RefData;
        int nSize = ChestInfo?.ChestSize ?? 0;
        if ((uint)nSize < (uint)data.InventorySlots.Count)
            Diagnostics.AssertFail("CGObjPC::OnChestLoaded: more slots than the chest size");
        StorageOwner owner = new(Name, CharID, true, TypeID);
        if (!Chest.Load(nSize, nSize, data.Items, data.InventorySlots, data.BindingOptions, data.RentItemInfos, refData, owner))
            return false;
        RefreshEngagedCos(Chest, 0, data.Cos, game.LocalNow());
        Chest.AttachLinkedStorages(data.LinkedStorages, 0, refData, owner);
        ChestGold = nGold;
        SendChest(game.PlayerDataBuffer);
        return true;
    }

    /// <summary>
    /// CGObjPC::SendChest (sub_4E1B70) with SendStorage (GObjPC.cpp:468): nothing for a chest that
    /// is not loaded; else 0x3047 {gold int64}, the chest (WriteToStream mode 1) split into 0x3049,
    /// then an empty 0x3048. The data is written to <paramref name="buffer"/> (g_PCDataBuffer).
    /// </summary>
    public bool SendChest(ByteStream buffer)
    {
        if (!Chest.HasOwner)
            return false;
        if (AllocClientMsg(MsgChestGold) is { } gold)
        {
            gold.WriteUInt64(unchecked((ulong)ChestGold));
            SendClientMsg(gold);
        }
        buffer.ReadPos = 0;
        buffer.WritePos = 0;
        Chest.Write(buffer, 1);
        SendSplit(buffer.Data, MsgChestData);
        if (AllocClientMsg(MsgChestEnd) is { } end)
            SendClientMsg(end);
        return true;
    }
}
