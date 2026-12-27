using System.Numerics;
using JmxVsro.BSNet;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Cos;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.NavMesh;

namespace JmxVsro.GameServer.Commands;

/// <summary>
/// The COS requests of a player (GObjPC_MsgHandler.cpp:3304 .. 3660): the owner's commands, the
/// release, the sale of a cart, mounting, storing a pet, the name of a COS and the pet options.
/// </summary>
public static class CosCommands
{
    /// <summary>The opcodes and answers of the COS requests (GObjPC_MsgHandler.cpp).</summary>
    public static class Opcodes
    {
        /// <summary>CGObjPC::OnCOSCommandReq.</summary>
        public const ushort CommandReq = 0x70C5;
        /// <summary>CGObjPC::OnCOSReleaseReq.</summary>
        public const ushort ReleaseReq = 0x70C6;
        /// <summary>CGObjPC::OnCOSSellReq.</summary>
        public const ushort SellReq = 0x70C7;
        /// <summary>CGObjPC::OnMountReq.</summary>
        public const ushort MountReq = 0x70CB;
        /// <summary>CGObjPC::OnCOSStoreReq.</summary>
        public const ushort StoreReq = 0x7116;
        /// <summary>CGObjPC::OnCOSRenameReq.</summary>
        public const ushort RenameReq = 0x7117;
        /// <summary>CGObjPC::OnPetOptionReq.</summary>
        public const ushort PetOptionReq = 0x7420;

        /// <summary>MSG_MOUNT_ACK.</summary>
        public const ushort MountAck = 0xB0CB;
        /// <summary>MSG_COS_STORE_ACK.</summary>
        public const ushort StoreAck = 0xB116;
        /// <summary>MSG_COS_RENAME_ACK.</summary>
        public const ushort RenameAck = 0xB117;
        /// <summary>MSG_PET_OPTION_ACK.</summary>
        public const ushort PetOptionAck = 0xB420;
        /// <summary>MSG_COS_RELEASE_ACK.</summary>
        public const ushort ReleaseAck = 0xB0C6;
        /// <summary>MSG_COS_SELL_ACK.</summary>
        public const ushort SellAck = 0xB0C7;
    }

    /// <summary>COS_NAME_MAX: the longest COS name.</summary>
    public const int CosNameMax = 12;
    /// <summary>COS_SELL_PRICE_MAX: the highest price of a sold cart.</summary>
    public const int CosSellPriceMax = 10000000;
    /// <summary>The NPC interaction that buys carts (OnCOSSellReq).</summary>
    public const byte SellCartInteraction = 11;

    /// <summary>Registers the handlers of this file in the player's table.</summary>
    public static void Register(PlayerCommandTable table)
    {
        table.RegisterPlayer(Opcodes.CommandReq, OnCosCommandRequest);
        table.RegisterPlayer(Opcodes.ReleaseReq, OnCosReleaseRequest);
        table.RegisterPlayer(Opcodes.SellReq, OnCosSellRequest);
        table.RegisterPlayer(Opcodes.MountReq, OnMountRequest);
        table.RegisterPlayer(Opcodes.StoreReq, OnCosStoreRequest);
        table.RegisterPlayer(Opcodes.RenameReq, OnCosRenameRequest);
        table.RegisterPlayer(Opcodes.PetOptionReq, OnPetOptionRequest);
    }

    /// <summary>
    /// CGObjPC::OnCOSCommandReq (0x70C5, 0x511DE0): the command of the game ID for the COS manager
    /// (<see cref="CosManager.OnCosCommand"/>). The WORD it returns is not used by the table (the COS
    /// sends its own errors).
    /// </summary>
    private static void OnCosCommandRequest(Game game, PlayerCharacter player, Msg msg)
    {
        uint dwGameID = msg.ReadUInt32();
        player.CosMgr.OnCosCommand(game, dwGameID, msg);
    }

    /// <summary>
    /// CGObjPC::OnMountReq (0x70CB, 0x5119B0): byte 1 mounts the COS of the ID (5 in a motion state,
    /// 11 with the state byte 0x0D; <see cref="PlayerCharacter.MountCos"/>), byte 0 dismounts (5
    /// unless the riding byte is 1; <see cref="PlayerCharacter.DismountCos"/>); anything else answers 2.
    /// </summary>
    private static void OnMountRequest(Game game, PlayerCharacter player, Msg msg)
    {
        byte byMount = msg.ReadByte();
        uint dwGameID = msg.ReadUInt32();
        ushort wResult = 2;
        if (byMount == 1)
        {
            if (player.MotionState != 0)
            {
                player.SendError(Opcodes.MountAck, 5);
                return;
            }
            if (player.State0D != 0)
            {
                player.SendError(Opcodes.MountAck, 11);
                return;
            }
            if (player.MountCos(game, dwGameID, out wResult))
                return;
        }
        else if (byMount == 0)
        {
            if (player.RidingFlag != 1)
            {
                player.SendError(Opcodes.MountAck, 5);
                return;
            }
            if (player.DismountCos(game, out wResult))
                return;
        }
        player.SendError(Opcodes.MountAck, wResult);
    }

    /// <summary>
    /// CGObjPC::OnCOSStoreReq (0x7116, 0x511A60): a pet goes back into its item: only a living player
    /// (0x4411) without the state bytes 0x0D (0x440D) / 0x13 2 (0x4420); errors 3 (no pet), 4 (100 or
    /// more away on X / Z), 0x440D (the pet has a target), 2 (no item or the store failed).
    /// </summary>
    private static void OnCosStoreRequest(Game game, PlayerCharacter player, Msg msg)
    {
        if (player.State0D != 0)
        {
            msg.SkipRemaining();
            player.SendError(Opcodes.StoreAck, 0x440D);
            return;
        }
        if (player.LifeState != 1)
        {
            msg.SkipRemaining();
            player.SendError(Opcodes.StoreAck, 0x4411);
            return;
        }
        if (player.State13 == 2)
        {
            msg.SkipRemaining();
            player.SendError(Opcodes.StoreAck, 0x4420);
            return;
        }
        uint dwGameID = msg.ReadUInt32();
        if (player.CosMgr.FindData(dwGameID) is not { } entry)
        {
            player.SendError(Opcodes.StoreAck, 3);
            return;
        }
        CosObject cos = entry.Cos;
        Vector3 offset = RegionId.OffsetXZ(cos.Place.Position, cos.Place.Region, player.Place.Position, player.Place.Region);
        if (offset.Length() >= 100.0)
        {
            player.SendError(Opcodes.StoreAck, 4);
            return;
        }
        if (cos.Tactics is { } tactics && tactics.Targets[0].ID != 0)
        {
            player.SendError(Opcodes.StoreAck, 0x440D);
            return;
        }
        if (entry.Item == null || !player.CosMgr.StoreCos(game, entry))
            player.SendError(Opcodes.StoreAck, 2);
    }

    /// <summary>
    /// CGObjPC::OnCOSRenameReq (0x7117, 0x511BB0): the name of a COS without one: 1 .. 12 characters
    /// (else 5), a valid character name (else 0x440E), then the naming job (its error otherwise).
    /// </summary>
    private static void OnCosRenameRequest(Game game, PlayerCharacter player, Msg msg)
    {
        uint dwGameID = msg.ReadUInt32();
        string name = msg.ReadString();
        if (name.Length == 0 || name.Length > CosNameMax)
        {
            player.SendError(Opcodes.RenameAck, 5);
            return;
        }
        if (!game.IsValidCharName(name))
        {
            player.SendError(Opcodes.RenameAck, 0x440E);
            return;
        }
        ushort wError = 1;
        if (!player.CosMgr.RequestRename(game, dwGameID, name, ref wError))
            player.SendError(Opcodes.RenameAck, wError);
    }

    /// <summary>
    /// CGObjPC::OnPetOptionReq (0x7420, 0x511D10): the option of a gold / silk pet
    /// (<see cref="CosManager.SetPetOption"/>): {1, ID, kind, option} or its error.
    /// </summary>
    private static void OnPetOptionRequest(Game game, PlayerCharacter player, Msg msg)
    {
        uint dwGameID = msg.ReadUInt32();
        byte byKind = msg.ReadByte();
        uint dwOption = msg.ReadUInt32();
        ushort wResult = player.CosMgr.SetPetOption(game, dwOption, dwGameID, byKind);
        if (wResult != 1)
        {
            player.SendError(Opcodes.PetOptionAck, wResult);
            return;
        }
        if (player.AllocClientMsg(Opcodes.PetOptionAck) is { } ack)
        {
            ack.WriteByte(1).WriteUInt32(dwGameID).WriteByte(byKind).WriteUInt32(dwOption);
            player.SendClientMsg(ack);
        }
    }

    /// <summary>
    /// CGObjPC::OnCOSReleaseReq (0x70C6, 0x511E00): the release of a COS that is not a pet (5): a cart
    /// drops its items first (slot 398); the entry is released (kind 1; 2 when that fails), answer {1}.
    /// </summary>
    private static void OnCosReleaseRequest(Game game, PlayerCharacter player, Msg msg)
    {
        uint dwGameID = msg.ReadUInt32();
        if (player.CosMgr.FindData(dwGameID) is not { } entry || entry.Cos.IsPet)
        {
            player.SendError(Opcodes.ReleaseAck, 5);
            return;
        }
        if (entry.Cos.IsCart)
            entry.Cos.DropAllItems(game);
        if (!player.CosMgr.ReleaseCosByID(game, dwGameID, false, 1))
        {
            player.SendError(Opcodes.ReleaseAck, 2);
            return;
        }
        if (player.AllocClientMsg(Opcodes.ReleaseAck) is { } ack)
        {
            ack.WriteByte(1);
            player.SendClientMsg(ack);
        }
    }

    /// <summary>
    /// CGObjPC::OnCOSSellReq (0x70C7, 0x511F40): only in the talk state 6 (else ignored). The cart is
    /// sold to an NPC that offers interaction 11 (else 3): a cart (5), kind 3 (5), a sellable cart
    /// (0x440A) without items (0x440B), not ridden (0x4409). The player gets the price of the
    /// reference (1 .. 10,000,000; reason 8), the cart is released (kind 1); answer {1, kind}.
    /// </summary>
    private static void OnCosSellRequest(Game game, PlayerCharacter player, Msg msg)
    {
        if (player.TalkState != 6)
            return;
        uint dwTargetID = msg.ReadUInt32();
        if (player.FindInteractionNPC(game, dwTargetID, out NpcNpcObject? npc) != 1 || npc == null
            || !npc.HasInteraction(SellCartInteraction))
        {
            player.SendError(Opcodes.SellAck, 3);
            return;
        }
        if (player.CosMgr.Cart is not { } cart)
        {
            player.SendError(Opcodes.SellAck, 5);
            return;
        }
        byte byKind = msg.ReadByte();
        if (byKind != 3)
        {
            player.SendError(Opcodes.SellAck, 5);
            return;
        }
        if (!cart.CanSell)
        {
            player.SendError(Opcodes.SellAck, 0x440A);
            return;
        }
        if (cart.InventoryHasItem)
        {
            player.SendError(Opcodes.SellAck, 0x440B);
            return;
        }
        if (player.RidingFlag == 1)
        {
            player.SendError(Opcodes.SellAck, 0x4409);
            return;
        }
        int nPrice = Math.Clamp(cart.Record.RefObj?.Price ?? 0, 1, CosSellPriceMax);
        player.OffsetGold(game.Services.Log, nPrice, 8, 1, 0);
        player.ReleaseCos(game, 1, false, cart.GameID);
        if (player.AllocClientMsg(Opcodes.SellAck) is { } ack)
        {
            ack.WriteByte(1).WriteByte(byKind);
            player.SendClientMsg(ack);
        }
    }
}
