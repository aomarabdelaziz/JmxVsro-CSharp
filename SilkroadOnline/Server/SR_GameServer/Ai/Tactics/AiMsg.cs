namespace JmxVsro.GameServer.Ai.Tactics;

/// <summary>
/// An AI message between the tactics of the monsters (AI::CAIMsg, AIMsg.h): a type (1 help, 2
/// attack for a time, 3 flee for a time, 4 gather around) and up to 256 bytes written and read in
/// order. A message given to many tactics is shared (the original counts its references; here the
/// garbage collector does).
/// </summary>
/// <remarks>
/// Deviation: the factory of the original (CGameAI's 10000 messages, AllocAIMsg) is not kept: a
/// message is made when needed, so allocation never fails.
/// </remarks>
public sealed class AiMsg(ushort wType)
{
    private const int Capacity = 256;
    private readonly byte[] _data = new byte[Capacity];
    private int _size;
    private int _readPos;

    /// <summary>+m_wType: the kind of the message.</summary>
    public ushort Type { get; } = wType;

    /// <summary>CAIMsg::Write: the bytes at the end (an overflow throws, as the original's).</summary>
    public AiMsg WriteByte(byte byValue)
    {
        _data[_size++] = byValue;
        return this;
    }

    /// <summary>CAIMsg::Write&lt;DWORD&gt;.</summary>
    public AiMsg WriteUInt32(uint dwValue)
    {
        BitConverter.TryWriteBytes(_data.AsSpan(_size, 4), dwValue);
        _size += 4;
        return this;
    }

    /// <summary>CAIMsg::BeginRead: reading starts at the first byte.</summary>
    public void BeginRead() => _readPos = 0;

    /// <summary>CAIMsg::Read (BYTE): beyond the written bytes it throws (the original throws 0).</summary>
    public byte ReadByte()
    {
        if (_readPos + 1 > _size)
            throw new InvalidOperationException("CAIMsg::Read past the end");
        return _data[_readPos++];
    }

    /// <summary>CAIMsg::Read (DWORD).</summary>
    public uint ReadUInt32()
    {
        if (_readPos + 4 > _size)
            throw new InvalidOperationException("CAIMsg::Read past the end");
        uint dwValue = BitConverter.ToUInt32(_data, _readPos);
        _readPos += 4;
        return dwValue;
    }
}

/// <summary>
/// The argument of event 11 of the command source (COS_FOLLOW_ARG, GObjCOS.cpp): the kind of the
/// follow (1 a COS of its owner, 2 a summoned COS, 3 a monster that follows) and the leader's game ID.
/// </summary>
public readonly record struct AiLeaderEvent(byte Kind, uint LeaderID);

/// <summary>
/// The attack event of a monster (SKILL_DAMAGE_EVENT, ZoeZoeRnd.h; event 2 and 14 of the command
/// source): the attacker, the damage, the aggro bonus and the aggro percent. The states and the
/// actions change the aggro bonus while it goes from monster to monster.
/// </summary>
public sealed class AiDamageEvent
{
    /// <summary>+00 the game ID of the attacker.</summary>
    public uint SourceID;
    /// <summary>+04 the damage.</summary>
    public int Damage;
    /// <summary>+08 the aggro bonus (the threat).</summary>
    public int Aggro;
    /// <summary>+0C the aggro percent.</summary>
    public int AggroPercent;
    /// <summary>+10.</summary>
    public uint Dw10;
    /// <summary>+14.</summary>
    public byte By14;
}

/// <summary>A target of a tactics (AI::AI_TARGET, 20 bytes; the current one and the one in reserve).</summary>
public sealed class AiTarget
{
    /// <summary>+00 the game ID.</summary>
    public uint ID;
    /// <summary>+04 the damage of the target.</summary>
    public uint Dw04;
    /// <summary>+08 the aggro (compared signed).</summary>
    public int Aggro;
    /// <summary>+0C.</summary>
    public byte B0C;
    /// <summary>+0D counted up by every attack of the target, 1 when set by a new target.</summary>
    public byte Set;
    /// <summary>+10 the AI tick it was set.</summary>
    public uint Time;

    /// <summary>AI_TARGET::CopyFrom (sub_545550).</summary>
    public void CopyFrom(AiTarget src)
    {
        ID = src.ID;
        Dw04 = src.Dw04;
        Aggro = src.Aggro;
        B0C = src.B0C;
        Set = src.Set;
        Time = src.Time;
    }

    /// <summary>AI_TARGET::Swap (sub_545580).</summary>
    public void Swap(AiTarget other)
    {
        AiTarget tmp = new();
        tmp.CopyFrom(other);
        other.CopyFrom(this);
        CopyFrom(tmp);
    }

    /// <summary>The ten DWORDs of the squad data cleared (the original clears both targets as one block).</summary>
    public void Clear()
    {
        ID = 0;
        Dw04 = 0;
        Aggro = 0;
        B0C = 0;
        Set = 0;
        Time = 0;
    }
}

/// <summary>
/// CLineUpper&lt;float, DWORD&gt; (AITactics_ExtRoutine.cpp): a min-heap of game IDs by distance
/// (index 0 unused); Pop gives the nearest (0 when empty).
/// </summary>
internal sealed class LineUpper
{
    private readonly List<(float Key, uint Value)> _heap = [];
    private int _count;

    /// <summary>CLineUpper::Reset: empty, the unused entry 0.</summary>
    public void Reset()
    {
        _count = 0;
        _heap.Clear();
        _heap.Add((0f, 0));
    }

    /// <summary>CLineUpper::Push and SiftUp of the new entry.</summary>
    public void Push(uint dwValue, float fKey)
    {
        int nIndex = _count + 1;
        if (_heap.Count > nIndex)
            _heap[nIndex] = (fKey, dwValue);
        else
            _heap.Add((fKey, dwValue));
        ++_count;
        SiftUp(_count);
    }

    private void SiftUp(int nIndex)
    {
        while (nIndex != 1)
        {
            int nParent = nIndex >> 1;
            if (_heap[nParent].Key < _heap[nIndex].Key)
                return;
            (_heap[nParent], _heap[nIndex]) = (_heap[nIndex], _heap[nParent]);
            nIndex = nParent;
        }
    }

    /// <summary>CLineUpper::Pop: the nearest value; ties go to the children, left first.</summary>
    public uint Pop()
    {
        int nCount = _count;
        if (nCount == 0)
            return 0;
        uint dwResult = _heap[1].Value;
        _count = nCount - 1;
        _heap[1] = _heap[nCount];
        int i = 1;
        for (;;)
        {
            int nOld = i;
            int nLeft = 2 * i;
            if (nLeft + 1 > _count)
            {
                if (nLeft > _count)
                    return dwResult;
                if (_heap[nLeft].Key > _heap[i].Key)
                    return dwResult;
                i = nLeft;
            }
            else
            {
                if (_heap[nLeft].Key <= _heap[i].Key)
                    i = nLeft;
                if (_heap[nLeft + 1].Key <= _heap[i].Key)
                    i = nLeft + 1;
            }
            if (nOld == i)
                break;
            (_heap[nOld], _heap[i]) = (_heap[i], _heap[nOld]);
        }
        return dwResult;
    }
}
