using System.Globalization;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerFramework;

namespace JmxVsro.GameServer.Items;

/// <summary>
/// AQ_CollectionBook (AsyncQuery_CollectionBook.cpp; job type 31): "exec _AddCollectionBook_Item
/// CharID, ThemeID, SlotIndex" of a registered collection book item. The player of the game ID
/// gets the result (<see cref="PlayerCharacter.OnCollectionBookJobResult"/>).
/// </summary>
/// <remarks>The original keeps the job in a class pool; the port makes one per registration. OnPost / OnUnpost do nothing.</remarks>
public sealed class CollectionBookJob(Game game) : OverlapJobLocal
{
    /// <summary>AQ_TYPE_COLLECTION_BOOK.</summary>
    public const int QueryType = 31;

    /// <summary>m_szItemName: 0x81 characters with the terminator.</summary>
    public const int ItemNameCapacity = 0x81;

    /// <summary>m_dwOwnerID: the game ID of the player.</summary>
    public uint OwnerID { get; private set; }
    /// <summary>m_dwCharID.</summary>
    public uint CharID { get; private set; }
    /// <summary>m_dwThemeID.</summary>
    public uint ThemeID { get; private set; }
    /// <summary>m_dwSlot.</summary>
    public uint Slot { get; private set; }
    /// <summary>m_szItemName: the item code name (GetItemName).</summary>
    public string ItemName { get; private set; } = string.Empty;
    /// <summary>m_szQuery.</summary>
    public string Query { get; private set; } = string.Empty;

    /// <summary>
    /// AQ_CollectionBook::Init: the owner task, the values and the statement. False when the item
    /// name does not fit its 0x81 bytes (StringCchCopyA fails).
    /// </summary>
    public bool Init(uint dwOwnerID, uint dwCharID, uint dwThemeID, uint dwSlot, string itemName)
    {
        Init(game.Services.HasMain ? game.Services.Main.MainTask : null);
        OwnerID = dwOwnerID;
        Slot = dwSlot;
        ThemeID = dwThemeID;
        CharID = dwCharID;
        if (itemName.Length >= ItemNameCapacity)
            return false;
        ItemName = itemName;
        Query = string.Create(CultureInfo.InvariantCulture, $"exec _AddCollectionBook_Item {dwCharID}, {dwThemeID}, {dwSlot}");
        AcquireId();
        return true;
    }

    /// <inheritdoc/>
    public override bool Prepare() => true;

    /// <summary>AQ_CollectionBook::Execute (AQ_ExecuteQuery28): the statement; an ODBC error logs "DB Query Error(%d): %s".</summary>
    public override bool Execute()
    {
        game.CountQuery();
        int nResult = game.Services.Queries.ExecuteWithReturnValue(Query, out _);
        if ((nResult & ~1) == 0)
            return true;
        Diagnostics.Log(LogFlags.Fatal, $"DB Query Error({nResult}): {Query}");
        return false;
    }

    /// <summary>AQ_CollectionBook::OnComplete: the player of the game ID gets the result (succeeded). True.</summary>
    public override bool OnComplete()
    {
        if (game.FindPlayerByGameID(OwnerID) is { } pc)
            pc.OnCollectionBookJobResult(game, this, true);
        return true;
    }

    /// <summary>AQ_CollectionBook::OnFail: the player of the game ID gets the result (failed). True.</summary>
    public override bool OnFail()
    {
        if (game.FindPlayerByGameID(OwnerID) is { } pc)
            pc.OnCollectionBookJobResult(game, this, false);
        return true;
    }
}
