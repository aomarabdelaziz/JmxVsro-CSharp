using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Items.Ground;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Objects;

// The drop of a new item at a character (GObjChar.cpp: CGObjChar::ForceDropItem, slot 149).
public abstract partial class CharacterObject
{
    /// <summary>The largest stack <see cref="ForceDropItem"/> gives an expendable (20000 with the large stack flag).</summary>
    public const int ForceDropMaxStack = 10000, ForceDropMaxLargeStack = 20000;

    /// <summary>The highest OptLevel of a forced drop.</summary>
    public const byte ForceDropMaxOptLevel = 8;

    /// <summary>
    /// CGObjChar::ForceDropItem (slot 149, 0x4AA680): a new item of the code name drops at the
    /// character. The record: RefItemID, OptLevel (<paramref name="byOptLevel"/>, 8 at most), Variance
    /// and MagParamNum 0; an equipment's Data is the reference's lowest durability, an
    /// expendable's the count (1 .. 10000, 1 .. 20000 with <paramref name="bLargeStack"/>), a
    /// TypeID2 2 item's <paramref name="nData"/>. A rent row (<paramref name="rent"/>) gives the
    /// record its rent info (CInstanceItem::CreateRentInfo). The object of
    /// <paramref name="dwOwnerID"/>, when it is a player and <paramref name="bNoOwner"/> is not
    /// set, becomes the pick owner (and the creator of a quest / event item); with
    /// <paramref name="bNoOwner"/> a quest / event item takes this player's name. The item goes
    /// to the ground at the character (reason 5). 1, or 0 for an unknown code name, an item that is
    /// not made, or a drop that fails (the item leaves the game).
    /// </summary>
    public int ForceDropItem(Game game, string codeName, int nCount, uint dwOwnerID, byte byOptLevel, bool bLargeStack,
                             bool bNoOwner, int nData, RefRentItem? rent)
    {
        RefObjCommon? refObj = game.Services.RefData.FindRefObjByCodeName(codeName);
        if (refObj == null)
            return 0;
        if (byOptLevel >= ForceDropMaxOptLevel)
            byOptLevel = ForceDropMaxOptLevel;

        InstanceItem record = new();
        record.InitData();
        record.RefItemID = refObj.ID;
        record.OptLevel = byOptLevel;
        record.Variance = 0;
        record.MagParamNum = 0;
        ushort wTypeID = refObj.TypeID;
        if ((wTypeID & 2) == 0 && (wTypeID & 0x1C) == 0x0C)
        {
            if ((wTypeID & 0x60) == 0x20)
            {
                // An equipment: the durability of the reference.
                record.Data = refObj is RefObjItem item ? (int)item.Dur.L : 0;
                record.MagParamNum = 0;
            }
            else if ((wTypeID & 0x60) == 0x60)
            {
                int nMax = bLargeStack ? ForceDropMaxLargeStack : ForceDropMaxStack;
                if (nCount < 1)
                    nCount = 1;
                else if (nCount >= nMax)
                    nCount = nMax;
                record.Data = nCount;
            }
            else if ((wTypeID & 0x60) == 0x40)
            {
                record.Data = nData;
            }
        }

        GroundItem? ground = null;
        if (rent == null || CreateRentInfo(game, record, rent))
            ground = game.CreateGroundItem(record, WorldID, LayerID, null);
        if (ground == null)
            return 0;

        uint dwPickOwner = 0;
        if (game.FindObject(dwOwnerID) is PlayerCharacter owner && !bNoOwner)
        {
            dwPickOwner = owner.JID;
            if (ground.Item.IsQuestOrEventItem)
                ground.Record.CreaterName = owner.Name;
        }
        else if (bNoOwner && ground.Item.IsQuestOrEventItem)
        {
            ground.Record.CreaterName = GetCharName();
        }
        ground.SetPickOwner(dwPickOwner);
        if (ground.DropToGround(game, WorldID, LayerID, Place, PlaceReason.ItemDrop) == 0)
        {
            game.RemoveObject(ground);
            return 0;
        }
        return 1;
    }

    // CGObjChar::GetCharName (slot 59, GObjChar.cpp:276): the name of the character's record (a
    // pet's record name too, CGObjCOS_Pet::GetCharName).
    private string GetCharName() => this switch
    {
        PlayerCharacter pc => pc.Name,
        Npc.NpcObject npc => npc.Record.CharName,
        _ => string.Empty,
    };

    // CInstanceItem::CreateRentInfo (sub_845D00): a new record of the rent table (0x34) from the row
    // becomes the item's rent info (its DBID the item's ID64); false (asserted) without the table.
    private protected static bool CreateRentInfo(Game game, InstanceItem record, RefRentItem rent)
    {
        if (game.RentItemTable?.CreateRecord() is not InstanceRentItemInfo info)
        {
            Diagnostics.AssertFail("CInstanceItem::CreateRentInfo: no table or record");
            return false;
        }
        info.InitData();
        RentInfo.SetFromRentItem(info, rent, game.LocalNow());
        info.nItemDBID = record.ID64;
        record.RentItemInfo = info;
        return true;
    }
}
