using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Player;
using JmxVsro.GameServer.Quests.Basic;

namespace JmxVsro.GameServer.Quests.Content.Shapes;

/// <summary>
/// CQMeetrocEct&lt;TQuest&gt; (QMeetrocEct.h / QMeetrocEct.inl, C136): the repeatable Roc deliver
/// quests QNO_RM_MEETROC_ECT_1 / 2 / 3. The binary has the same talk per quest (vf22 0x90D9B0 /
/// 0x90E1C0 / 0x90E9C0) with the item and its count of the quest; slot 63 is the shared
/// CBasicQuest::DropGatherQuest (sub_9108B0). The set-up is template Q005
/// (QUEST_SETUP_GATHER_AT_NPC) in each class.
/// </summary>
/// <remarks>TQuest::s_pszItem / s_nItemCount are <see cref="Item"/> / <see cref="ItemCount"/>.</remarks>
public abstract class QMeetrocEct : BasicQuest
{
    /// <param name="codeName">The quest's code name.</param>
    /// <param name="item">TQuest::s_pszItem.</param>
    /// <param name="nItemCount">TQuest::s_nItemCount: the items needed and paid.</param>
    protected QMeetrocEct(string codeName, string item, int nItemCount) : base(codeName)
    {
        Item = item;
        ItemCount = nItemCount;
    }

    /// <summary>TQuest::s_pszItem: the item delivered.</summary>
    public string Item { get; }

    /// <summary>TQuest::s_nItemCount: the items needed and paid.</summary>
    public int ItemCount { get; }

    /// <summary>
    /// Slot 22 (CQMeetrocEct::OnEvent01; the NPC, the event, the answer kind, the player). Handler 0
    /// for every page; the quest data is asked first (not read). Kind 0: status 4 the progress page
    /// 1 (accept / deny); running (1 / 7 / 8): fewer than <see cref="ItemCount"/> items the cannot
    /// text, no inventory room (slot 66) the fail text (page 2 both), else (and at status 2) the
    /// reward window (page 3). Kind 1: the menu closed and the spots. Kind 2, status 4: page 1 (page
    /// 2 then) answer 5 prepares and starts the quest with the accept text and saves it when the
    /// quest data exists (another answer: the no-reward text); page 2 closes. Kind 2 otherwise: page
    /// 2 closes; page 3 pays: without quest data the log; no free slot the fail text (page 2); else
    /// <see cref="ItemCount"/> single items deleted (the first stack each time; a WORD result other
    /// than 1 ends the slot), the pay step 1 saved and the reward (slot 67): fully paid (step 8) the
    /// achievement, status 4 again (1, 1), saved, slot 62, the menu closed and the spots.
    /// </summary>
    /// <remarks>
    /// Not ready: 0 (eax not set in the original). Without a player: 0 (the original dereferences
    /// NULL). The early ends with a call's result return it as 1 / 0 where the C# call is a bool.
    /// </remarks>
    public override int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (Ready == 0)
            return 0;
        if (other is not PlayerCharacter pc)
            return 0;
        QuestMenuContext menu = pc.Menu;
        pc.GetQuestData(ID);
        QuestEventRegistration? handler = NpcHandlers01[0];
        if (nKind == 0)
        {
            if (pc.GetQuestStatus(ID) == 4)
            {
                menu.Page = 1;
                return QuestScriptUtil.ShowMenu(pc, this, TalkProgress, 1, 2, handler);
            }
            if (pc.GetQuestStatus(ID) == 1 || pc.GetQuestStatus(ID) == 7 || pc.GetQuestStatus(ID) == 8)
            {
                if (unchecked((uint)pc.InquireSameItem(game, 0, Item, 2, 0, true)) < unchecked((uint)ItemCount))
                {
                    menu.Page = 2;
                    return QuestScriptUtil.ShowMenu(pc, this, TalkCannot, 0, 1, handler);
                }
                if (CanPayQuest(game, pc) == 0)
                {
                    menu.Page = 2;
                    return QuestScriptUtil.ShowMenu(pc, this, TalkFail, 0, 1, handler);
                }
            }
            else
            {
                byte byStatus = pc.GetQuestStatus(ID);
                if (byStatus != 2)
                    return byStatus;
            }
            menu.Page = 3;
            return pc.ShowRewardWindow(ID, 4, TalkReward ?? string.Empty, handler);
        }
        if (nKind == 1)
        {
            pc.TerminateMenu(game);
            return UpdateSpots(game, pc, obj);
        }
        if (nKind != 2)
            return nKind - 2;
        if (pc.GetQuestStatus(ID) == 4)
        {
            if (menu.Page == 2)
            {
                pc.TerminateMenu(game);
                return UpdateSpots(game, pc, obj);
            }
            if (menu.Page != 1)
                return unchecked((int)(menu.Page - 2));
            uint dwResponse = menu.Response;
            menu.Page = 2;
            if (dwResponse != 5)
                return QuestScriptUtil.ShowMenu(pc, this, TalkNoReward, 0, 1, handler);
            int nResult = pc.PrepareQuestData(game, ID);
            if (nResult != 1)
                return nResult;
            StartQuest(game, pc);
            QuestScriptUtil.ShowMenu(pc, this, TalkAccept, 0, 1, handler);
            if (pc.GetQuestData(ID) == null)
                return 0;
            return pc.SaveQuestNow(game, ID) ? 1 : 0;
        }
        if (menu.Page == 2)
        {
            pc.TerminateMenu(game);
            return UpdateSpots(game, pc, obj);
        }
        if (menu.Page != 3)
            return unchecked((int)(menu.Page - 3));
        if (pc.GetQuestData(ID) is not { } entry)
            return game.Quests.Server.Log(0x2000000, $"fail pay quest. because don`t have QuestData : {CodeName}[{ID}] - >{pc.Name}");
        if (pc.FindEmptySlotNum(0, out _) == 0)
        {
            menu.Page = 2;
            return QuestScriptUtil.ShowMenu(pc, this, TalkFail, 0, 1, handler);
        }
        for (int i = 0; i < ItemCount; ++i)
        {
            int nSlot = pc.InquireSameItem(game, 0, Item, 0, 0, true);
            bool bDeleted = pc.DelItemExt(game, 0, unchecked((byte)nSlot), 1, out ushort wResult, 0, 0);
            if (wResult != 1)
                return bDeleted ? 1 : 0;
        }
        BasicQuestData data = new(entry.Data);
        data.PayStep = 1;
        pc.SaveQuestNow(game, ID);
        int nReward = GiveReward(game, pc, obj);
        if (nReward == 0)
            return game.Quests.Server.Log(0x2000000, $"fail pay quest : {CodeName}[{ID}] -> {pc.Name}");
        if (data.PayStep != 8)
            return nReward;
        pc.AddQuestAchievementCount(game, ID);
        pc.UpdateQuestStatus(game, ID, 4, true, true);
        pc.SaveQuestNow(game, ID);
        CloseQuest(game, pc);
        pc.TerminateMenu(game);
        return UpdateSpots(game, pc, obj);
    }

    /// <summary>Slot 63 (sub_9108B0, folded): CBasicQuest::DropGatherQuest.</summary>
    public override int DropQuest(Game game, PlayerCharacter pc, int nArg) => DropGatherQuest(game, pc, nArg);
}
