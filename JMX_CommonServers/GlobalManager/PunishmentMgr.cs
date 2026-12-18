using OpenVSRO.BSLib.DB;
using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.GlobalManager;

// The active punishments (blocks) of the accounts. The main process loads them at start
// ("exec _QueryActivePunishmet" on the account DB), OverlapJobPunishment adds new ones, a timer
// (every 60 s) starts and ends them, and 0x6318 from a shard reads the active ones of a user.
// Every start and end is told to the shard manager of the user's shard with 0x6317 {BYTE 0
// started / 1 ended, JID, type[, SYSTEMTIME end]}.
public sealed class PunishmentInfo
{
    public uint JID;
    public byte Type;
    public bool Active;         // the begin has passed (0x6317 {0} was sent)
    public long Begin;          // FILETIME of the local time
    public long End;
}

// CPunishmentMgr (g_pPunishmentManager).
public sealed class PunishmentMgr
{
    // The size of the 0x6318 answer block: 0x10 entries {BYTE active, SYSTEMTIME end}.
    public const int ActiveBufferSize = 0x110;
    private const int ActiveEntrySize = 0x11;
    private const int RowSize = 0x25;    // DWORD JID, BYTE type, 2 timestamps

    private static readonly long s_fileTimeEpoch = new DateTime(1601, 1, 1).Ticks;

    public static readonly PunishmentMgr Instance = new();

    public ProcessTask? Task;       // main task (relays)
    // multimap<JID, punishment>: the entries of a JID in insertion order.
    public readonly SortedDictionary<uint, List<PunishmentInfo>> Map = [];

    public int Count => Map.Values.Sum(l => l.Count);

    // Punishment_TimestampToFileTime: the local time of the timestamp as FILETIME (fraction
    // ignored). An invalid date keeps the first fields of the SYSTEMTIME (as the original).
    public static long TimestampToFileTime(DBTimestamp ts)
    {
        try
        {
            if (ts.Year >= 1601)
                return new DateTime(ts.Year, ts.Month, ts.Day, ts.Hour, ts.Minute, ts.Second).Ticks - s_fileTimeEpoch;
        }
        catch (ArgumentOutOfRangeException)
        {
        }
        uint dwLow = (ushort)ts.Year | ((uint)ts.Month << 16);
        uint dwHigh = (uint)ts.Day << 16;
        return (long)(((ulong)dwHigh << 32) | dwLow);
    }

    // FileTimeToSystemTime of a FILETIME (DateTime.MinValue when it cannot be converted).
    public static DateTime FileTimeToDateTime(long ft)
    {
        long ticks = ft + s_fileTimeEpoch;
        return ft >= 0 && ticks <= DateTime.MaxValue.Ticks ? new DateTime(ticks) : DateTime.MinValue;
    }

    public static DateTime TimestampToDateTime(DBTimestamp ts)
    {
        try
        {
            return new DateTime(ts.Year, ts.Month, ts.Day, ts.Hour, ts.Minute, ts.Second);
        }
        catch (ArgumentOutOfRangeException)
        {
            return DateTime.MinValue;
        }
    }

    // The 16 SYSTEMTIME bytes of a timestamp (day of week and milliseconds 0).
    public static byte[] TimestampToSystemTimeBytes(DBTimestamp ts)
    {
        byte[] b = new byte[16];
        BitConverter.TryWriteBytes(b, (ushort)ts.Year);
        BitConverter.TryWriteBytes(b.AsSpan(2), ts.Month);
        BitConverter.TryWriteBytes(b.AsSpan(6), ts.Day);
        BitConverter.TryWriteBytes(b.AsSpan(8), ts.Hour);
        BitConverter.TryWriteBytes(b.AsSpan(10), ts.Minute);
        BitConverter.TryWriteBytes(b.AsSpan(12), ts.Second);
        return b;
    }

    public static long LocalFileTimeNow() => DateTime.Now.Ticks - s_fileTimeEpoch;

    private void Insert(PunishmentInfo info)
    {
        if (!Map.TryGetValue(info.JID, out List<PunishmentInfo>? list))
            Map[info.JID] = list = [];
        list.Add(info);
    }

    // DB_QueryActivePunishmet: keeps the task, loads the punishments of the account DB and
    // marks the ones whose begin has passed. False (logged) when the query fails.
    public bool Load(ProcessTask? task)
    {
        Task = task;
        DBQuery query = new(GmDB.Account, 0, RowSize);
        query.Trigger = q =>
        {
            if (!q.RowFetched)
            {
                Array.Clear(q.Buffer);
                return true;
            }
            DBRowReader row = q.Row();
            uint dwJID = row.ReadUInt32();
            byte byType = row.ReadByte();
            DBTimestamp begin = row.ReadTimestamp();
            DBTimestamp end = row.ReadTimestamp();
            Insert(new PunishmentInfo
            {
                JID = dwJID,
                Type = byType,
                Begin = TimestampToFileTime(begin),
                End = TimestampToFileTime(end),
            });
            return true;
        };
        if (query.ExecuteFormat("exec _QueryActivePunishmet") < 0)
        {
            Log.Printf(0x1000000, "Failed To Get Punishment Data");
            return false;
        }
        long ftNow = LocalFileTimeNow();
        foreach (List<PunishmentInfo> list in Map.Values)
        {
            foreach (PunishmentInfo info in list)
            {
                if (info.Begin <= ftNow)
                    info.Active = true;
            }
        }
        Log.Printf(0, $"Punishment Information [Count: {Count}] loaded.");
        return true;
    }

    private void Relay(Msg msg, uint dwJID)
    {
        ContentUser? user = ContentUserManager.Instance.Find(dwJID);
        if (user == null)
            return;
        CertShard? shard = ServerArch.FindShard(user.ShardId);
        if (shard == null || Task?.Job is not ServerProcessBase process)
            return;
        process.RelayMsgToBody(msg, shard.ManagerId, 0, 0, 0);
    }

    // 0x6317 {1, JID, type} to the shard manager of the logged-in user.
    public void SendEnded(uint dwJID, byte byType)
    {
        Msg msg = new(0x6317);
        msg.WriteByte(1);
        msg.WriteUInt32(dwJID);
        msg.WriteByte(byType);
        Relay(msg, dwJID);
    }

    // 0x6317 {0, JID, type, SYSTEMTIME end} to the shard manager of the logged-in user.
    public void SendStarted(uint dwJID, byte byType, ReadOnlySpan<byte> endSystemTime)
    {
        Msg msg = new(0x6317);
        msg.WriteByte(0);
        msg.WriteUInt32(dwJID);
        msg.WriteByte(byType);
        msg.WriteBytes(endSystemTime);
        Relay(msg, dwJID);
    }

    // Removes the first punishment of the account with the type; false when there is none.
    public bool RemoveByType(uint dwJID, uint dwType)
    {
        if (!Map.TryGetValue(dwJID, out List<PunishmentInfo>? list))
            return false;
        int i = list.FindIndex(p => p.Type == dwType);
        if (i < 0)
            return false;
        list.RemoveAt(i);
        if (list.Count == 0)
            Map.Remove(dwJID);
        return true;
    }

    // A punishment of the account replaces the one of the same type; types 1 and 2 are refused
    // (false). 0x6317 is sent for the replaced punishment and for the new one when its begin
    // has passed.
    public bool Add(uint dwJID, uint dwType, DBTimestamp begin, DBTimestamp end)
    {
        if (dwType == 1 || dwType == 2)
            return false;
        if (RemoveByType(dwJID, dwType))
            SendEnded(dwJID, (byte)dwType);
        PunishmentInfo info = new()
        {
            JID = dwJID,
            Type = (byte)dwType,
            Begin = TimestampToFileTime(begin),
            End = TimestampToFileTime(end),
        };
        info.Active = info.Begin <= LocalFileTimeNow();
        Insert(info);
        if (info.Active)
            SendStarted(dwJID, (byte)dwType, TimestampToSystemTimeBytes(end));
        return true;
    }

    // 0x6318: ActiveBufferSize bytes with the entry of every active punishment of type 3 and 4
    // (entry type - 3); the number of them.
    public byte GetActive(uint dwJID, Span<byte> output)
    {
        output[..ActiveBufferSize].Clear();
        if (!Map.TryGetValue(dwJID, out List<PunishmentInfo>? list))
            return 0;
        byte byCount = 0;
        foreach (PunishmentInfo info in list)
        {
            if (!info.Active)
                continue;
            int nType = info.Type;
            // Only types 3 and 4 have a slot; others (types below 3 come from the DB) are
            // skipped.
            if (nType < 3 || nType > 4)
                continue;
            Span<byte> entry = output.Slice((nType - 3) * ActiveEntrySize, ActiveEntrySize);
            GmUtil.WriteSystemTime(entry[1..], FileTimeToDateTime(info.End));
            entry[0] = 1;
            ++byCount;
        }
        return byCount;
    }

    // Timer 0x22: ends the active punishments whose end has passed and starts the others whose
    // begin has passed.
    public void Tick()
    {
        long ftNow = LocalFileTimeNow();
        foreach ((uint dwJID, List<PunishmentInfo> list) in Map.ToArray())
        {
            foreach (PunishmentInfo info in list.ToArray())
            {
                if (info.Active)
                {
                    if (info.End > ftNow)
                        continue;
                    SendEnded(info.JID, info.Type);
                    list.Remove(info);
                    continue;
                }
                if (info.Begin <= ftNow)
                {
                    info.Active = true;
                    SendStarted(info.JID, info.Type, GmUtil.SystemTimeBytes(FileTimeToDateTime(info.End)));
                }
            }
            if (list.Count == 0)
                Map.Remove(dwJID);
        }
    }
}
