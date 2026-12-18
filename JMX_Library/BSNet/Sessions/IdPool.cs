namespace OpenVSRO.BSNet;

// Pool of non-zero 32-bit IDs (CIDPool): free IDs wait in a FIFO; the pool refills itself in
// steps of GrowBy fresh IDs when it runs low. ID 0 is never handed out. Not thread safe: the
// owner locks.
public sealed class IdPool
{
    private readonly Queue<uint> _free = new();
    private uint _nextId = 1;

    public uint GrowBy { get; set; } = 5000;

    // Queues the next GrowBy IDs. Once the sequence wraps, only returned IDs are available.
    public void Grow()
    {
        for (uint i = 0; i < GrowBy && _nextId != 0; ++i)
        {
            _free.Enqueue(_nextId);
            ++_nextId;
        }
    }

    // Grows when the queue is empty or holds fewer than a fifth of the step.
    public uint Alloc()
    {
        if (_free.Count == 0 || GrowBy * 0.2 > _free.Count)
            Grow();
        return _free.Count == 0 ? 0 : _free.Dequeue();
    }

    public void Free(uint dwId)
    {
        if (dwId != 0)
            _free.Enqueue(dwId);
    }
}
