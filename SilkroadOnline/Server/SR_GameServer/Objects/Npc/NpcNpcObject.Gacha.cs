using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Objects.Npc;

// The gacha interactions of a town NPC (GObjNPCNPC.cpp:408 OnGachaRequest, 460 OnInteraction18Request).
public sealed partial class NpcNpcObject
{
    /// <summary>The item log of a gacha (0x70).</summary>
    public const byte LogOpGacha = 0x70;

    /// <summary>
    /// CGObjNPCNPC::OnGachaRequest (GObjNPCNPC.cpp:408): {DWORD key, BYTE slot}. An NPC without the
    /// gacha interaction (0x11) or without a gacha map gives 0x1C0F; a slot out of the inventory's
    /// size 0x1806; no item 0x1809; not a ticket (3-3-14-1) 0x1806; a ticket out of its rent
    /// period 0x183D. A roll of 0 .. 9999 below the weight of the key's WIN reward wins; otherwise
    /// a second roll picks the LOSE reward (no reward: 2). The ticket becomes the capsule of the
    /// reward (<see cref="PlayerCharacter.ExchangeGachaItem"/>; failed: 5) and the item log 0x70
    /// {slot, win, count, RefItemID} is written: 1.
    /// </summary>
    public ushort OnGachaRequest(Game game, PlayerCharacter pc, Msg msg)
    {
        uint dwKey = msg.ReadUInt32();
        byte bySlot = msg.ReadByte();
        if (!HasInteraction(NpcInteraction.Gacha))
            return 0x1C0F;
        if (pc.CharID == 0)
            Diagnostics.AssertFail("CGObjNPCNPC::OnGachaRequest: no player");
        if (bySlot >= pc.Inventory.Size)
            return 0x1806;
        ReferenceData refData = game.Services.RefData;
        RefGachaNpcMap? map = refData.FindGachaNpcMap(unchecked((uint)RefObjID));
        if (map == null)
            return 0x1C0F;
        InventoryItem? item = pc.Inventory[bySlot];
        if (item == null)
            return 0x1809;
        if (!RefTypeID.Is(item.TypeID, 0, 3, 3, 14, 1))
            return 0x1806;
        if (item.GetRentState(game.LocalNow()) != 1)
            return 0x183D;

        ushort wRoll = (ushort)(game.Services.Enchant.Rand() % 10000);
        RefGachaItemSet? reward = refData.FindWinReward(unchecked((uint)map.SelectionGachaID), dwKey);
        if (reward == null)
            return 2;
        bool bWin = wRoll < reward.Weight;
        if (!bWin)
        {
            ushort wLoseRoll = (ushort)(game.Services.Enchant.Rand() % 10000);
            reward = refData.RollLoseReward(unchecked((uint)map.WasteGachaID), wLoseRoll);
            if (reward == null)
                return 2;
        }
        uint dwItemID = reward.RefItemID;
        ushort wCount = reward.Count;
        if (!pc.ExchangeGachaItem(game, bWin, bySlot, dwItemID, wCount, reward))
            return 5;
        game.Services.Log.LogItem(pc, null, LogOpGacha, bySlot, bWin ? (byte)1 : (byte)0, wCount, dwItemID, null, null, 0);
        return 1;
    }

    /// <summary>
    /// CGObjNPCNPC::OnInteraction18Request (GObjNPCNPC.cpp:460): an NPC without the gacha operator
    /// interaction (18) gives 0x1C0F; otherwise the rented capsules of the player become their
    /// tickets again (<see cref="PlayerCharacter.ReturnGachaCapsules"/>): 1, else 5.
    /// </summary>
    public ushort OnInteraction18Request(Game game, PlayerCharacter pc)
    {
        if (!HasInteraction(NpcInteraction.GachaOperator))
            return 0x1C0F;
        if (pc.CharID == 0)
            Diagnostics.AssertFail("CGObjNPCNPC::OnInteraction18Request: no player");
        return pc.ReturnGachaCapsules(game) ? (ushort)1 : (ushort)5;
    }
}
