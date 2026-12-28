using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Objects.Npc;

// The repair interaction of a town NPC (GObjNPCNPC.cpp:295 OnRepairRequest, 326 RepairItem).
public sealed partial class NpcNpcObject
{
    private const string GObjNpcNpcFile = "D:\\WORK2005\\Source\\SilkroadOnline\\Server\\SR_GameServer\\GObjNPCNPC.cpp";

    /// <summary>
    /// CGObjNPCNPC::OnRepairRequest (GObjNPCNPC.cpp:295): an NPC without the repair interaction (4)
    /// gives 5, a player without gold 0x1C07 (the rest of the message is skipped). Kind 1 repairs
    /// the slot of the next byte; kind 2 repairs every slot of the inventory's capacity until the
    /// gold runs out (0x1C07) and gives 1; another kind asserts (2).
    /// </summary>
    public ushort OnRepairRequest(Game game, PlayerCharacter pc, Msg msg)
    {
        if (!HasInteraction(NpcInteraction.Repair))
        {
            msg.SkipRemaining();
            return 5;
        }
        if (pc.Record.RemainGold <= 0)
        {
            msg.SkipRemaining();
            return 0x1C07;
        }
        byte byKind = msg.ReadByte();
        if (byKind == 1)
            return RepairItem(game, pc, msg.ReadByte());
        if (byKind == 2)
        {
            int nCapacity = pc.Inventory.Capacity;
            for (int i = 0; i < nCapacity; ++i)
            {
                if (RepairItem(game, pc, (byte)i) == 0x1C07)
                    break;
            }
            return 1;
        }
        Diagnostics.AssertFail("CGObjNPCNPC::OnRepairRequest: kind " + byKind);
        return 2;
    }

    /// <summary>
    /// CGObjNPCNPC::RepairItem (GObjNPCNPC.cpp:326): no gold 0x1C07, no item 3, an item that may
    /// not be repaired 0x1C11; an accessory or job equipment gives 1 untouched. A broken item needs
    /// the revive flag (else 0x1C12) and pays CostRevive first (more than the gold: 0x1C07). The
    /// rest of the gold buys points (<see cref="InventoryItem.CalcRepair"/>, its error returned):
    /// none repairs one point for the revive cost alone (no revive cost: 0x1C07), otherwise the
    /// price + the revive cost (1 .. the gold, the CLAMP line 1214 for no gold) is paid for the
    /// points. The repair count of the item goes down (<see cref="InventoryItem.UseRepairCount"/>); 1.
    /// </summary>
    public ushort RepairItem(Game game, PlayerCharacter pc, byte bySlot)
    {
        if (pc.Record.RemainGold <= 0)
            return 0x1C07;
        InventoryItem? item = pc.Inventory[bySlot];
        if (item == null)
            return 3;
        if (!item.CanRepair(game.Services.RefData) || !item.IsEquip)
            return 0x1C11;
        if (item.IsAccessory || item.IsJobEquip)
            return 1;

        long nGold = pc.Record.RemainGold;
        if (nGold <= 0)
            return 0x1C07;
        uint dwRevive = 0;
        if (item.IsBroken)
        {
            if (!item.CanRevive)
                return 0x1C12;
            if (item.Record.RefObj == null)
                Diagnostics.AssertFail("CGObjNPCNPC::RepairItem: no reference");
            dwRevive = unchecked((uint)(item.Record.RefObj?.CostRevive ?? 0));
            if (dwRevive > nGold)
                return 0x1C07;
            nGold -= dwRevive;
            if (nGold < 0)
                Diagnostics.AssertFail("CGObjNPCNPC::RepairItem: negative gold");
        }

        uint dwCost = item.CalcRepair(nGold, out int nRepair, out ushort wResult);
        if (wResult != 1)
            return wResult;
        if (nRepair == 0)
        {
            if (dwRevive == 0)
                return 0x1C07;
            pc.ApplyRepair(game, bySlot, 1, dwRevive);
        }
        else
        {
            long nTotal = unchecked(dwCost + dwRevive);
            long nMax = pc.Record.RemainGold;
            if (nMax < 1)
            {
                Diagnostics.Log(LogFlags.FatalToFile,
                    $"CLAMP() ==> min({1.0:F3}) exceeded max({(double)nMax:F3}) value), File: {GObjNpcNpcFile}, Line: 1214");
                nTotal = 1;
                if (nTotal >= nMax)
                    nTotal = nMax;
            }
            else if (nTotal < 1)
                nTotal = 1;
            else if (nTotal >= nMax)
                nTotal = nMax;
            pc.ApplyRepair(game, bySlot, nRepair, nTotal);
        }
        item.UseRepairCount(game.Services.RefData, game.Services.Enchant.PostBrutalQuery, pc);
        return 1;
    }
}
