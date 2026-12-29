using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.Tests;

// CGObjPC::SendStorageUpdate for a server-added inventory item (operation 0x0E, AddItem_EXT, as
// the quests give items): the 0xB034 answer must carry the item after its head, as the C++'s
// shared pick-up block writes it; without it the client reads past the end and asserts
// (MsgStreamBuffer.h:247, "MSGID:0xB034,R(4),W(4)").
internal static partial class GameServerTests
{
    public static void StorageAddItemAnswer()
    {
        if (!HasLocalMapData())
        {
            Console.Write("(skipped: no local data) ");
            return;
        }
        using DiagScope diag = new();
        var (game, _, _, player, _, client, _) = StorageFixture(211, "Adder", []);

        bool bAdded = player.AddItemExt(game, 0, "ITEM_ETC_HP_POTION_01", 3, out ushort wResult, 0, bNewStack: true);
        Check(bAdded && wResult == 1, $"AddItem_EXT added the item (result 0x{wResult:X})");
        InventoryItem? item = player.Inventory[PlayerCharacter.FirstBagSlot];
        Check(item != null && item.StockCount == 3, "the potion is on the first bag slot");

        byte[] ack = Only(client.Sent.Select(s => ClientMsg(s.Msg)).Select(m => (m.Opcode, m.Payload)).ToList(),
                          PlayerCharacter.MsgStorageUpdate, "the add item answer");
        ByteStream stream = new(0x1000);
        item!.Write(stream, 1);
        byte[] itemBytes = stream.Data.ToArray();
        Check(ack.Length > 4 && ack[0] == 1 && ack[1] == PlayerCharacter.OpAddInventoryItem && ack[2] == PlayerCharacter.FirstBagSlot,
              "0xB034 {1, 0x0E, slot, ...} " + Convert.ToHexString(ack));
        Check(ack.Length >= itemBytes.Length && ack.AsSpan(ack.Length - itemBytes.Length).SequenceEqual(itemBytes),
              "the item follows the head " + Convert.ToHexString(ack));
        Check(diag.Asserts.Count == 0, "no asserts: " + string.Join(" | ", diag.Asserts));
    }
}
