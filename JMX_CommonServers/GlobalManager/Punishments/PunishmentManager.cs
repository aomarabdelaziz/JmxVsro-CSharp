using OpenVSRO.BSLib.DB;
using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.GlobalManager.Punishments;

/// <summary>An account block: its type and the local times it begins and ends.</summary>
public sealed class Punishment(uint jid, byte type, DateTime begin, DateTime end)
{
    public uint JID { get; } = jid;
    public byte Type { get; } = type;
    public DateTime Begin { get; } = begin;
    public DateTime End { get; } = end;
    /// <summary>The begin has passed and the shard was told (0x6317 {0}).</summary>
    public bool Active { get; set; }
}

/// <summary>
/// The account punishments (blocks). Loaded at start, added by the SMC, started and ended by a
/// timer once a minute; a shard reads the active ones of a user with 0x6318. Every start and end
/// is told to the shard manager of the user's shard (0x6317) while the user is logged in.
/// </summary>
/// <remarks>Used by the main process thread; the window reads a copy.</remarks>
public sealed class PunishmentManager(Action<uint, Msg> sendToUsersShard)
{
    public const ushort MsgPunishmentNotify = 0x6317;

    /// <summary>The size of the 0x6318 answer block: 16 entries {BYTE active, SYSTEMTIME end}.</summary>
    public const int ActiveBlockSize = 0x110;
    private const int ActiveEntrySize = 0x11;
    private const int FirstSlotType = 3;
    private const int LastSlotType = 4;

    private readonly object _sync = new();
    private readonly Dictionary<uint, List<Punishment>> _byJid = [];

    public int Count
    {
        get { lock (_sync) return _byJid.Values.Sum(list => list.Count); }
    }

    /// <summary>"exec _QueryActivePunishmet" on the account DB; false (logged) when the query fails.</summary>
    public bool Load(DBSessionMgr? accountDb)
    {
        const int rowSize = 0x25;   // DWORD JID, BYTE type, 2 timestamps
        List<Punishment> loaded = [];
        DBQuery query = new(accountDb, 0, rowSize)
        {
            Trigger = q =>
            {
                if (!q.RowFetched)
                {
                    Array.Clear(q.Buffer);
                    return true;
                }
                DBRowReader row = q.Row();
                uint jid = row.ReadUInt32();
                byte type = row.ReadByte();
                DateTime begin = ToLocalTime(row.ReadTimestamp());
                DateTime end = ToLocalTime(row.ReadTimestamp());
                loaded.Add(new Punishment(jid, type, begin, end));
                return true;
            },
        };
        if (query.ExecuteFormat("exec _QueryActivePunishmet") < 0)
        {
            Log.Warning("Failed To Get Punishment Data");
            return false;
        }

        DateTime now = DateTime.Now;
        lock (_sync)
        {
            foreach (Punishment punishment in loaded)
            {
                punishment.Active = punishment.Begin <= now;
                Insert(punishment);
            }
        }
        Log.Notify($"Punishment Information [Count: {Count}] loaded.");
        return true;
    }

    /// <summary>
    /// A new punishment replaces the account's one of the same type; types 1 and 2 are refused.
    /// The shard is told about the replaced one, and about the new one when it begins now.
    /// </summary>
    public bool Add(uint jid, uint type, DBTimestamp begin, DBTimestamp end)
    {
        if (type is 1 or 2)
            return false;
        Punishment punishment = new(jid, (byte)type, ToLocalTime(begin), ToLocalTime(end));
        punishment.Active = punishment.Begin <= DateTime.Now;
        bool replaced;
        lock (_sync)
        {
            replaced = RemoveByType(jid, type);
            Insert(punishment);
        }
        if (replaced)
            SendEnded(jid, (byte)type);
        if (punishment.Active)
            SendStarted(jid, (byte)type, SystemTimeOf(end));
        return true;
    }

    /// <summary>
    /// 0x6318: the block of the account's active punishments of types 3 and 4
    /// ({BYTE 1, SYSTEMTIME end} at slot type - 3).
    /// </summary>
    public byte[] GetActiveBlock(uint jid)
    {
        byte[] block = new byte[ActiveBlockSize];
        lock (_sync)
        {
            if (!_byJid.TryGetValue(jid, out List<Punishment>? list))
                return block;
            foreach (Punishment punishment in list)
            {
                if (!punishment.Active || punishment.Type is < FirstSlotType or > LastSlotType)
                    continue;
                Span<byte> entry = block.AsSpan((punishment.Type - FirstSlotType) * ActiveEntrySize, ActiveEntrySize);
                entry[0] = 1;
                GmUtil.WriteSystemTime(entry[1..], punishment.End);
            }
        }
        return block;
    }

    /// <summary>Timer: ends the punishments whose end has passed and starts those whose begin has passed.</summary>
    public void Tick()
    {
        DateTime now = DateTime.Now;
        List<Punishment> ended = [];
        List<Punishment> started = [];
        lock (_sync)
        {
            foreach ((uint jid, List<Punishment> list) in _byJid)
            {
                foreach (Punishment punishment in list)
                {
                    if (punishment.Active)
                    {
                        if (punishment.End <= now)
                            ended.Add(punishment);
                    }
                    else if (punishment.Begin <= now)
                    {
                        punishment.Active = true;
                        started.Add(punishment);
                    }
                }
            }
            foreach (Punishment punishment in ended)
                Remove(punishment);
        }
        foreach (Punishment punishment in ended)
            SendEnded(punishment.JID, punishment.Type);
        foreach (Punishment punishment in started)
            SendStarted(punishment.JID, punishment.Type, GmUtil.SystemTimeBytes(punishment.End));
    }

    /// <summary>A copy of the punishments (for the window).</summary>
    public Punishment[] GetAll()
    {
        lock (_sync)
            return [.. _byJid.Values.SelectMany(list => list)];
    }

    // ---------------------------------------------------------------------------------------

    private void Insert(Punishment punishment)
    {
        if (!_byJid.TryGetValue(punishment.JID, out List<Punishment>? list))
            _byJid[punishment.JID] = list = [];
        list.Add(punishment);
    }

    private bool RemoveByType(uint jid, uint type)
    {
        if (!_byJid.TryGetValue(jid, out List<Punishment>? list))
            return false;
        int index = list.FindIndex(p => p.Type == type);
        if (index < 0)
            return false;
        list.RemoveAt(index);
        if (list.Count == 0)
            _byJid.Remove(jid);
        return true;
    }

    private void Remove(Punishment punishment)
    {
        if (!_byJid.TryGetValue(punishment.JID, out List<Punishment>? list))
            return;
        list.Remove(punishment);
        if (list.Count == 0)
            _byJid.Remove(punishment.JID);
    }

    // 0x6317 {1, JID, type}.
    private void SendEnded(uint jid, byte type) =>
        sendToUsersShard(jid, new Msg(MsgPunishmentNotify).WriteByte(1).WriteUInt32(jid).WriteByte(type));

    // 0x6317 {0, JID, type, SYSTEMTIME end}.
    private void SendStarted(uint jid, byte type, byte[] endSystemTime)
    {
        Msg msg = new Msg(MsgPunishmentNotify).WriteByte(0).WriteUInt32(jid).WriteByte(type);
        msg.WriteBytes(endSystemTime);
        sendToUsersShard(jid, msg);
    }

    /// <summary>The local time of a timestamp (fraction ignored); an invalid date is DateTime.MinValue (at once due).</summary>
    public static DateTime ToLocalTime(DBTimestamp timestamp)
    {
        try
        {
            return new DateTime(timestamp.Year, timestamp.Month, timestamp.Day, timestamp.Hour, timestamp.Minute, timestamp.Second);
        }
        catch (ArgumentOutOfRangeException)
        {
            return DateTime.MinValue;
        }
    }

    // The SYSTEMTIME of the timestamp as it is (day of week and milliseconds 0), as the original sent on Add.
    private static byte[] SystemTimeOf(DBTimestamp timestamp)
    {
        byte[] bytes = new byte[16];
        BitConverter.TryWriteBytes(bytes, (ushort)timestamp.Year);
        BitConverter.TryWriteBytes(bytes.AsSpan(2), timestamp.Month);
        BitConverter.TryWriteBytes(bytes.AsSpan(6), timestamp.Day);
        BitConverter.TryWriteBytes(bytes.AsSpan(8), timestamp.Hour);
        BitConverter.TryWriteBytes(bytes.AsSpan(10), timestamp.Minute);
        BitConverter.TryWriteBytes(bytes.AsSpan(12), timestamp.Second);
        return bytes;
    }
}
