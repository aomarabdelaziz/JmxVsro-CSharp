using JmxVsro.BSLib.Util;

namespace JmxVsro.GameServer.Schedules;

/// <summary>The defines of the battle arena jobs (the concrete classes CGame_BattleArena* of the original).</summary>
public static class BattleArenaScheduleDefines
{
    /// <summary>CGame_BattleArenaRandomParticipation.</summary>
    public const string RandomParticipation = "SCHEDULE_DEF_BATTLE_ARENA_RANDOM_PARTICIPATION";
    /// <summary>CGame_BattleArenaPartyParticipation.</summary>
    public const string PartyParticipation = "SCHEDULE_DEF_BATTLE_ARENA_PARTY_PARTICIPATION";
    /// <summary>CGame_BattleArenaGuildParticipation.</summary>
    public const string GuildParticipation = "SCHEDULE_DEF_BATTLE_ARENA_GUILD_PARTICIPATION";
    /// <summary>CGame_BattleArenaJobParticipation.</summary>
    public const string JobParticipation = "SCHEDULE_DEF_BATTLE_ARENA_JOB_PARTICIPATION";
    /// <summary>CGame_BattleArenaRandom.</summary>
    public const string Random = "SCHEDULE_DEF_BATTLE_ARENA_RANDOM";
    /// <summary>CGame_BattleArenaParty.</summary>
    public const string Party = "SCHEDULE_DEF_BATTLE_ARENA_PARTY";
    /// <summary>CGame_BattleArenaGuild.</summary>
    public const string Guild = "SCHEDULE_DEF_BATTLE_ARENA_GUILD";
    /// <summary>CGame_BattleArenaJob.</summary>
    public const string Job = "SCHEDULE_DEF_BATTLE_ARENA_JOB";
}

/// <summary>
/// CGameSJ_BattleArenaScheduleParticipation: the registration of a battle arena kind. One class
/// for the four concrete jobs (they differ only in the define). The messages are not checked for
/// null in the original.
/// </summary>
public sealed class BattleArenaParticipationJob(Game game, string define) : GameScheduleJob(game, define)
{
    /// <summary>m_byType.</summary>
    public byte Type { get; private set; }
    /// <summary>m_byKind: the arena kind.</summary>
    public byte Kind { get; private set; }
    /// <summary>m_dwValue (BeginParticipation).</summary>
    public uint DwValue { get; private set; }
    /// <summary>m_wValue (BeginParticipation).</summary>
    public ushort WValue { get; private set; }

    /// <inheritdoc/>
    protected override GameScheduleJob CreateCopy() => new BattleArenaParticipationJob(Game, DefineName);

    /// <summary>vf05: BattleArenaManager.BeginParticipation(dwValue, kind, wValue); true.</summary>
    public override bool OnBegin()
    {
        Game.Worlds.BattleArenas.BeginParticipation(Game, DwValue, Kind, WValue);
        LogState($"Scheduleing : CGameSJ_BattleArenaScheduleParticipation ({Kind}) is Start !!");
        return true;
    }

    /// <summary>vf07: BattleArenaManager.OnParticipationEnded(kind).</summary>
    public override void OnEnd(DateTime32 now)
    {
        Game.Worlds.BattleArenas.OnParticipationEnded(Game, Kind);
        LogState($"Scheduleing : CGameSJ_BattleArenaScheduleParticipation ({Kind}) is End !!");
    }

    /// <summary>vf08: {BYTE type, BYTE kind, DWORD, WORD}.</summary>
    public override void OnBeginMsg(Msg? msg)
    {
        ArgumentNullException.ThrowIfNull(msg);
        Type = msg.ReadByte();
        Kind = msg.ReadByte();
        DwValue = msg.ReadUInt32();
        WValue = msg.ReadUInt16();
    }

    /// <summary>vf09: {BYTE type, BYTE kind}, then NotifyParticipate(kind).</summary>
    public override void OnUpdateMsg(Msg? msg)
    {
        ArgumentNullException.ThrowIfNull(msg);
        Type = msg.ReadByte();
        Kind = msg.ReadByte();
        Game.Worlds.BattleArenas.NotifyParticipate(Game, Kind);
    }

    /// <summary>0x677B80: {BYTE type, BYTE kind}.</summary>
    public override void OnEndMsg(Msg? msg)
    {
        ArgumentNullException.ThrowIfNull(msg);
        Type = msg.ReadByte();
        Kind = msg.ReadByte();
    }
}

/// <summary>CGame_BattleArenaSchedule: the match of a battle arena kind (one class for the four concrete jobs).</summary>
public sealed class BattleArenaScheduleJob(Game game, string define) : GameScheduleJob(game, define)
{
    /// <summary>m_byType: the update kind (14 one minute left, 9 finish, 18 the revivals wait).</summary>
    public byte Type { get; private set; }
    /// <summary>m_byKind: the arena kind.</summary>
    public byte Kind { get; private set; }

    /// <inheritdoc/>
    protected override GameScheduleJob CreateCopy() => new BattleArenaScheduleJob(Game, DefineName);

    /// <summary>vf05: Notify5MinutesLeft(kind); true.</summary>
    public override bool OnBegin()
    {
        Game.Worlds.BattleArenas.Notify5MinutesLeft(Game, Kind);
        LogState($"Scheduleing : CGame_BattleArenaSchedule ({Kind}) is Start !!");
        return true;
    }

    /// <summary>vf07: CloseArenas(kind).</summary>
    public override void OnEnd(DateTime32 now)
    {
        Game.Worlds.BattleArenas.CloseArenas(Game, Kind);
        LogState($"Scheduleing : CGame_BattleArenaSchedule ({Kind}) is End !!");
    }

    /// <summary>0x677B80: {BYTE type, BYTE kind} (no null check).</summary>
    public override void OnBeginMsg(Msg? msg)
    {
        ArgumentNullException.ThrowIfNull(msg);
        Type = msg.ReadByte();
        Kind = msg.ReadByte();
    }

    /// <summary>vf09: {BYTE type, BYTE kind}; type 14 Notify1MinuteLeft, 9 FinishArenas, 18 the manager's m_dw110 1 (three separate tests).</summary>
    public override void OnUpdateMsg(Msg? msg)
    {
        ArgumentNullException.ThrowIfNull(msg);
        Type = msg.ReadByte();
        Kind = msg.ReadByte();
        if (Type == 14)
            Game.Worlds.BattleArenas.Notify1MinuteLeft(Game, Kind);
        if (Type == 9)
            Game.Worlds.BattleArenas.FinishArenas(Game, Kind);
        if (Type == 18)
            Game.Worlds.BattleArenas.HoldRevivals();
    }

    /// <summary>vf10: {BYTE type, BYTE kind}; without a message the "Msg is NULL - Update" log (0x1000000).</summary>
    public override void OnEndMsg(Msg? msg)
    {
        if (msg == null)
        {
            LogNoMsg(0x1000000, "Update");
            return;
        }
        Type = msg.ReadByte();
        Kind = msg.ReadByte();
    }
}
