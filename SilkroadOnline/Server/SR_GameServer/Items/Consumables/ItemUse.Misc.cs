using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Skills;
using JmxVsro.GameServer.Util;
using JmxVsro.GameServer.World;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;
using JmxVsro.ServerCommon.Shard;

namespace JmxVsro.GameServer.Items.Consumables;

// The item effects of GItemExpendable.cpp, GItemEquip.cpp and GItemMonsterCapsule.cpp that act on
// the player alone: the monster capsule, the avatar items (activation, period), the instance world
// entry, the static avatar, the skill items, the resurrection, the repair and mutation items, and
// the Hwan items of the used item limits.
public static partial class ItemUse
{
    /// <summary>The 0x3078 message of an avatar item's period: {BYTE kind 2, BYTE slot, int seconds left}.</summary>
    public const ushort MsgAvatarPeriod = 0x3078;
    /// <summary>The item log operation of a skill item (UseMiscItem TypeID4 1 .. 3).</summary>
    public const byte LogOpSkillItem = 0x6E;
    /// <summary>The item log operation of an avatar period item (UseMiscItem TypeID4 16).</summary>
    public const byte LogOpAvatarPeriod = 0x99;

    /// <summary>
    /// CGItemMonsterCapsule::DoJob (vf306, 0x493B90): the count becomes 1; a capsule of TypeID3 2 is
    /// used (<see cref="UseMonsterCapsule"/>), another asserts (0x183E). On success the count is 0
    /// (the capsule goes).
    /// </summary>
    private static ushort DoMonsterCapsuleJob(Game game, PlayerCharacter player, InventoryItem item, ref int nCount)
    {
        nCount = 1;
        ushort wResult = UseItemResult.CantUse;
        if (((item.TypeID >> 7) & 0xF) == 2)
            wResult = UseMonsterCapsule(game, player, item);
        else
            Diagnostics.AssertFail("CGItemMonsterCapsule::DoJob: TypeID3");
        if (wResult == UseItemResult.Ok)
            nCount = 0;
        return wResult;
    }

    /// <summary>
    /// CGItemMonsterCapsule::UseSummonOrScroll (vf307, 0x493C30): 2 in body mode 4, without item
    /// Data or a skill code name (Params[0]), or for an unknown skill; the skill on the owner with
    /// the item's serial and Data (5 when it fails); the hide buff ends. 1.
    /// </summary>
    private static ushort UseMonsterCapsule(Game game, PlayerCharacter player, InventoryItem item)
    {
        if (player.BodyMode == 4)
            return UseItemResult.Failed;
        string code = item.RefItem?.Params[0].Desc ?? string.Empty;
        if (item.Record.Data == 0 || code.Length == 0)
            return UseItemResult.Failed;
        if (game.Services.RefData.FindSkillByCodeName(code) is not { } refSkill)
            return UseItemResult.Failed;
        int nData = item.Record.Data;
        long nSerial = item.Record.Serial64;
        if (!game.SkillEngine.UseSkill(player, game.Skills.Find(unchecked((uint)refSkill.ID)), nSerial, unchecked((uint)nData)))
            return 5;
        player.SkillBlock.HideBuff?.End(0);
        return UseItemResult.Ok;
    }

    /// <summary>
    /// CGItemEquip::ActivateAvatarItem (vf325, 0x498060): 2 by default; the owner must be in the
    /// world for its client (0x186B) and the item unused (Data 0, else 2). Data becomes now +
    /// Params[0] seconds, written by an <see cref="AvatarSpecialJob"/> of kind 2 (0x1811 when it
    /// cannot be made or posted). 1.
    /// </summary>
    private static ushort ActivateAvatarItem(Game game, PlayerCharacter player, InventoryItem item)
    {
        if (player.WorldState != PlayerWorldState.InWorld)
            return UseItemResult.NotInWorld;
        InstanceItem record = item.Record;
        if (record.Data != 0)
            return UseItemResult.Failed;
        int nSeconds = item.RefItem?.Params[0].Param ?? 0;
        record.Data = unchecked((int)(game.UnixNow() + nSeconds));
        AvatarSpecialJob job = new(game);
        if (!job.Init(player.JID, record, AvatarSpecialJob.KindActivate, item))
        {
            job.ReturnToPool();
            return 0x1811;
        }
        return job.Post() ? UseItemResult.Ok : (ushort)0x1811;
    }

    /// <summary>
    /// TypeID4 16 of UseMiscItem: the period of a 3-1-14 item. The slot BYTE must be one of 13 ..
    /// 111 (0x1882) and hold such an item (3) that has a period (Data, else 0x18F8). The end (Data
    /// while it is still valid, else now) gets Params[0] seconds more; an
    /// <see cref="AvatarSpecialJob"/> of kind 1 (0x1811 when it cannot be made), item log 0x99 (to
    /// the slot), the post (0x1811 when it fails), then 0x3078 {2, slot, seconds left}. 1.
    /// </summary>
    private static ushort ExtendAvatarPeriod(Game game, PlayerCharacter player, InventoryItem item, Msg msg)
    {
        byte bySlot = msg.ReadByte();
        if (unchecked((byte)(bySlot - 13)) > 0x62)
            return 0x1882;
        InventoryItem? target = player.Inventory[bySlot];
        if (target == null || !RefTypeID.Is(target.TypeID, 0, 3, 1, 14))
            return 3;
        InstanceItem record = target.Record;
        if (record.Data == 0)
            return 0x18F8;
        int nSeconds = item.RefItem!.Params[0].Param;
        long nNow = game.UnixNow();
        long nFrom = target.IsAvatarPeriodValid(nNow) ? record.Data : nNow;
        int nEnd = unchecked((int)(nFrom + nSeconds));
        record.Data = nEnd;
        int nRemain = unchecked((int)(nEnd - game.UnixNow()));
        AvatarSpecialJob job = new(game);
        if (!job.Init(player.JID, record, AvatarSpecialJob.KindPeriod, target))
        {
            job.ReturnToPool();
            return 0x1811;
        }
        game.Services.Log.LogItem(player, null, LogOpAvatarPeriod, 0xFF, bySlot, 0, 0, item, null, 0);
        if (!job.Post())
            return 0x1811;
        if (player.AllocClientMsg(MsgAvatarPeriod) is { } notice)
        {
            notice.WriteByte(2).WriteByte(bySlot).WriteInt32(nRemain);
            player.SendClientMsg(notice);
        }
        return UseItemResult.Ok;
    }

    /// <summary>
    /// CGItemExpendable::EnterInstanceWorld (sub_4A08E0): a player in a battle field region answers
    /// 6219; the world of the code name Params[1] must exist (6206); the level must be within
    /// (BYTE)Params[2] .. (BYTE)Params[3] (6225); a (BYTE)Params[5] of 7 needs the party master
    /// (6223). Then an instance world is made for the player ({JID, 9, the item's RefObjID, 5, 0,
    /// the world's duration and empty remain time, 0} on the world's layer 1): 1, 6226 when the
    /// world manager answers 7, else 6206.
    /// </summary>
    private static ushort EnterInstanceWorld(Game game, PlayerCharacter player, InventoryItem item)
    {
        if ((player.Region?.Ref?.IsBattleField ?? 0) == 1)
            return 6219;
        RefObjItem? refItem = item.RefItem;
        RefGameWorld? world = refItem != null ? game.Services.RefData.FindGameWorldByCodeName(refItem.Params[1].Desc) : null;
        if (world == null || refItem == null)
            return 6206;
        byte byMaxLevel = unchecked((byte)refItem.Params[3].Param);
        byte byMinLevel = unchecked((byte)refItem.Params[2].Param);
        if (byMinLevel > player.Level || player.Level > byMaxLevel)
            return 6225;
        if (unchecked((byte)refItem.Params[5].Param) == 7)
        {
            if (player.Party is not { } party || player.JID != party.MasterJID)
                return 6223;
        }
        GameWorldCreateParam param = new()
        {
            Dw0 = player.JID,
            B4 = 9,
            Dw8 = unchecked((uint)refItem.ID),
            B12 = 5,
            B13 = 0,
            Duration = unchecked((uint)world.WorldDurationTime),
            EmptyRemainTime = unchecked((uint)world.WorldEmptyRemainTime),
            B24 = 0,
        };
        uint dwKey = GameWorldManager.MakeKey(unchecked((ushort)world.ID), 1);
        ushort wResult = game.Worlds.CreateInstanceWorld(game, player, dwKey, param);
        if (wResult == 1)
            return UseItemResult.Ok;
        return wResult == 7 ? (ushort)6226 : (ushort)6206;
    }

    /// <summary>
    /// PC_STATIC_AVATAR::SetParam (GCharAbnormalStatusMgr.cpp:101; TypeID4 4 of UseSummonOrScroll):
    /// Param1 of the static avatar row becomes <paramref name="dwValue"/> and its update (group 2)
    /// goes out as a brutal query; when the query cannot be made or posted the old value comes back
    /// (false).
    /// </summary>
    /// <remarks>A player without a static avatar row (the loader refuses one) answers false.</remarks>
    public static bool SetStaticAvatarParam(Game game, PlayerCharacter player, uint dwValue)
    {
        if (player.StaticAvatars.Count == 0)
        {
            Diagnostics.AssertFail("PC_STATIC_AVATAR::SetParam: no record");
            return false;
        }
        InstanceStaticAvatar record = player.StaticAvatars[0];
        int nOld = record.Param1;
        record.Param1 = unchecked((int)dwValue);
        record.BuildUpdate(out string sql, 2);
        if (!game.Services.Enchant.PostBrutalQuery(sql))
        {
            record.Param1 = nOld;
            return false;
        }
        return true;
    }

    /// <summary>
    /// TypeID4 1 .. 3 of UseMiscItem: the skill (buff) of Params[0]. No reference, no Params[0] or
    /// an unknown skill asserts (2); a skill that cannot be used answers 2. Otherwise item log 0x6E
    /// (the item's slot from 13, the skill ID as the item argument); 1.
    /// </summary>
    private static ushort UseSkillItem(Game game, PlayerCharacter player, InventoryItem item)
    {
        RefObjItem? refItem = item.RefItem;
        SkillData? skill = null;
        if (refItem != null && refItem.Params[0].Param != 0)
            skill = game.Skills.Find(unchecked((uint)refItem.Params[0].Param));
        if (refItem == null || skill == null)
        {
            Diagnostics.AssertFail("CGItemExpendable::UseMiscItem: skill item");
            return UseItemResult.Failed;
        }
        int nSkillID = refItem.Params[0].Param;
        long nID64 = item.Record.Serial64;
        if (!game.SkillEngine.UseSkill(player, skill, nID64, 0))
            return UseItemResult.Failed;
        uint dwRefObjID = unchecked((uint)refItem.ID);
        byte bySlot = player.Inventory.FindItemSlotFrom(item, 13);
        // The skill ID goes in the item argument of the log.
        game.Services.Log.LogItem(player, null, LogOpSkillItem, bySlot, 0, dwRefObjID, 0, nSkillID, null, 0);
        return UseItemResult.Ok;
    }

    /// <summary>
    /// CGItemExpendable::UseResurrection (0x49FF20): only a dead player (6279). The lost experience
    /// (its absolute value) is read, the player revives in place (ReturnToTown 1); Params[2] percent
    /// of it (half with PK state 2; a fraction above 0.000001 rounds up) comes back. The HP / MP
    /// are <paramref name="dwAmount"/> each, else <paramref name="dwRecoverRate"/> percent of the
    /// maxima (Recover flags 8). A training camp leader refreshes the honor buffs. 1.
    /// </summary>
    public static ushort UseResurrection(Game game, PlayerCharacter player, uint dwAmount, uint dwExpRate, uint dwRecoverRate)
    {
        if (player.LifeState != 2)
            return 6279;

        uint dwLostExp = player.LostExp;
        if ((dwLostExp & 0x80000000u) != 0)
            dwLostExp = unchecked(0u - dwLostExp);
        player.ReturnToTown(game, 1);
        float fRate = (float)(dwExpRate / 100.0);
        if (player.PKState == 2)
            fRate = (float)(fRate * 0.5);
        float fExp = (float)(dwLostExp * (double)fRate);
        // 0x49FFC2 truncates to a signed qword before taking the low DWORD.
        uint dwExp = unchecked((uint)(long)fExp);
        float fRest = (float)(fExp - (double)dwExp);
        if (fRest > 0.000001f)
            ++dwExp;
        if (dwExp != 0)
            player.OffsetExpPoint(game, 0, dwExp, 0, false);

        int nHP = 0;
        int nMP = 0;
        if (dwAmount != 0)
        {
            nHP = unchecked((int)dwAmount);
            nMP = unchecked((int)dwAmount);
        }
        else if (dwRecoverRate != 0)
        {
            float fRecover = (float)(dwRecoverRate / 100.0);
            nHP = (int)(player.MaxHP * (double)fRecover);
            nMP = (int)(player.MaxMP * (double)fRecover);
        }
        player.Recover(nHP, nMP, 8);

        if (player.TrainingCamp is { } camp && camp.IsMemberLeader(player.CharID))
            camp.RefreshLeaderHonorBuffs();
        return UseItemResult.Ok;
    }

    /// <summary>
    /// TypeID4 7 of UseMiscItem: every equipment of the inventory that may be repaired and is below
    /// its maximum durability (CGItemEquip m_nMaxDurability) gets it back
    /// (<see cref="PlayerCharacter.OffsetItemDurability"/>); each repaired item uses one repair
    /// count. 1 when one was repaired, else 0x1888.
    /// </summary>
    private static ushort UseRepairItem(Game game, PlayerCharacter player)
    {
        int nRepaired = 0;
        int nSlots = player.Inventory.Capacity;
        for (int i = 0; i < nSlots; ++i)
        {
            InventoryItem? item = player.Inventory[i];
            if (item == null || !item.IsEquip || !item.CanRepair(game.Services.RefData))
                continue;
            int nDur = item.Stats?.MaxDurability ?? 0;
            int nData = item.Record.Data;
            if (nDur == nData)
                continue;
            if (player.OffsetItemDurability(game, unchecked((byte)i), nDur - nData) == 1)
            {
                nRepaired += 1;
                item.UseRepairCount(game.Services.RefData, game.Services.Enchant.PostBrutalQuery, player);
            }
        }
        return nRepaired != 0 ? UseItemResult.Ok : (ushort)0x1888;
    }

    /// <summary>
    /// TypeID4 8 of UseMiscItem: the slot BYTE must be one of 13 .. 111 (0x1882) and hold an armour
    /// (0x1884) whose degree is not above Params[0] (0x1883); it becomes the item of its
    /// OrgObjCodeName128 (none: 2) through <see cref="PlayerCharacter.MutateItemAt"/> (1, else 2).
    /// </summary>
    private static ushort UseMutationItem(Game game, PlayerCharacter player, InventoryItem item, Msg msg)
    {
        byte bySlot = msg.ReadByte();
        if (unchecked((byte)(bySlot - 13)) > 0x62)
            return 0x1882;
        InventoryItem? target = player.Inventory[bySlot];
        if (target == null || !target.IsEquip || !target.IsArmor)
            return 0x1884;
        int nMaxDegree = item.RefItem?.Params[0].Param ?? 0;
        if (target.GetDegree() > nMaxDegree)
            return 0x1883;
        string codeName = target.Record.RefObj?.OrgObjCodeName128 ?? string.Empty;
        if (codeName.Length == 0)
            return UseItemResult.Failed;
        return player.MutateItemAt(game, bySlot, codeName) == 1 ? UseItemResult.Ok : UseItemResult.Failed;
    }

    /// <summary>
    /// CGItemExpendable::CheckHwanItem (sub_4A00C0): 2 without a player, 6281 for a dead one, 6350
    /// in body mode 1, 6206 with a full Hwan count (5), else 1.
    /// </summary>
    public static ushort CheckHwanItem(PlayerCharacter? player)
    {
        if (player == null)
            return UseItemResult.Failed;
        if (player.LifeState == 2)
            return 6281;
        if (player.BodyMode == 1)
            return 6350;
        return player.Record.RemainHwanCount != PlayerCharacter.HwanCountMax ? UseItemResult.Ok : (ushort)6206;
    }

    /// <summary>
    /// CGItemExpendable::UseHwanItem (sub_4A0600): <see cref="CheckHwanItem"/>; on 1 the player stops
    /// and the Hwan count grows by <paramref name="byValue"/>.
    /// </summary>
    public static ushort UseHwanItem(PlayerCharacter player, byte byValue)
    {
        ushort wResult = CheckHwanItem(player);
        if (wResult == UseItemResult.Ok)
        {
            player.StopMove(player.PrepareWorldEntry(), true);
            player.AddHwanCount(byValue, 0);
        }
        return wResult;
    }
}
