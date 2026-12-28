using JmxVsro.BSNet;
using JmxVsro.GameServer.Items;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.Tests;

// The avatar operations of the storage request: 0x24 an inventory avatar item into the avatar
// inventory, 0x23 back into the inventory (a dress takes its attachment along).
internal static partial class GameServerTests
{
    private const int AvatarHatRef = 7101, AvatarHat2Ref = 7102, AvatarDressRef = 7103, AvatarAttachRef = 7104;

    private static RefObjItem AvatarRef(int nID, string code, int nTID4, byte byChildren = 0)
    {
        RefObjItem refItem = NoReqLevels(new RefObjItem
        {
            ID = nID, CodeName128 = code, TypeID = RefTypeID.Pack(0, 0, 3, 1, 13, (byte)nTID4), MaxStack = 1, ReqGender = 2, Dur = EquipDur,
        });
        refItem.ChildItemCount = byChildren;
        return refItem;
    }

    public static void AvatarItems()
    {
        if (!HasLocalMapData())
        {
            Console.Write("(skipped: no local data) ");
            return;
        }
        using DiagScope diag = new();
        var (game, _, db, player, source, client, _) = StorageFixture(
            910, "Dresser", [(201, AvatarHatRef, 0, 13), (202, AvatarHat2Ref, 0, 14), (203, AvatarAttachRef, 0, 15), (204, AvatarDressRef, 0, 16)],
            AvatarRef(AvatarHatRef, "ITEM_AVATAR_HAT_A", 1), AvatarRef(AvatarHat2Ref, "ITEM_AVATAR_HAT_B", 1),
            AvatarRef(AvatarDressRef, "ITEM_AVATAR_DRESS", 2, 1), AvatarRef(AvatarAttachRef, "ITEM_AVATAR_ATTACH", 3));

        byte[] Request(byte byOp, byte bySrc, byte byDst)
        {
            Msg msg = new(0x7034);
            msg.WriteBytes(Bytes(byOp, bySrc, byDst));
            msg.ReadPos = Msg.HeaderSize;
            source.Push(msg);
            game.PumpCommands(player);
            var answers = client.Sent.Select(s => ClientMsg(s.Msg)).Where(m => m.Opcode == 0xB034).Select(m => m.Payload).ToList();
            client.Sent.Clear();
            Check(answers.Count == 1, $"one 0xB034 for 0x{byOp:X2} {bySrc} -> {byDst}");
            return answers[0];
        }
        List<string> Statements()
        {
            List<string> list = [.. db.Statements];
            db.Statements.Clear();
            return list;
        }

        // A hat into avatar slot 0: _STRG_MOVE_ITEM of operation 36.
        byte[] answer = Request(0x24, 13, 0);
        Check(answer[0] == 1, "hat on: ok");
        Check(player.AvatarInventory[0]?.ID64 == 201 && player.Inventory[13] == null, "hat on: slots");
        Check(Statements().SequenceEqual(["STRG {?=CALL _STRG_MOVE_ITEM (36,910,910,0,13,0,0,0)}"]), "hat on: statement");

        // A second item of the same TypeID is refused (0x180E), as is an attachment without a dress.
        Check(Request(0x24, 14, 1).SequenceEqual(Bytes((byte)2, StorageError.Denied)), "second hat: 0x180E");
        Check(Request(0x24, 15, 2).SequenceEqual(Bytes((byte)2, StorageError.Denied)), "attachment without a dress: 0x180E");
        // An equipment slot is no avatar source (3).
        Check(Request(0x24, 2, 1).SequenceEqual(Bytes((byte)2, StorageError.NotInDB)), "equipment source: 3");

        // The dress, then its attachment.
        Check(Request(0x24, 16, 1)[0] == 1 && player.AvatarInventory[1]?.ID64 == 204, "dress on");
        Check(Request(0x24, 15, 2)[0] == 1 && player.AvatarInventory[2]?.ID64 == 203, "attachment on (dress with a child)");
        Statements();

        // The dress off: the attachment goes along first (a sub-update of 0x23), then the dress.
        answer = Request(0x23, 1, 0xFF);
        Check(answer[0] == 1, "dress off: ok");
        Check(player.AvatarInventory[1] == null && player.AvatarInventory[2] == null, "dress off: avatar slots empty");
        Check(player.Inventory[13]?.ID64 == 204 && player.Inventory[15]?.ID64 == 203, "dress off: dress in the first empty slot, attachment in the next");
        Check(Statements().SequenceEqual([
            "STRG {?=CALL _STRG_MOVE_ITEM (35,910,910,0,2,15,0,0)}",
            "STRG {?=CALL _STRG_MOVE_ITEM (35,910,910,0,1,13,0,0)}"]), "dress off: the sub-update's statement first");

        // The hat off into the first empty slot.
        Check(Request(0x23, 0, 0xFF)[0] == 1 && player.AvatarInventory[0] == null && player.Inventory[16]?.ID64 == 201, "hat off");
        Check(Request(0x23, 0, 0xFF).SequenceEqual(Bytes((byte)2, StorageError.NoItem)), "empty avatar slot: 0x1809");

        Check(diag.Asserts.All(a => a.Contains("PC_TRIJOB_BLOCK::WriteToStream")), "no asserts: " + string.Join("; ", diag.Asserts));
    }
}
