using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Events;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Events;

/// <summary>
/// CQEV_CH_EVENT_KISAENG_070919 (QEV_CH_EVENT_KISAENG_070919.h, code in QEV_WINTER_EVENT_2009.cpp;
/// object g_QEV_CH_EVENT_KISAENG_070919 0xD23CB0, dynamic initializer sub_875EC0, template Q010):
/// the event 10077, ten ITEM_ETC_E070919_TROPHY handed in at NPC_CH_EVENT_KISAENG1 give one of 16
/// pay items drawn by the ratios (ten of the items 13 .. 15).
/// </summary>
/// <remarks>Not in the registry of the original (QuestScriptObjects.h): the class is ported, no object is made.</remarks>
public sealed class QEV_CH_EVENT_KISAENG_070919() : NormalEvent("QEV_CH_EVENT_KISAENG_070919")
{
    /// <summary>The trophies one exchange takes.</summary>
    internal const int TrophiesPerItem = 10;

    /// <summary>vf21 (0x875F30): the ID, the pay items and ratios (percent), the NPC, the drop item, the texts. The stores in the binary's order. 1.</summary>
    public override int SetupConfig(Game game)
    {
        Ratios[0] = 0.3f;
        PayItemCount = 16;
        RatioCount = 16;
        Ratios[1] = 0.7f;
        ID = 10077;
        TalkMenuItem = "SN_QEV_CH_EVENT_KISAENG_070919";
        Ratios[2] = 5.0f;
        PayItems[0] = "ITEM_ETC_ARCHEMY_MAGICSTONE_LUCK_09";
        PayItems[1] = "ITEM_ETC_ARCHEMY_MAGICSTONE_LUCK_08";
        Ratios[3] = 1.0f;
        PayItems[2] = "ITEM_ETC_ARCHEMY_MAGICSTONE_LUCK_07";
        PayItems[3] = "ITEM_ETC_ARCHEMY_REINFORCE_RECIPE_WEAPON_B";
        PayItems[4] = "ITEM_ETC_ARCHEMY_REINFORCE_RECIPE_SHIELD_B";
        Ratios[4] = 5.0f;
        PayItems[5] = "ITEM_ETC_ARCHEMY_REINFORCE_RECIPE_ARMOR_B";
        PayItems[6] = "ITEM_ETC_ARCHEMY_REINFORCE_RECIPE_ACCESSARY_B";
        Ratios[5] = 3.0f;
        PayItems[7] = "ITEM_ETC_E051123_EVATION_SCROLL";
        PayItems[8] = "ITEM_ETC_E051123_HIT_SCROLL";
        Ratios[6] = 5.0f;
        PayItems[9] = "ITEM_ETC_E051123_SPEED_UP_SCROLL";
        PayItems[10] = "ITEM_ETC_E051123_AGILITY_SCROLL";
        Ratios[7] = 7.0f;
        PayItems[11] = "ITEM_ETC_E051123_HP500_SCROLL";
        Ratios[8] = 7.0f;
        PayItems[12] = "ITEM_ETC_E051123_MP500_SCROLL";
        Ratios[9] = 7.0f;
        PayItems[13] = "ITEM_ETC_HP_SPOTION_01";
        Ratios[10] = 7.0f;
        PayItems[14] = "ITEM_ETC_MP_SPOTION_01";
        PayItems[15] = "ITEM_ETC_ALL_SPOTION_01";
        Ratios[11] = 10.0f;
        NpcCodeNames[0] = "NPC_CH_EVENT_KISAENG1";
        Ratios[12] = 10.0f;
        DropItems[0] = "ITEM_ETC_E070919_TROPHY";
        Answers[0] = "SN_TALK_QEV_CH_EVENT_KISAENG_070910_B";
        Ratios[13] = 13.0f;
        Answers[1] = "SN_TALK_COMMON_EXIT";
        Ratios[14] = 13.0f;
        FirstNpcMenus[0] = "SN_NPC_CH_EVENT_KISAENG1_QS";
        FirstNpcMenus[5] = "SN_TALK_QEV_CH_EVENT_KISAENG_070919_A";
        Ratios[15] = 6.0f;
        FirstNpcMenus[1] = "SN_TALK_QEV_CH_EVENT_KISAENG_070919_E";
        FirstNpcMenus[2] = "SN_TALK_QEV_CH_EVENT_KISAENG_070919_D";
        DropRatios[0] = 0.0f;
        FirstNpcMenus[3] = "SN_TALK_QEV_CH_EVENT_KISAENG_070919_C";
        return 1;
    }

    /// <summary>
    /// vf30 (0x8760F0; the NPC, the event, the kind, the player). Kind 0 (page 0, the answer
    /// Answers[1]): ten trophies and a free slot: slot 25 gives the pay item (the done text _C;
    /// another result than 1 asserts and closes the menu, 0); no free slot: the inventory-full text
    /// _D; fewer trophies: _E. Kind 2 closes the menu (0). Else nKind - 2.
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
        if (unchecked((uint)QuestScriptUtil.InquireItem(game, pc, DropItems[0], 2, -1)) < TrophiesPerItem)
        {
            text = FirstNpcMenus[1];
        }
        else if (pc.FindEmptySlotNum(0, out _) == 0)
        {
            text = FirstNpcMenus[2];
        }
        else if (GiveEventItems(game, pc) == 1)
        {
            text = FirstNpcMenus[3];
        }
        else
        {
            Diagnostics.AssertFail("CQEV_CH_EVENT_KISAENG_070919::OnEvent30: not given");
            pc.TerminateMenu(game);
            return 0;
        }
        context.Page = 0;
        return QuestScriptUtil.ShowMenu(pc, ID, text, Answers, 1, 1, handler);
    }

    /// <summary>
    /// vf25 (0x876240): more than one free slot needs ten trophies (0; with one free slot or none the
    /// count is not asked). A pay item by a draw of 0 .. 100 against the summed ratios (the first sum
    /// not below the draw; index 0 when none is): one, ten of the items 13 .. 15 (AddItem_EXT;
    /// another result than 1 asserts: 0). Then ten trophies are deleted, stack by stack (a failed
    /// deletion asserts and is logged: 0). 1.
    /// </summary>
    public override int GiveEventItems(Game game, PlayerCharacter pc)
    {
        if (pc.FindEmptySlotNum(0, out _) > 1 &&
            unchecked((uint)QuestScriptUtil.InquireItem(game, pc, DropItems[0], 2, -1)) < TrophiesPerItem)
            return 0;
        float fDraw = (float)(game.Quests.Server.Rand() / 32767.0);
        float fRoll = (float)(fDraw * 100.0 + 0.0);
        float fSum = 0.0f;
        int nIndex = 0;
        int nCount = 1;
        for (int i = 0; i < RatioCount; ++i)
        {
            fSum += Ratios[i];
            if (fSum >= fRoll)
            {
                nIndex = i;
                if (i >= 13 && i <= 15)
                    nCount = 10;
                break;
            }
        }
        pc.AddItemExt(game, 0, PayItems[nIndex], nCount, out ushort wResult, 0, 0, 0, 0, true);
        if (wResult != 1)
        {
            Diagnostics.AssertFail("CQEV_CH_EVENT_KISAENG_070919::GiveEventItems: " + PayItems[nIndex]);
            return 0;
        }
        return KisaengEvents.TakeTrophies(game, this, pc, TrophiesPerItem) ? 1 : 0;
    }

    /// <summary>sub_877A00 (slot 36, folded): event 1 to slot 30.</summary>
    public override int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        OnEvent30(game, obj, nEvent, nKind, other);
}

/// <summary>The trophy exchange the KISAENG and winter events repeat (one copy per slot in the original).</summary>
internal static class KisaengEvents
{
    /// <summary>The first registration of the NPC of the index (m_aadwNPCHandler[nIndex][0]); null for the count of a missing NPC.</summary>
    public static QuestEventRegistration? HandlerAt(NormalEvent ev, int nIndex) =>
        nIndex >= 0 && nIndex < NormalEvent.MaxNpcs ? ev.NpcHandlers[nIndex, 0] : null;

    /// <summary>
    /// The take loop of vf25 (0x876240 / 0x876AE0 / 0x877C50): <paramref name="nCount"/> items of the
    /// drop item deleted stack by stack (a larger stack loses what is left, a smaller one goes
    /// whole). A failed deletion asserts and logs " don`t have EventItem! CharName[%s] QuestID[%d]
    /// code[%d]" (0x1000000): false.
    /// </summary>
    /// <remarks>The original passes the slot in the low byte of a stack DWORD; the slot BYTE is passed here.</remarks>
    public static bool TakeTrophies(Game game, NormalEvent ev, PlayerCharacter pc, uint nCount)
    {
        uint nLeft = nCount;
        do
        {
            byte bySlot = unchecked((byte)QuestScriptUtil.InquireItem(game, pc, ev.DropItems[0], 0, 0));
            uint nStack = unchecked((uint)QuestScriptUtil.InquireItem(game, pc, ev.DropItems[0], 1, 0));
            ushort wResult;
            if (nStack > nLeft)
            {
                wResult = QuestScriptUtil.DeleteItem(game, pc, bySlot, unchecked((int)nLeft), 0);
                nLeft = 0;
            }
            else
            {
                wResult = QuestScriptUtil.DeleteItem(game, pc, bySlot, -1, 0);
                nLeft -= nStack;
            }
            if (wResult != 1)
            {
                Diagnostics.AssertFail(ev.CodeName + "::GiveEventItems: no event item");
                game.Quests.Server.Log(0x1000000, $" don`t have EventItem! CharName[{pc.Name}] QuestID[{(int)ev.ID}] code[{wResult}]");
                return false;
            }
        }
        while (nLeft != 0);
        return true;
    }
}
