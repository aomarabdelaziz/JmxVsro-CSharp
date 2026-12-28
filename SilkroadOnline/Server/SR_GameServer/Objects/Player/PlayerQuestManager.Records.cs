using JmxVsro.BSLib.DB;
using JmxVsro.GameServer.Quests.Engine;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Objects.Player;

// The quest records (new quests, achievement counts, end dates, the save) and the accepted /
// completed quest IDs of the player (CGObjPC +0x21F0 / +0x2200).
public sealed partial class PlayerQuestManager
{
    private readonly List<uint> _acceptedQuestIDs = [];
    private readonly List<uint> _completedQuestIDs = [];

    /// <summary>CGObjPC +0x21F0 m_vec21F0: the accepted quests (status 1 / 7); the party shares read them.</summary>
    public IReadOnlyList<uint> AcceptedQuestIDs => _acceptedQuestIDs;
    /// <summary>CGObjPC +0x2200 m_vec2200: the completed quests (status 8).</summary>
    public IReadOnlyList<uint> CompletedQuestIDs => _completedQuestIDs;

    /// <summary>
    /// sub_570CB0 / sub_570F10 / sub_571170 (AddNewQuest, inlined in the three): 1 when the player has
    /// the quest. Else a new _CHARQUEST record (the character and quest ID, start and end time now,
    /// the achievement count, the quest data 0; the dirty bits reset, then the status) becomes a quest
    /// of the player and the <see cref="QuestDataJob"/> of the operation is posted; 0.
    /// </summary>
    /// <remarks>A quest ID without a reference gives the record back and adds nothing (asserted; the original keeps the quest with a NULL reference).</remarks>
    private int AddNewQuest(Game game, uint dwQuestID, byte byOp, short nCount, byte byStatus)
    {
        if (Find(dwQuestID) != null)
            return 1;

        DBTable? table = QuestTable(game);
        InstanceQuest record = table?.CreateRecord() as InstanceQuest ?? new InstanceQuest();
        record.InitData();
        record.CharID = unchecked((int)_owner.CharID);
        record.QuestID = unchecked((int)dwQuestID);
        DBTimestamp now = DBTimestamp.FromDateTime(game.LocalNow());
        record.StartTime = now;
        record.EndTime = now;
        record.AchievementCount = nCount;
        record.QuestData1 = 0;
        record.QuestData2 = 0;
        record.ClearAllDirty();
        record.Status = byStatus;

        if (game.Services.RefData.FindQuest(dwQuestID) is not { } refQuest)
        {
            Diagnostics.AssertFail("CGObjPC_QuestManager::AddNewQuest: no reference of quest " + dwQuestID);
            table?.FreeRecord(record);
            return 0;
        }
        QuestEntry entry = new(refQuest, record);
        _quests[dwQuestID] = entry;
        _inLoadOrder.Add(entry);

        QuestDataJob job = new(game);
        job.Init(byOp, _owner.GameID, _owner.CharID, dwQuestID);
        game.PostTimedJob(job);
        return 0;
    }

    /// <summary>sub_570CB0 (PrepareQuestData; CGObjPC slot 98): operation 0, count 0, status 4.</summary>
    public int PrepareQuestData(Game game, uint dwQuestID) => AddNewQuest(game, dwQuestID, QuestDataJob.OpPrepare, 0, 4);

    /// <summary>sub_570F10 (PrepareClosedQuestData; slot 99): operation 1, count 0, status 5.</summary>
    public int PrepareClosedQuestData(Game game, uint dwQuestID) => AddNewQuest(game, dwQuestID, QuestDataJob.OpPrepareClosed, 0, 5);

    /// <summary>sub_571170 (SaveClearQuestNow; slot 100): operation 2, count 1, status 4.</summary>
    public int SaveClearQuestNow(Game game, uint dwQuestID) => AddNewQuest(game, dwQuestID, QuestDataJob.OpSaveClear, 1, 4);

    /// <summary>
    /// OnQuestDataJob (GObjPC.cpp, the answer of job type 7): an operation above 2 asserts; else the
    /// quest manager raises event 5 of the quest with the player as the argument and the object and
    /// the operation as the kind.
    /// </summary>
    public void OnQuestDataJobDone(Game game, QuestDataJob job)
    {
        if (job.Op > QuestDataJob.OpSaveClear)
        {
            Diagnostics.AssertFail("OnQuestDataJob: operation " + job.Op);
            return;
        }
        game.Quests.OnQuestDataJob(job.QuestID, _owner, job.Op, _owner, QuestDataJob.DoneEvent, false);
    }

    /// <summary>sub_5713D0 (GetAchievementCount): the achievement count of the quest, 0 without it.</summary>
    public ushort GetAchievementCount(uint dwQuestID) => Find(dwQuestID) is { } entry ? unchecked((ushort)entry.Record.AchievementCount) : (ushort)0;

    /// <summary>sub_5713F0 (GetQuestEndDate): the end time of the quest, zero without it.</summary>
    public DBTimestamp GetQuestEndDate(uint dwQuestID) => Find(dwQuestID)?.Record.EndTime ?? default;

    /// <summary>
    /// sub_571450 (GetAchievementCountByName): the achievement count of the quest of the code name;
    /// a code name the quest manager does not know logs "QuestCodeName(%s) is not RefQuest in
    /// Database." (0).
    /// </summary>
    public ushort GetAchievementCountByName(Game game, string codeName)
    {
        if (game.Quests.FindQuestByCodeName(codeName) is not RefQuest refQuest)
        {
            Diagnostics.Log(0x2000000, $"QuestCodeName({codeName}) is not RefQuest in Database.");
            return 0;
        }
        return GetAchievementCount(unchecked((uint)refQuest.ID));
    }

    /// <summary>
    /// sub_5714B0 (GetRecvQuestCount; CGObjPC slot 110): the quests of IDs up to 10000 that are not
    /// finished (4 / 5 / 6); 0xFF before the load or after the release (no owner in the original).
    /// </summary>
    public byte GetRecvQuestCount()
    {
        if (!_bInitialized)
            return 0xFF;
        byte byCount = 0;
        foreach (QuestEntry entry in _inLoadOrder)
        {
            if (entry.QuestID > 10000)
                continue;
            if (!IsFinished(entry.Status))
                ++byCount;
        }
        return byCount;
    }

    /// <summary>
    /// sub_571520 (AddAchievementCount; CGObjPC slot 108): the end time now, the achievement count + 1.
    /// A quest the player does not have asserts (false; the original goes on through NULL).
    /// </summary>
    public bool AddAchievementCount(Game game, uint dwQuestID)
    {
        if (Find(dwQuestID) is not { } entry)
        {
            Diagnostics.AssertFail("CGObjPC_QuestManager::AddAchievementCount: no quest " + dwQuestID);
            return false;
        }
        entry.Record.EndTime = DBTimestamp.FromDateTime(game.LocalNow());
        entry.Record.AchievementCount = unchecked((short)(entry.Record.AchievementCount + 1));
        return true;
    }

    /// <summary>sub_571590 (SetAchievementCount; CGObjPC slot 109): the end time now, the achievement count set. As <see cref="AddAchievementCount"/>.</summary>
    public bool SetAchievementCount(Game game, uint dwQuestID, byte byCount)
    {
        if (Find(dwQuestID) is not { } entry)
        {
            Diagnostics.AssertFail("CGObjPC_QuestManager::SetAchievementCount: no quest " + dwQuestID);
            return false;
        }
        entry.Record.EndTime = DBTimestamp.FromDateTime(game.LocalNow());
        entry.Record.AchievementCount = byCount;
        return true;
    }

    /// <summary>
    /// sub_571600 (SaveQuestNow; CGObjPC slot 104): the quest data into the record and the UPDATE of
    /// its dirty group 2 posted as a brutal query. False without the quest or a statement, else the
    /// post's result.
    /// </summary>
    public bool SaveQuestNow(Game game, uint dwQuestID)
    {
        if (Find(dwQuestID) is not { } entry)
            return false;
        entry.StoreQuestData();
        entry.Record.BuildUpdate(out string sql, 2);
        if (sql.Length == 0)
            return false;
        return game.PostTimedJobBrutalQuery(sql);
    }

    /// <summary>
    /// sub_5716E0 (FillQuestIDVectors): per quest in load order the ID into the accepted (status 1 /
    /// 7) or completed (8) IDs, without a duplicate check.
    /// </summary>
    public void FillQuestIDVectors()
    {
        foreach (QuestEntry entry in _inLoadOrder)
        {
            byte byStatus = entry.Status;
            if (byStatus is 1 or 7)
                _acceptedQuestIDs.Add(entry.QuestID);
            else if (byStatus == 8)
                _completedQuestIDs.Add(entry.QuestID);
        }
    }

    /// <summary>
    /// sub_571770 (AddAcceptedQuestID): the ID joins the accepted IDs once, then the party hears it
    /// (CParty::OnMemberQuestAccepted, with the quest's divide type as the share kind, slot 423).
    /// </summary>
    public void AddAcceptedQuestID(Game game, uint dwQuestID)
    {
        if (_acceptedQuestIDs.Contains(dwQuestID))
            return;
        _acceptedQuestIDs.Add(dwQuestID);
        _owner.Party?.OnMemberQuestAccepted(_owner, dwQuestID, game.Quests.GetDivideType(dwQuestID));
    }

    /// <summary>sub_5717F0 (RemoveAcceptedQuestID): the ID leaves the accepted IDs, then the party hears it.</summary>
    public void RemoveAcceptedQuestID(uint dwQuestID)
    {
        if (!_acceptedQuestIDs.Remove(dwQuestID))
            return;
        _owner.Party?.OnMemberQuestRemoved(_owner, dwQuestID);
    }

    /// <summary>sub_571880 (AddCompletedQuestID): the ID joins the completed IDs once.</summary>
    public void AddCompletedQuestID(uint dwQuestID)
    {
        if (!_completedQuestIDs.Contains(dwQuestID))
            _completedQuestIDs.Add(dwQuestID);
    }

    /// <summary>sub_5718F0 (RemoveCompletedQuestID): the ID leaves the completed IDs.</summary>
    public void RemoveCompletedQuestID(uint dwQuestID) => _completedQuestIDs.Remove(dwQuestID);

    /// <summary>
    /// sub_572340 (CGObjPC slot 203 / the trijob leave): 1 when the quest manager's handler says an
    /// accepted or completed quest keeps the player's job (Quest::CQuestManager::Sub580100, slot 5 of
    /// the scripts' handler), else 0.
    /// </summary>
    public int QuestKeepsJob(QuestManager quests)
    {
        foreach (uint dwQuestID in _acceptedQuestIDs)
        {
            if (quests.CheckQuest5(dwQuestID) != 0)
                return 1;
        }
        foreach (uint dwQuestID in _completedQuestIDs)
        {
            if (quests.CheckQuest5(dwQuestID) != 0)
                return 1;
        }
        return 0;
    }
}
