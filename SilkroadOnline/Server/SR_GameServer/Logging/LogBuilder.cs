using System.Globalization;
using JmxVsro.GameServer.Objects;

namespace JmxVsro.GameServer.Logging;

/// <summary>
/// The builder of the log database rows (CLogBuilder, Transaction.cpp): it fills a row from the
/// game objects and posts its write (<see cref="LogWriteJob"/>): character rows to the third overlap
/// task, item rows to the fourth.
/// </summary>
/// <remarks>
/// The character log part is ported, with the texts of the operations entering the world uses
/// (<see cref="CharLogOperation"/>), and the item log framework (LogBuilder.Items.cs). The texts
/// of the other operations (trade, guild, PK, siege, arena, ...) and the fortress, server event
/// and schedule logs come with their callers.
/// </remarks>
/// <param name="queries">The log database (read when a job is made).</param>
public sealed partial class LogBuilder(Func<ILogQueries> queries)
{
    /// <summary>
    /// CMainProcess::PostJobToTask to m_apOverlapTask[2]: posts the job; false without the task (the
    /// job then goes back to its pool). Null: nothing is posted.
    /// </summary>
    public Func<LogWriteJob, bool>? Poster { get; set; }
    /// <summary>The owner task of the jobs (AQ_Base::InitOwner: the main task), read when a job is made.</summary>
    public Func<ProcessTask?>? Owner { get; set; }
    /// <summary>InterlockedIncrement(&amp;g_lQueryCount) per write.</summary>
    public Action? CountQuery { get; set; }

    /// <summary>CLogBuilder::LogChar: a character row of the player (nothing without one).</summary>
    public bool LogChar(string? desc, PlayerCharacter? player, byte byOperation, uint dwData1, uint dwData2)
    {
        if (player == null)
            return false;
        CharLogEntry entry = new() { CharID = player.CharID, Operation = byOperation, Data1 = dwData1, Data2 = dwData2 };
        FillCharLog(entry, desc, player);
        return PostCharLog(entry);
    }

    /// <summary>
    /// CLogBuilder::LogChar of operation 19 (FillCharLog case 19): a player's kill of
    /// <paramref name="other"/>; kind 5 (a guild war) is "[my guild vs his guild(victim: name)]",
    /// another "[My: job, murder state, team] [His(name): job, murder state, team]", with the place.
    /// </summary>
    /// <remarks>
    /// Deviation: the original's first data is the other player's pointer (written to the row as
    /// it is); the port writes its game ID. A player without a guild is "unknown guild".
    /// </remarks>
    public bool LogCharVersus(PlayerCharacter player, PlayerCharacter other, byte byOperation, uint dwKind)
    {
        CharLogEntry entry = new() { CharID = player.CharID, Operation = byOperation, Data1 = other.GameID, Data2 = dwKind };
        entry.Description = dwKind == 5
            ? $"[{GuildNameOr(player)} vs {GuildNameOr(other)}(victim: {other.Name})]"
            : $"[My: {JobName(player)}, {MurderStateName(player.PKState)}, {FreeBattleTeamName(player)}] " +
              $"[His({other.Name}): {JobName(other)}, {MurderStateName(other.PKState)}, {FreeBattleTeamName(other)}]";
        entry.Position = FormatPosition(player);
        return PostCharLog(entry);
    }

    // CGObjPC::GetGuildName leaves the default "unknown guild" of FillCharLog without a guild.
    private static string GuildNameOr(PlayerCharacter pc) => pc.Guild?.Name ?? "unknown guild";

    /// <summary>CLogBuilder::GetJobName: the name of the trade job state.</summary>
    public static string JobName(CharacterObject chr) => chr.GetJobState() switch
    {
        1 => "Trader",
        2 => "Robber",
        3 => "Hunter",
        _ => "no job",
    };

    /// <summary>CLogBuilder::GetMurderStateName: the name of the PK state.</summary>
    public static string MurderStateName(byte byState) => byState switch
    {
        0 => "Neutral",
        1 => "Assaulter",
        2 => "Murderer",
        _ => "Unknown",
    };

    /// <summary>CLogBuilder::GetFreeBattleTeamName: the name of the free battle team.</summary>
    public static string FreeBattleTeamName(PlayerCharacter? player) => player?.FreeBattleTeam switch
    {
        1 => "JuJak",
        2 => "HyeonMu",
        3 => "CheongRyong",
        4 => "BackHo",
        5 => "Kirin",
        _ => "no freebattle team",
    };

    /// <summary>CLogBuilder::LogCharByID: a character row of the character ID (nothing for 0).</summary>
    public bool LogCharByID(string? desc, uint dwCharID, byte byOperation, uint dwData1, uint dwData2)
    {
        if (dwCharID == 0)
            return false;
        CharLogEntry entry = new() { CharID = dwCharID, Operation = byOperation, Data1 = dwData1, Data2 = dwData2 };
        FillCharLog(entry, desc, null);
        return PostCharLog(entry);
    }

    /// <summary>
    /// CLogBuilder::FillCharLog (the cases ported): operation 9 the gold of the record and the
    /// place, 11 the gold, 103 / 104 / 107 the text (asserted without; 107 then "unknown"), 106
    /// "CampID : %d" of Data1; then a row still without text takes <paramref name="desc"/>.
    /// </summary>
    private static void FillCharLog(CharLogEntry entry, string? desc, PlayerCharacter? player)
    {
        switch (entry.Operation)
        {
            case CharLogOperation.EnterWorld when player != null:
                entry.Description = player.Record.RemainGold.ToString(CultureInfo.InvariantCulture);
                entry.Position = FormatPosition(player);
                break;
            case CharLogOperation.Gold when player != null:
                entry.Description = player.Record.RemainGold.ToString(CultureInfo.InvariantCulture);
                break;
            case 103:   // the training camp: created, paid
            case 104:
                if (!string.IsNullOrEmpty(desc))
                    entry.Description = desc;
                else
                    Util.Diagnostics.AssertFail("CLogBuilder::FillCharLog: no text for " + entry.Operation);
                break;
            case 106:   // the training camp: joined
                entry.Description = string.Create(CultureInfo.InvariantCulture, $"CampID : {(int)entry.Data1}");
                break;
            case 107:   // the training camp: invited
                if (!string.IsNullOrEmpty(desc))
                {
                    entry.Description = desc;
                }
                else
                {
                    entry.Description = "unknown";
                    Util.Diagnostics.AssertFail("CLogBuilder::FillCharLog: no text for " + entry.Operation);
                }
                break;
        }
        if (entry.Description.Length == 0 && !string.IsNullOrEmpty(desc))
            entry.Description = desc;
    }

    /// <summary>
    /// CLogBuilder::FormatPosition: "area name(0xregion) (x, z)" of the object's region (the
    /// coordinates truncated); empty outside a region.
    /// </summary>
    public static string FormatPosition(GameObject obj)
    {
        if (obj.Region?.Ref is not { } refRegion)
            return string.Empty;
        var place = obj.Place;
        return string.Create(CultureInfo.InvariantCulture,
            $"{refRegion.AreaName}(0x{place.Region.Value:x}) ({(int)place.Position.X}, {(int)place.Position.Z})");
    }

    /// <summary>CLogBuilder::PostCharLog: the write job to the third overlap task; false when it is not posted.</summary>
    private bool PostCharLog(CharLogEntry entry)
    {
        LogWriteJob? job = LogWriteJob.Create(Owner?.Invoke(), queries(), entry, CountQuery);
        if (job == null)
            return false;
        if (Poster != null && Poster(job))
            return true;
        job.ReturnToPool();
        return false;
    }
}
