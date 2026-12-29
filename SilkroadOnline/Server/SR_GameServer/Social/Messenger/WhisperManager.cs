using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Db;

namespace JmxVsro.GameServer.Social.Messenger;

/// <summary>
/// WMGR::CWhisperManager (WhisperManager.cpp; vftable 0xAE0C14, a member of CGObjPC at +0x1FC0):
/// the names a player blocks from whispering. The names live in
/// <see cref="PlayerCharacter.BlockedWhisperers"/> (loaded with the character); a change goes
/// through the database first (<see cref="WhisperBlockingJob"/>) and the set follows its answer.
/// </summary>
/// <remarks>
/// The results go to the whisper block handler (sub_518DB0) as they are: 0 done / posted, 1 list
/// full, 2 already blocked, 3 not blocked or the own name, 4 failed.
/// </remarks>
public static class WhisperManager
{
    /// <summary>0: the job was posted (AddBlock / DelBlock) or the change is done (the answers).</summary>
    public const int Done = 0;
    /// <summary>1: the list has 20 names.</summary>
    public const int Full = 1;
    /// <summary>2: the name is blocked (Find), or is already (AddBlock).</summary>
    public const int Blocked = 2;
    /// <summary>3: the name is not blocked (Find, DelBlock) or is the player's own (AddBlock).</summary>
    public const int NotBlocked = 3;
    /// <summary>4: the job failed or the name was refused.</summary>
    public const int Failed = 4;
    /// <summary>The most names of the list.</summary>
    public const int MaxNames = 20;

    /// <summary>The job kind that adds a name (AQ_WhisperBlockingJob::m_nKind).</summary>
    public const int KindAdd = 1;
    /// <summary>The job kind that removes a name.</summary>
    public const int KindRemove = 2;

    /// <summary>CWhisperManager::Find (sub_435DB0): 2 when the name is blocked, 3 otherwise.</summary>
    public static int Find(PlayerCharacter owner, string name) =>
        owner.BlockedWhisperers.Contains(name) ? Blocked : NotBlocked;

    /// <summary>
    /// CWhisperManager::AddBlock (sub_4356F0): 2 for a blocked name, 1 with 20 names, 3 for the
    /// owner's own name (CompareStringA, locale 0x400: case sensitive), 4 for a name
    /// CheckSqlInjection refuses; else the job that adds the name (<see cref="PostJob"/>).
    /// </summary>
    public static int AddBlock(Game game, PlayerCharacter owner, string name)
    {
        if (Find(owner, name) == Blocked)
            return Blocked;
        if (owner.BlockedWhisperers.Count >= MaxNames)
            return Full;
        if (string.Equals(name, owner.Name, StringComparison.Ordinal))
            return NotBlocked;
        if (ShardDb.CheckSqlInjection(name, out _) != 0)
            return Failed;
        return PostJob(game, KindAdd, name, owner);
    }

    /// <summary>
    /// CWhisperManager::DelBlock (sub_435AE0): 3 for an empty list or a name that is not blocked, 4
    /// for a name CheckSqlInjection refuses; else the job that removes the name.
    /// </summary>
    public static int DelBlock(Game game, PlayerCharacter owner, string name)
    {
        if (owner.BlockedWhisperers.Count == 0)
            return NotBlocked;
        if (Find(owner, name) == NotBlocked)
            return NotBlocked;
        if (ShardDb.CheckSqlInjection(name, out _) != 0)
            return Failed;
        return PostJob(game, KindRemove, name, owner);
    }

    /// <summary>
    /// CWhisperManager::OnAddBlockDone (sub_435930): the procedure's result 1 gives 3, 2 gives 1, 3
    /// gives 2, 100 adds the job's name (0); anything else 4.
    /// </summary>
    public static int OnAddBlockDone(PlayerCharacter owner, WhisperBlockingJob job)
    {
        switch (job.Result)
        {
            case 1:
                return NotBlocked;
            case 2:
                return Full;
            case 3:
                return Blocked;
            case 100:
                owner.BlockedWhisperers.Add(job.Name);
                return Done;
            default:
                return Failed;
        }
    }

    /// <summary>
    /// CWhisperManager::OnDelBlockDone (sub_435CD0): the procedure's result 1 gives 2, 100 removes
    /// the job's name (0); anything else 4.
    /// </summary>
    public static int OnDelBlockDone(PlayerCharacter owner, WhisperBlockingJob job)
    {
        switch (job.Result)
        {
            case 1:
                return Blocked;
            case 100:
                owner.BlockedWhisperers.Remove(job.Name);
                return Done;
            default:
                return Failed;
        }
    }

    /// <summary>
    /// WhisperManager_PostJob (the post of sub_4356F0 / sub_435AE0): 0 when the job went to the
    /// second overlap task (its OnPost holds the player), 4 when it could not be made or posted.
    /// </summary>
    public static int PostJob(Game game, int nKind, string name, PlayerCharacter owner)
    {
        WhisperBlockingJob job = new(game);
        if (!job.Init(nKind, name, owner))
        {
            job.ReturnToPool();
            return Failed;
        }
        job.OnPost();
        if (game.Messengers.PostJob(job, MessengerManager.SecondTask))
            return Done;
        job.OnUnpost();
        return Failed;
    }

    /// <summary>
    /// OnWhisperBlocked (GObjPC.cpp:1508; CGObjPC::OnQuerySucceeded type 25): the answer of the job
    /// to the block list (kind 1 <see cref="OnAddBlockDone"/>, 2 <see cref="OnDelBlockDone"/>),
    /// then 0xB30D {kind, result, the name for result 0}. False (QUERY_FAILED, asserted) for
    /// another kind.
    /// </summary>
    public static bool OnJobDone(PlayerCharacter owner, WhisperBlockingJob job)
    {
        byte byKind;
        int nResult;
        if (job.Kind == KindAdd)
        {
            byKind = KindAdd;
            nResult = OnAddBlockDone(owner, job);
        }
        else if (job.Kind == KindRemove)
        {
            byKind = KindRemove;
            nResult = OnDelBlockDone(owner, job);
        }
        else
        {
            Diagnostics.AssertFail("OnWhisperBlocked: kind " + job.Kind);
            return false;
        }
        if (owner.AllocClientMsg(MessengerOpcodes.WhisperBlockAck) is { } msg)
        {
            msg.WriteByte(byKind).WriteByte(unchecked((byte)nResult));
            if (nResult == Done)
                msg.WriteString(job.Name);
            owner.SendClientMsg(msg);
        }
        return true;
    }
}
