using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.GameServer.Objects.Player;

/// <summary>
/// The collection book of a player (PC_BLOCK_22C0, CollectionBook.cpp): for each theme with a
/// registered item, the bits of its filled slots (slot n is bit n - 1).
/// </summary>
/// <remarks>The registration of items (0x7B1A and friends) comes with the items of Phase 4.</remarks>
public sealed class CollectionBook
{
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
