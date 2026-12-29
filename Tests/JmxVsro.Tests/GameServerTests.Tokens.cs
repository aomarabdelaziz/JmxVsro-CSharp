using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects;
using JmxVsro.ServerCommon.Reference;
using static JmxVsro.Tests.ServerCommonTests;

namespace JmxVsro.Tests;

// The token currencies of an NPC shop purchase (CGObjPC::GetTokens / PayWithTokens / ReleaseTokens,
// Shop_GetTokenCount): the token stacks of the bag are counted, paid from in order, and forgotten.
internal static partial class GameServerTests
{
    private const int TokenRef1 = 7301, TokenRef2 = 7302;

    public static void PlayerTokens()
    {
        if (!HasLocalMapData())
        {
            Console.Write("(skipped: no local data) ");
            return;
        }
        using DiagScope diag = new();
        ushort wTokenType = RefTypeID.Pack(0, 0, 3, 3, 5, 1);
        RefObjItem token1 = EnchantItem(TokenRef1, "ITEM_ETC_SD_TOKEN_01", wTokenType, nMaxStack: 100);
        RefObjItem token2 = EnchantItem(TokenRef2, "ITEM_ETC_SD_TOKEN_02", wTokenType, nMaxStack: 100);
        // Two stacks of the first token (30 in slot 14, 50 in slot 16), one of the second (slot 15).
        EnchantHarness h = EnchantFixture(1400, [(501, TokenRef1, 30, 14), (502, TokenRef2, 7, 15), (503, TokenRef1, 50, 16)], token1, token2);
        PlayerCharacter player = h.Player;

        Check(player.GetTokenCount(6, out uint dwCount) && dwCount == 80, "kind 6: 80 tokens in two stacks");
        Check(player.GetTokenCount(7, out dwCount) && dwCount == 7, "kind 7: 7 tokens");
        Check(!player.GetTokenCount(8, out _) && player.GetTokens(8, false) == null, "kind 8: no stacks");

        // 60 of kind 6: the stack of slot 14 is used up, the one of slot 16 keeps 20.
        player.GetTokenCount(6, out _);
        StorageUpdate update = new();
        update.Costs[6] = 60;
        player.PayWithTokens(update, 6);
        Check(player.Inventory[14] == null && player.Inventory[16]?.StockCount == 20, "paid: slot 14 empty, slot 16 keeps 20");
        Check(update.Subs.Count == 2
              && update.Subs[0] is { Operation: PlayerCharacter.TokenUpdateOperation, SrcSlot: 14, Count: 0, By08: 8 } first
              && first.Params[1] == TokenRef1 && first.Params[2] == (6u | 30u << 16) && first.Params[3] == 2
              && update.Subs[1] is { SrcSlot: 16, Count: 20 } second && second.Params[2] == (6u | 50u << 16),
              "paid: one sub-update per stack (slot, reference, kind | old count, count left)");
        Check(player.Inventory[15]?.StockCount == 7, "the other kind is untouched");

        player.ReleaseTokens();
        Check(player.GetTokens(6, false) == null && player.GetTokens(7, false) == null, "released: no stacks kept");
        StorageUpdate none = new();
        none.Costs[6] = 5;
        player.PayWithTokens(none, 6);
        Check(none.Subs.Count == 0 && player.Inventory[16]?.StockCount == 20, "released: nothing to pay with");
    }
}
