using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Basic;

namespace JmxVsro.GameServer.Quests.Content.Europe;

/// <summary>
/// The code the talks of the EU quests of the class agent EUR (QNO_EU_ADVENTURER_1, CONS_*,
/// FERRY2_1, GENERAL_1 / 2, IVY_1 .. 3, WITCH_1 / 1_1) repeat inline in the binary (the pay page,
/// the end of the talk, the item gift with its log).
/// </summary>
internal static class HelpersEUR
{
    /// <summary>The answer COMMON_END sent after a pay.</summary>
    public const string CommonEnd = "SN_TALK_COMMON_END";

    /// <summary>
    /// The pay page (3) of the talks (inline in every slot 22): without quest data "fail pay quest.
    /// because don`t have QuestData : %s[%d] - &gt;%s" is logged; else the pay step 1, saved, slot 65
    /// (the NPC, 1): a failure logs "fail pay quest : %s[%d] -&gt; %s" (both 0x2000000). True when
    /// slot 65 paid.
    /// </summary>
    public static bool PayPage(Game game, BasicQuest quest, PlayerCharacter pc, GameObject? npc)
    {
        if (pc.GetQuestData(quest.ID) is not { } entry)
        {
            game.Quests.Server.Log(0x2000000, $"fail pay quest. because don`t have QuestData : {quest.CodeName}[{unchecked((int)quest.ID)}] - >{pc.Name}");
            return false;
        }
        new BasicQuestData(entry.Data).PayStep = 1;
        pc.SaveQuestNow(game, quest.ID);
        if (quest.PayQuest(game, pc, npc, 1) != 0)
            return true;
        game.Quests.Server.Log(0x2000000, $"fail pay quest : {quest.CodeName}[{unchecked((int)quest.ID)}] -> {pc.Name}");
        return false;
    }

    /// <summary>The end of the talks: the menu closed, SN_TALK_COMMON_END after a pay (m_dw48C), then the spots (slot 70).</summary>
    public static int EndTalk(Game game, BasicQuest quest, PlayerCharacter pc, GameObject? npc, bool bPaid)
    {
        pc.TerminateMenu(game);
        if (bPaid && quest.Dw48C != 0)
            pc.SendQuestEventMessage(CommonEnd);
        return quest.UpdateSpots(game, pc, npc);
    }

    /// <summary>
    /// IGObj::AddItem_EXT(0, code, n, &amp;r, 0, 0, 0, 0, 0, 1, 0, 0) as the quests give items; the
    /// WORD result.
    /// </summary>
    public static ushort AddQuestItem(Game game, PlayerCharacter pc, string? codeName, int nCount)
    {
        pc.AddItemExt(game, 0, codeName, nCount, out ushort wResult, 0, 0, 0, 0, true);
        return wResult;
    }

    /// <summary>"Failed to add item to player [JID: %d]" (0x2000000); the log's result.</summary>
    public static int LogAddItemFailed(Game game, PlayerCharacter pc) =>
        game.Quests.Server.Log(0x2000000, $"Failed to add item to player [JID: {unchecked((int)pc.JID)}]");

    /// <summary>
    /// The free slot test of the quests (IGObj::FindEmptySlotNum of the inventory): true when the
    /// player has one.
    /// </summary>
    public static bool HasEmptySlot(PlayerCharacter pc) => pc.FindEmptySlotNum(0, out _) != 0;
}
