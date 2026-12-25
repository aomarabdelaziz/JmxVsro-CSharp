using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Objects;

/// <summary>
/// The chat limiter of a player (PC_CHAT_LIMITER, CGObjPC +0x1FA0): the fourth message within 4 s,
/// or the sixth within 10 s, blocks the region chat for 10 s. Each window starts at its first
/// message.
/// </summary>
public struct ChatLimiter
{
    /// <summary>+04: the tick count until which the chat is refused.</summary>
    public uint BlockedUntil;
    private uint _firstShort;   // +08 the first message of the 4 s window
    private uint _firstLong;    // +0C the first message of the 10 s window
    private byte _shortCount;   // +10
    private byte _longCount;    // +11

    /// <summary>
    /// PC_CHAT_LIMITER::Check (sub_4DDAE0): true when the message may go. The message that
    /// reaches a limit is refused and starts the 10 s block.
    /// </summary>
    public bool Check(uint dwNow)
    {
        if (BlockedUntil >= dwNow)
            return false;
        byte byShort = ++_shortCount;
        byte byLong = ++_longCount;
        if (byShort == 1)
            _firstShort = dwNow;
        if (byLong == 1)
            _firstLong = dwNow;

        if (byShort == 4)
        {
            if (dwNow - _firstShort <= 4000)
                return Block(dwNow);
            _shortCount = 0;
            _firstShort = dwNow;
        }
        if (byLong >= 6)
        {
            if (dwNow - _firstLong <= 10000)
                return Block(dwNow);
            _firstLong = dwNow;
            _longCount = 0;
        }
        return true;
    }

    private bool Block(uint dwNow)
    {
        BlockedUntil = dwNow + 10000;
        _shortCount = 0;
        _longCount = 0;
        return false;
    }
}

// The chat state of CGObjPC (GObjPC.cpp): the limiter of the region chat and the notice of a
// blocked chat.
public sealed partial class PlayerCharacter
{
    /// <summary>The notice of a chat limit (0x302D {10}, CheckChatLimit).</summary>
    public const ushort MsgChatLimit = 0x302D;
    /// <summary>The notice of a blocked chat: kind and packed time (0x3405, NotifyIfBlocked).</summary>
    public const ushort MsgChatBlocked = 0x3405;

    private ChatLimiter _chatLimiter;

    /// <summary>+0x1FA0 m_ChatLimiter (reset with the player).</summary>
    public ref ChatLimiter ChatLimiter => ref _chatLimiter;

    /// <summary>
    /// CGObjPC::CheckChatLimit (slot 398, 0x4F0C20): 1 when the region chat may go; 0 while the
    /// chat is blocked; -1 (after 0x302D {10} to the player) when the limiter refuses this one.
    /// </summary>
    public int CheckChatLimit(uint dwNow)
    {
        if (_chatLimiter.BlockedUntil >= dwNow)
            return 0;
        if (_chatLimiter.Check(dwNow))
            return 1;
        if (AllocClientMsg(MsgChatLimit) is { } msg)
        {
            msg.WriteByte(10);
            SendClientMsg(msg);
        }
        return -1;
    }

    /// <summary>
    /// CGObjPC::NotifyIfBlocked (sub_4F0A00): when the command source keeps a block time for the
    /// kind (0: extra 4, 1: extra 3; another kind asserts and reads extra 0, which is never set),
    /// 0x3405 {kind, packed time} goes to the player and the answer is true.
    /// </summary>
    public bool NotifyIfBlocked(byte byKind)
    {
        if (UserInfo is not { } info)
            return false;
        byte byExtra = byKind switch
        {
            0 => 4,
            1 => 3,
            _ => AssertKind(byKind),
        };
        Span<uint> time = stackalloc uint[4];
        if (!info.TryGetExtra(byExtra, time))
            return false;
        if (AllocClientMsg(MsgChatBlocked) is { } msg)
        {
            msg.WriteByte(byKind).WriteUInt32(PackSystemTime(time));
            SendClientMsg(msg);
        }
        return true;

        static byte AssertKind(byte byKind)
        {
            Diagnostics.AssertFail("CGObjPC::NotifyIfBlocked: kind " + byKind);
            return 0;
        }
    }

    /// <summary>
    /// SystemTime_Pack (GObjPCTokenMap.cpp) of a SYSTEMTIME kept as four DWORDs (year | month,
    /// day of week | day, hour | minute, second | milliseconds): the second, then 6 bits of the
    /// minute, 5 of the hour, 5 of the day, 4 of the month and 6 of the year minus 16, as the
    /// original shifts them.
    /// </summary>
    public static uint PackSystemTime(ReadOnlySpan<uint> time)
    {
        uint dwYear = time[0] & 0xFFFF, dwMonth = time[0] >> 16;
        uint dwDay = time[1] >> 16;
        uint dwHour = time[2] & 0xFFFF, dwMinute = time[2] >> 16;
        uint dwSecond = time[3] & 0xFFFF;
        uint dw = (dwSecond << 6) | (dwMinute & 0x3F);
        dw = (dw << 5) | (dwHour & 0x1F);
        dw = (dw << 5) | (dwDay & 0x1F);
        dw = (dw << 4) | (dwMonth & 0x0F);
        return (dw << 6) | ((dwYear - 16) & 0x3F);
    }
}
