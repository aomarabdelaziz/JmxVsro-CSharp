using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.GameServer.Objects.Player;

/// <summary>
/// The collection book of a player (PC_BLOCK_22C0, CollectionBook.cpp): for each theme with a
/// registered item, the bits of its filled slots (slot n is bit n - 1).
/// </summary>
/// <remarks>
/// The original also counts the items of each theme (sThemeData +0x08, IsThemeComplete); the port
/// keeps only the slot bits and counts them when a theme is asked
/// (<see cref="CountItems"/>), which is the same number for the slots of the theme.
/// </remarks>
public sealed class CollectionBook
{
    /// <summary>COLLECTION_BOOK_DISCONNECT_REASON.</summary>
    public const byte DisconnectReason = 4;

    private readonly SortedDictionary<uint, uint[]> _themes = [];

    /// <summary>m_mapTheme: the slot bits of each theme, by theme ID.</summary>
    public IReadOnlyDictionary<uint, uint[]> Themes => _themes;

    /// <summary>
    /// PC_BLOCK_22C0::Load (sub_69E2D0): each row sets the bit of its slot in its theme. A row of an
    /// unknown theme, or past the theme's slot count, is logged and skipped.
    /// </summary>
    public bool Load(List<InstanceCollectionBook> rows, ReferenceData refData, string ownerName)
    {
        foreach (InstanceCollectionBook row in rows)
        {
            uint dwThemeID = unchecked((uint)row.ThemeID);
            RefCollectionBookTheme? theme = refData.FindCollectionBookThemeByID(dwThemeID);
            if (theme == null)
            {
                Diagnostics.Log(LogFlags.Warning,
                    $"Can't find ReferenceData. Why have this CollectionBook_Theme ID? ThemeID : {dwThemeID}, Character : {ownerName}");
                continue;
            }
            if (!_themes.TryGetValue(dwThemeID, out uint[]? bits))
            {
                // sThemeData::Init (sub_69E030): a DWORD per 32 slots of the theme.
                uint dwWords = (theme.CompleteNum >> 5) + ((theme.CompleteNum & 0x1F) != 0 ? 1u : 0u);
                _themes.Add(dwThemeID, bits = new uint[dwWords]);
            }
            uint dwSlot = unchecked((uint)row.SlotIndex);
            // Slot 0 makes the original's vector::at throw; the port logs and skips it as a slot
            // out of range.
            if (dwSlot <= theme.CompleteNum && dwSlot != 0)
            {
                uint dwBit = dwSlot - 1;
                bits[dwBit >> 5] |= 1u << (int)(dwBit & 0x1F);
            }
            else
            {
                Diagnostics.Log(LogFlags.Warning,
                    $"SlotIndex is larger than ReferenceData. Why have this Data? ThemeID : {dwThemeID}, SlotIndex : {dwSlot} Character : {ownerName}");
            }
        }
        rows.Clear();
        return true;
    }

    /// <summary>
    /// PC_BLOCK_22C0::RegisterItem (sub_69E790): the collection book item of the code name (none:
    /// "Can't find RefCollectionBook_Item CodeName : %s", false); its theme is made when missing
    /// (sThemeData::Init: an unknown theme logs "Can't find RefCollectionBook_Theme ID : %u",
    /// false). Slot 0, a slot past the theme's words or a slot already set: false. Then the save
    /// job (_AddCollectionBook_Item) is posted (else false) and the slot is set. True.
    /// </summary>
    /// <remarks>
    /// The original reads the CharID of the job from GetID64 of the owner (its low DWORD, the
    /// CharID of a player); the port passes <see cref="PlayerCharacter.CharID"/>. A slot past the
    /// words logs and disconnects in IsSlotSet only when the slot is asked; here the word check
    /// comes first, as in the original.
    /// </remarks>
    public bool RegisterItem(Game game, PlayerCharacter owner, string codeName)
    {
        ReferenceData refData = game.Services.RefData;
        if (refData.CollectionBookItems.GetValueOrDefault(codeName) is not { } refItem)
        {
            Diagnostics.Log(LogFlags.FatalToFile, $"Can't find RefCollectionBook_Item CodeName : {codeName}");
            return false;
        }
        uint dwThemeID = refItem.ThemeID;
        uint dwSlot = refItem.SlotIndex;
        if (!_themes.TryGetValue(dwThemeID, out uint[]? bits))
        {
            if (refData.FindCollectionBookThemeByID(dwThemeID) is not { } theme)
            {
                Diagnostics.Log(LogFlags.FatalToFile, $"Can't find RefCollectionBook_Theme ID : {dwThemeID}");
                return false;
            }
            uint dwWords = (theme.CompleteNum >> 5) + ((theme.CompleteNum & 0x1F) != 0 ? 1u : 0u);
            _themes.Add(dwThemeID, bits = new uint[dwWords]);
        }
        if (dwSlot == 0 || ((dwSlot - 1) >> 5) >= (uint)bits.Length || IsSlotSet(game, owner, dwSlot, bits))
            return false;
        Items.CollectionBookJob job = new(game);
        if (!job.Init(owner.GameID, owner.CharID, dwThemeID, dwSlot, refItem.ItemCodeName))
            return false;
        if (!game.PostTimedJob(job))
            return false;
        uint dwBit = dwSlot - 1;
        bits[dwBit >> 5] |= 1u << (int)(dwBit & 0x1F);
        return true;
    }

    /// <summary>
    /// PC_BLOCK_22C0::IsItemRegisteredByName (sub_69EB00): the slot of the collection book item of
    /// the code name is set (IsItemSlotRegistered); an unknown code name logs "Requested invalid
    /// CollectionBook_Item CodeName! : %s" (false); a theme without an entry is not registered.
    /// </summary>
    public bool IsItemRegisteredByName(Game game, PlayerCharacter owner, string codeName)
    {
        if (game.Services.RefData.CollectionBookItems.GetValueOrDefault(codeName) is not { } refItem)
        {
            Diagnostics.Log(LogFlags.FatalToFile, $"Requested invalid CollectionBook_Item CodeName! : {codeName}");
            return false;
        }
        if (!_themes.TryGetValue(refItem.ThemeID, out uint[]? bits))
            return false;
        return IsSlotSet(game, owner, refItem.SlotIndex, bits);
    }

    /// <summary>The number of set slots of a theme (sThemeData +0x08 m_nItemCount); 0 without the theme.</summary>
    public int CountItems(uint dwThemeID)
    {
        if (!_themes.TryGetValue(dwThemeID, out uint[]? bits))
            return 0;
        int nCount = 0;
        foreach (uint dw in bits)
            nCount += System.Numerics.BitOperations.PopCount(dw);
        return nCount;
    }

    /// <summary>
    /// PC_BLOCK_22C0::IsSlotSet (sub_69EDC0): the bit of the slot; a slot past the words logs
    /// "Requested invalid CollectionBook_Item SlotIndex! CharName : %s", asserts and disconnects
    /// the owner (reason 4), false.
    /// </summary>
    private static bool IsSlotSet(Game game, PlayerCharacter owner, uint dwSlot, uint[] bits)
    {
        uint dwWord = (dwSlot - 1) >> 5;
        uint dwBit = (dwSlot - 1) & 0x1F;
        if (dwWord + 1 <= (uint)bits.Length)
            return (bits[dwWord] & (1u << (int)dwBit)) != 0;
        Diagnostics.Log(LogFlags.FatalToFile, $"Requested invalid CollectionBook_Item SlotIndex! CharName : {owner.Name}");
        Diagnostics.AssertFail("PC_BLOCK_22C0::IsSlotSet: slot");
        game.DisconnectPlayer(owner, DisconnectReason);
        return false;
    }

    /// <summary>
    /// PC_BLOCK_22C0::WriteToStream (sub_69E530, mode 1): the theme count, then theme ID, word index
    /// and bits for each word with a bit set. A theme without words is logged and asserted, and
    /// false tells the owner to disconnect (as the original does).
    /// </summary>
    public bool Write(ByteStream stream, string ownerName)
    {
        stream.WriteDword(unchecked((uint)_themes.Count));
        foreach ((uint dwThemeID, uint[] bits) in _themes)
        {
            if (bits.Length == 0)
            {
                Diagnostics.Log(LogFlags.FatalToFile, $"Size of SlotData is 0! ThemeID : {dwThemeID}, Character : {ownerName}");
                Diagnostics.AssertFail("PC_BLOCK_22C0::WriteToStream: no slot data");
                return false;
            }
            for (uint i = 0; i < bits.Length; ++i)
            {
                if (bits[i] != 0)
                    stream.WriteDword(dwThemeID).WriteDword(i).WriteDword(bits[i]);
            }
        }
        return true;
    }
}
