using System.Numerics;
using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Events;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;

namespace JmxVsro.GameServer.Quests.Content.Shapes;

/// <summary>
/// sChinsBoxConfig (QEVChinsBox.h): the set-up of a treasure box (slot 21).
/// </summary>
/// <param name="ID">dwID: the event ID (COURAGE 10141).</param>
/// <param name="TalkMenuItem">pszTalkMenuItem ("SN_QET_TQ_TREASUREBOX1").</param>
/// <param name="Npc">pszNPC ("NPC_TQ_TREASUREBOX1").</param>
/// <param name="Key">pszKey: the drop item ("ITEM_ETC_TREASUREBOX_KEY_COURAGE").</param>
/// <param name="KeyDropRatio">fKeyDropRatio: percent of a monster of the tomb (slot 38).</param>
/// <param name="Title">pszTitle ("SN_NPC_TQ_TREASUREBOX1_QS").</param>
/// <param name="Ratios">afRatio: the percent of the rewards 0 .. 8 of slot 25.</param>
public sealed record ChinsBoxConfig(uint ID, string TalkMenuItem, string Npc, string Key, float KeyDropRatio, string Title,
                                    float[] Ratios);

/// <summary>sChinsBoxEquip (QEVChinsBox.h): an equipment reward of slot 25 (the arguments of GiveEquipment).</summary>
/// <param name="Repairable">bRepairable: 0, the item gets MATTR_NOT_REPARABLE.</param>
/// <param name="Arg8">nArg8: AddItem_EXT's eighth argument (the plus).</param>
/// <param name="Kind">byKind: the kind of GetRandomRowNameByKind(9, kind).</param>
public readonly record struct ChinsBoxEquip(bool Repairable, int Arg8, byte Kind);

/// <summary>sChinsBoxReward (QEVChinsBox.h): the rewards of slot 25 by the drawn index.</summary>
/// <param name="HurtPercent">0: percent of the maximum HP taken (HurtPlayer).</param>
/// <param name="Gold">2: the gold.</param>
/// <param name="PotionCount">3: the count of <paramref name="Potion"/>.</param>
/// <param name="Potion">3: the potion.</param>
/// <param name="Recipe">4: one recipe.</param>
/// <param name="Equip">5 .. 8: the equipment.</param>
public sealed record ChinsBoxReward(float HurtPercent, uint Gold, uint PotionCount, string Potion, string Recipe,
                                    ChinsBoxEquip[] Equip);

/// <summary>
/// CQEVChinsBox / CQEVChinsBoxT&lt;TBox&gt; (QEVChinsBox.h / .inl, C134): the treasure boxes of the tomb of
/// Qin-Shi (QEV_CHINS_COURAGE_BOX, _TRIAL_BOX, _CHALLENGE_BOX, _HERO_BOX). The folded slots 30
/// (sub_914A60), 36 (sub_877A00) and 38 (sub_914420) of the four vftables, and the template slots 21 /
/// 25 with the constants of each box (<see cref="Config"/>, <see cref="RewardTable"/>).
/// </summary>
public abstract class QEVChinsBox : NormalEvent
{
    /// <summary>CNormalEvent::ctor with the code name.</summary>
    protected QEVChinsBox(string codeName) : base(codeName)
    {
    }

    /// <summary>TBox::s_Config: the set-up of the box.</summary>
    protected abstract ChinsBoxConfig Config { get; }

    /// <summary>TBox::s_Reward: the rewards of the box.</summary>
    protected abstract ChinsBoxReward RewardTable { get; }

    /// <summary>
    /// Slot 21 (CQEVChinsBoxT::SetupConfig; COURAGE 0x913680, TRIAL 0x913CC0, CHALLENGE 0x9145C0): nine
    /// pay items (all ITEM_ETC_HP_SPOTION_01, never given) with the ratios, the event ID, the talk
    /// menu item, a global event, the NPC, the key as the drop item, the answers, the title and the
    /// texts _04 / _05. 1.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        ChinsBoxConfig cfg = Config;
        PayItemCount = 9;
        RatioCount = 9;
        for (int i = 0; i < 9; ++i)
        {
            Ratios[i] = cfg.Ratios[i];
            PayItems[i] = "ITEM_ETC_HP_SPOTION_01";
        }
        ID = cfg.ID;
        TalkMenuItem = cfg.TalkMenuItem;
        GlobalEvent = 1;
        NpcCodeNames[0] = cfg.Npc;
        DropItems[0] = cfg.Key;
        DropRatios[0] = cfg.KeyDropRatio;
        Answers[0] = "SN_TALK_QEV_CH_EVENT_KISAENG_070214_B";
        Answers[1] = "SN_TALK_COMMON_EXIT";
        FirstNpcMenus[0] = cfg.Title;
        FirstNpcMenus[1] = "SN_TALK_QET_TQ_TREASUREBOX_04";
        FirstNpcMenus[2] = "SN_TALK_QET_TQ_TREASUREBOX_05";
        return 1;
    }

    /// <summary>
    /// Slot 25 (CQEVChinsBoxT::GiveEventItems; COURAGE 0x9139A0, TRIAL 0x9141E0, CHALLENGE 0x914B70,
    /// HERO 0x9151C0): without the key 0. The draw of 0 .. 100 against the summed ratios of the
    /// <see cref="NormalEvent.RatioCount"/> rewards (the first sum not below the draw; index 0 when
    /// none is): 0 HurtPlayer, 1 the guards (<see cref="SpawnRewardGuards"/>), 2 the gold (OffsetGold
    /// reason 1, then BackupData(128, 0)), 3 the potions, 4 one recipe, 5 .. 8 the equipment. A
    /// reward that does not give 1 ends with its result; else one key is deleted (a failed deletion
    /// asserts and is logged: 0). The reward's result.
    /// </summary>
    /// <remarks>
    /// The original passes the slot of the key in the low byte of a DWORD whose upper bytes are the
    /// event pointer's; the slot BYTE is passed here.
    /// </remarks>
    public override int GiveEventItems(Game game, PlayerCharacter pc)
    {
        ChinsBoxReward reward = RewardTable;
        if (QuestScriptUtil.InquireItem(game, pc, DropItems[0], 2, -1) == 0)
            return 0;
        int nIndex = 0;
        float fDraw = (float)(game.Quests.Server.Rand() / 32767.0);
        float fRoll = (float)(fDraw * 100.0 + 0.0);
        float fSum = 0.0f;
        for (int i = 0; i < RatioCount; ++i)
        {
            fSum += Ratios[i];
            if (fSum >= fRoll)
            {
                nIndex = i;
                break;
            }
        }
        int nResult;
        switch (nIndex)
        {
            case 0:
                nResult = HurtPlayer(pc, reward.HurtPercent);
                break;
            case 1:
                nResult = SpawnRewardGuards(game, pc);
                break;
            case 2:
                pc.QuestOffsetGold(game, reward.Gold, 1, 1, 1);
                game.BackupPlayer(pc, 128);
                nResult = 1;
                break;
            case 3:
                nResult = GiveItemCount(game, pc, reward.Potion, reward.PotionCount);
                break;
            case 4:
                nResult = GiveItemCount(game, pc, reward.Recipe, 1);
                break;
            case 5:
            case 6:
            case 7:
            case 8:
            {
                ChinsBoxEquip equip = reward.Equip[nIndex - 5];
                nResult = GiveEquipment(game, pc, equip.Repairable, equip.Arg8, equip.Kind);
                break;
            }
            default:
                return 0;
        }
        if (nResult != 1)
            return nResult;
        byte bySlot = unchecked((byte)QuestScriptUtil.InquireItem(game, pc, DropItems[0], 0, 0));
        ushort wResult = QuestScriptUtil.DeleteItem(game, pc, bySlot, 1, 0);
        if (wResult != 1)
        {
            Diagnostics.AssertFail("CQEVChinsBoxT::GiveEventItems: no key");
            game.Quests.Server.Log(0x1000000, $" don`t have EventItem! CharName[{pc.Name}] QuestID[{(int)ID}] code[{wResult}]");
            return 0;
        }
        return nResult;
    }

    /// <summary>
    /// Slot 30 (sub_914A60, folded in the four boxes; the NPC, the event, the kind, the player). Kind
    /// 0, page 0, the answer Answers[1]: no key (InquireSameItem count 0) the text NOT_ACHIEVED
    /// (m_psz854); a key and a free slot slot 25, then the menu closes (0); a key and no free slot
    /// INVENTORY_FULL (m_psz858). Kind 2 closes the menu (0). Else nKind - 2.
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
        string? text;
        if (QuestScriptUtil.InquireItem(game, pc, DropItems[0], 2, -1) == 0)
        {
            text = FirstNpcMenus[1];
        }
        else if (pc.FindEmptySlotNum(0, out _) == 0)
        {
            text = FirstNpcMenus[2];
        }
        else
        {
            GiveEventItems(game, pc);
            pc.TerminateMenu(game);
            return 0;
        }
        context.Page = 0;
        QuestEventRegistration? handler = nIndex >= 0 && nIndex < MaxNpcs ? NpcHandlers[nIndex, 0] : null;
        return QuestScriptUtil.ShowMenu(pc, ID, text, Answers, 1, 1, handler);
    }

    /// <summary>Slot 36 (sub_877A00, folded): event 1 to slot 30.</summary>
    public override int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        OnEvent30(game, obj, nEvent, nKind, other);

    /// <summary>
    /// Slot 38 (sub_914420, folded in the four boxes): a monster of the tomb (slot 195) killed by the
    /// player drops one key owned by the player by the key's drop ratio (8 times for a party
    /// monster, slot 193; CheckPercent, ForceDropItem). Without a key code name 0; an object that is
    /// no monster asserts. The last call's result.
    /// </summary>
    public override int OnEvent06(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (DropItems[0] == null || obj == null)
            return 0;
        if (!obj.IsChinsTombMonster)
            return 0;
        float fFactor = 1.0f;
        if (obj is not MonsterObject monster)
        {
            Diagnostics.AssertFail("CQEVChinsBox::OnEvent06: not a monster");
            return 0;
        }
        if (monster.IsPartyMonster)
            fFactor = 8.0f;
        float fPercent = DropRatios[0] * fFactor;
        if (!game.Quests.Server.CheckPercent(fPercent))
            return 0;
        uint dwOwnerID = (other as GameObject)?.GameID ?? 0;
        return monster.ForceDropItem(game, DropItems[0]!, 1, dwOwnerID, 0, false, false, 0, null);
    }

    /// <summary>
    /// The guards of reward 1 (C136): <see cref="SpawnGuards"/> with two MOB_TQ_TREASURE_GUARD_CLON
    /// (COURAGE / TRIAL); CHALLENGE and HERO spawn one MOB_TQ_TREASURE_GUARD (sub_9146E0).
    /// </summary>
    protected virtual int SpawnRewardGuards(Game game, PlayerCharacter pc) =>
        SpawnGuards(game, pc, "MOB_TQ_TREASURE_GUARD_CLON", 2);

    /// <summary>
    /// sub_9140F0 (CQEVChinsBox::HurtPlayer): a player loses the percent of its maximum HP: the new HP
    /// is cur - max * percent / 100 (at least 1.0), ConsumeHpMp(cur - (int)new, 0, 1), then the text
    /// _02. 1.
    /// </summary>
    public static int HurtPlayer(PlayerCharacter pc, float fPercent)
    {
        double dCur = pc.CurHP;
        double dFactor = fPercent / 100.0;
        double dMax = pc.MaxHP;
        double dHP = 1.0;
        if (!(1.0 > dCur - dMax * dFactor))
        {
            dCur = pc.CurHP;
            dMax = pc.MaxHP;
            dHP = dCur - dMax * dFactor;
        }
        int nCur = pc.CurHP;
        pc.ConsumeHpMp(nCur - (int)dHP, 0, 1);
        pc.SendQuestEventMessage("SN_TALK_QET_TQ_TREASUREBOX_02");
        return 1;
    }

    /// <summary>
    /// sub_913DE0 (CQEVChinsBox::SpawnGuards: two MOB_TQ_TREASURE_GUARD_CLON) and sub_9146E0
    /// (CQEV_CHINS_CHALLENGE_BOX::SpawnRewardGuards: one MOB_TQ_TREASURE_GUARD): the guards spawned in
    /// the world instance {1, 1} (kind 1, no tactics, the player's region and position, angle 0,
    /// radius 30, no owner, flags 6); after the last one the text _03 goes to the player: 1. No
    /// monster or a failed spawn: asserted, 0.
    /// </summary>
    public static int SpawnGuards(Game game, PlayerCharacter pc, string monster, int nCount)
    {
        uint dwRefObjID = game.Quests.Server.GetRefObjIDByCodeName(monster);
        if (dwRefObjID != 0)
        {
            NavPlace place = new(pc.Place.Region, pc.Place.Position);
            byte byCount = 0;
            for (;;)
            {
                if (game.Quests.Server.SpawnMonster(0x00010001, 1, unchecked((int)dwRefObjID), 0, place, 0, 30.0f, null, 6) == null)
                    break;
                if (++byCount >= nCount)
                {
                    pc.SendQuestEventMessage("SN_TALK_QET_TQ_TREASUREBOX_03");
                    return 1;
                }
            }
        }
        Diagnostics.AssertFail("CQEVChinsBox::SpawnGuards: " + monster);
        return 0;
    }

    /// <summary>
    /// sub_9149F0 (CQEVChinsBox::GiveItemCount): <paramref name="nCount"/> items given
    /// (AddItem_EXT, a new stack) after a non-zero count and a free slot. 1 on the result 1; 0
    /// without a count or a slot; else asserted, 0.
    /// </summary>
    public static int GiveItemCount(Game game, PlayerCharacter pc, string codeName, uint nCount)
    {
        if (nCount == 0 || pc.FindEmptySlotNum(0, out _) == 0)
            return 0;
        pc.AddItemExt(game, 0, codeName, unchecked((int)nCount), out ushort wResult, 0, 0, 0, 0, true);
        if (wResult == 1)
            return 1;
        Diagnostics.AssertFail("CQEVChinsBox::GiveItemCount: " + codeName);
        return 0;
    }

    /// <summary>
    /// CQEVChinsBoxT::GiveEquipment (sub_9137A0 / sub_913EF0 / sub_9147F0 / sub_914FC0, identical): a
    /// random equipment item of the kind (GetRandomRowNameByKind(9, kind)) given to a player with a
    /// free slot (plus <paramref name="nArg8"/>, a new stack), with MATTR_NOT_REPARABLE 1 unless
    /// <paramref name="bRepairable"/>. 1; 0 without a free slot or an item name, asserted 0 when
    /// AddItem_EXT fails.
    /// </summary>
    /// <remarks>
    /// GetRandomRowNameByKind is not ported (the event item table is not loaded: an empty name), so
    /// this gives nothing yet.
    /// </remarks>
    public static int GiveEquipment(Game game, PlayerCharacter pc, bool bRepairable, int nArg8, byte byKind)
    {
        if (pc.FindEmptySlotNum(0, out _) == 0)
            return 0;
        AddItemMagicOpt[]? options = bRepairable ? null : [new AddItemMagicOpt("MATTR_NOT_REPARABLE", 1, false)];   // sQuestParam: m_dwValue 1, m_dw20 0
        string item = game.Quests.Server.GetRandomRowNameByKind(9, byKind);
        if (item.Length == 0)
            return 0;
        pc.AddItemExt(game, 0, item, 1, out ushort wResult, 0, 0, 0, unchecked((byte)nArg8), true, 0, null, options);
        if (wResult != 1)
        {
            Diagnostics.AssertFail("CQEVChinsBoxT::GiveEquipment: " + item);
            return 0;
        }
        return 1;
    }
}
