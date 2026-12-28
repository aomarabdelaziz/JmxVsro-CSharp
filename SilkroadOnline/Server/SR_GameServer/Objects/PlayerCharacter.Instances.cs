using System.Numerics;
using JmxVsro.GameServer.Items.Enchant;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Objects;

// The instance world parts of the player outside its world context file: the dungeon key clear of
// the parties and the data driven worlds, the saved place of the returns.

public sealed partial class PlayerCharacter
{
    /// <summary>
    /// The inlined dungeon key clear (CPartyManager::DismissParty / RemoveMember mode 1,
    /// CParty::RemoveMember, CGameWorldLayer::RemovePCsWithoutParty): the record entered last
    /// (<see cref="FindLastEnteredInstanceData"/>) gets DungeonKeyID 0 (dirty group 2), becomes the
    /// active record and is backed up (part 0x200). Nothing without a record.
    /// </summary>
    public void ClearLastInstanceKey(Game game)
    {
        if (FindLastEnteredInstanceData() is not { } data)
            return;
        data.DungeonKeyID = 0;
        ActiveInstanceData = data;
        game.BackupPlayer(this, SaveParts.InstanceWorld);
    }

    /// <summary>
    /// CGObjPC::GetSavedPlace (GObjPC.cpp:3513): the record's LatestRegion, position and WorldID.
    /// </summary>
    public void GetSavedPlace(out ushort wRegion, out Vector3 pos, out ushort wWorld)
    {
        wRegion = unchecked((ushort)Record.LatestRegion);
        pos = new Vector3(Record.PosX, Record.PosY, Record.PosZ);
        wWorld = unchecked((ushort)Record.WorldID);
    }

    /// <summary>LINK_RESTRICT_*: the restriction kinds of a teleport link.</summary>
    public const uint LinkRestrictLevel = 1, LinkRestrictNoCart = 2, LinkRestrictState = 3, LinkRestrictHasItem = 4,
        LinkRestrictTakeItem = 5, LinkRestrictNoJob = 6, LinkRestrictJobSuitCart = 7;

    /// <summary>LINK_ERROR_*.</summary>
    public const ushort LinkErrorLevel = 0x1C15, LinkErrorState = 0x1C19, LinkErrorNoItem = 0x1C23, LinkErrorJob = 0x1C24;

    /// <summary>
    /// CGObjPC::CheckTeleportLink (GObjPC_MsgHandler.cpp:4075): the restrictions of the link, in
    /// order (bind method 0: the first failure is the answer): 1 the level Data1 .. Data2 (0x1C15),
    /// 2 no cart (0x1C10), 3 none of the bits Data1 of the state byte 0x0C (0x1C19), 4 / 5 an item of
    /// the reference object Data1 in the bags (0x1C23; 5 takes it), 6 no job (Data1 / Data2 must be
    /// 0, asserted; 0x1C24), 7 no cart with a thief suit (0x1C10). Bind method 1 asserts (2). Then
    /// the items of 5 are taken (DelItem_EXT one each; 0x1C23 when that fails). 1 when it passes.
    /// </summary>
    /// <remarks>
    /// The item search (CGStorage::FindItemHasSameRefObj in DB items) compares the item's reference
    /// object from the first bag slot (13).
    /// </remarks>
    public ushort CheckTeleportLink(Game game, RefTeleLink link)
    {
        List<byte> takeSlots = [];
        foreach (RefTeleLinkRestrict restrict in link.Restricts)
        {
            ushort wResult = 1;
            switch (restrict.Restrict)
            {
                case LinkRestrictLevel:
                    if (Level < restrict.Data1 || Level > restrict.Data2)
                        wResult = LinkErrorLevel;
                    break;
                case LinkRestrictNoCart:
                    if (CosMgr.HasCart)
                        wResult = Commands.TeleportCommands.ErrorHasCart;
                    break;
                case LinkRestrictState:
                    if (((1u << _state[PlayerStateByte.PK]) & restrict.Data1) != 0)
                        wResult = LinkErrorState;
                    break;
                case LinkRestrictHasItem:
                case LinkRestrictTakeItem:
                    if (restrict.Data1 != 0)
                    {
                        RefObjCommon? refObj = game.Services.RefData.FindRefObj(unchecked((int)restrict.Data1));
                        if (refObj == null)
                            wResult = Commands.TeleportCommands.ErrorInvalid;
                        byte bySlot = 0xFF;
                        for (int i = 13; i < Inventory.Size; ++i)
                        {
                            if (Inventory[i] is { } item && item.ID64 != 0 && ReferenceEquals(item.Record.RefObj, refObj))
                            {
                                bySlot = (byte)i;
                                break;
                            }
                        }
                        if (bySlot == 0xFF)
                            wResult = LinkErrorNoItem;
                        else if (restrict.Restrict == LinkRestrictTakeItem)
                            takeSlots.Add(bySlot);
                    }
                    break;
                case LinkRestrictNoJob:
                    if (restrict.Data1 != 0 || restrict.Data2 != 0)
                        Diagnostics.AssertFail("CGObjPC::CheckTeleportLink: no job data");
                    else if (GetJobState() != 4)
                        wResult = LinkErrorJob;
                    break;
                case LinkRestrictJobSuitCart:
                    if (Inventory[8] is { IsJobSuitType2: true } && CosMgr.HasCart)
                        wResult = Commands.TeleportCommands.ErrorHasCart;
                    break;
            }
            if (link.RestrictBindMethod == 0 && wResult != 1)
                return wResult;
        }
        if (link.RestrictBindMethod == 1)
        {
            Diagnostics.AssertFail("CGObjPC::CheckTeleportLink: bind method 1");
            return Commands.TeleportCommands.ErrorInvalid;
        }
        foreach (byte bySlot in takeSlots)
        {
            if (!InventoryOps.DelItemExt(game, this, 0, bySlot, 1, out _, 3, 0))
                return LinkErrorNoItem;
        }
        return 1;
    }
}
