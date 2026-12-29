using JmxVsro.BSNet;

namespace JmxVsro.ServerCommon.Shard;

/// <summary>The locales of the configuration (LOCALE key), <see cref="ShardInfo.Locale"/>.</summary>
public enum ShardLocale
{
    /// <summary>SHARD_LOCALE_NONE: no LOCALE key (the shard information is not sent).</summary>
    None = -1,
    /// <summary>SHARD_LOCALE_KOREA.</summary>
    Korea = 0,
    /// <summary>SHARD_LOCALE_CHINA.</summary>
    China = 1,
    /// <summary>SHARD_LOCALE_TAIWAN.</summary>
    Taiwan = 2,
    /// <summary>SHARD_LOCALE_JAPAN.</summary>
    Japan = 3,
    /// <summary>SHARD_LOCALE_VIETNAM.</summary>
    Vietnam = 4,
    /// <summary>SHARD_LOCALE_ENGLISH.</summary>
    English = 5,
}

/// <summary>
/// The shard configuration and the siege schedule state (sShardInfo, ServerCommon\ShardInfo.h;
/// 0xAC bytes, CMainProcess + 0x42310 of SR_ShardManager). The shard manager fills it from its
/// configuration and the siege schedule and sends it to every game server as 0x3C06
/// (<see cref="Write"/>). The main process owns one instance.
/// </summary>
/// <remarks>
/// The game server reads it with <see cref="Read"/>. The padding bytes of the original (+06, +27,
/// +96, +A3, +A7) are not kept.
/// </remarks>
public sealed class ShardInfo
{
    /// <summary>
    /// sShardInfo_ctor (SR_ShardManager 0x41bfd0): locale none, meter rate hours 3 and 5, the rest
    /// zero. (The original clears only the first two SYSTEMTIMEs; the others are zero here too.)
    /// </summary>
    public ShardInfo()
    {
    }

    /// <summary>+00 nLocale: the LOCALE key (<see cref="ShardLocale"/>).</summary>
    public int Locale { get; set; } = (int)ShardLocale.None;
    /// <summary>+04 bTeenage: VIOLANCE_RESTRICT = TEENAGE.</summary>
    public byte Teenage { get; set; }
    /// <summary>+05 b05.</summary>
    public byte B05 { get; set; }
    /// <summary>+08 strCrestFtpUrl: CREST_FTP_URL.</summary>
    public string CrestFtpUrl { get; set; } = string.Empty;
    /// <summary>+24 bRequestPeriod: the siege request period is running.</summary>
    public byte RequestPeriod { get; set; }
    /// <summary>+25 bSiegeRunning.</summary>
    public byte SiegeRunning { get; set; }
    /// <summary>+26 bTaxPeriod.</summary>
    public byte TaxPeriod { get; set; }
    /// <summary>+28 stPrevSiegeBegin.</summary>
    public SystemTime PrevSiegeBegin;
    /// <summary>+38 stSiegeBegin.</summary>
    public SystemTime SiegeBegin;
    /// <summary>+48 stSiegeEnd.</summary>
    public SystemTime SiegeEnd;
    /// <summary>+58 stPeriodBegin: the request or tax period that began last (at start: the next SCHEDULE_DEF_SIEGE_REQUEST_PERIOD).</summary>
    public SystemTime PeriodBegin;
    /// <summary>+68 stPeriodEnd.</summary>
    public SystemTime PeriodEnd;
    /// <summary>+78 strBillingServerUrl: BILLING_SERVER_URL.</summary>
    public string BillingServerUrl { get; set; } = string.Empty;
    /// <summary>+94 byMeterRateFirstHour (3).</summary>
    public byte MeterRateFirstHour { get; set; } = 3;
    /// <summary>+95 byMeterRateSecondHour (5).</summary>
    public byte MeterRateSecondHour { get; set; } = 5;
    /// <summary>+98 bFlagEvent (a BOOL: four bytes on the wire).</summary>
    public int FlagEvent { get; set; }
    /// <summary>+9C bBattleArenaRandom.</summary>
    public byte BattleArenaRandom { get; set; }
    /// <summary>+9D bBattleArenaParty.</summary>
    public byte BattleArenaParty { get; set; }
    /// <summary>+9E bBattleArenaGuild.</summary>
    public byte BattleArenaGuild { get; set; }
    /// <summary>+9F bBattleArenaJob.</summary>
    public byte BattleArenaJob { get; set; }
    /// <summary>+A0 bArenaMatchOccupy.</summary>
    public byte ArenaMatchOccupy { get; set; }
    /// <summary>+A1 bArenaMatchPoint.</summary>
    public byte ArenaMatchPoint { get; set; }
    /// <summary>+A2 bArenaMatchFlag.</summary>
    public byte ArenaMatchFlag { get; set; }
    /// <summary>+A4 wBattleArenaFlags: bit 0 random, 1 party, 2 guild, 3 job.</summary>
    public ushort BattleArenaFlags { get; set; }
    /// <summary>+A6 bServerEventSystem.</summary>
    public byte ServerEventSystem { get; set; }
    /// <summary>+A8 dwOsTimeChangeState (SR_ShardManager only): 1 after its main process is built.</summary>
    public uint OsTimeChangeState { get; set; }

    /// <summary>
    /// sShardInfo_Write (SR_ShardManager 0x41b7f0, SR_ShardManager\ShardData.cpp): the 0x3C06
    /// shard information. Locale (4), teenage, b05, crest FTP URL, request period, siege running,
    /// tax period, the five SYSTEMTIMEs, billing URL, the two meter rate hours, flag event (4),
    /// the four battle arena bytes, the three arena match bytes, the battle arena flags (2),
    /// server event system.
    /// </summary>
    public void Write(Msg msg)
    {
        msg.WriteInt32(Locale);
        msg.WriteByte(Teenage);
        msg.WriteByte(B05);
        msg.WriteString(CrestFtpUrl);
        msg.WriteByte(RequestPeriod);
        msg.WriteByte(SiegeRunning);
        msg.WriteByte(TaxPeriod);
        PrevSiegeBegin.Write(msg);
        SiegeBegin.Write(msg);
        SiegeEnd.Write(msg);
        PeriodBegin.Write(msg);
        PeriodEnd.Write(msg);
        msg.WriteString(BillingServerUrl);
        msg.WriteByte(MeterRateFirstHour);
        msg.WriteByte(MeterRateSecondHour);
        msg.WriteInt32(FlagEvent);
        msg.WriteByte(BattleArenaRandom);
        msg.WriteByte(BattleArenaParty);
        msg.WriteByte(BattleArenaGuild);
        msg.WriteByte(BattleArenaJob);
        msg.WriteByte(ArenaMatchOccupy);
        msg.WriteByte(ArenaMatchPoint);
        msg.WriteByte(ArenaMatchFlag);
        msg.WriteUInt16(BattleArenaFlags);
        msg.WriteByte(ServerEventSystem);
    }

    /// <summary>
    /// sShardInfo::Read (SR_GameServer sub_404880): the 0x3C06 shard information, the fields of
    /// <see cref="Write"/> in the same order.
    /// </summary>
    public void Read(Msg msg)
    {
        Locale = msg.ReadInt32();
        Teenage = msg.ReadByte();
        B05 = msg.ReadByte();
        CrestFtpUrl = msg.ReadString();
        RequestPeriod = msg.ReadByte();
        SiegeRunning = msg.ReadByte();
        TaxPeriod = msg.ReadByte();
        PrevSiegeBegin = SystemTime.Read(msg);
        SiegeBegin = SystemTime.Read(msg);
        SiegeEnd = SystemTime.Read(msg);
        PeriodBegin = SystemTime.Read(msg);
        PeriodEnd = SystemTime.Read(msg);
        BillingServerUrl = msg.ReadString();
        MeterRateFirstHour = msg.ReadByte();
        MeterRateSecondHour = msg.ReadByte();
        FlagEvent = msg.ReadInt32();
        BattleArenaRandom = msg.ReadByte();
        BattleArenaParty = msg.ReadByte();
        BattleArenaGuild = msg.ReadByte();
        BattleArenaJob = msg.ReadByte();
        ArenaMatchOccupy = msg.ReadByte();
        ArenaMatchPoint = msg.ReadByte();
        ArenaMatchFlag = msg.ReadByte();
        BattleArenaFlags = msg.ReadUInt16();
        ServerEventSystem = msg.ReadByte();
    }

    /// <summary>sShardInfo::IsBattleArenaEnabled (SR_GameServer sub_426410): one of the four battle arena kinds is on.</summary>
    public bool IsBattleArenaEnabled =>
        BattleArenaRandom != 0 || BattleArenaParty != 0 || BattleArenaGuild != 0 || BattleArenaJob != 0;
}

/// <summary>
/// The hours of the meter rate (MeterRateConfig_GetStatic, SR_ShardManager 0x41b9b0: a
/// function-local static BYTE[2], both 0 at start). The shard manager owns one instance instead
/// of the static.
/// </summary>
public sealed class MeterRateConfig
{
    /// <summary>[0]: the first hour.</summary>
    public byte FirstHour { get; set; }
    /// <summary>[1]: the second hour.</summary>
    public byte SecondHour { get; set; }
}
