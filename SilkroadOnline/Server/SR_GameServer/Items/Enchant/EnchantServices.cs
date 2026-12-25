using JmxVsro.GameServer.Objects;
using JmxVsro.ServerCommon.Records;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Items.Enchant;

/// <summary>
/// What the enchant objects need besides the player and the game: the random source of the rolls,
/// the player parameters the ratios add, and the posts of the database jobs (GameDBJob_Post /
/// AQ_BrutalQuery::Post) and of the inventory save (AQ_CharDataSaver of DelItem_EXT). Owned by
/// <see cref="GameServices"/>; tests replace the members.
/// </summary>
public sealed class EnchantServices
{
    private readonly GameServices _services;

    /// <summary>The services of the game server the defaults post through.</summary>
    public EnchantServices(GameServices services)
    {
        _services = services;
        JobPoster = PostToSecondTask;
        SaveJobPoster = PostInventorySave;
    }

    /// <summary>
    /// rand() of the MS runtime (0 .. 0x7FFF): every roll of the enchant code (Enchant.cpp,
    /// Enchant_Reinforce.cpp, Enchant_SocketMaker.cpp, Bless_AvatarItemWithNPC.cpp) calls the CRT
    /// rand(), which the process seeds once at start-up. The port uses the framework's seeded
    /// generator (<see cref="ServerGlobals.Rand"/>, seeded by the application); the values differ
    /// from the CRT sequence, the distribution (and every "% n") is the same.
    /// </summary>
    public Func<int> Rand { get; set; } = ServerGlobals.Rand;

    /// <summary>
    /// CGObjChar::GetParam (slot 0x2B0) for the enchant ratios: parameter 172 (the stone bonus)
    /// and 173 (the reinforce bonus). The parameter keeper comes with the buffs (Phase 4); until
    /// then no buff or item raises them and they are 0.
    /// </summary>
    public Func<PlayerCharacter, int, int> GetParam { get; set; } = static (_, _) => 0;

    /// <summary>
    /// GameDBJob_Post (job, 1) / CMainProcess::PostJobToTask (m_apOverlapTask[1]): a job to the
    /// second overlap task; false when it is not posted (the job is not returned to its pool here).
    /// </summary>
    public Func<OverlapJobLocal, bool> JobPoster { get; set; }

    /// <summary>
    /// AQ_CharDataSaver::Alloc + Init (player, <paramref name="nMask"/>, 0) and GameDBJob_Post, the
    /// way DelItem_EXT saves a partly deleted stack: 0 when there is nothing to save (Init failed),
    /// 1 when the job is posted, 2 when the post failed.
    /// </summary>
    public Func<PlayerCharacter, int, int> SaveJobPoster { get; set; }

    /// <summary>The main task, the owner of the jobs (null before the main process is made).</summary>
    private ProcessTask? Owner => _services.HasMain ? _services.Main.MainTask : null;

    /// <summary>
    /// AQ_BrutalQuery::Post (AsyncQuery.cpp:1038 / 1056): false for an empty statement; the job
    /// to the second overlap task. A job that is not posted is not returned (as in the original).
    /// </summary>
    public bool PostBrutalQuery(string sql)
    {
        if (sql.Length == 0)
            return false;
        BrutalQueryJob job = BrutalQueryJob.Create(Owner, _services.Queries, sql, _services.Game.CountQuery);
        return JobPoster(job);
    }

    /// <summary>
    /// AQ_BindOptionWithItem::Alloc + Init (<paramref name="player"/>, <paramref name="nKind"/>,
    /// <paramref name="option"/>): the job of the option (Init cannot fail here: the statement
    /// always fits).
    /// </summary>
    public BindOptionJob CreateBindOptionJob(PlayerCharacter player, int nKind, InstanceBindingOptionWithItem option) =>
        BindOptionJob.Create(Owner, _services.Queries, _services.Game, _services.Game.CountQuery, player, nKind, option);

    /// <summary>
    /// GameDBJob_Post (job, 1) with the job's OnPost (the player's async-query flag) first, undone
    /// when the post fails; false when it is not posted.
    /// </summary>
    public bool PostBindOption(BindOptionJob job)
    {
        job.OnPost();
        if (JobPoster(job))
            return true;
        job.OnUnpost();
        return false;
    }

    private bool PostToSecondTask(OverlapJobLocal job)
    {
        if (!_services.HasMain)
            return false;
        ProcessTask? task = _services.Main.OverlapTasks[1];
        if (task == null)
            Diagnostics.AssertFail("GameDBJob_Post: no overlap task 1");
        return _services.Main.PostJobToTask(job, task);
    }

    private int PostInventorySave(PlayerCharacter player, int nMask)
    {
        if (!_services.HasMain)
            return 0;
        if (_services.Main.CreateSaveJob(player, nMask) is not { } job)
            return 0;
        return _services.Main.PostSaveJob(job) ? 1 : 2;
    }
}
