using System.Globalization;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Items.Enchant;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Objects;

// The changes of the player an item use makes (GObjPC.cpp: CGObjPC::MutateItemAt slot 141,
// DB_Update_CHAR).
public sealed partial class PlayerCharacter
{
    /// <summary>The 0x3040 mask of <see cref="MutateItemAt"/>: the RefItemID.</summary>
    public const byte MutateItemMask = 1;
    /// <summary>The relation flags of a new character model (NotifyRelations 0x40).</summary>
    public const uint RelationModelChanged = 0x40;
    /// <summary>The training camp member value kind of the model (SendMemberChanged 7).</summary>
    public const int CampMemberModel = 7;

    /// <summary>
    /// CGObjPC::MutateItemAt (slot 141, 0x4EFB60): the item of an inventory slot (13 .. 111,
    /// asserted, 0) becomes the reference item of <paramref name="codeName"/>: 0 without the item or
    /// the reference, 1 when it is that item already. The RefItemID changes, the reference object
    /// is resolved again, "UPDATE _ITEMS SET REFITEMID = %d WHERE ID64 = %I64d" goes out as a
    /// brutal query and 0x3040 {slot, 1, RefItemID} to the player. 1.
    /// </summary>
    public int MutateItemAt(Game game, byte bySlot, string codeName)
    {
        if (unchecked((uint)(bySlot - 13)) > 0x62)
        {
            Diagnostics.AssertFail("CGObjPC::MutateItemAt: slot " + bySlot);
            return 0;
        }
        InventoryItem? item = Inventory[bySlot];
        if (item == null)
            return 0;
        if (game.Services.RefData.FindRefObjByCodeName(codeName) is not { } refObj)
            return 0;
        int nRefItemID = refObj.ID;
        if (item.Record.RefItemID == nRefItemID)
            return 1;
        InstanceItem record = item.Record;
        record.RefItemID = nRefItemID;
        record.RefObj = null;
        record.ResolveRefObj(game.Services.RefData);
        game.Services.Enchant.PostBrutalQuery(string.Create(CultureInfo.InvariantCulture,
            $"UPDATE _ITEMS SET REFITEMID = {nRefItemID} WHERE ID64 = {record.ID64}"));
        if (AllocClientMsg(InventoryOps.MsgItemChange) is { } msg)
        {
            msg.WriteByte(bySlot).WriteByte(MutateItemMask).WriteUInt32(unchecked((uint)nRefItemID));
            SendClientMsg(msg);
        }
        return 1;
    }

    /// <summary>
    /// DB_Update_CHAR (0x4EFE50; UseMiscItem TypeID4 9): the character becomes another player model
    /// (TypeID 1-1-1 with the bionic bit, else 2) of the same race (Country, else 2); a model of the
    /// other gender (CharGender) needs the equipment slots 0 .. 5 and 8 and the avatar slots 0 .. 4
    /// empty (0x1892). RefObjID and Scale go to the record (dirty bit 0x20) and as "UPDATE _CHAR
    /// SET REFOBJID = %d, SCALE = %d WHERE CHARID = %d" to the database, the relations hear 0x40,
    /// the training camp the new model (kind 7), then the teleport state 1 with a job to the
    /// player's own place after 1 s. 1.
    /// </summary>
    /// <remarks>
    /// The port keeps the object's reference (<see cref="GameObject.Ref"/>) apart from the record,
    /// where the original reads it through the record: it follows the record here.
    /// </remarks>
    public ushort UpdateCharModel(Game game, uint dwRefObjID, byte byScale)
    {
        if (game.Services.RefData.FindRefObj(unchecked((int)dwRefObjID)) is not { } refObj)
            return 2;
        ushort wTypeID = refObj.TypeID;
        if ((wTypeID & 2) == 0 || (wTypeID & 0x1C) != 4 || (wTypeID & 0x60) != 0x20)
            return 2;
        InstancePC record = Record;
        RefObjCommon? curRef = record.RefObj;
        if (refObj.Country != (curRef?.Country ?? 0))
            return 2;
        if ((curRef as RefObjChar)?.CharGender != (refObj as RefObjChar)?.CharGender)
        {
            for (int i = 0; i < 6; ++i)
            {
                if (Inventory[i] != null)
                    return 0x1892;
            }
            if (Inventory[8] != null)
                return 0x1892;
            for (int i = 0; i < 5; ++i)
            {
                if (AvatarInventory[i] != null)
                    return 0x1892;
            }
        }
        record.RefObjID = unchecked((int)dwRefObjID);
        record.Scale = byScale;
        record.RefObj = null;
        record.ResolveRefObj(game.Services.RefData);
        Ref = record.RefObj;
        record.Dirty |= 0x20;
        game.Services.Enchant.PostBrutalQuery(string.Create(CultureInfo.InvariantCulture,
            $"UPDATE _CHAR SET REFOBJID = {unchecked((int)dwRefObjID)}, SCALE = {byScale} WHERE CHARID = {unchecked((int)CharID)}"));
        NotifyRelations(RelationModelChanged);
        if (TrainingCamp is { } camp)
            Social.TrainingCamps.TrainingCamp.SendMemberChanged(game, camp, CharID, CampMemberModel, dwRefObjID);
        SetTeleportState(new TeleportTarget(TeleportTargetKind.Home, null), 1, 3, 1.0f);
        return 1;
    }
}
