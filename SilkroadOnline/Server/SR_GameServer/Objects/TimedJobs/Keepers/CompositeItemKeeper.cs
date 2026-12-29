using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Records;

namespace JmxVsro.GameServer.Objects.TimedJobs;

/// <summary>
/// CTJ_CompositeItemKeeper (TJ_CompositeItemKeeper.cpp; vftable 0xB050FC, category 5): a timed
/// composite item of a player (a limited use item, a buff item, a character status buff or a
/// limited quest). The record's Data1 is the four-character kind of the work
/// (<see cref="CreateWork"/>); the work gets the elapsed time while the record's TimeToKeep (an
/// absolute time) is not reached. CTJ_CompositeItemKeeperForPet derives from it (the class is not
/// sealed for that).
/// </summary>
public class CompositeItemKeeper(TimedJobClock clock) : TimedJob
{
    /// <summary>COMPOSITE_WORK_BUFF_CHAR_STATUS 'BCS1': <see cref="BuffCharacterStatus"/>.</summary>
    public const int WorkBuffCharStatus = 0x42435331;
    /// <summary>COMPOSITE_WORK_BUFF_ITEM 'BFI1': <see cref="BuffItem"/>.</summary>
    public const int WorkBuffItem = 0x42464931;
    /// <summary>COMPOSITE_WORK_USED_ITEM_LIMIT 'UIL1': <see cref="UsedItemLimit"/>.</summary>
    public const int WorkUsedItemLimit = 0x55494C31;
    /// <summary>COMPOSITE_WORK_USED_QUEST_LIMIT 'UQL1': <see cref="UsedQuestLimit"/>.</summary>
    public const int WorkUsedQuestLimit = 0x55514C31;
    /// <summary>The item log of the end.</summary>
    public const byte LogEnd = 123;

    /// <summary>The clocks the keeper and its work read.</summary>
    public TimedJobClock Clock { get; } = clock;

    /// <summary>+14 m_pWork: the work of the record's Data1, null before <see cref="Initialize"/>.</summary>
    public CompositeItemWork? Work { get; private set; }

    /// <summary>
    /// CTJ_CompositeItemKeeper::vf15 (0x654C40): a new work of the kind; an unknown kind asserts
    /// (null).
    /// </summary>
    protected virtual CompositeItemWork? CreateWork(int nKind)
    {
        switch (nKind)
        {
            case WorkUsedItemLimit:
                return new UsedItemLimit();
            case WorkBuffCharStatus:
                return new BuffCharacterStatus();
            case WorkBuffItem:
                return new BuffItem();
            case WorkUsedQuestLimit:
                return new UsedQuestLimit();
        }
        Diagnostics.AssertFail("CTJ_CompositeItemKeeper::CreateWork: kind " + nKind);
        return null;
    }

    /// <summary>
    /// CTJ_CompositeItemKeeper::vf03 (0x654D50): CTimedJob's slot 3 (with 0); then the work of the
    /// record's Data1 (asserted to be the first one) is created and gets the job.
    /// </summary>
    /// <remarks>The original writes the job into the work that an unknown kind does not make (a NULL write); the port fails then.</remarks>
    public override bool Initialize(TimedJobManager manager, CharacterObject owner, TimedJobRecord record, int nArg4)
    {
        if (!base.Initialize(manager, owner, record, 0))
            return false;
        if (Work != null)
            Diagnostics.AssertFail("CTJ_CompositeItemKeeper::Initialize: a work is set");
        Work = CreateWork(record.Data1);
        if (Work == null)
            return false;
        Work.Job = this;
        return true;
    }

    /// <summary>CTJ_CompositeItemKeeper::vf12 (0x654DB0): the work (asserted) starts. True while now is before the TimeToKeep (unsigned).</summary>
    public override bool Start(Game game)
    {
        if (Work == null)
        {
            Diagnostics.AssertFail("CTJ_CompositeItemKeeper::Start: no work");
            return false;
        }
        Work.OnStart(game);
        return unchecked((uint)Clock.Now) < unchecked((uint)Record!.TimeToKeep);
    }

    /// <summary>
    /// CTJ_CompositeItemKeeper::vf08 (0x654DF0): before the TimeToKeep the elapsed time goes to
    /// the job and the work (true); from then on the work ends, item log 123 (JobID, Data1, Data2
    /// as the item, the record as the parameter) and false.
    /// </summary>
    public override bool Update(Game game, float fElapsed)
    {
        TimedJobRecord record = Record!;
        if (unchecked((uint)Clock.Now) >= unchecked((uint)record.TimeToKeep))
        {
            Work!.OnEnd(game);
            Manager!.LogItem(game, LogEnd, 0, 0, unchecked((uint)record.JobID), record.Data1, null, record.Data2, record);
            return false;
        }
        Elapsed += fElapsed;
        Work!.AddValue(game, fElapsed);
        return true;
    }

    /// <summary>CTJ_CompositeItemKeeper::vf09 (0x654EB0): the work is reset and dropped, then CTimedJob's slot 9.</summary>
    public override void Clear()
    {
        Work?.Reset();
        Work = null;
        base.Clear();
    }
}
