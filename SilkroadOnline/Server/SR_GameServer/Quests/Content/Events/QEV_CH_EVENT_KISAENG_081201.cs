using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Events;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Events;

/// <summary>
/// CQEV_CH_EVENT_KISAENG_081201 (QEV_CH_EVENT_KISAENG_081201.h, C134, code in
/// QEV_WINTER_EVENT_2009.cpp; object g_QEV_CH_EVENT_KISAENG_081201 0xD245A0, dynamic initializer
/// sub_8764C0, template Q010): the event 10145, ten ITEM_ETC_E080723_ICETROPHY handed in at
/// NPC_CH_EVENT_KISAENG1 give one of 15 pay items drawn by the ratios (the counts from the count
/// vector: ten of the items 12 .. 14). The texts are KISAENG_070919's. Slot 36 is the folded
/// sub_877A00.
/// </summary>
public sealed class QEV_CH_EVENT_KISAENG_081201() : NormalEvent("QEV_CH_EVENT_KISAENG_081201")
{
    private const int PayItemTotal = 15;

    private static readonly string[] s_items =
    [
        "ITEM_ETC_ARCHEMY_MAGICSTONE_LUCK_09", "ITEM_ETC_ARCHEMY_MAGICSTONE_LUCK_08",
        "ITEM_ETC_ARCHEMY_REINFORCE_RECIPE_WEAPON_B", "ITEM_ETC_ARCHEMY_REINFORCE_RECIPE_SHIELD_B",
        "ITEM_ETC_ARCHEMY_REINFORCE_RECIPE_ARMOR_B", "ITEM_ETC_ARCHEMY_REINFORCE_RECIPE_ACCESSARY_B",
        "ITEM_ETC_E051123_EVATION_SCROLL", "ITEM_ETC_E051123_HIT_SCROLL",
        "ITEM_ETC_E051123_SPEED_UP_SCROLL", "ITEM_ETC_E051123_AGILITY_SCROLL",
        "ITEM_ETC_E051123_HP500_SCROLL", "ITEM_ETC_E051123_MP500_SCROLL", "ITEM_ETC_HP_SPOTION_01",
        "ITEM_ETC_MP_SPOTION_01", "ITEM_ETC_ALL_SPOTION_01",
    ];

    private static readonly int[] s_counts = [1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 10, 10, 10];

    private static readonly float[] s_ratios =
        [1.0f, 5.0f, 1.0f, 5.0f, 3.0f, 5.0f, 7.0f, 7.0f, 7.0f, 7.0f, 10.0f, 10.0f, 13.0f, 13.0f, 6.0f];

    /// <summary>
    /// vf21 (0x876530): the pay item counts resized to 15 (-1), then per item (an index at or above
    /// the pay item count asserts) the code name, the count, the ratio. Then the drop item, the NPC
    /// and the texts (the 070919 ones). 1.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        ID = 10145;
        TalkMenuItem = "SN_QEV_CH_EVENT_KISAENG_081201";
        RatioCount = PayItemTotal;
        PayItemCount = PayItemTotal;
        while (PayItemCounts.Count < PayItemTotal)
            PayItemCounts.Add(-1);
        if (PayItemCounts.Count > PayItemTotal)
            PayItemCounts.RemoveRange(PayItemTotal, PayItemCounts.Count - PayItemTotal);
        for (int i = 0; i < PayItemTotal; ++i)
        {
            if (PayItemCount <= i)
                Diagnostics.AssertFail("CQEV_CH_EVENT_KISAENG_081201::SetupConfig: pay item index");
            PayItems[i] = s_items[i];
            PayItemCounts[i] = s_counts[i];
            Ratios[i] = s_ratios[i];
        }
        DropItemCount2 = 1;
        DropRatios[0] = 0.0f;
        DropItems[0] = "ITEM_ETC_E080723_ICETROPHY";
        NpcCodeNames[0] = "NPC_CH_EVENT_KISAENG1";
        Answers[0] = "SN_TALK_QEV_CH_EVENT_KISAENG_070919_B";
        Answers[1] = "SN_TALK_COMMON_EXIT";
        FirstNpcMenus[0] = "SN_NPC_CH_EVENT_KISAENG1_QS";
        FirstNpcMenus[5] = "SN_TALK_QEV_CH_EVENT_KISAENG_070919_A";
        FirstNpcMenus[1] = "SN_TALK_QEV_CH_EVENT_KISAENG_070919_E";
        FirstNpcMenus[2] = "SN_TALK_QEV_CH_EVENT_KISAENG_070919_D";
        FirstNpcMenus[3] = "SN_TALK_QEV_CH_EVENT_KISAENG_070919_C";
        return 1;
    }

    /// <summary>
    /// vf30 (0x8769A0; the NPC, the event, the kind, the player). Kind 0 (page 0, the answer
    /// Answers[1]): fewer than ten trophies _E; a full inventory (the FindEmptySlotNum result
    /// 0x1807) _D; slot 25 gave: _C; else no menu (slot 25's result). Kind 2 closes the menu (0).
    /// Else nKind - 2.
    /// </summary>
    /// <remarks>Without a player (the original reads its menu context through NULL) 0.</remarks>
    public override int OnEvent30(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (other is not PlayerCharacter pc)
            return 0;
        QuestMenuContext context = pc.Menu;
        int nIndex = FindNPCIndex(obj);
        if (nKind != 0)
        {
            if (nKind == 2)
            {
                pc.TerminateMenu(game);
                return 0;
            }
            return nKind - 2;
        }
        QuestEventRegistration? handler = KisaengEvents.HandlerAt(this, nIndex);
        string? text;
        if (unchecked((uint)QuestScriptUtil.InquireItem(game, pc, DropItems[0], 2, -1)) < QEV_CH_EVENT_KISAENG_070919.TrophiesPerItem)
        {
            text = FirstNpcMenus[1];
        }
        else
        {
            pc.FindEmptySlotNum(0, out ushort wResult);
            if (wResult == 0x1807)
            {
                text = FirstNpcMenus[2];
            }
            else
            {
                int nGiven = GiveEventItems(game, pc);
                if (nGiven != 1)
                    return nGiven;
                text = FirstNpcMenus[3];
            }
        }
        context.Page = 0;
        return QuestScriptUtil.ShowMenu(pc, ID, text, Answers, 1, 1, handler);
    }

    /// <summary>
    /// vf25 (0x876AE0): fewer than ten trophies or a full inventory (the FindEmptySlotNum result
    /// 0x1807): 0. The draw of 0 .. 100 against the summed ratios of the pay items (the first sum not
    /// below the draw; index 0 when none is) comes first; then ten trophies are deleted stack by
    /// stack (a failed deletion asserts and is logged: 0), then the drawn item with its count
    /// (another result than 1 asserts: 0). 1.
    /// </summary>
    /// <remarks>The original asserts without a player; the port's slot always has one.</remarks>
    public override int GiveEventItems(Game game, PlayerCharacter pc)
    {
        if (unchecked((uint)QuestScriptUtil.InquireItem(game, pc, DropItems[0], 2, -1)) < QEV_CH_EVENT_KISAENG_070919.TrophiesPerItem)
            return 0;
        pc.FindEmptySlotNum(0, out ushort wFree);
        if (wFree == 0x1807)
            return 0;
        int nIndex = 0;
        float fDraw = (float)(game.Quests.Server.Rand() / 32767.0);
        float fRoll = (float)(fDraw * 100.0 + 0.0);
        float fSum = 0.0f;
        for (int i = 0; i < PayItemCount; ++i)
        {
            fSum += Ratios[i];
            if (fSum >= fRoll)
            {
                nIndex = i;
                break;
            }
        }
        if (!KisaengEvents.TakeTrophies(game, this, pc, QEV_CH_EVENT_KISAENG_070919.TrophiesPerItem))
            return 0;
        int nCount = PayItemCounts[nIndex];
        pc.AddItemExt(game, 0, PayItems[nIndex], nCount, out ushort wResult, 0, 0, 0, 0, true);
        if (wResult == 1)
            return 1;
        Diagnostics.AssertFail("CQEV_CH_EVENT_KISAENG_081201::GiveEventItems: " + PayItems[nIndex]);
        return 0;
    }

    /// <summary>sub_877A00 (slot 36, folded): event 1 to slot 30.</summary>
    public override int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        OnEvent30(game, obj, nEvent, nKind, other);
}
