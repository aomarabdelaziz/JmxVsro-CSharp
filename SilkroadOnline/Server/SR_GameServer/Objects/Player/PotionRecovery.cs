using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Objects.Player;

/// <summary>
/// CPotionRecovery (GItemExpendable.cpp / PotionRecovery.cpp; CGObjPC +0x1D58): the HP and MP
/// potions that recover over time, one queue each, ticked once a second.
/// </summary>
public sealed class PotionRecovery
{
    /// <summary>POTION_RECOVERY: the amount of one tick and the ticks left.</summary>
    private struct Entry(int nTotal)
    {
        /// <summary>sub_49A0C0: a fifth of the total (asserted positive) for 4 ticks, clamped to 1 .. 1000000.</summary>
        public int Amount = Clamp(nTotal / 5);
        public int Ticks = 4;

        private static int Clamp(int nAmount)
        {
            if (nAmount <= 0)
                Diagnostics.AssertFail("POTION_RECOVERY: amount");
            return nAmount < 1 ? 1 : (nAmount >= 1000000 ? 1000000 : nAmount);
        }
    }

    /// <summary>The over-time recovery flags of Recover (0x20).</summary>
    public const ushort RecoverFlags = 0x20;

    // m_list[0] HP, m_list[1] MP.
    private readonly LinkedList<Entry>[] _lists = [new(), new()];

    /// <summary>True while either queue holds an entry.</summary>
    public bool IsActive => _lists[0].Count != 0 || _lists[1].Count != 0;

    /// <summary>CPotionRecovery::Clear (sub_49A4C0): both queues are emptied.</summary>
    public void Clear()
    {
        _lists[0].Clear();
        _lists[1].Clear();
    }

    /// <summary>
    /// CPotionRecovery::Tick (sub_49A510): one tick of the first entry of each queue (dropped after
    /// its last); the owner recovers the amounts (flags 0x20) when either is positive.
    /// </summary>
    public void Tick(CharacterObject owner)
    {
        int nHP = 0, nMP = 0;
        for (int i = 0; i < 2; ++i)
        {
            LinkedList<Entry> list = _lists[i];
            if (list.First is not { } node)
                continue;
            ref Entry entry = ref node.ValueRef;
            if (entry.Ticks <= 0)
                Diagnostics.AssertFail("CPotionRecovery::Tick: ticks");
            if (i == 0)
                nHP = entry.Amount;
            else
                nMP = entry.Amount;
            if (--entry.Ticks <= 0)
                list.RemoveFirst();
        }
        if (nHP > 0 || nMP > 0)
            owner.Recover(nHP, nMP, RecoverFlags);
    }

    /// <summary>
    /// CPotionRecovery::Add (sub_49A5B0). Over time: a fifth of each amount is given at once and
    /// queued for 4 more ticks, while the current value plus the queue stays below the maximum.
    /// Otherwise the amounts are given at once: a queue whose entries would overflow the maximum
    /// keeps those up to the overflowing one (the whole queue goes when the amount alone overflows).
    /// </summary>
    public void Add(CharacterObject owner, bool bOverTime, int nHP, int nMP)
    {
        if (!bOverTime)
        {
            int nGiveHP = 0, nGiveMP = 0;
            for (int i = 0; i < 2; ++i)
            {
                int nAmount = i != 0 ? nMP : nHP;
                if (nAmount == 0)
                    continue;
                int nCur = i != 0 ? owner.CurMP : owner.CurHP;
                int nMax = i != 0 ? owner.MaxMP : owner.MaxHP;
                int nOver = nCur + nAmount - nMax;
                LinkedList<Entry> list = _lists[i];
                if (nOver > 0)
                {
                    list.Clear();
                }
                else
                {
                    for (LinkedListNode<Entry>? node = list.First; node != null; node = node.Next)
                    {
                        nOver += node.Value.Ticks * node.Value.Amount;
                        if (nOver <= 0)
                            continue;
                        while (node.Next != null)
                            list.Remove(node.Next);
                        break;
                    }
                }
                if (i == 0)
                    nGiveHP = nHP;
                else
                    nGiveMP = nMP;
            }
            owner.Recover(nGiveHP, nGiveMP, RecoverFlags);
            return;
        }

        int nOverHP = 0, nOverMP = 0;
        if (nHP > 0 && owner.CurHP + GetQueued(0) < owner.MaxHP)
        {
            Entry entry = new(nHP);
            nOverHP = entry.Amount;
            _lists[0].AddLast(entry);
        }
        if (nMP > 0 && owner.CurMP + GetQueued(1) < owner.MaxMP)
        {
            Entry entry = new(nMP);
            nOverMP = entry.Amount;
            _lists[1].AddLast(entry);
        }
        if (nOverHP > 0 || nOverMP > 0)
            owner.Recover(nOverHP, nOverMP, RecoverFlags);
    }

    /// <summary>j_STL_list_Xinvarg_21: what the queue still gives.</summary>
    private int GetQueued(int nIndex)
    {
        int nSum = 0;
        foreach (Entry entry in _lists[nIndex])
            nSum += entry.Ticks * entry.Amount;
        return nSum;
    }
}
