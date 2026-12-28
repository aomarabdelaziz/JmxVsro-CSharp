using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Items.Enchant;
using JmxVsro.GameServer.Objects.Player;
using JmxVsro.GameServer.Protocol;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Objects;

/// <summary>
/// The IGObj / CGObjPC slots CBasicQuest and the mission handlers call (GObjPC.cpp) that the player
/// quest slots (PlayerCharacter.QuestSlots*.cs) do not cover. The slots that are plain
/// calls of an existing member (GetQuestStatus, SaveQuestNow, ShowMenu, AddItem_EXT, ...) are
/// called directly by the quest code.
/// </summary>
/// <remarks>
/// Added by the "qbasic" part of the Phase 8 fan-out; its other slots were merged into the player
/// quest slots.
/// </remarks>
public sealed partial class PlayerCharacter
{
    /// <summary>CGObjPC::QB_ForceBlockOperation (slot 143): the bits join the quest blocks (+0x217C); the bits.</summary>
    public uint QbForceBlockOperation(uint dwFlag)
    {
        QuestBlocks |= dwFlag;
        return dwFlag;
    }

    /// <summary>
    /// CGObjPC::IsAccomplishedCollectionBook_Theme2 (slot 208): PC_BLOCK_22C0::IsThemeAccomplishedByName
    /// (the theme of the code name complete: its set items are its CompleteNum). An unknown theme is
    /// logged ("Requested invalid CollectionBook_Theme CodeName! : %s"), false.
    /// </summary>
    public bool IsAccomplishedCollectionBookTheme2(Game game, string? themeCodeName)
    {
        string name = themeCodeName ?? string.Empty;
        if (game.RefData.FindCollectionBookTheme(name) is not { } theme)
        {
            Diagnostics.Log(0x2000001, "Requested invalid CollectionBook_Theme CodeName! : " + name);
            return false;
        }
        if (!CollectionBook.Themes.ContainsKey(theme.ID))
            return false;
        return CollectionBook.CountItems(theme.ID) == theme.CompleteNum;
    }

    /// <summary>
    /// CGObjPC::GetPartyInfo (slot 76) as the quests read it (GOBJ_PARTY_INFO +0C the type flags:
    /// bit 0 the experience share, bit 1 the item share): the type of the player's party; false
    /// without a party.
    /// </summary>
    public bool GetPartyType(out byte byType, out uint dwMasterJID)
    {
        if (Party is not { } party)
        {
            byType = 0;
            dwMasterJID = 0;
            return false;
        }
        byType = party.Type;
        dwMasterJID = party.MasterJID;
        return true;
    }
}
