namespace JmxVsro.GameServer.Items;

// The size changes of a pet's inventory (GStorage.cpp CGStorage::SetSize; the size change of
// CBuffCharacterStatusForPet::OnEnd).
public sealed partial class ItemStorage
{
    /// <summary>
    /// CGStorage::SetSize (GStorage.cpp:298): the usable size; a size above the capacity raises the
    /// capacity, and a size not below the capacity resizes the slots to it. True.
    /// </summary>
    public bool SetSize(byte bySize)
    {
        int nSize = bySize;
        bool bResize = Capacity <= nSize;
        if (Capacity < nSize)
            Capacity = nSize;
        Size = nSize;
        if (bResize)
            Array.Resize(ref _slots, nSize);
        return true;
    }

    /// <summary>The usable size written directly (CGStorage +0x20, CBuffCharacterStatusForPet::OnEnd).</summary>
    public void SetUsableSize(int nSize) => Size = nSize;
}
