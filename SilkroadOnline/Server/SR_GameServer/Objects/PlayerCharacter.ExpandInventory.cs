using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Objects;

// The expansion of the inventory and the chest (GObjPC.cpp:3209 HasExInventoryQuest, 3243
// ExpandInventory, 3278 ExpandInventory2, 1257 OnStorageExpanded).
public sealed partial class PlayerCharacter
{
    /// <summary>The answer of a storage that grew: {BYTE type (1 the inventory, 2 the chest), BYTE new size}.</summary>
    public const ushort MsgStorageExpanded = 0x3092;
    /// <summary>The most inventory slots of ExpandInventory with one of the inventory quests.</summary>
    public const int ExInventoryLimit = 99;
    /// <summary>The most inventory slots of ExpandInventory without the quests.</summary>
    public const int InventoryLimit = 77;
    /// <summary>The most chest slots.</summary>
    public const int ChestLimit = 210;
    /// <summary>The most inventory slots of ExpandInventory2.</summary>
    public const int InventoryLimit2 = 112;

    /// <summary>The six inventory quests of HasExInventoryQuest.</summary>
    public static readonly string[] ExInventoryQuests =
    [
        "QSP_CH_EXINVENTORY_1",
        "QSP_EU_EXINVENTORY_1",
        "QSP_WC_EXINVENTORY_2",
        "QSP_CA_EXINVENTORY_2",
        "QSP_KT_EXINVENTORY_3",
        "QSP_RM_EXINVENTORY_4",
    ];

    private static int s_nExInventoryQuestNoted;

    /// <summary>
    /// CGObjPC::HasExInventoryQuest (sub_4E13B0): true when one of the six inventory quests has
    /// status 8 or a nonzero achievement count in the player's quest manager.
    /// </summary>
    /// <remarks>
    /// Not ported yet: the quest manager (CGObjPC_QuestManager::GetQuestStatus /
    /// GetAchievementCount, Phase 8): false (noted once), so the inventory grows to 77 slots only.
    /// </remarks>
    public bool HasExInventoryQuest()
    {
        NoteOnce(ref s_nExInventoryQuestNoted, "CGObjPC::HasExInventoryQuest (the inventory quests of the quest manager, Phase 8)");
        return false;
    }

    /// <summary>
    /// CGObjPC::ExpandInventory (vf173, 0x4E1910): the inventory (kind 0: up to 99 slots with one of
    /// the inventory quests, else 77; and never above 99) or the chest (kind 3: ChestSize must be
    /// above 0, 2 otherwise; up to 210) grows by <paramref name="nAmount"/> (a BYTE) through a
    /// <see cref="StorageExpanderJob"/>. 3 for another kind, 0x18FE above the limit, 2 when the job
    /// is not set up or not posted, else 1.
    /// </summary>
    public ushort ExpandInventory(Game game, int nAmount, int nKind)
    {
        nAmount = (byte)nAmount;
        if (nKind != 0)
        {
            if (nKind != StorageExpanderJob.KindChest)
                return 3;
            byte byChestSize = ChestInfo?.ChestSize ?? 0;
            if (byChestSize == 0)
                return 2;
            if (byChestSize + nAmount > ChestLimit)
                return 0x18FE;
        }
        else
        {
            int nLimit = HasExInventoryQuest() ? ExInventoryLimit : InventoryLimit;
            int nCapacity = Inventory.Capacity;
            if (nLimit - nCapacity < nAmount)
                return 0x18FE;
            if (nCapacity + nAmount > ExInventoryLimit)
                return 0x18FE;
        }
        StorageExpanderJob job = new(game);
        if (!job.Init(this, nAmount, nKind))
            return 2;
        return job.Post() ? (ushort)1 : (ushort)2;
    }

    /// <summary>
    /// CGObjPC::ExpandInventory2 (vf174, 0x4E19D0): the inventory grows by <paramref name="nAmount"/>
    /// up to 112 slots (kind 0, no quest check). 2 above the limit or on failure, else 1.
    /// </summary>
    public ushort ExpandInventory2(Game game, int nAmount)
    {
        nAmount = (byte)nAmount;
        if (Inventory.Capacity + nAmount > InventoryLimit2)
            return 2;
        StorageExpanderJob job = new(game);
        if (!job.Init(this, nAmount, StorageExpanderJob.KindInventory))
            return 2;
        return job.Post() ? (ushort)1 : (ushort)2;
    }

    /// <summary>
    /// CGObjPC::OnAsyncQueryResult for an AQ_StorageExpander (type 17). Succeeded:
    /// <see cref="OnStorageExpanded"/>; a done result frees the player (OnUnpost), a failed one
    /// logs "AQ succeeded but AsyncQueryCompleted() error occurred [AQType: 17]" and disconnects (4).
    /// Failed: "AQ Failed! Log out!! [AQType: 17]" and the player is disconnected (4).
    /// </summary>
    internal void OnStorageExpanderJobResult(Game game, StorageExpanderJob job, bool bSucceeded)
    {
        if (!bSucceeded)
        {
            Diagnostics.Log(LogFlags.Warning, $"AQ Failed! Log out!! [AQType: {StorageExpanderJob.QueryType}]");
            game.DisconnectPlayer(this, 4);
            return;
        }
        if (OnStorageExpanded(job))
            job.OnUnpost();
        else
        {
            Diagnostics.Log(LogFlags.Warning, $"AQ succeeded but AsyncQueryCompleted() error occurred [AQType: {StorageExpanderJob.QueryType}]");
            game.DisconnectPlayer(this, 4);
        }
    }

    /// <summary>
    /// OnStorageExpanded (GObjPC.cpp:1257): the inventory (kind 0, type 1, InventorySize) or the
    /// chest (kind 3, type 2, ChestSize) takes the new size when it is set up (a failure is logged:
    /// false); then 0x3092 {type, the new usable size}. Another kind is logged (false).
    /// </summary>
    private bool OnStorageExpanded(StorageExpanderJob job)
    {
        int nKind = job.Kind;
        byte bySize;
        byte byType;
        ItemStorage storage;
        if (nKind == StorageExpanderJob.KindInventory)
        {
            bySize = (byte)Record.InventorySize;
            storage = Inventory;
            byType = 1;
        }
        else if (nKind == StorageExpanderJob.KindChest)
        {
            bySize = ChestInfo?.ChestSize ?? 0;
            storage = Chest;
            byType = 2;
        }
        else
        {
            Diagnostics.Log(LogFlags.FatalToFile,
                $"Expand Unknow Storage!! Check DB table whether expanded!! GSTORAGE_TYPE[{nKind}]CharDBID[{unchecked((int)CharID)}]Name[{Name}]");
            return false;
        }
        if (storage.HasOwner && !storage.SetSize(bySize))
        {
            Diagnostics.Log(LogFlags.FatalToFile,
                $"Expand Storage Failed!! GSTORAGE_TYPE[{nKind}]CharDBID[{unchecked((int)CharID)}] Name[{Name}] ExpandSize[{bySize}]");
            return false;
        }
        if (AllocClientMsg(MsgStorageExpanded) is { } msg)
        {
            msg.WriteByte(byType).WriteByte((byte)storage.Size);
            SendClientMsg(msg);
        }
        return true;
    }
}
