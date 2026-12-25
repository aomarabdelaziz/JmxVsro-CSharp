using System.Globalization;
using JmxVsro.GameServer.Objects;

namespace JmxVsro.GameServer.Logging;

/// <summary>
/// The builder of the log database rows (CLogBuilder, Transaction.cpp): it fills a row from the
/// game objects and posts its write (<see cref="LogWriteJob"/>) to the third overlap task.
/// </summary>
/// <remarks>
/// The character log part is ported, with the texts of the operations entering the world uses
/// (<see cref="CharLogOperation"/>). The texts of the other operations (trade, guild, PK, siege,
/// arena, ...) and the item, fortress, server event and schedule logs come with their callers.
/// </remarks>
/// <param name="queries">The log database (read when a job is made).</param>
public sealed class LogBuilder(Func<ILogQueries> queries)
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

    /// <summary>
    /// CLogBuilder::LogStorageUpdate: the item log row of a storage update. The item log
    /// (FillItemLog, Transaction.cpp) comes with the item core's log slice (PLAN.md Phase 3); until
    /// then the updates are counted here and nothing is written.
    /// </summary>
    public void LogStorageUpdate(Items.StorageUpdate update) => ++StorageUpdatesLogged;

    /// <summary>The storage updates <see cref="LogStorageUpdate"/> received (until the item log is ported; tests read it).</summary>
    public int StorageUpdatesLogged { get; private set; }

    /// <summary>CLogBuilder::LogChar: a character row of the player (nothing without one).</summary>
    public bool LogChar(string? desc, PlayerCharacter? player, byte byOperation, uint dwData1, uint dwData2)
    {
        if (player == null)
            return false;
        CharLogEntry entry = new() { CharID = player.CharID, Operation = byOperation, Data1 = dwData1, Data2 = dwData2 };
        FillCharLog(entry, desc, player);
        return PostCharLog(entry);
    }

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
    /// place, 11 the gold; then a row still without text takes <paramref name="desc"/>.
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
