using System.Buffers.Binary;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects.Player;

namespace JmxVsro.GameServer.Objects;

// The potions of a player: the item cooldown flags (the DWORD at state byte 8; GObjPC.cpp
// CheckItemCooldown sub_4EB410, StartItemCooldown sub_4E0AB0) and the recovery over time
// (m_PotionRecovery, AddPotionRecovery sub_4EF450).
public sealed partial class PlayerCharacter
{
    /// <summary>The state byte of the item cooldown flags (the DWORD +08 of the state block).</summary>
    public const int StateItemCoolFlags = 0x08;

    /// <summary>m_PotionRecovery (+0x1D58): the HP / MP potions over time.</summary>
    public PotionRecovery Potions { get; } = new();

    /// <summary>The DWORD of the item cooldown flags (state bytes 8 .. 11).</summary>
    private uint ItemCoolFlags
    {
        get => BinaryPrimitives.ReadUInt32LittleEndian(_state.AsSpan(StateItemCoolFlags, 4));
        set => BinaryPrimitives.WriteUInt32LittleEndian(_state.AsSpan(StateItemCoolFlags, 4), value);
    }

    /// <summary>
    /// CGObjPC::CheckItemCooldown (sub_4EB410): the cooldown bit of an expendable: 3-1 the kinds
    /// 1 .. 5 and 7 (1, 2, 4, 8, 0x10, 0x20; another kind false), 3-2 0x100 for kind 1 and 0x40
    /// otherwise; 3-13-13 no bit (false when its first parameter is set); other items false. True
    /// when the bit is not set in state byte 8.
    /// </summary>
    /// <remarks>
    /// Only the byte 8 is tested, as in the original: the bit 0x100 of the status potions is never
    /// seen set there, so they have no cooldown test.
    /// </remarks>
    public bool CheckItemCooldown(InventoryItem item, out int nCoolID)
    {
        nCoolID = 0;
        if (!item.IsExpendable)
            return false;
        int nMask = _state[StateItemCoolFlags];
        ushort wTypeID = item.TypeID;
        int nType3 = (wTypeID >> 7) & 0x0F;
        int nType4 = (wTypeID >> 11) & 0x1F;
        switch (nType3)
        {
            case 1:
                nCoolID = nType4 switch { 1 => 1, 2 => 2, 3 => 4, 4 => 8, 5 => 0x10, 7 => 0x20, _ => 0 };
                return nCoolID != 0 && (nCoolID & nMask) == 0;
            case 2:
                nCoolID = nType4 != 1 ? 0x40 : 0x100;
                return (nCoolID & nMask) == 0;
            case 13:
                if (nType4 != 13)
                    return false;
                if (item.RefItem is { } refItem && refItem.Params[0].Param != 0)
                    return false;
                return (nCoolID & nMask) == 0;
            default:
                return false;
        }
    }

    /// <summary>
    /// CGObjPC::StartItemCooldown (sub_4E0AB0): a bit not set yet is set, and a state change of
    /// type 6 (AJ_STATE_PC_CLEAR_FLAGS) clears it after the delay. A bit byte of 0xFF or a delay
    /// not above 0 asserts.
    /// </summary>
    public void StartItemCooldown(int nCoolID, float fDelay)
    {
        uint dwMask = unchecked((uint)nCoolID);
        if (dwMask == 0)
            return;
        if ((ItemCoolFlags & dwMask) != 0)
            return;
        ItemCoolFlags |= dwMask;
        if ((byte)dwMask >= 0xFF)
            Util.Diagnostics.AssertFail("CGObjPC::StartItemCooldown: mask");
        if (!(fDelay > 0.0f))
            Util.Diagnostics.AssertFail("CGObjPC::StartItemCooldown: delay");
        AddStateChange(StateChangeKind.ClearFlags, (byte)dwMask, fDelay);
    }

    /// <summary>
    /// AJStateChanger::Update of AJ_STATE_PC_CLEAR_FLAGS (AsyncJobMgr.cpp:158): the byte 8 without
    /// the bits, stored as the DWORD (the three bytes after it become 0).
    /// </summary>
    private void ClearItemCoolFlags(byte byMask) => ItemCoolFlags = (uint)(_state[StateItemCoolFlags] & ~byMask);

    /// <summary>CGObjPC::AddPotionRecovery (sub_4EF450): the potion goes to <see cref="Potions"/>.</summary>
    public void AddPotionRecovery(int nHP, int nMP, bool bOverTime) => Potions.Add(this, bOverTime, nHP, nMP);
}
