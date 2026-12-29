using System.Globalization;
using JmxVsro.GameServer.Login;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Skills;

/// <summary>
/// AQ_SkillManager (AQ type 4, AsyncQuery_SkillManager.cpp): one change of a player's skills or
/// masteries through <c>exec _skill_manage op, CharID, skill, value</c>. The operations are
/// <see cref="OpLearnSkill"/> .. <see cref="OpWithdrawMastery"/>; the answer goes back to the skill
/// block of the player (<see cref="SkillEngine.OnSkillManage"/>) when it still exists.
/// </summary>
public sealed class SkillManageJob : OverlapJobLocal
{
    /// <summary>AQ_TYPE_SKILL_MANAGER.</summary>
    public const int QueryType = 4;
    /// <summary>Operation 0: a skill learned (0xB0A1).</summary>
    public const int OpLearnSkill = 0;
    /// <summary>Operation 1: a mastery raised (0xB0A2).</summary>
    public const int OpRaiseMastery = 1;
    /// <summary>Operation 2: a skill withdrawn (0xB202).</summary>
    public const int OpWithdrawSkill = 2;
    /// <summary>Operation 3: a mastery withdrawn (0xB203).</summary>
    public const int OpWithdrawMastery = 3;

    private readonly IShardQueries _db;
    private readonly Game _game;
    private readonly Action? _countQuery;

    private SkillManageJob(IShardQueries db, Game game, Action? countQuery)
    {
        _db = db;
        _game = game;
        _countQuery = countQuery;
    }

    /// <summary>m_dwOwnerID: the game ID of the player.</summary>
    public uint OwnerID { get; private set; }
    /// <summary>m_nOp: the operation.</summary>
    public int Op { get; private set; }
    /// <summary>m_dwSkillID: the skill or mastery ID.</summary>
    public uint SkillID { get; private set; }
    /// <summary>m_dwValue: the new skill ID or the mastery level.</summary>
    public uint Value { get; private set; }
    /// <summary>m_szQuery: the statement.</summary>
    public string Query { get; private set; } = string.Empty;

    /// <summary>
    /// AQ_SkillManager::Alloc + Init (DB_skill_manage, 0x4587A0): the owner and the statement
    /// <c>exec _skill_manage op, CharID, skill, value</c> (the values printed signed, as %d).
    /// </summary>
    public static SkillManageJob Create(ProcessTask? owner, IShardQueries db, Game game, Action? countQuery,
                                        PlayerCharacter player, int nOp, uint dwSkillID, uint dwValue)
    {
        SkillManageJob job = new(db, game, countQuery)
        {
            OwnerID = player.GameID,
            Op = nOp,
            SkillID = dwSkillID,
            Value = dwValue,
        };
        job.Query = string.Create(CultureInfo.InvariantCulture,
            $"exec _skill_manage {nOp}, {unchecked((int)player.CharID)}, {unchecked((int)dwSkillID)}, {unchecked((int)dwValue)}");
        job.AcquireId();
        job.Init(owner);
        return job;
    }

    /// <inheritdoc/>
    public override bool Prepare() => true;

    /// <summary>
    /// AQ_ExecuteQuery28 (sub_44D270): the statement with ExecDirectWithReturnValue; an ODBC error
    /// is logged ("DB Query Error(%d): %s") and fails the job.
    /// </summary>
    public override bool Execute()
    {
        _countQuery?.Invoke();
        int nResult = _db.Execute(Query);
        if ((nResult & ~1) == 0)
            return true;
        Diagnostics.Log(LogFlags.Fatal, $"DB Query Error({nResult}): {Query}");
        return false;
    }

    /// <summary>AQ_SkillManager::vf07 (0x458870): the player, when it still exists, gets the success.</summary>
    public override bool OnComplete()
    {
        if (_game.FindObject(OwnerID) is PlayerCharacter player)
            _game.SkillEngine.OnSkillManage(player, Op, true, SkillID, Value);
        return true;
    }

    /// <summary>AQ_SkillManager::vf08 (0x4588B0): the player, when it still exists, gets the failure.</summary>
    public override bool OnFail()
    {
        if (_game.FindObject(OwnerID) is PlayerCharacter player)
            _game.SkillEngine.OnSkillManage(player, Op, false, SkillID, Value);
        return true;
    }

    /// <summary>AQ_SkillManager::vf02 (0x458850): the ID and the owner are released.</summary>
    public override void ReturnToPool()
    {
        base.ReturnToPool();
        OwnerID = 0;
        Query = string.Empty;
    }
}
