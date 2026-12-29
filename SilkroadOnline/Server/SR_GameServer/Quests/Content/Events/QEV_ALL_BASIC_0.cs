using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Content.Templates;

namespace JmxVsro.GameServer.Quests.Content.Events;

/// <summary>
/// CQEV_ALL_BASIC_0 (QEV_ALL_BASIC_0.h; its .obj is QEV_WINTER_EVENT_2009.cpp; object
/// g_QEV_ALL_BASIC_0 0xD25780, dynamic initializer sub_878050, template Q001): the potion merchant
/// event quest of level 1. SetupConfig vf55 0x8780C0 (template Q014, QEV_ALL_BASIC_SETUP level 1),
/// slot 23 vf23 0x878600 (template Q002, the text "SN_TALK_QEV_ALL_BASIC_0_03"), slot 31 vf31
/// 0x878470 of its own.
/// </summary>
public sealed class QEV_ALL_BASIC_0() : AllBasicEventQuest("QEV_ALL_BASIC_0", 1, "SN_TALK_QEV_ALL_BASIC_0_03")
{
    /// <summary>
    /// Slot 31 (vf31 0x878470, C134; event 11, the player last): at the quest's first NPC (strcmp,
    /// case-sensitive) the talk menu item is disabled. Elsewhere the status test of sub_87BE20 (a
    /// dropped quest that may not start again goes back to 4, saved) gives the flag, then the quest
    /// data (when there is one) gets the reward key and the mission mask 1 and is saved, and the
    /// menu item is set. EnableTalkMenuItem's result (the binary returns void); 0 when not ready.
    /// </summary>
    /// <remarks>Without the player, the NPC or the NPC list (the original reads through them) 0.</remarks>
    public override int OnEvent11(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (Ready == 0)
            return 0;
        if (other is not PlayerCharacter pc || NpcList is not { } npcList)
            return 0;
        string name = game.Quests.Server.GetQuestName(ID);
        if (string.CompareOrdinal(CodeNameOf(obj) ?? string.Empty, npcList.Npcs[0] ?? string.Empty) == 0)
            return pc.EnableTalkMenuItem(name, false) ? 1 : 0;
        bool bEnable = false;
        if (pc.GetQuestStatus(ID) != 4)
        {
            if (pc.GetQuestStatus(ID) == 1 || pc.GetQuestStatus(ID) == 7 || pc.GetQuestStatus(ID) == 8)
            {
                bEnable = true;
            }
            else if (pc.GetQuestStatus(ID) == 6 && RetryAfterDrop == 0)
            {
                pc.UpdateQuestStatus(game, ID, 4, true, true);
                pc.SaveQuestNow(game, ID);
                bEnable = true;
            }
        }
        if (pc.GetQuestData(ID) is { } entry)
        {
            BasicQuestData data = new(entry.Data);
            data.RewardKey = 1;
            data.MissionMask = 1;
            pc.SaveQuestNow(game, ID);
        }
        return pc.EnableTalkMenuItem(name, bEnable) ? 1 : 0;
    }
}
