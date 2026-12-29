using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects;

namespace JmxVsro.Tests;

// The quest event hooks of the player (RaiseEvent2 sites): each raise sets the object's event
// result (+0x13C) to 1, which these checks read.
internal static partial class GameServerTests
{
    public static void QuestEventHooks()
    {
        if (!HasLocalMapData())
        {
            Console.Write("(skipped: no local data) ");
            return;
        }
        using DiagScope diag = new();
        var (game, _, _, player, source, client, _) = StorageFixture(212, "Hooked", [(7001, StorageSwordRef, 30, 13)]);

        // An equipment item put on (CGObjPC::OnEquipMoved): event 0x0C.
        player.EventResult = 0;
        List<byte[]> answers = StorageRequest(game, player, source, client, 13, 6, 0);
        Check(answers.Count == 1 && answers[0][0] == 1 && player.Inventory[6] != null, "the sword is put on");
        Check(player.EventResult == 1, "event 0x0C of the put on");

        // The 60 s tick (CGObjPC::vf417): event 14.
        player.EventResult = 0;
        player.OnTick60s(game);
        Check(player.EventResult == 1, "event 14 of the 60 s tick");

        // A saved collection book entry (OnCollectionBookSaved): event 61.
        player.EventResult = 0;
        player.OnCollectionBookJobResult(game, new CollectionBookJob(game), true);
        Check(player.EventResult == 1, "event 61 of the collection book");

        // A kill without a shared party (CGObjChar::RaisePartyEvent): kind 4 goes to the target.
        player.EventResult = 0;
        player.RaisePartyEvent(game, player, 4);
        Check(player.EventResult == 1, "event 4 of a kill without a party");

        // The spawn of an NPC to a player (the blocks, RaiseEvent2(10)).
        player.EventResult = 0;
        player.OnSeenBy(player);
        Check(player.EventResult == 1, "event 10 when seen by a player");

        // The share turn (CGObjChar::NextShareIndex).
        Check(CharacterObject.NextShareIndex(0, 3) == 1 && CharacterObject.NextShareIndex(2, 3) == 0, "NextShareIndex");
        Check(diag.Asserts.Count == 0, "no asserts: " + string.Join(" | ", diag.Asserts));
    }
}
