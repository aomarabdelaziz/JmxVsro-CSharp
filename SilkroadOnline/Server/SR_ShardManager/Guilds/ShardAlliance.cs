using OpenVSRO.ServerCommon.Guilds;
using OpenVSRO.ServerCommon.Records;

namespace OpenVSRO.ShardManager.Guilds;

/// <summary>
/// An alliance of the shard manager (CAlliance with the DB functions of Guild.cpp:
/// RemoveGuildSlot 0x434040, DBRemove 0x4341e0, SetCrestRev 0x434380, AddGuild 0x43bca0). The
/// guild manager creates it for every alliance entry (<see cref="GuildManager.CreateAlliance"/>).
/// </summary>
public sealed class ShardAlliance(GuildManager manager) : Alliance
{
    /// <summary>The update group of the Ally slots.</summary>
    public const int GroupAllies = 2;
    /// <summary>The update group of the crest revisions.</summary>
    public const int GroupCrest = 3;

    private GuildSql Sql => manager.Sql;

    /// <summary>
    /// CAlliance::RemoveGuildSlot (0x434040): the slot of the guild 0, saved (group 2); restored
    /// on failure.
    /// </summary>
    public ushort RemoveGuildSlot(uint dwGuildID)
    {
        InstanceAlliedClan? record = Record;
        if (record == null || dwGuildID == 0)
            return GuildResults.NotInUnion;
        int nSlot = 0;
        while (record.GetAlly(nSlot) != (int)dwGuildID)
        {
            if (++nSlot >= InstanceAlliedClan.AllyCount)
                return GuildResults.NotInUnion;
        }
        record.SetAlly(nSlot, 0);
        if (Sql.ExecRecordUpdate(record, GroupAllies) != 1)
        {
            record.SetAlly(nSlot, (int)dwGuildID);
            return GuildResults.Failed;
        }
        return GuildResults.Ok;
    }

    /// <summary>
    /// CAlliance::DBRemove (0x4341e0): _AllianceRemove (a failure or a result of 0 or below
    /// fails), then the guilds of the slots lose the alliance (record only) and the record goes
    /// back to its table.
    /// </summary>
    public ushort DBRemove()
    {
        if (Record == null)
            return GuildResults.NoRecord;
        if (!Sql.ExecProcedure(GuildSql.AllianceRemove(Record.ID), out int nResult) || nResult <= 0)
            return GuildResults.Failed;
        for (int i = 0; i < InstanceAlliedClan.AllyCount; ++i)
        {
            uint dwGuildID = (uint)Record.GetAlly(i);
            if (dwGuildID != 0)
                manager.FindGuildT(dwGuildID)?.ClearAllianceID();
        }
        ReleaseRecord();
        return GuildResults.Ok;
    }

    /// <summary>
    /// CAlliance::SetCrestRev (0x434380): the current crest revision (and the last one for a new
    /// crest), saved (group 3); restored on failure.
    /// </summary>
    public ushort SetCrestRev(int nCrestRev)
    {
        if (Record == null)
            return GuildResults.Failed;
        int nPrevious = Record.CurCrestRev;
        int nLast = Record.LastCrestRev;
        Record.CurCrestRev = nCrestRev;
        if (nCrestRev != 0)
            Record.LastCrestRev = nCrestRev;
        if (Sql.ExecRecordUpdate(Record, GroupCrest) != 1)
        {
            Record.CurCrestRev = nPrevious;
            Record.LastCrestRev = nLast;
            return GuildResults.Failed;
        }
        return GuildResults.Ok;
    }

    /// <summary>
    /// CAlliance::AddGuild (0x43bca0): the guild into the free slot (saved, group 2), then the
    /// guild's alliance (saved). A used slot asserts and logs "AddAlliance error!!"; a failed
    /// second step clears the slot again.
    /// </summary>
    public ushort AddGuild(Guild? guild, byte bySlot)
    {
        InstanceAlliedClan? record = Record;
        if (record == null || bySlot >= InstanceAlliedClan.AllyCount || guild?.Record == null || guild.GetAllianceID() != 0)
            return GuildResults.Failed;
        if (record.GetAlly(bySlot) != 0)
        {
            Diagnostics.AssertFail("CAlliance::AddGuild: slot in use");
            Log.Printf(LogFlags.FatalToFile, $"AddAlliance error!! allianceID[{record.ID}] slot[{bySlot}] is not null");
            return GuildResults.Failed;
        }
        uint dwGuildID = guild.GetID();
        record.SetAlly(bySlot, (int)dwGuildID);
        bool bSaved = Sql.ExecRecordUpdate(record, GroupAllies) == 1;
        ushort wResult = bSaved ? guild.SetAllianceID(this, 1) : GuildResults.Failed;
        if (wResult != GuildResults.Ok)
        {
            record.SetAlly(bySlot, 0);
            if (bSaved && Sql.ExecRecordUpdate(record, GroupAllies) != 1)
                Log.Printf(LogFlags.FatalToFile, $"Failed to clear alliance {record.ID} slot {bySlot} for guild {dwGuildID}");
        }
        return wResult;
    }
}
