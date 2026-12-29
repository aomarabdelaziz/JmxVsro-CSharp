using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Player;
using JmxVsro.GameServer.Quests.Basic;

namespace JmxVsro.GameServer.Quests.Content.Shapes;

/// <summary>
/// CQArchemy&lt;TQuest&gt; (QArchemy.h / QArchemy.inl, C140 porter): the repeatable Roc item quests
/// QNO_RM_ARCHEMY_1 .. 8. The binary has the same talk per quest (vf22 0x90F270 / 0x90FB00 /
/// 0x910390 / 0x910E40 / 0x9116D0 / 0x911F60 / 0x9127F0 / 0x913080; only the item differs); slot
/// 63 is the shared CBasicQuest::DropGatherQuest (sub_9108B0). The set-up is template Q005
/// (QUEST_SETUP_GATHER_AT_NPC) in each class.
/// </summary>
/// <remarks>
/// TQuest::s_pszItem is <see cref="Item"/>; <see cref="ItemCount"/> (ITEM_COUNT) items are paid.
/// The talk is CQMeetrocEct's with another order: kind 0 tests the reward (slot 59) instead of
/// the item count, the pay page tests the count.
/// </remarks>
public abstract class QArchemy : BasicQuest
{
    /// <summary>ITEM_COUNT: the items paid.</summary>
    public const int ItemCount = 3;

    /// <param name="codeName">The quest's code name.</param>
    /// <param name="item">TQuest::s_pszItem: the item of the quest (ITEM_QNO_RM_ARCHEMY_&lt;n&gt;).</param>
    protected QArchemy(string codeName, string item) : base(codeName)
    {
        Item = item;
    }

    /// <summary>TQuest::s_pszItem: the item gathered and paid.</summary>
    public string Item { get; }

    /// <summary>
    /// Slot 22 (CQArchemy::OnEvent01; the NPC, the event, the answer kind, the player). Handler 0 for
    /// every page; the quest data is asked first (not read). Kind 0: status 4 the progress page 1
    /// (accept / deny); running (1 / 7 / 8): no reward (slot 59) the cannot text, no inventory room
    /// (slot 66 not 1) the fail text (page 2 both), else (and at status 2) the reward window (page
    /// 3). Kind 1: the spots. Kind 2, status 4: page 1 (page 2 then) answer 5 prepares and starts the
    /// quest with the accept text and saves it when the quest data exists, then (also when the
    /// prepare failed) the deliver chat; another answer the no-reward text; page 2 closes and the
    /// spots. Kind 2 otherwise: page 2 closes and the spots; page 3 pays: without quest data the
    /// log; fewer than three items the cannot text, no free slot the fail text (page 2 both, no
    /// close); else three single items deleted (the first stack each time; a WORD result other than
    /// 1 ends the slot), the pay step 1 saved and the reward (slot 67): fully paid (step 8) the
    /// achievement, status 4 again (1, 1), saved, slot 62, the menu closed and the spots; a failed
    /// reward is logged. Then the menu is closed and the spots updated (page 2: twice each).
    /// </summary>
    /// <remarks>
    /// Not ready: 0 (eax not set in the original). Without a player: 0 (the original dereferences
    /// NULL). The deletion's early end returns DelItem_EXT's result as 1 / 0.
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
                if (HasReward(game, pc) == 0)
                {
                    menu.Page = 2;
                    return QuestScriptUtil.ShowMenu(pc, this, TalkCannot, 0, 1, handler);
                }
                if (CanPayQuest(game, pc) != 1)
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
            return UpdateSpots(game, pc, obj);
        if (nKind != 2)
            return nKind - 2;
        if (pc.GetQuestStatus(ID) == 4)
        {
            if (menu.Page == 1)
            {
                uint dwResponse = menu.Response;
                menu.Page = 2;
                if (dwResponse != 5)
                    return QuestScriptUtil.ShowMenu(pc, this, TalkNoReward, 0, 1, handler);
                if (pc.PrepareQuestData(game, ID) == 1)
                {
                    StartQuest(game, pc);
                    QuestScriptUtil.ShowMenu(pc, this, TalkAccept, 0, 1, handler);
                    if (pc.GetQuestData(ID) != null)
                        pc.SaveQuestNow(game, ID);
                }
                return pc.SendQuestEventMessage(ChatDeliver) ? 1 : 0;
            }
            if (menu.Page != 2)
                return unchecked((int)(menu.Page - 2));
            pc.TerminateMenu(game);
            return UpdateSpots(game, pc, obj);
        }
        if (menu.Page == 2)
        {
            pc.TerminateMenu(game);
            UpdateSpots(game, pc, obj);
        }
        else if (menu.Page == 3)
        {
            if (pc.GetQuestData(ID) is not { } entry)
            {
                game.Quests.Server.Log(0x2000000, $"fail pay quest. because don`t have QuestData : {CodeName}[{ID}] - >{pc.Name}");
            }
            else
            {
                if (unchecked((uint)pc.InquireSameItem(game, 0, Item, 2, 0, true)) < ItemCount)
                {
                    menu.Page = 2;
                    return QuestScriptUtil.ShowMenu(pc, this, TalkCannot, 0, 1, handler);
                }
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
                if (GiveReward(game, pc, obj) != 0)
                {
                    if (data.PayStep == 8)
                    {
                        pc.AddQuestAchievementCount(game, ID);
                        pc.UpdateQuestStatus(game, ID, 4, true, true);
                        pc.SaveQuestNow(game, ID);
                        CloseQuest(game, pc);
                        pc.TerminateMenu(game);
                        UpdateSpots(game, pc, obj);
                    }
                }
                else
                {
                    game.Quests.Server.Log(0x2000000, $"fail pay quest : {CodeName}[{ID}] -> {pc.Name}");
                }
            }
        }
        pc.TerminateMenu(game);
        return UpdateSpots(game, pc, obj);
    }

    /// <summary>Slot 63 (sub_9108B0, folded): CBasicQuest::DropGatherQuest.</summary>
    public override int DropQuest(Game game, PlayerCharacter pc, int nArg) => DropGatherQuest(game, pc, nArg);
}
