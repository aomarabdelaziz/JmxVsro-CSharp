using System.Globalization;
using JmxVsro.BSLib.DB;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Cos;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Items.Consumables;

// The pet items of the owner (GItemExpendable.cpp: CGItemExpendable::UsePetItem, slot 327, and
// ExtendPetRentTime).
public static partial class ItemUse
{
    /// <summary>
    /// CGItemExpendable::UsePetItem (GItemExpendable.cpp:2160, slot 327). TypeID3 2 needs TypeID4 7
    /// (asserted otherwise, the result kept): the status potion of a pet of the owner (the game ID
    /// DWORD; not a COS of the owner, a silk pet or a mercenary 3) cures by the six costs of the
    /// potion's parameters. TypeID3 1: TypeID4 4 / 5 / 7 the HP / MP potion of a pet (the cooldown
    /// 0x185B, no amount 2, fewer than 4 bytes left 0x1811, not a COS of the owner 0x1871, a
    /// mercenary or silk pet 3; in the abnormal state of the mask bit 0x20 the HP is taken and the
    /// MP comes back, otherwise both come back; the cooldown 1.1 s); 6 the revival of the dead pet
    /// of a summon item (<see cref="RevivePetItem"/>); 9 the HGP potion of a summoned gold pet; other
    /// TypeID4 assert (the result kept). On success the source of the region notice is the pet.
    /// </summary>
    private static ushort UsePetItem(Game game, PlayerCharacter player, InventoryItem item, Msg msg, ushort wResult, ref uint dwSourceID)
    {
        ushort wTypeID = item.TypeID;
        int nTID3 = (wTypeID >> 7) & 0xF;
        int nTID4 = (wTypeID >> 11) & 0x1F;
        if (nTID3 == 2)
        {
            if (nTID4 != 7)
            {
                Diagnostics.AssertFail("CGItemExpendable::UsePetItem: TID4");
                return wResult;
            }
            uint dwTargetID = msg.ReadUInt32();
            if (game.FindObject(dwTargetID) is not CosObject target || target.IsSilkPet || target.IsMercenary
                || target.Owner != player)
                return 3;
            target.Abnormal.CureStatus(game, GetParams6(item), null, null, null);
            dwSourceID = dwTargetID;
            return UseItemResult.Ok;
        }
        if (nTID3 != 1)
        {
            Diagnostics.AssertFail("CGItemExpendable::UsePetItem: TID3");
            return wResult;
        }
        switch (nTID4)
        {
            case 4:
            case 5:
            case 7:
                return UsePetPotion(game, player, item, msg, ref dwSourceID);
            case 6:
                return RevivePetItem(game, player, msg);
            case 9:
                return UsePetHgpPotion(game, player, item, msg, ref dwSourceID);
            default:
                Diagnostics.AssertFail("CGItemExpendable::UsePetItem: TID4");
                return wResult;
        }
    }

    /// <summary>CGItemExpendable::GetParams6 (GItemExpendable.cpp:805): Params[0] .. [5] of the reference item (0 without one).</summary>
    private static uint[] GetParams6(InventoryItem item)
    {
        uint[] adwParams = new uint[6];
        if (item.RefItem is { } refItem)
        {
            for (int i = 0; i < 6; ++i)
                adwParams[i] = unchecked((uint)refItem.Params[i].Param);
        }
        return adwParams;
    }

    // UsePetItem cases 4 / 5 / 7: the HP / MP potion of a pet of the owner.
    private static ushort UsePetPotion(Game game, PlayerCharacter player, InventoryItem item, Msg msg, ref uint dwSourceID)
    {
        if (!player.CheckItemCooldown(item, out int nCoolID))
            return 0x185B;
        GetPotionAmounts(player, item, out int nHP, out _, out int nMP);
        if (nHP <= 0 && nMP <= 0)
            return UseItemResult.Failed;
        if (unchecked((ushort)(msg.WritePos - msg.ReadPos)) < 4)
            return 0x1811;
        uint dwTargetID = msg.ReadUInt32();
        if (game.FindObject(dwTargetID) is not CosObject target || target.Owner != player)
            return 0x1871;
        if (target.IsMercenary)
            return 3;
        if (target.IsSilkPet)
            return 3;
        if ((target.Abnormal.Mask & 0x20) != 0)
        {
            // In this state the HP potion takes HP; the MP comes back at once.
            target.ConsumeHpMp(nHP, 0, 0x20);
            target.Recover(0, nMP, 0x20);
        }
        else
        {
            target.Recover(nHP, nMP, 0x20);
        }
        player.StartItemCooldown(nCoolID, 1.1f);
        dwSourceID = target.GameID;
        return UseItemResult.Ok;
    }

    /// <summary>
    /// UsePetItem case 6: the revival of the dead pet of a summon item in the inventory (the slot
    /// BYTE; 0xFF or above the capacity asserts, 0x1806; no summon item, no COS or a living one 3).
    /// The COS gets the life bit, the HP / MP of its reference and, below 30 % HGP, 3000 HGP; a COS
    /// update job (the item as its target; 0x1811 when it cannot be made or posted), then character
    /// log 0xD9 with the pet's name. 1.
    /// </summary>
    /// <remarks>
    /// The pet amounts the original reads from GetPotionAmounts are not used by this case. The
    /// job's target is the summon item itself (CosJob.InitUpdate with the item): the port's items
    /// have no game ID for the answer to look up.
    /// </remarks>
    private static ushort RevivePetItem(Game game, PlayerCharacter player, Msg msg)
    {
        byte bySlot = msg.ReadByte();
        ItemStorage storage = player.Inventory;
        if (bySlot == 0xFF || bySlot > storage.Capacity)
        {
            Diagnostics.AssertFail("CGItemExpendable::UsePetItem: slot " + bySlot);
            return 0x1806;
        }
        if (storage[bySlot] is not CosSummonerItem summoner || summoner.Cos is not { } data)
            return 3;
        InstanceCOS cos = data.Record;
        if ((cos.State & 1) != 0)
            return 3;
        RefObjChar? refChar = cos.RefObj as RefObjChar;
        cos.State = unchecked((byte)(cos.State ^ 1));
        cos.HP = refChar?.MaxHP ?? 0;
        cos.MP = refChar?.MaxMP ?? 0;
        float fHGP = (float)((unchecked((ushort)cos.HGP) * 100) / 10000.0);
        if (fHGP < 30.0)
            cos.HGP = 3000;
        string name = cos.GetName();
        CosJob job = new(game);
        if (!job.InitUpdate(player, summoner, cos))
        {
            job.ReturnToPool();
            return 0x1811;
        }
        if (!game.PostTimedJob(job))
            return 0x1811;
        game.Services.Log.LogChar(name, player, 0xD9, 0, 0);
        return UseItemResult.Ok;
    }

    /// <summary>
    /// CGItemExpendable::FindSummonerItem (GItemExpendable.cpp:1107): the COS record of the summon
    /// item in an inventory slot of 13 .. 111 (else 3); 0x18B8 without a summon item or COS.
    /// </summary>
    private static InstanceCOS? FindSummonerItem(PlayerCharacter player, byte bySlot, out CosSummonerItem? summoner, out ushort wResult)
    {
        summoner = null;
        if (unchecked((byte)(bySlot - 13)) > 0x62)
        {
            wResult = 3;
            return null;
        }
        summoner = player.Inventory[bySlot] as CosSummonerItem;
        if (summoner?.Cos?.Record is { } cos)
        {
            wResult = UseItemResult.Ok;
            return cos;
        }
        wResult = 0x18B8;
        return null;
    }

    /// <summary>
    /// CGItemExpendable::ExtendPetRentTime (GItemExpendable.cpp:2366): TypeID4 12 (asserted, the
    /// result kept). The summon item of the slot BYTE (<see cref="FindSummonerItem"/>) must hold a
    /// silk pet (0x18B8); its rent end (now when it is past) gets Params[0] minutes more and the
    /// life bit; a rent time job (2 when it cannot be made or posted); character log 0xDB with the
    /// new end ("%d-%d-%d %d:%d:%d") and " TargetCOS ID[%d] Name[%s]" ("!!Nonamed!!" without a
    /// name). 1.
    /// </summary>
    /// <remarks>The fraction of the rent end stays as it was, as the original sets only the fields to the second.</remarks>
    private static ushort ExtendPetRentTime(Game game, PlayerCharacter player, InventoryItem item, Msg msg, ushort wResult)
    {
        if (((item.TypeID >> 11) & 0x1F) != 12)
        {
            Diagnostics.AssertFail("CGItemExpendable::ExtendPetRentTime: TID4");
            return wResult;
        }
        byte bySlot = msg.ReadByte();
        InstanceCOS? cos = FindSummonerItem(player, bySlot, out CosSummonerItem? summoner, out wResult);
        if (wResult != UseItemResult.Ok || cos == null || summoner == null)
            return wResult;
        if (cos.RefObj == null)
            Diagnostics.AssertFail("CGItemExpendable::ExtendPetRentTime: no reference");
        if (!RefTypeID.Is(cos.RefObj?.TypeID ?? 0, 1, 1, 2, 3, 4))
            return 0x18B8;
        RefObjItem refItem = item.RefItem!;
        DBTimestamp ts = cos.RentEndTime;
        DateTime now = game.LocalNow();
        DateTime end;
        try
        {
            end = new DateTime(ts.Year, ts.Month, ts.Day, ts.Hour, ts.Minute, ts.Second, DateTimeKind.Local);
        }
        catch (ArgumentOutOfRangeException)
        {
            end = now;
        }
        if ((long)Math.Floor((end - now).TotalSeconds) <= 0)
            end = now;
        DateTime newEnd = end.AddMinutes(refItem.Params[0].Param);
        ts = ts with
        {
            Year = (short)newEnd.Year, Month = (ushort)newEnd.Month, Day = (ushort)newEnd.Day,
            Hour = (ushort)newEnd.Hour, Minute = (ushort)newEnd.Minute, Second = (ushort)newEnd.Second,
        };
        cos.RentEndTime = ts;
        if ((cos.State & 1) == 0)
            cos.State = unchecked((byte)(cos.State | 1));
        CosJob job = new(game);
        if (!job.InitUpdateRentTime(player, cos, summoner))
        {
            job.ReturnToPool();
            return UseItemResult.Failed;
        }
        if (!game.PostTimedJob(job))
            return UseItemResult.Failed;
        string name = "!!Nonamed!!";
        if (cos.GetName() is { Length: > 0 } cosName)
            name = cosName;
        string text = string.Create(CultureInfo.InvariantCulture,
            $"{ts.Year}-{ts.Month}-{ts.Day} {ts.Hour}:{ts.Minute}:{ts.Second} TargetCOS ID[{cos.ID}] Name[{name}]");
        game.Services.Log.LogChar(text, player, 0xDB, 0, 0);
        return UseItemResult.Ok;
    }

    // UsePetItem case 9: the HGP of a summoned gold pet.
    private static ushort UsePetHgpPotion(Game game, PlayerCharacter player, InventoryItem item, Msg msg, ref uint dwSourceID)
    {
        uint dwCosID = msg.ReadUInt32();
        if (player.CosMgr.FindCos(dwCosID) is not { IsGoldPet: true } cos)
            return 3;
        int nOldHGP = unchecked((ushort)cos.Record.HGP);
        float fHGP = (float)((nOldHGP * 100) / 10000.0);
        if (!(fHGP < 99.0f))
            return 0x18B3;
        int nAdd = (item.RefItem?.Params[0].Param ?? 0) * 10000 / 100;
        if (nAdd < 1 || nAdd >= 10000)
            Diagnostics.AssertFail("CGItemExpendable::UsePetItem: HGP amount");
        long nHGP = (long)(uint)nOldHGP + nAdd;
        if (nHGP < 1)
            nHGP = 1;
        else if (nHGP >= 10000)
            nHGP = 10000;
        cos.Record.HGP = unchecked((short)nHGP);
        CosJob job = new(game);
        if (!job.InitUpdateHgp(player, cos, nOldHGP))
        {
            job.ReturnToPool();
            return 0x1811;
        }
        if (!game.PostTimedJob(job))
            return 0x1811;
        dwSourceID = dwCosID;
        return UseItemResult.Ok;
    }
}
