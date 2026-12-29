using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Events;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Events;

/// <summary>
/// CQEV_WINTER_EVENT_2009 (QEV_WINTER_EVENT_2009_Event.h, C133 porter, code in
/// QEV_WINTER_EVENT_2009.cpp; object g_QEV_WINTER_EVENT_2009 0xD24E90, dynamic initializer
/// sub_876D80, template Q010): the event 20000. MOB_EV_WINTER_SNOWMAN kills are noticed and drop
/// ITEM_ETC_E091216_SNOWFLAKE (50 %); at NPC_CH_EVENT_KISAENG1 one ITEM_ETC_E091216_PINE and ten
/// snowflakes buy a pay item (35, drawn by the ratios), as often as the items last.
/// </summary>
public sealed class QEV_WINTER_EVENT_2009() : NormalEvent("QEV_WINTER_EVENT_2009")
{
    private const int PayItemTotal = 35;

    private static readonly string[] s_items =
    [
        "ITEM_EVENT_AVATAR_M_NEWHALLOWEEN", "ITEM_EVENT_AVATAR_M_NEWHALLOWEEN_ATTACH",
        "ITEM_EVENT_AVATAR_M_NEWHALLOWEEN_HAT", "ITEM_EVENT_AVATAR_W_NEWHALLOWEEN",
        "ITEM_EVENT_AVATAR_W_NEWHALLOWEEN_ATTACH", "ITEM_EVENT_AVATAR_W_NEWHALLOWEEN_HAT",
        "ITEM_EU_AXE_11_A", "ITEM_EU_CROSSBOW_11_A", "ITEM_EU_DAGGER_11_A", "ITEM_EU_DARKSTAFF_11_A",
        "ITEM_EU_HARP_11_A", "ITEM_EU_STAFF_11_A", "ITEM_EU_SWORD_11_A", "ITEM_EU_TSTAFF_11_A",
        "ITEM_EU_TSWORD_11_A", "ITEM_CH_BLADE_11_A", "ITEM_CH_BOW_11_A", "ITEM_CH_SPEAR_11_A",
        "ITEM_CH_SWORD_11_A", "ITEM_CH_TBLADE_11_A", "ITEM_EVENT_BALLOON_A_EDENP_DMG_ABS",
        "ITEM_EVENT_BALLOON_A_EDENP_DMG_UP", "ITEM_EVENT_BALLOON_B_EDENP_INT",
        "ITEM_EVENT_BALLOON_B_EDENP_STR", "ITEM_EVENT_DAMAGE_ABS_20P_SCROLL",
        "ITEM_EVENT_DAMAGE_INC_20P_SCROLL", "ITEM_EVENT_GLOBAL_CHATTING",
        "ITEM_EVENT_REVERSE_RETURN_SCROLL", "ITEM_EVENT_RETURN_SCROLL_HIGH_SPEED",
        "ITEM_EVENT_REPAIR_HAMMER", "ITEM_EVENT_COS_C_SCARABAEUS_SCROLL",
        "ITEM_EVENT_COS_C_WILDPIG_SCROLL", "ITEM_EVENT_COS_C_OSTRICH_SCROLL",
        "ITEM_EVENT_COS_C_PEGASUS_SCROLL", "ITEM_EVENT_COS_C_RUDOLPH",
    ];

    private static readonly float[] s_ratios =
    [
        0.05f, 0.045f, 0.045f, 0.045f, 0.045f, 0.045f, 0.045f, 0.045f, 0.045f, 0.045f,
        0.045f, 0.045f, 0.045f, 0.045f, 0.045f, 0.045f, 0.045f, 0.045f, 0.045f, 0.045f,
        5.0f, 5.0f, 5.0f, 5.0f, 5.0f, 5.0f, 5.0f, 4.095f, 15.0f, 15.0f,
        6.0f, 6.0f, 6.0f, 6.0f, 6.0f,
    ];

    /// <summary>+8E4 m_dwSnowmanRefObjID: the ID of MOB_EV_WINTER_SNOWMAN.</summary>
    public uint SnowmanRefObjID;
    /// <summary>+8E8 m_dwFlakesPerItem: 10, the snowflakes one exchange takes.</summary>
    public uint FlakesPerItem;
    /// <summary>+8EC m_byServerEventSystem: the shard's bServerEventSystem (the notices).</summary>
    public byte ServerEventSystem;

    /// <summary>
    /// vf21 (0x876DF0): the pay item counts resized to 35 (-1), then per item (an index at or above
    /// the pay item count asserts) the code name, the count 1, the ratio. Then the drop items, the
    /// NPC, the texts and the snowman. 1; 0 (asserted) without the snowman object.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        ID = 20000;
        TalkMenuItem = "SN_QEV_SERVER_EVENT_QUEST_A";
        RatioCount = PayItemTotal;
        PayItemCount = PayItemTotal;
        while (PayItemCounts.Count < PayItemTotal)
            PayItemCounts.Add(-1);
        if (PayItemCounts.Count > PayItemTotal)
            PayItemCounts.RemoveRange(PayItemTotal, PayItemCounts.Count - PayItemTotal);
        for (int i = 0; i < PayItemTotal; ++i)
        {
            if (PayItemCount <= i)
                Diagnostics.AssertFail("CQEV_WINTER_EVENT_2009::SetupConfig: pay item index");
            PayItems[i] = s_items[i];
            PayItemCounts[i] = 1;
            Ratios[i] = s_ratios[i];
        }
        DropRatios[0] = 50.0f;
        DropRatios[1] = 0.0f;
        DropItemCount2 = 1;
        DropItems[0] = "ITEM_ETC_E091216_SNOWFLAKE";
        DropItems[1] = "ITEM_ETC_E091216_PINE";
        NpcCodeNames[0] = "NPC_CH_EVENT_KISAENG1";
        Answers[0] = "SN_TALK_QEV_SERVER_EVENT_QUEST_B";
        Answers[1] = "SN_TALK_COMMON_EXIT";
        FirstNpcMenus[0] = "SN_NPC_CH_EVENT_KISAENG1_QS";
        FirstNpcMenus[5] = "SN_TALK_QEV_SERVER_EVENT_QUEST_A";
        FirstNpcMenus[1] = "SN_TALK_QEV_SERVER_EVENT_QUEST_E";
        FirstNpcMenus[2] = "SN_TALK_QEV_SERVER_EVENT_QUEST_D";
        FirstNpcMenus[3] = "SN_TALK_QEV_SERVER_EVENT_QUEST_C";
        if (game.RefData.FindRefObjByCodeName("MOB_EV_WINTER_SNOWMAN") is not { } refMob)
        {
            Diagnostics.AssertFail("CQEV_WINTER_EVENT_2009::SetupConfig: MOB_EV_WINTER_SNOWMAN");
            return 0;
        }
        SnowmanRefObjID = unchecked((uint)refMob.ID);
        FlakesPerItem = 10;
        ServerEventSystem = game.Quests.Server.GetShardInfo().ServerEventSystem;
        return 1;
    }

    /// <summary>
    /// vf30 (0x877A10; the NPC, the event, the kind, the player). No NPC or no player: an assert, 0.
    /// Kind 0: the offer _A with the answers _B / exit (page 0). Kind 2, page 0 with the answer 5:
    /// fewer than ten snowflakes or no pine show _E (page 1); a full inventory (the FindEmptySlotNum
    /// result 0x1807) _D; else slot 25: _C when it gave, else _E (page 1). Page 0 with the answer 6
    /// or page 1 close the menu. The call's result, else 0.
    /// </summary>
    public override int OnEvent30(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (obj == null || other is not PlayerCharacter pc)
        {
            Diagnostics.AssertFail("CQEV_WINTER_EVENT_2009::OnEvent30: no NPC or menu context");
            return 0;
        }
        QuestMenuContext context = pc.Menu;
        int nIndex = FindNPCIndex(obj);
        QuestEventRegistration? handler = KisaengEvents.HandlerAt(this, nIndex);
        if (nKind == 0)
        {
            context.Page = 0;
            return QuestScriptUtil.ShowMenu(pc, ID, FirstNpcMenus[5], Answers, 0, 2, handler);
        }
        if (nKind != 2)
            return 0;
        if (context.Page != 0 || context.Response != 5)
        {
            if ((context.Page == 0 && context.Response == 6) || context.Page == 1)
                pc.TerminateMenu(game);
            return 0;
        }
        if (FlakesPerItem > unchecked((uint)QuestScriptUtil.InquireItem(game, pc, DropItems[0], 2, -1)))
        {
            context.Page = 1;
            return QuestScriptUtil.ShowMenu(pc, ID, FirstNpcMenus[1], Answers, 1, 1, handler);
        }
        if (QuestScriptUtil.InquireItem(game, pc, DropItems[1], 2, -1) == 0)
        {
            context.Page = 1;
            return QuestScriptUtil.ShowMenu(pc, ID, FirstNpcMenus[1], Answers, 1, 1, handler);
        }
        pc.FindEmptySlotNum(0, out ushort wResult);
        if (wResult == 0x1807)
        {
            context.Page = 1;
            return QuestScriptUtil.ShowMenu(pc, ID, FirstNpcMenus[2], Answers, 1, 1, handler);
        }
        int nGiven = GiveEventItems(game, pc);
        context.Page = 1;
        string? text = nGiven == 1 ? FirstNpcMenus[3] : FirstNpcMenus[1];
        return QuestScriptUtil.ShowMenu(pc, ID, text, Answers, 1, 1, handler);
    }

    /// <summary>
    /// vf25 (0x877C50): fewer snowflakes than <see cref="FlakesPerItem"/>: 0. Then while the player
    /// has that many: stop at a full inventory (0x1807) or without a pine; one pine deleted, ten
    /// snowflakes deleted stack by stack (each search starts at the slot found before), one pay item
    /// by a draw of 0 .. 100 against the summed ratios with its count. A failed deletion or
    /// AddItem_EXT is logged ("Failed to del item. ..." / "Failed to add item. ...", 0x2000001) and
    /// asserted: 0. 0 when nothing was given; else, with the server event system, the middleman is
    /// told the count (NotifyDetectingCount). 1.
    /// </summary>
    /// <remarks>
    /// When no ratio sum reaches the draw, the original reads the count past the vector (vector::at
    /// throws out_of_range); the port asserts and stops with 0.
    /// </remarks>
    public override int GiveEventItems(Game game, PlayerCharacter pc)
    {
        byte bySlotFrom = 0;
        int nGiven = 0;
        uint nTotal = unchecked((uint)QuestScriptUtil.InquireItem(game, pc, DropItems[0], 2, 0));
        if (nTotal < FlakesPerItem)
            return 0;
        do
        {
            pc.FindEmptySlotNum(0, out ushort wResult);
            if (wResult == 0x1807)
                break;
            byte byPine = unchecked((byte)QuestScriptUtil.InquireItem(game, pc, DropItems[1], 0, -1));
            if (byPine == 0xFF)
                break;
            wResult = QuestScriptUtil.DeleteItem(game, pc, byPine, 1, 0);
            if (wResult != 1)
                return FailDelete(game, pc, wResult);
            uint nLeft = 10;
            do
            {
                byte bySlot = unchecked((byte)QuestScriptUtil.InquireItem(game, pc, DropItems[0], 0, bySlotFrom));
                bySlotFrom = bySlot;
                if (bySlot == 0xFF)
                    break;
                uint nCount = unchecked((uint)QuestScriptUtil.InquireItem(game, pc, DropItems[0], 1, bySlot));
                if (nCount >= nLeft)
                    nCount = nLeft;
                wResult = QuestScriptUtil.DeleteItem(game, pc, bySlot, unchecked((int)nCount), 0);
                if (wResult != 1)
                    return FailDelete(game, pc, wResult);
                nTotal -= nCount;
                nLeft -= nCount;
            }
            while (nLeft != 0);
            float fDraw = (float)(game.Quests.Server.Rand() / 32767.0);
            float fRoll = (float)(fDraw * 100.0 + 0.0);
            float fSum = 0.0f;
            int nIndex = 0;
            for (; nIndex < PayItemCount; ++nIndex)
            {
                fSum += Ratios[nIndex];
                if (fSum >= fRoll)
                    break;
            }
            if (nIndex >= PayItemCounts.Count)
            {
                Diagnostics.AssertFail("CQEV_WINTER_EVENT_2009::GiveEventItems: vector::at out_of_range");
                return 0;
            }
            int nItemCount = PayItemCounts[nIndex];
            pc.AddItemExt(game, 0, PayItems[nIndex], nItemCount, out wResult, 0, 0, 0, 0, true);
            if (wResult != 1)
            {
                game.Quests.Server.Log(0x2000001, $"Failed to add item. CharName[{pc.Name}] QuestID[{(int)ID}] ErrorCode[{wResult}]");
                Diagnostics.AssertFail("CQEV_WINTER_EVENT_2009::GiveEventItems: add item");
                return 0;
            }
            ++nGiven;
        }
        while (nTotal >= FlakesPerItem);
        if (nGiven == 0)
            return 0;
        if (ServerEventSystem == 1)
            game.ServerEvents.NotifyDetectingCount(game, ID, pc.JID, unchecked((uint)nGiven));
        return 1;
    }

    // The log and assert of a failed deletion of vf25.
    private int FailDelete(Game game, PlayerCharacter pc, ushort wResult)
    {
        game.Quests.Server.Log(0x2000001, $"Failed to del item. CharName[{pc.Name}] QuestID[{(int)ID}] ErrorCode[{wResult}]");
        Diagnostics.AssertFail("CQEV_WINTER_EVENT_2009::GiveEventItems: del item");
        return 0;
    }

    /// <summary>sub_877A00 (slot 36, folded): event 1 to slot 30.</summary>
    public override int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        OnEvent30(game, obj, nEvent, nKind, other);

    /// <summary>
    /// vf37 (0x877950, event 4; the player, the event, the kind, the monster). No player or no
    /// monster: an assert; another class than a monster: logged ("OnEVENT_KILL_MONSTER!!
    /// Winter_Event_2009. Monster[%d] is not monster class.", 0x2000001) and asserted. A snowman gets
    /// the event's event 6 handler (RegisterEventHandler(1, ID, 6)); with the server event system
    /// the middleman is told the player's JID (NotifyDetecting). 0.
    /// </summary>
    public override int OnEvent04(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (obj == null || other is not GameObject mob)
        {
            Diagnostics.AssertFail("CQEV_WINTER_EVENT_2009::OnEvent04: no player or monster");
            return 0;
        }
        if (!mob.IsMonster)
        {
            game.Quests.Server.Log(0x2000001,
                $"OnEVENT_KILL_MONSTER!! Winter_Event_2009. Monster[{mob.Ref?.ID ?? 0}] is not monster class.");
            Diagnostics.AssertFail("CQEV_WINTER_EVENT_2009::OnEvent04: not a monster");
            return 0;
        }
        if (SnowmanRefObjID != unchecked((uint)(mob.Ref?.ID ?? 0)))
            return 0;
        mob.RegisterEventHandler(1, ID, 6);
        if (ServerEventSystem == 1)
            game.ServerEvents.NotifyDetecting(game, ID, (obj as PlayerObject)?.JID ?? 0);
        return 0;
    }

    /// <summary>
    /// vf38 (0x877870, event 6; the monster, the event, the kind, the player). With the drop item, a
    /// monster and a player: another class than a monster is logged ("OnEVENT_MONSTER_DROP_ITEM!!
    /// Winter Event 2009. Monster[%d] is not monster class.", 0x2000001) and asserted; a snowman
    /// drops the drop item count (m_nDropItemCount2) of snowflakes for the player by the drop ratio
    /// (CheckPercent). 0 (the binary returns void).
    /// </summary>
    public override int OnEvent06(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (DropItems[0] == null || obj == null || other is not GameObject player)
            return 0;
        if (!obj.IsMonster || obj is not CharacterObject mob)
        {
            game.Quests.Server.Log(0x2000001,
                $"OnEVENT_MONSTER_DROP_ITEM!! Winter Event 2009. Monster[{obj.Ref?.ID ?? 0}] is not monster class.");
            Diagnostics.AssertFail("CQEV_WINTER_EVENT_2009::OnEvent06: not a monster");
            return 0;
        }
        if (SnowmanRefObjID != unchecked((uint)(obj.Ref?.ID ?? 0)))
            return 0;
        if (!game.Quests.Server.CheckPercent(DropRatios[0]))
            return 0;
        mob.ForceDropItem(game, DropItems[0]!, DropItemCount2, player.GameID, 0, false, false, 0, null);
        return 0;
    }
}
