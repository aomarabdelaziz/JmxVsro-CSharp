using System.Numerics;
using JmxVsro.GameServer.Ai.Tactics;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;

namespace JmxVsro.GameServer.Objects.Cos;

/// <summary>
/// CPositioner (Positioner.cpp, vftable 0xAF96B4; the member +0x04 of CGObjPC_COSManager): the 8
/// places around a player. Each slot is a direction around the player and holds the tactics of
/// the pet / mercenary standing there; the tactics keeps its slot index (+E4,
/// <see cref="AiTactics.DwE4"/>).
/// </summary>
public sealed class Positioner
{
    /// <summary>SLOT_COUNT: the places around the player.</summary>
    public const int SlotCount = 8;

    private readonly AiTactics?[] _slots = new AiTactics?[SlotCount];

    /// <summary>+04 m_nCount: the used slots.</summary>
    public int Count { get; private set; }

    /// <summary>+08 m_apSlot: the tactics of a slot (null when free).</summary>
    public AiTactics? GetSlot(int nSlot) => _slots[nSlot];

    /// <summary>sub_555330 (Reset): the slots, then the count.</summary>
    public void Reset()
    {
        Array.Clear(_slots);
        Count = 0;
    }

    /// <summary>sub_5554B0 (Leave): the tactics gives up its slot (only when it holds it).</summary>
    public Positioner Leave(uint dwSlot, AiTactics tactics)
    {
        if (dwSlot <= 7 && _slots[dwSlot] == tactics)
        {
            _slots[dwSlot] = null;
            --Count;
        }
        return this;
    }

    /// <summary>sub_555460 (Take): the slot is given up and a slot around the place is taken again. 0.</summary>
    public int Take(uint dwSlot, AiTactics tactics, NavPlace place)
    {
        Leave(dwSlot, tactics).TakeAround(place, tactics);
        return 0;
    }

    /// <summary>
    /// sub_555340 (TakeAround): the slot of the direction from the tactics' owner to the place
    /// (AI_GetDirectionSlot, <see cref="Squad.GetDirectionSlot"/>), or the nearest free one; -1
    /// when the two regions are not near each other. A full positioner hands the slot out without
    /// taking it (the tactics' slot index is left as it is).
    /// </summary>
    /// <remarks>
    /// The offset goes from the tactics' owner to the place, as the C++ rewrite's fix GS-1050 does
    /// (the binary passes it the other way round; with the fixed AI_GetDirectionSlot that sent
    /// every pet to the far side of its owner).
    /// </remarks>
    public int TakeAround(NavPlace place, AiTactics tactics)
    {
        NavPlace ownerPlace = tactics.Owner!.Place;
        if (!RegionId.IsNear(ownerPlace.Region, place.Region))
            return -1;
        Vector3 offset = RegionId.OffsetXZ(ownerPlace.Position, ownerPlace.Region, place.Position, place.Region);
        int nSlot = Squad.GetDirectionSlot(offset);
        if (Count >= SlotCount)
            return nSlot;
        if (_slots[nSlot] == null)
        {
            int nResult = SetSlot(nSlot, tactics);
            tactics.DwE4 = (uint)nSlot;
            return nResult;
        }
        int nStep = 0;
        int nFree;
        do
        {
            nFree = FindFreeSlot(ref nStep, nSlot);
        }
        while (nFree == -1 && nStep < SlotCount);
        if (nFree is < 0 or >= SlotCount)
        {
            Diagnostics.AssertFail("CPositioner::TakeAround: no free slot");
            return nSlot;
        }
        int nTaken = SetSlot(nFree, tactics);
        tactics.DwE4 = (uint)nFree;
        return nTaken;
    }

    /// <summary>sub_5554A0 (SetSlot): the slot is set, counted when it was free. The slot.</summary>
    public int SetSlot(int nSlot, AiTactics tactics)
    {
        if (_slots[nSlot] == null)
            ++Count;
        _slots[nSlot] = tactics;
        return nSlot;
    }

    /// <summary>
    /// sub_5554D0 (FindFreeSlot): the step is advanced and the slot that far after, then before
    /// the slot is tried; -1 when both are taken.
    /// </summary>
    public int FindFreeSlot(ref int nStep, int nSlot)
    {
        if (nSlot == -1)
        {
            Diagnostics.AssertFail("CPositioner::FindFreeSlot: slot -1");
            return -1;
        }
        int nCur = ++nStep;
        int nTry = (nCur + nSlot) % SlotCount;
        if (nTry is < 0 or >= SlotCount)
        {
            Diagnostics.AssertFail("CPositioner::FindFreeSlot: slot " + nTry);
            return nSlot;
        }
        if (_slots[nTry] == null)
            return nTry;
        nTry = (nSlot - nCur + SlotCount) % SlotCount;
        if (nTry is < 0 or >= SlotCount)
        {
            Diagnostics.AssertFail("CPositioner::FindFreeSlot: slot " + nTry);
            return nSlot;
        }
        if (_slots[nTry] == null)
            return nTry;
        return -1;
    }
}
