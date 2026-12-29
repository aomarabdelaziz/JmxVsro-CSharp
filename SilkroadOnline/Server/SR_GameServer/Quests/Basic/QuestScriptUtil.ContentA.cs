using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Items.Enchant;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Engine;

namespace JmxVsro.GameServer.Quests.Basic;

// QuestScript (QuestScriptUtil.h): the accessors of the header's head and the helpers the quest
// classes of the content wave 2 (area A: the events, the special, tutorial, China, West China, Khotan
// and trade quests) use.
public static partial class QuestScriptUtil
{
    /// <summary>
    /// QuestScript::ShowMenu: IGObj::ShowMenu with the text and <paramref name="nAnswerCount"/> answers
    /// (kind 4; the handler of the NPC's event 1).
    /// </summary>
    public static int ShowMenu(PlayerCharacter pc, uint dwQuestID, string? text, IReadOnlyList<string?> answers,
                               int nAnswerCount, QuestEventRegistration? handler)
    {
        int nCount = Math.Min(nAnswerCount, answers.Count);
        string[] items = new string[Math.Max(nCount, 0)];
        for (int i = 0; i < items.Length; ++i)
            items[i] = answers[i] ?? string.Empty;
        return pc.ShowMenu(dwQuestID, 4, text ?? string.Empty, items, nAnswerCount, handler, null, 0);
    }

    /// <summary>
    /// QuestScript::ShowMenu with the answers of <paramref name="answers"/> from
    /// <paramref name="nFirst"/> (the original passes the address of an entry of the quest's answer
    /// array, e.g. &amp;m_apszAnswer[1]).
    /// </summary>
    public static int ShowMenu(PlayerCharacter pc, uint dwQuestID, string? text, string?[] answers, int nFirst,
                               int nAnswerCount, QuestEventRegistration? handler) =>
        ShowMenu(pc, dwQuestID, text, new ArraySegment<string?>(answers, nFirst, answers.Length - nFirst), nAnswerCount, handler);

    /// <summary>
    /// QuestScript::InquireItem: IGObj::InquireSameItem of the code name (kind 0, in the database
    /// items 1): <paramref name="nMode"/> 0 the slot of a stack, 1 the count of that stack, 2 the
    /// count of every stack; <paramref name="nArg4"/> 0 or -1 (the scripts pass both).
    /// </summary>
    public static int InquireItem(Game game, PlayerCharacter pc, string? codeName, int nMode, int nArg4) =>
        pc.InquireSameItem(game, 0, codeName, nMode, nArg4, true);

    /// <summary>QuestScript::DeleteItem: IGObj::DelItem_EXT of the slot (the last argument as the caller passes it); the WORD result.</summary>
    public static ushort DeleteItem(Game game, PlayerCharacter pc, int nSlot, int nCount, uint dwArg6)
    {
        InventoryOps.DelItemExt(game, pc, 0, unchecked((byte)nSlot), nCount, out ushort wResult, 0, dwArg6);
        return wResult;
    }

    /// <summary>QuestScript::IsInProgress: the quest is in progress (status 1, 7 or 8).</summary>
    public static bool IsInProgress(PlayerCharacter pc, uint dwQuestID)
    {
        byte byStatus = pc.GetQuestStatus(dwQuestID);
        return byStatus == 1 || byStatus == 7 || byStatus == 8;
    }

    /// <summary>
    /// QuestScript::TwoNPCTalk (sub_8E6440, C133; slot 22 of CQNO_WC_POTION_3 / 4, CQNO_WC_SMITH_3,
    /// CQNO_TQ_BAEKRYOUNG_5 / 13 and CQNO_RM_SLAVE2_2 by identical code folding; the quest implements
    /// <see cref="IQuestTwoNpcTalk"/>): the talk of the first NPC of the NPC list goes to the
    /// quest's slot 103 (OnFirstNPCTalk), the one of the second NPC to slot 104 (OnSecondNPCTalk).
    /// The slot's result, or the second CompareText's.
    /// </summary>
    /// <remarks>Without the NPC, the player or the NPC list (the original reads through them) 0.</remarks>
    public static int TwoNPCTalk<TQuest>(Game game, TQuest quest, GameObject? npc, int nEvent, int nKind, object? other)
        where TQuest : BasicQuest, IQuestTwoNpcTalk
    {
        if (npc == null || other is not PlayerCharacter pc || quest.NpcList is not { } list)
            return 0;
        string code = BasicQuest.CodeNameOf(npc) ?? string.Empty;
        if (QuestServer.CompareText(code, list.Npcs[0] ?? string.Empty) == 0)
            return quest.OnFirstNPCTalk(game, npc, nEvent, nKind, pc);
        int nResult = QuestServer.CompareText(code, list.Npcs[1] ?? string.Empty);
        if (nResult == 0)
            return quest.OnSecondNPCTalk(game, npc, nEvent, nKind, pc);
        return nResult;
    }

    /// <summary>
    /// QuestScript::GiveArmorPiece (template Q035, C130; sub_8859D0 CQTUTORIAL2_EU_3::GiveHelmet,
    /// sub_880E00 CQTUTORIAL2_CH_4, sub_887110 CQTUTORIAL2_EU_4): the armour piece of the player's
    /// gender (147: 1 man, 0 woman; another gives nothing) and armour type (146:
    /// <paramref name="byClothes"/> clothes, <paramref name="byLight"/> light, else heavy) is given
    /// (AddItem_EXT kind 0, 1 piece, new stack). <paramref name="items"/>: man clothes / light /
    /// heavy, woman clothes / light / heavy. True when the result is 1; <paramref name="wResult"/>
    /// keeps the caller's value when nothing is given.
    /// </summary>
    public static bool GiveArmorPiece(Game game, ref ushort wResult, PlayerCharacter pc, IReadOnlyList<string> items,
                                      byte byClothes = 9, byte byLight = 10)
    {
        byte byArmor = pc.GetCurArmorType(null);
        int nBase = -1;
        if (pc.GetGender() != 0)
        {
            if (pc.GetGender() == 1)
                nBase = 0;
        }
        else
        {
            nBase = 3;
        }
        if (nBase >= 0)
        {
            int nIndex = byArmor == byClothes ? 0 : (byArmor == byLight ? 1 : 2);
            pc.AddItemExt(game, 0, items[nBase + nIndex], 1, out wResult, 0, 0, 0, 0, true);
        }
        return wResult == 1;
    }

    /// <summary>
    /// QuestScript::PlainTalk (sub_8A5CA0, C137; slot 22 of CQNO_KT_ACCESSORY_2, CQNO_KT_ACCESSORY_3
    /// and CQNO_KT_SMITH_3, one body by identical code folding; QNO_KT_ACCESSORY_2.cpp): the talk of a
    /// quest with one NPC (handler 0) from the quest's texts, without script, mission talks or a party
    /// test. Kind 0: status 4: a used-up repeat count (RepeatMax &gt; 0, RepeatLeft 0) shows TalkRepeat
    /// (page 2), else TalkProgress with accept / deny (page 1); running (1 / 7 / 8): the first talk
    /// only marks the data started, closes the menu and updates the spots; later without a reward
    /// (slot 59) TalkCannot (page 0); with one pay step 1, saved, then the reward window TalkReward
    /// (page 3) or, when slot 66 fails, TalkFail (page 0); status 2: the reward window (page 3). Kind
    /// 1: the spots (the menu stays). Kind 2, status 4: page 1 (page 2 first): the accept starts the
    /// quest when PrepareQuestData gives 1 (slot 61, TalkAccept; another result returns), the deny
    /// shows TalkNoReward; page 2 closes the menu and updates the spots. Kind 2, another status: page 3
    /// pays (pay step 1, saved, slot 65 with 1; logged on failures); then the menu closed, COMMON_END
    /// after a pay (m_dw48C) and the spots. The last call's result (the binary returns void).
    /// </summary>
    /// <remarks>
    /// Without a player or the condition 0; a running quest without quest data (the original writes
    /// through NULL) returns 0.
    /// </remarks>
    public static int PlainTalk(Game game, BasicQuest quest, GameObject? npc, int nKind, object? other)
    {
        if (quest.Ready == 0 || other is not PlayerCharacter pc)
            return 0;
        uint dwID = quest.ID;
        QuestMenuContext menu = pc.Menu;
        QuestEventRegistration? handler = quest.NpcHandlers01[0];
        if (nKind == 0)
        {
            if (pc.GetQuestStatus(dwID) == 4)
            {
                if (quest.Condition is not { } cond)
                    return 0;
                if (cond.RepeatMax > 0 && cond.RepeatLeft == 0)
                {
                    menu.Page = 2;
                    return ShowMenu(pc, dwID, quest.TalkRepeat, quest.Answers, 0, 1, handler);
                }
                menu.Page = 1;
                return ShowMenu(pc, dwID, quest.TalkProgress, quest.Answers, 1, 2, handler);
            }
            if (IsInProgress(pc, dwID))
            {
                if (pc.GetQuestData(dwID) is not { } entry)
                    return 0;
                BasicQuestData data = new(entry.Data);
                if (data.Started != 1)
                {
                    data.Started = 1;
                    pc.TerminateMenu(game);
                    return quest.UpdateSpots(game, pc, npc);
                }
                if (quest.HasReward(game, pc) == 0)
                {
                    menu.Page = 0;
                    return ShowMenu(pc, dwID, quest.TalkCannot, quest.Answers, 0, 1, handler);
                }
                data.PayStep = 1;
                pc.SaveQuestNow(game, dwID);
                if (quest.CanPayQuest(game, pc) == 0)
                {
                    menu.Page = 0;
                    return ShowMenu(pc, dwID, quest.TalkFail, quest.Answers, 0, 1, handler);
                }
                int nResult = pc.ShowRewardWindow(dwID, 4, quest.TalkReward ?? string.Empty, handler);
                menu.Page = 3;
                return nResult;
            }
            if (pc.GetQuestStatus(dwID) != 2)
                return 0;
            menu.Page = 3;
            return pc.ShowRewardWindow(dwID, 4, quest.TalkReward ?? string.Empty, handler);
        }
        if (nKind == 1)
            return quest.UpdateSpots(game, pc, npc);
        if (nKind != 2)
            return 0;
        if (pc.GetQuestStatus(dwID) == 4)
        {
            if (menu.Page == 1)
            {
                uint dwResponse = menu.Response;
                menu.Page = 2;
                if (dwResponse != 5)
                    return ShowMenu(pc, dwID, quest.TalkNoReward, quest.Answers, 0, 1, handler);
                int nPrepared = pc.PrepareQuestData(game, dwID);
                if (nPrepared != 1)
                    return nPrepared;
                quest.StartQuest(game, pc);
                return ShowMenu(pc, dwID, quest.TalkAccept, quest.Answers, 0, 1, handler);
            }
            if (menu.Page != 2)
                return 0;
            pc.TerminateMenu(game);
            return quest.UpdateSpots(game, pc, npc);
        }
        bool bPaid = false;
        if (menu.Page == 3)
        {
            if (pc.GetQuestData(dwID) is not { } pay)
            {
                game.Quests.Server.Log(0x2000000, $"fail pay quest. because don`t have QuestData : {quest.CodeName}[{(int)dwID}] - >{pc.Name}");
            }
            else
            {
                new BasicQuestData(pay.Data).PayStep = 1;
                pc.SaveQuestNow(game, dwID);
                if (quest.PayQuest(game, pc, npc, 1) != 0)
                    bPaid = true;
                else
                    game.Quests.Server.Log(0x2000000, $"fail pay quest : {quest.CodeName}[{(int)dwID}] -> {pc.Name}");
            }
        }
        pc.TerminateMenu(game);
        if (bPaid && quest.Dw48C != 0)
            pc.SendQuestEventMessage("SN_TALK_COMMON_END");
        return quest.UpdateSpots(game, pc, npc);
    }
}
