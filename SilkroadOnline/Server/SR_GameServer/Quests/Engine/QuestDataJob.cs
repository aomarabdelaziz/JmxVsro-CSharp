using System.Globalization;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerFramework;

namespace JmxVsro.GameServer.Quests.Engine;

/// <summary>
/// AQ_QuestDataManager (AsyncQuery_QuestDataManager.cpp; vftable 0xAE44CC, job type 7): runs
/// "exec _quest_manage op,CharID,QuestID" for a quest a player got (CGObjPC_QuestManager's
/// PrepareQuestData / PrepareClosedQuestData / SaveClearQuestNow); the player then raises event 5
/// of the quest with the operation as the kind.
/// </summary>
/// <remarks>The original keeps the job in a class pool; the port makes one per quest. OnPost / OnUnpost do nothing.</remarks>
public sealed class QuestDataJob(Game game) : OverlapJobLocal
{
    /// <summary>AQ_TYPE_QUEST_DATA_MANAGER.</summary>
    public const int QueryType = 7;
    /// <summary>QUEST_MANAGE_OP_0: a new quest (PrepareQuestData, status 4).</summary>
    public const byte OpPrepare = 0;
    /// <summary>QUEST_MANAGE_OP_1: a closed quest (PrepareClosedQuestData, status 5).</summary>
    public const byte OpPrepareClosed = 1;
    /// <summary>QUEST_MANAGE_OP_2: a quest cleared at once (SaveClearQuestNow, count 1, status 4).</summary>
    public const byte OpSaveClear = 2;
    /// <summary>The event the player raises for the quest when the job is done.</summary>
    public const int DoneEvent = 5;

    /// <summary>+028 m_dwOwnerID: the game ID of the player.</summary>
    public uint OwnerID { get; private set; }
    /// <summary>+02C m_dwCharID.</summary>
    public uint CharID { get; private set; }
    /// <summary>+030 m_dwQuestID.</summary>
    public uint QuestID { get; private set; }
    /// <summary>+034 m_byOp: <see cref="OpPrepare"/> .. <see cref="OpSaveClear"/>.</summary>
    public byte Op { get; private set; }
    /// <summary>+035 m_szQuery.</summary>
    public string Query { get; private set; } = string.Empty;

    /// <summary>
    /// DB_quest_manage (0x455F50): the owner task, the values and the statement; an operation above 2
    /// asserts (and leaves no statement).
    /// </summary>
    public void Init(byte byOp, uint dwOwnerID, uint dwCharID, uint dwQuestID)
    {
        Init(game.Services.HasMain ? game.Services.Main.MainTask : null);
        OwnerID = dwOwnerID;
        CharID = dwCharID;
        QuestID = dwQuestID;
        Op = byOp;
        if (byOp > OpSaveClear)
        {
            Diagnostics.AssertFail("AQ_QuestDataManager::Init: operation " + byOp);
            return;
        }
        Query = string.Create(CultureInfo.InvariantCulture, $"exec _quest_manage {Op},{unchecked((int)CharID)},{unchecked((int)QuestID)}");
        AcquireId();
    }

    /// <inheritdoc/>
    public override bool Prepare() => true;

    /// <summary>
    /// AQ_QuestDataManager::vf06 (0x455FE0): the statement on connection 0 without a return value;
    /// a database error logs "DB Query Error(%d): %s" (false).
    /// </summary>
    public override bool Execute()
    {
        game.CountQuery();
        int nResult = game.Services.Queries.ExecuteWithReturnValue(Query, out _);
        if ((nResult & ~1) == 0)
            return true;
        Diagnostics.Log(0x2000000, $"DB Query Error({nResult}): {Query}");
        return false;
    }

    /// <summary>
    /// AQ_QuestDataManager::vf07 (0x456040): the player of the game ID gets the answer
    /// (CGObjPC::OnAsyncQueryResult, type 7: OnQuestDataJob raises event 5 of the quest with the
    /// operation as the kind). True.
    /// </summary>
    public override bool OnComplete()
    {
        if (game.FindObject(OwnerID) is PlayerCharacter pc)
            pc.Quests.OnQuestDataJobDone(game, this);
        return true;
    }

    /// <summary>AQ_QuestDataManager::vf08 (0x456080): the failure of type 7 does nothing for the player. True.</summary>
    public override bool OnFail() => true;
}
