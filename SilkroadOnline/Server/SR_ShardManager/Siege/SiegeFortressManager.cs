using OpenVSRO.ServerCommon.Shard;
using OpenVSRO.ShardManager.Protocol;

namespace OpenVSRO.ShardManager.Siege;

/// <summary>
/// The siege fortress manager of the shard (CSiegeFortressMgr, SiegeFortress.cpp; 8 bytes,
/// g_pSiegeFortressMgr): it only relays the fortress messages of a game server to the others
/// (0x385F) and fills the siege times of the main process at start.
/// </summary>
public sealed class SiegeFortressManager(ShardServices services)
{
    /// <summary>The relay types of 0x385F.</summary>
    public static class Types
    {
        /// <summary>{DWORD, WORD}.</summary>
        public const byte Type7 = 7;
        /// <summary>The owner change {DWORD fortress, BYTE kind, DWORD old guild, DWORD new guild}.</summary>
        public const byte OwnerChange = 8;
        /// <summary>{DWORD, DWORD, BYTE}.</summary>
        public const byte Type12 = 12;
        /// <summary>{DWORD, DWORD, BYTE}.</summary>
        public const byte Type13 = 13;
        /// <summary>The rest of the message relayed as it is.</summary>
        public const byte Type25 = 25;
        /// <summary>The rest of the message relayed as it is.</summary>
        public const byte Type26 = 26;
    }

    /// <summary>The services of the shard.</summary>
    public ShardServices Services => services;

    /// <summary>
    /// The relays of <see cref="OnMsg_385F"/> go here instead of the game servers (not in the
    /// original: a test observes them). Null: the running game servers.
    /// </summary>
    internal Action<Msg>? RelaySink { get; set; }

    /// <summary>CSiegeFortressMgr::vf01 (0x6649b0, a shared "return 1"; CMainProcess::InitGameWorld).</summary>
    public bool Initialize() => true;

    private void Broadcast(Msg msg)
    {
        if (RelaySink != null)
            RelaySink(msg);
        else if (services.HasMain)
            services.Main.BroadcastToGameServers(msg, 0);
    }

    /// <summary>
    /// CSiegeFortressMgr::OnMsg_385F (0x668e80): relays the message to the game servers by its
    /// first byte: 7 {DWORD, WORD}; 8 {DWORD, BYTE, DWORD old guild, DWORD new guild} relayed as
    /// {8, DWORD, old guild} (kind 2 with a new owner first resets the new owner's siege
    /// authorities); 12 / 13 {DWORD, DWORD, BYTE}; 25 / 26 the rest as it is. Another type asserts.
    /// </summary>
    public void OnMsg_385F(Msg msg)
    {
        byte byType = msg.ReadByte();
        switch (byType)
        {
            case Types.Type7:
            {
                uint dw1 = msg.ReadUInt32();
                ushort w2 = msg.ReadUInt16();
                Broadcast(new Msg(ShardOpcodes.SiegeNotify).WriteByte(byType).WriteUInt32(dw1).WriteUInt16(w2));
                break;
            }
            case Types.OwnerChange:
            {
                uint dw1 = msg.ReadUInt32();
                byte by2 = msg.ReadByte();
                uint dwOldGuildID = msg.ReadUInt32();
                uint dwNewGuildID = msg.ReadUInt32();
                if (by2 == 2 && dwOldGuildID != dwNewGuildID)
                    services.Guilds.ResetSiegeAuthority(dwNewGuildID);
                Broadcast(new Msg(ShardOpcodes.SiegeNotify).WriteByte(byType).WriteUInt32(dw1).WriteUInt32(dwOldGuildID));
                break;
            }
            case Types.Type12:
            case Types.Type13:
            {
                uint dw1 = msg.ReadUInt32();
                uint dw2 = msg.ReadUInt32();
                byte by3 = msg.ReadByte();
                Broadcast(new Msg(ShardOpcodes.SiegeNotify).WriteByte(byType).WriteUInt32(dw1).WriteUInt32(dw2).WriteByte(by3));
                break;
            }
            case Types.Type25:
            case Types.Type26:
            {
                Msg relay = new Msg(msg.Opcode).WriteByte(byType);
                relay.WriteBytes(msg.UnreadSpan);
                Broadcast(relay);
                msg.SkipRemaining();
                break;
            }
            default:
                Diagnostics.AssertFail($"CSiegeFortressMgr::OnMsg_385F: type {byType}");
                break;
        }
    }

    /// <summary>
    /// CSiegeFortressMgr::InitSiegeScheduleTimes (0x668920, CShard_ScheduleManager::Init): the
    /// begin of the previous SCHEDULE_DEF_SIEGE_PERIOD, the next one (begin + 30 minutes, end)
    /// and the next SCHEDULE_DEF_SIEGE_REQUEST_PERIOD into the siege times of the main process.
    /// The periods are time_t values (0 when the schedule manager found none: the original's
    /// zeroed period); each becomes the local time.
    /// </summary>
    /// <remarks>
    /// TODO(wave 3: ShardSchedule.cpp::CShard_ScheduleManager::Init): the schedule manager looks the
    /// periods up (GetPrevPeriods / GetNextPeriods with the current time, one period each) and calls
    /// this.
    /// </remarks>
    public static void InitSiegeScheduleTimes(ShardInfo info, long tPrevSiegeBegin, long tSiegeBegin, long tSiegeEnd,
                                              long tRequestBegin, long tRequestEnd)
    {
        info.PrevSiegeBegin = LocalTime(tPrevSiegeBegin);
        info.SiegeBegin = LocalTime(tSiegeBegin + 1800);
        info.SiegeEnd = LocalTime(tSiegeEnd);
        info.PeriodBegin = LocalTime(tRequestBegin);
        info.PeriodEnd = LocalTime(tRequestEnd);
    }

    /// <summary>CDateTime(time_t).GetAsSystemTime: the local time of the time_t value.</summary>
    public static SystemTime LocalTime(long t) => SystemTime.FromDateTime(DateTimeOffset.FromUnixTimeSeconds(t).LocalDateTime);
}
