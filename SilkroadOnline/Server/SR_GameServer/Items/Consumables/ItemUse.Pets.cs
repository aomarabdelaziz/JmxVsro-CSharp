using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Cos;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Items.Consumables;

// The pet items of the owner (GItemExpendable.cpp: CGItemExpendable::UsePetItem, slot 327).
public static partial class ItemUse
{
    /// <summary>
    /// CGItemExpendable::UsePetItem (GItemExpendable.cpp:2160): TypeID3 1 TypeID4 9 the HGP potion of
    /// a summoned gold pet (the COS game ID DWORD; not a gold pet of the owner 3; HGP 99 % or more
    /// 0x18B3): Params[0] percent more (clamped to 1 .. 10000), the HGP job of the COS (0x1811 when
    /// it cannot be made or posted). TypeID3 2 needs TypeID4 7 and TypeID3 1 the TypeID4 4 .. 7 and
    /// 9 (asserted otherwise, the result kept).
    /// </summary>
    /// <remarks>
    /// Not ported yet: the HP / MP potions of a pet (TypeID4 4 / 5 / 7: the item cooldown and the
    /// potion amounts come with the potions, Phase 4), the status potion of a pet (TypeID3 2: the
    /// cure of the potion's parameters) and the revival of a dead pet in its summon item (TypeID4 6:
    /// the summoner item's COS data). They answer the result held before the effect.
    /// </remarks>
    private static ushort UsePetItem(Game game, PlayerCharacter player, InventoryItem item, Msg msg, ushort wResult)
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
            return Pending("pet status potion (UsePetItem, CureStatus of the potion's parameters)", wResult);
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
                return Pending("pet HP / MP potion (UsePetItem, the potion cooldown of Phase 4)", wResult);
            case 6:
                return Pending("pet revival item (UsePetItem, the summoner item's COS data)", wResult);
            case 9:
                return UsePetHgpPotion(game, player, item, msg);
            default:
                Diagnostics.AssertFail("CGItemExpendable::UsePetItem: TID4");
                return wResult;
        }
    }

    // UsePetItem case 9: the HGP of a summoned gold pet.
    private static ushort UsePetHgpPotion(Game game, PlayerCharacter player, InventoryItem item, Msg msg)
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
        return UseItemResult.Ok;
    }

}
