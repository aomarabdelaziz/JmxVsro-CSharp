using JmxVsro.GameServer.Objects.Cos;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Records;

namespace JmxVsro.GameServer.Objects.TimedJobs;

/// <summary>
/// CTimedJobManagerForPet (TimedJobManagerForPet.cpp, 0x6603A0 .. 0x660740; CGObjCOS_Pet +0x1CE4):
/// the timed jobs of a pet in the _TIMEDJOBFORPET table, inserted by
/// <see cref="TimedJobInsertJobForPet"/>. The logs and the messages go to the pet's owner.
/// </summary>
/// <remarks>
/// Category 0 is <see cref="PetSkillKeeper"/> (when CTJ_SkillKeeper::CanEngage), category 5
/// <see cref="PetCompositeItemKeeper"/>; both build the pet statements (slots 6 / 7). The port's
/// pet manager and insert job also build those statements themselves
/// (<see cref="TimedJob.BuildPetInsertQuery"/>, <see cref="TimedJob.BuildPetDeleteQuery"/>) for
/// every job of a pet.
/// </remarks>
public sealed class TimedJobManagerForPet : TimedJobManager
{
    /// <summary>
    /// CTimedJobManagerForPet::vf01 (0x660470): category 0 the skill keeper (null when it cannot
    /// engage), 5 the pet's composite item keeper; any other asserts and logs ("Oops, there is an
    /// unknown TimedJob!!! [Job Category: %d]") and gives null.
    /// </summary>
    public override TimedJob? CreateJob(Game? game, byte byCategory, int nJobID)
    {
        if (byCategory == TimedJobCategory.Skill)
        {
            if (game == null || Owner == null || !SkillKeeper.CanEngage(game, unchecked((uint)nJobID), Owner))
                return null;
            return new PetSkillKeeper(TimedJobClock.Of(game));
        }
        if (byCategory != TimedJobCategory.CompositeItem)
        {
            Diagnostics.AssertFail("CTimedJobManagerForPet::CreateJob: category " + byCategory);
            Diagnostics.Log(LogFlags.Fatal, $"Oops, there is an unknown TimedJob!!! [Job Category: {byCategory}]");
            return null;
        }
        return new PetCompositeItemKeeper(TimedJobClock.Of(game));
    }

    /// <summary>CTimedJobManagerForPet::vf02 (0x6604D0): a record of the _TIMEDJOBFORPET table (0x12; a plain record without it).</summary>
    protected override TimedJobRecord CreateRecord(Game game) =>
        game.TimedJobForPetTable?.CreateRecord() as InstanceTimedJobForPet ?? new InstanceTimedJobForPet();

    /// <summary>CTimedJobManagerForPet::vf03 (0x660700): an AQ_TimedJobForPet.</summary>
    protected override TimedJobInsertJob CreateInsertJob(Game game) => new TimedJobInsertJobForPet(game);

    /// <summary>
    /// CTimedJobManagerForPet::vf04 (0x660530): the delete statement of a job with a record ID
    /// (slot 7 of the pet jobs: "DELETE _TIMEDJOBFORPET WHERE ID = %d") through AQ_BrutalQuery.
    /// </summary>
    protected override void DeleteJobRecord(Game game, TimedJob job)
    {
        if (job.RecordID == 0)
            return;
        if (TimedJob.BuildPetDeleteQuery(job) is not { } sql)
            return;
        game.PostTimedJobBrutalQuery(sql);
    }

    // CGObjCOS +0x1CD8: the owner of the pet, null without one.
    private PlayerCharacter? PetOwner => (Owner as CosObject)?.Owner;

    /// <summary>CTimedJobManagerForPet::vf05 (0x660660): CLogBuilder::LogItem of the pet's owner (nothing without one).</summary>
    public override void LogItem(Game game, byte byOperation, byte byFrom, byte byTo, uint dw64, int n68,
                                 GameObject? other, object? item, object? param)
    {
        if (PetOwner is not { } owner)
            return;
        game.Services.Log.LogItem(owner, other, byOperation, byFrom, byTo, dw64, n68, item, param, 0);
    }

    /// <summary>CTimedJobManagerForPet::vf06 (0x6606C0): CLogBuilder::LogChar of the pet's owner (nothing without one).</summary>
    public override void LogChar(Game game, byte byOperation, uint dw10, uint dw14, string? desc)
    {
        if (PetOwner is not { } owner)
            return;
        game.Services.Log.LogChar(desc, owner, byOperation, dw10, dw14);
    }

    /// <summary>CTimedJobManagerForPet::vf07 (0x660620): a message of the owner's client (null without an owner).</summary>
    public override Msg? AllocMsg(ushort wOpcode) => PetOwner?.AllocClientMsg(wOpcode);

    /// <summary>CTimedJobManagerForPet::vf08 (0x660640): the message to the owner's client.</summary>
    public override void SendMsg(Msg msg) => PetOwner?.SendClientMsg(msg);

    /// <summary>
    /// CTimedJobManagerForPet::vf09 (0x660710): without the pet's owner the job goes back and
    /// false; otherwise GameDBJob_Post (job, 1). The job holds the owner while it runs (OnPost).
    /// </summary>
    protected override bool PostInsertJob(Game game, TimedJobInsertJob job)
    {
        if (PetOwner == null)
        {
            job.ReturnToPool();
            return false;
        }
        job.OnPost();
        if (game.PostTimedJob(job))
            return true;
        job.OnUnpost();
        job.ReturnToPool();
        return false;
    }

    /// <summary>GObj_Cast(owner)->GetID64(): the COS ID of the pet.</summary>
    protected override uint OwnerCharID(CharacterObject owner) => owner is CosObject cos ? unchecked((uint)cos.ID64) : 0;
}

/// <summary>
/// AQ_TimedJobForPet (AsyncQuery_TimedJob.cpp; job type 10): inserts the record of a new timed
/// job of a pet; the answer goes to the pet of the COS ID among the COS of the owner's JID
/// (<see cref="PetObject.OnTimedJobQueryResult"/>).
/// </summary>
public sealed class TimedJobInsertJobForPet(Game game) : TimedJobInsertJob(game)
{
    /// <summary>+5C m_dwCOSID: the COS ID of the pet.</summary>
    public uint CosID { get; private set; }

    /// <summary>
    /// AQ_TimedJobForPet::Init: a pet (asserted) with a COS ID, a timed job with a record and no
    /// record ID; the insert statement of the pet jobs (<see cref="TimedJob.BuildPetInsertQuery"/>)
    /// and the owner's JID. False (asserted) otherwise.
    /// </summary>
    public override bool Init(CharacterObject owner, TimedJob timedJob)
    {
        if (owner is not PetObject pet)
        {
            Diagnostics.AssertFail("AQ_TimedJobForPet::Init: not a pet");
            return false;
        }
        if (pet.ID64 != 0 && timedJob.Record != null && timedJob.RecordID == 0)
        {
            CosID = unchecked((uint)pet.Record.ID);
            Init(Game.Services.HasMain ? Game.Services.Main.MainTask : null);
            AcquireId();
            if (TimedJob.BuildPetInsertQuery(timedJob) is { Length: > 0 } sql)
            {
                Query = sql;
                JID = pet.OwnerJID;
                TimedJob = timedJob;
                return true;
            }
        }
        Diagnostics.AssertFail("AQ_TimedJobForPet::Init: the timed job");
        return false;
    }

    /// <summary>
    /// AQ_TimedJobForPet::Answer: the player of the JID finds its COS of the COS ID (CGObjPC::vf375)
    /// and the pet gets the answer; nothing when either is gone.
    /// </summary>
    protected override void Answer(bool bSucceeded)
    {
        if (Game.FindPlayerByJID(JID) is not { } pc)
            return;
        if (pc.CosMgr.FindDataByCosID(CosID)?.Cos is PetObject pet)
            pet.OnTimedJobQueryResult(Game, this, bSucceeded);
    }

    /// <summary>AQ_TimedJobForPet::ReleaseId: the base's, and no COS ID.</summary>
    public override void ReturnToPool()
    {
        base.ReturnToPool();
        CosID = 0;
    }
}
