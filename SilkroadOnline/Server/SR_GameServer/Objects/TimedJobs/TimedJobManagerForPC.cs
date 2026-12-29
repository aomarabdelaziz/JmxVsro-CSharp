using System.Globalization;
using JmxVsro.ServerCommon.Records;

namespace JmxVsro.GameServer.Objects.TimedJobs;

/// <summary>
/// CTimedJobManagerForPC (TimedJobManagerForPC.cpp; CGObjPC +0x1DFC): the timed jobs of a player
/// in the _TIMEDJOB table, inserted by <see cref="TimedJobInsertJob"/>.
/// </summary>
public sealed class TimedJobManagerForPC : TimedJobManager
{
    /// <summary>
    /// vf02 (0x6567A0): g_pShardDB-&gt;GetTable(TABLE_TIMEDJOB)-&gt;CreateRecord(), so the record
    /// builds its UPDATE with the table (a plain record when the table is missing).
    /// </summary>
    protected override TimedJobRecord CreateRecord(Game game) =>
        game.TimedJobTable?.CreateRecord() as InstanceTimedJob ?? new InstanceTimedJob();

    /// <summary>vf03 (0x656930): an AQ_TimedJob.</summary>
    protected override TimedJobInsertJob CreateInsertJob(Game game) => new(game);

    /// <summary>
    /// vf04 (0x656800): "DELETE _TIMEDJOB WHERE ID = %d" through AQ_BrutalQuery; nothing for a job
    /// without a record ID.
    /// </summary>
    protected override void DeleteJobRecord(Game game, TimedJob job)
    {
        if (job.RecordID == 0)
            return;
        game.PostTimedJobBrutalQuery(string.Create(CultureInfo.InvariantCulture, $"DELETE _TIMEDJOB WHERE ID = {job.RecordID}"));
    }

    /// <summary>vf05 (0x6568A0): CLogBuilder::LogItem of the owner (the second 64-bit value 0).</summary>
    public override void LogItem(Game game, byte byOperation, byte byFrom, byte byTo, uint dw64, int n68,
                                 GameObject? other, object? item, object? param) =>
        game.Services.Log.LogItem(Owner as PlayerCharacter, other, byOperation, byFrom, byTo, dw64, n68, item, param, 0);

    /// <summary>vf06 (0x6568F0): CLogBuilder::LogChar of the owner.</summary>
    public override void LogChar(Game game, byte byOperation, uint dw10, uint dw14, string? desc) =>
        game.Services.Log.LogChar(desc, Owner as PlayerCharacter, byOperation, dw10, dw14);

    /// <summary>vf07 (0x656880): a message of the owner's client.</summary>
    public override Msg? AllocMsg(ushort wOpcode) => (Owner as PlayerCharacter)?.AllocClientMsg(wOpcode);

    /// <summary>vf08 (0x656890): the message to the owner's client.</summary>
    public override void SendMsg(Msg msg) => (Owner as PlayerCharacter)?.SendClientMsg(msg);

    /// <summary>vf09 (0x656940): GameDBJob_Post (job, 1); the job holds the player while it runs.</summary>
    protected override bool PostInsertJob(Game game, TimedJobInsertJob job)
    {
        job.OnPost();
        if (game.PostTimedJob(job))
            return true;
        job.OnUnpost();
        job.ReturnToPool();
        return false;
    }

    /// <summary>sub_656500 (CGObjPC::SetPKState): slot 14 (7, state) of every PK state handler.</summary>
    public void OnPKStateChanged(int nState)
    {
        foreach (TimedJob job in JobsOfKind(KindPKState).ToArray())
            job.OnOwnerStateChanged(KindPKState, nState);
    }
}
