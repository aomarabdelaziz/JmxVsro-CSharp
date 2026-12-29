namespace JmxVsro.GameServer.Items.Enchant;

/// <summary>
/// PC_MAKESTUFF_ENTRY: one item of a make-stuff job: its inventory slot (0xFF none), the item
/// and the count to consume.
/// </summary>
/// <remarks>
/// The original keeps the item pointer (dw4) as a DWORD; the port keeps the object. As in the
/// original, an item that moves to another slot between the request and the tick step stays in
/// the entry with its old slot.
/// </remarks>
public sealed class MakeStuffEntry
{
    /// <summary>+0 dwSlot.</summary>
    public uint Slot = 0xFF;
    /// <summary>+4 dw4: the item.</summary>
    public InventoryItem? Item;
    /// <summary>+8 dw8: the count.</summary>
    public uint Count;

    /// <summary>The values of an empty entry: {0xFF, 0, 0}.</summary>
    public void Reset()
    {
        Slot = 0xFF;
        Item = null;
        Count = 0;
    }
}

/// <summary>
/// PC_MAKESTUFF_STATE (CGObjPC +0x2210, GObjPC.h:281): the alchemy job of a player that the
/// one-second tick (CGObjPC::vf415) runs at its third tick.
/// </summary>
/// <remarks>
/// The two vectors of the original (+12 the new'd entries, +22 the rondo stacks) belong to the
/// make-stuff of 0x7155 / 0x7157 (Items/Alchemy: the material resolution, the compound and the
/// equipment resolution).
/// </remarks>
public sealed class MakeStuffState
{
    /// <summary>The entries an enchantment uses (+32 aEntry[5]: 0 the target, 1 the stone, 2 .. 4 the other materials).</summary>
    public const int EntryCount = 5;

    /// <summary>A new state (all values reset).</summary>
    public MakeStuffState()
    {
        for (int i = 0; i < EntryCount; ++i)
            Entries[i] = new MakeStuffEntry();
    }

    /// <summary>+00 by00: the socket of a socket insert.</summary>
    public byte Socket;
    /// <summary>+01 by01: the kind (<see cref="MakeStuffKind"/>).</summary>
    public byte Kind;
    /// <summary>+02 dw02: 1 while a job is pending.</summary>
    public uint Active;
    /// <summary>+06 dw06: the ticks of the job; the step runs at 3.</summary>
    public uint Ticks;
    /// <summary>+0A dw0A: the steps of the job.</summary>
    public uint Steps;
    /// <summary>+0E dw0E: the steps done.</summary>
    public uint StepsDone;
    /// <summary>+32 aEntry[5].</summary>
    public MakeStuffEntry[] Entries { get; } = new MakeStuffEntry[EntryCount];
    /// <summary>+12 vecOwned: the new'd {slot, item, count} entries of a 0x7155 request.</summary>
    public List<MakeStuffEntry> Owned { get; } = [];
    /// <summary>+22 vec22: the rondo stacks of the inventory.</summary>
    public List<MakeStuffEntry> RondoStacks { get; } = [];

    /// <summary>PC_MAKESTUFF_STATE::Reset (sub_4DD990, GObjPC.cpp:2121): every value 0, the entries {0xFF, 0, 0}.</summary>
    public void Reset()
    {
        Socket = 0;
        Kind = 0;
        Active = 0;
        Ticks = 0;
        Steps = 0;
        StepsDone = 0;
        Owned.Clear();
        RondoStacks.Clear();
        foreach (MakeStuffEntry entry in Entries)
            entry.Reset();
    }
}
