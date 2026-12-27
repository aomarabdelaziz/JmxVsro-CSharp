using JmxVsro.BSLib.DB;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Trade;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.TrainingCamp;

namespace JmxVsro.GameServer.Social.TrainingCamps;

/// <summary>
/// CTrainingCampManager (TrainingCamp.cpp; the static object 0xD01154,
/// GetSingleton_CTrainingCampManager 0xD6A99C): the game server's copies of the training camps
/// (<see cref="TrainingCampMgrCommon.Camps"/>, the map +0x14), the camp of each member's CharID
/// (the map +0x20) and the ranking board packet (+0x2C). The shard manager keeps them current
/// with the notices 0x3C80 (<see cref="OnShardMsg"/>); the requests of the players go out as
/// camp jobs (<see cref="TrainingCampJob"/>) and the invitation as the wait-response question of
/// query type 9.
/// </summary>
public sealed partial class TrainingCampManager : TrainingCampMgrCommon
{
    private readonly Game _game;
    private readonly Dictionary<uint, TrainingCamp> _campsByChar = [];

    /// <summary>The manager of the game; the invitation query (type 9) joins its transactions.</summary>
    public TrainingCampManager(Game game) : base(game.Services.Db)
    {
        _game = game;
        Store = new ShardTrainingCampStore(game.Services.Db);
        QueryPoster = PostToOverlapTask;
        game.Transactions.RegisterQuery(QueryCampJoin, new TrainingCampWaitQuery(this));
    }

    /// <summary>The query type of the camp invitation (trs_wait_response type 9).</summary>
    public const byte QueryCampJoin = 9;

    /// <summary>The game of the manager.</summary>
    public Game Game => _game;

    /// <summary>The shard DB of the camps (tests replace it before the first camp is made).</summary>
    public ITrainingCampStore Store { get; set; }

    /// <summary>
    /// CMainProcess::PostJobToTask (job, m_apOverlapTask[n]) of the camp queries (n 0: the honor
    /// ranks, 1: the buff saves); false when it is not posted. Tests run the job by hand.
    /// </summary>
    public Func<TrainingCampQueryJob, int, bool> QueryPoster { get; set; }

    /// <summary>+2C m_pBoardMsg: the payload of the ranking board (0xB478); null before the load.</summary>
    public Msg? BoardMsg { get; private set; }

    /// <summary>The camps by CharID (the map +0x20).</summary>
    public int MemberCount => _campsByChar.Count;

    private bool PostToOverlapTask(TrainingCampQueryJob job, int nTask)
    {
        GameServices services = _game.Services;
        if (!services.HasMain)
            return false;
        ProcessTask? task = services.Main.OverlapTasks[nTask];
        if (task == null)
        {
            Diagnostics.AssertFail("CTrainingCampManager: no overlap task " + nTask);
            return false;
        }
        return services.Main.PostJobToTask(job, task);
    }

    private TrainingCampQueryJob NewQueryJob() =>
        TrainingCampQueryJob.Create(this, _game.Services.HasMain ? _game.Services.Main.MainTask : null, _game.CountQuery);

    // -- the camps ------------------------------------------------------------------------------

    /// <summary>sub_4DDDE0: the camp of the ID, null for 0 or an unknown ID.</summary>
    public TrainingCamp? FindCampByID(uint dwCampID) => FindCamp(dwCampID) as TrainingCamp;

    /// <summary>sub_5DCB70 / sub_5E1860: the camp of the character, null without one.</summary>
    public TrainingCamp? FindCampByCharID(uint dwCharID) => _campsByChar.GetValueOrDefault(dwCharID);

    /// <summary>sub_5DCAF0: the character's camp into the map +0x20 (nothing when the CharID is there).</summary>
    public void AddCampByChar(uint dwCharID, TrainingCamp camp) => _campsByChar.TryAdd(dwCharID, camp);

    /// <summary>sub_5DCB20: the CharID leaves the map +0x20.</summary>
    public void RemoveCampByChar(uint dwCharID) => _campsByChar.Remove(dwCharID);

    /// <summary>
    /// CTrainingCampManager::vf01 (0x5DEAA0): the ranking board packet (asserted when there is
    /// one), every camp of _TRAININGCAMP ("WHERE ID &lt;&gt; 0", <see cref="AddCamp"/>) and the
    /// honor rank query; then every member of every camp goes into the map +0x20. False when the
    /// select or the query fails.
    /// </summary>
    public override bool Load()
    {
        if (BoardMsg != null)
            Diagnostics.AssertFail("CTrainingCampManager::Load: board packet");
        BoardMsg = new Msg(0xFFFF);
        List<InstanceTrainingCamp> rows = [];
        if (!Store.SelectWhere(ShardTableSlot.TrainingCamp, "WHERE ID <> 0", rows))
        {
            Store.FreeRecords(ShardTableSlot.TrainingCamp, rows);
            Diagnostics.AssertFail("CTrainingCampMgrCommon::Load: select failed");
            return false;
        }
        foreach (InstanceTrainingCamp camp in rows)
            AddCamp(camp);
        if (!PostHonorRankQuery())
            return false;
        foreach (TrainingCampCommon camp in Camps.Values)
        {
            foreach (uint dwCharID in camp.Members.Keys)
                _campsByChar.TryAdd(dwCharID, (TrainingCamp)camp);
        }
        return true;
    }

    /// <summary>
    /// CTrainingCampManager::vf02 (0x5DEC40): the ranking board packet goes, the map +0x20 is
    /// emptied, the online players of every camp lose it and every camp is cleared (its records
    /// back to the shard DB).
    /// </summary>
    public override void Clear()
    {
        BoardMsg = null;
        _campsByChar.Clear();
        foreach (TrainingCampCommon camp in Camps.Values)
        {
            foreach (TrainingCampMember member in camp.Members.Values)
            {
                if (member.User is PlayerCharacter pc && pc.TrainingCamp == camp)
                    pc.TrainingCamp = null;
            }
            camp.Clear();
        }
        Camps.Clear();
    }

    /// <summary>
    /// CTrainingCampManager::vf03 (0x5DEBD0): Clear and Load (a failure ends the process), then
    /// the online player of every member takes its camp again (AttachPC). True.
    /// </summary>
    /// <remarks>Deviation: the original calls exit(0) when the load fails; the port logs it as fatal and goes on without the camps.</remarks>
    public override bool Reload()
    {
        if (!ClearAndLoad())
            Diagnostics.Log(LogFlags.Fatal, "CTrainingCampManager::Reload: the load failed (the original exits the process)");
        foreach ((uint dwCharID, TrainingCamp camp) in _campsByChar)
        {
            if (_game.FindPlayerByCharID(dwCharID) is { } pc)
                camp.AttachPC(pc);
        }
        return true;
    }

    /// <summary>
    /// CTrainingCampManager::vf04 (0x5DECC0): a new camp loads the record (cleared on failure); an
    /// ID already in the map asserts and keeps the old camp (the map insert of the original). The
    /// new camp; null for no record or a failed load.
    /// </summary>
    public override TrainingCampCommon? AddCamp(InstanceTrainingCamp camp)
    {
        if (camp == null)
            return null;
        TrainingCamp newCamp = new(this);
        if (!newCamp.Load(camp))
        {
            newCamp.Clear();
            return null;
        }
        if (Camps.ContainsKey((uint)camp.ID))
            Diagnostics.AssertFail("CTrainingCampManager::AddCamp: duplicate camp " + camp.ID);
        Camps.TryAdd((uint)camp.ID, newCamp);
        return newCamp;
    }

    /// <summary>
    /// TrainingCamp_DBLoadMemberBuffs (0x45e780) through the store: the buff records of a member
    /// by slot appended to the list; true when there is at least one. False for an ID of 0 or a
    /// failed select (the list is freed, asserted).
    /// </summary>
    public bool LoadMemberBuffs(uint dwCampID, List<InstanceTrainingCampBuffStatus> list, uint dwCharID)
    {
        if (dwCampID == 0 || dwCharID == 0)
            return false;
        string clause = $"WHERE CampID = {(int)dwCampID} AND RecipientCharID = {(int)dwCharID} ORDER BY BuffSlotIdx ASC";
        if (!Store.SelectWhere(ShardTableSlot.TrainingCampBuffStatus, clause, list))
        {
            Store.FreeRecords(ShardTableSlot.TrainingCampBuffStatus, list);
            Diagnostics.AssertFail("TrainingCamp_DBLoadMemberBuffs: select failed");
            return false;
        }
        return list.Count != 0;
    }

    /// <summary>
    /// TrainingCamp_DBLoadCamp (0x45ebf0, sub_5E4970) through the store: the camp record ("WHERE
    /// ID = %d"); null for no row or a failed select (asserted). More than one row asserts; the
    /// first is returned.
    /// </summary>
    public InstanceTrainingCamp? LoadCamp(uint dwCampID)
    {
        List<InstanceTrainingCamp> rows = [];
        if (!Store.SelectWhere(ShardTableSlot.TrainingCamp, $"WHERE ID = {(int)dwCampID}", rows))
        {
            Store.FreeRecords(ShardTableSlot.TrainingCamp, rows);
            Diagnostics.AssertFail("TrainingCamp_DBLoadCamp: select failed");
            return null;
        }
        if (rows.Count == 0)
            return null;
        if (rows.Count > 1)
            Diagnostics.AssertFail("TrainingCamp_DBLoadCamp: more than one row");
        return rows[0];
    }

    // -- the shard manager's notices 0x3C80 ------------------------------------------------------

    /// <summary>
    /// sub_5E0190 (CGame's 0x3C80): the kind BYTE: 0 a new camp, 1 disbanded, 2 a member added, 3
    /// a member deleted, 4 graduated, 5 a member value, 6 chat, 7 the comment, 8 reload
    /// ("TrainingCamp Information Reloaded!!"), 9 a member name, 11 the honor rank query, 13 a
    /// member position, 20 an answer to an application, 21 a member joined; another kind asserts.
    /// The rest of the packet is skipped afterwards.
    /// </summary>
    public void OnShardMsg(Msg msg)
    {
        byte byKind = msg.ReadByte();
        switch (byKind)
        {
            case TrainingCampNotice.Created:
                OnCampCreated(msg);
                break;
            case TrainingCampNotice.Disbanded:
                OnCampDisbanded(msg);
                break;
            case TrainingCampNotice.MemberAdded:
                OnMemberAddedMsg(msg);
                break;
            case TrainingCampNotice.MemberDeleted:
                OnMemberDeletedMsg(msg);
                break;
            case TrainingCampNotice.MemberGraduated:
                OnMemberGraduatedMsg(msg);
                break;
            case TrainingCampNotice.MemberValue:
                if (FindCampByID(msg.ReadUInt32()) is { } valueCamp)
                    valueCamp.OnMemberValueChanged(msg);
                else
                    msg.SkipRemaining();
                break;
            case TrainingCampNotice.Chat:
                OnChat(msg);
                break;
            case TrainingCampNotice.Comment:
                if (FindCampByID(msg.ReadUInt32()) is { } commentCamp)
                    commentCamp.OnCommentChanged(msg);
                else
                    msg.SkipRemaining();
                break;
            case TrainingCampNotice.Reload:
                if (Reload())
                    Diagnostics.Log(LogFlags.Notify, "TrainingCamp Information Reloaded!!");
                break;
            case TrainingCampNotice.MemberName:
                OnMemberNameUpdated(msg);
                break;
            case TrainingCampNotice.HonorRanks:
                PostHonorRankQuery();
                break;
            case TrainingCampNotice.MemberPosition:
                if (FindCampByID(msg.ReadUInt32()) is { } positionCamp)
                    positionCamp.OnMemberPosition(msg);
                else
                    msg.SkipRemaining();
                break;
            case TrainingCampNotice.ApplicationAnswer:
                OnRequestAnswer(msg);
                break;
            case TrainingCampNotice.MemberJoined:
                OnMemberJoinedMsg(msg);
                break;
            default:
                Diagnostics.AssertFail("CTrainingCampManager::OnShardMsg: kind " + byKind);
                break;
        }
        msg.SkipRemaining();
    }

    /// <summary>
    /// sub_5E06D0: camp ID; the record from the DB, a new camp (<see cref="AddCamp"/>), then every
    /// member of the camp goes into the map +0x20 ("LoadTrainingCamp Data Failed!!
    /// TrainingCampID[%d]" without the record).
    /// </summary>
    private void OnCampCreated(Msg msg)
    {
        uint dwCampID = msg.ReadUInt32();
        if (LoadCamp(dwCampID) is not { } record)
        {
            Diagnostics.Log(LogFlags.FatalToFile, $"LoadTrainingCamp Data Failed!! TrainingCampID[{(int)dwCampID}]");
            return;
        }
        AddCamp(record);
        // The original does not check the camp after AddCamp.
        if (FindCampByID(dwCampID) is not { } camp)
            return;
        foreach (uint dwCharID in camp.Members.Keys)
            _campsByChar.TryAdd(dwCharID, camp);
    }

    /// <summary>
    /// sub_5E04F0: camp ID; the members leave the map +0x20, the camp tells its members
    /// (NotifyDisbanded), is cleared and leaves the map. Nothing for an unknown camp.
    /// </summary>
    private void OnCampDisbanded(Msg msg)
    {
        uint dwCampID = msg.ReadUInt32();
        if (FindCampByID(dwCampID) is not { } camp)
            return;
        foreach (uint dwCharID in camp.Members.Keys)
            _campsByChar.Remove(dwCharID);
        camp.NotifyDisbanded();
        camp.Clear();
        Camps.Remove(dwCampID);
    }

    /// <summary>
    /// sub_5E2E10 + NewMemberRecord: a new member record of the member table read from the packet
    /// (the counterpart of TrainingCampMemberData::WriteToMsg), its buffs from the DB unless it is
    /// a mentor.
    /// </summary>
    private InstanceTrainingCampMember NewMemberRecord(Msg msg, uint dwCampID, List<InstanceTrainingCampBuffStatus> buffs)
    {
        InstanceTrainingCampMember? record = Store.CreateRecord<InstanceTrainingCampMember>(ShardTableSlot.TrainingCampMember);
        if (record == null)
        {
            Diagnostics.AssertFail("CTrainingCampManager: no member table");
            record = new InstanceTrainingCampMember();
        }
        record.CampID = msg.ReadInt32();
        record.CharID = msg.ReadInt32();
        record.RefObjID = msg.ReadInt32();
        record.CharName = msg.ReadString();
        record.MemberClass = msg.ReadByte();
        record.CharJoinedLevel = msg.ReadByte();
        record.JoinDate = ReadTimestamp(msg);
        record.CharCurLevel = msg.ReadByte();
        record.CharMaxLevel = msg.ReadByte();
        record.HonorPoint = msg.ReadInt32();
        if (record.MemberClass != TrainingCampClass.Mentor)
            LoadMemberBuffs(dwCampID, buffs, (uint)record.CharID);
        return record;
    }

    /// <summary>A TIMESTAMP_STRUCT of 16 bytes (the counterpart of TrainingCampRecords.WriteTimestamp).</summary>
    internal static DBTimestamp ReadTimestamp(Msg msg)
    {
        short year = unchecked((short)msg.ReadUInt16());
        ushort month = msg.ReadUInt16();
        ushort day = msg.ReadUInt16();
        ushort hour = msg.ReadUInt16();
        ushort minute = msg.ReadUInt16();
        ushort second = msg.ReadUInt16();
        uint fraction = msg.ReadUInt32();
        return new DBTimestamp(year, month, day, hour, minute, second, fraction);
    }

    /// <summary>
    /// sub_5E0790 (kind 2): camp ID, then a new member from the packet, AddMemberAndNotify and the
    /// CharID into the map +0x20. An unknown camp skips the packet.
    /// </summary>
    private void OnMemberAddedMsg(Msg msg)
    {
        uint dwCampID = msg.ReadUInt32();
        if (FindCampByID(dwCampID) is not { } camp)
        {
            msg.SkipRemaining();
            return;
        }
        List<InstanceTrainingCampBuffStatus> buffs = [];
        InstanceTrainingCampMember record = NewMemberRecord(msg, dwCampID, buffs);
        camp.AddMemberAndNotify(record, buffs);
        AddCampByChar((uint)record.CharID, camp);
    }

    /// <summary>
    /// sub_5E0A30 (kind 21): camp ID, the member as kind 2; its online player (by CharID) gets the
    /// camp (AttachPC), 0x3C80 {10, 1, the camp (mask 0xFF)}, its relations are updated
    /// (OnMemberMoved) and the char log 106 (camp ID). Nothing for an unknown camp.
    /// </summary>
    private void OnMemberJoinedMsg(Msg msg)
    {
        uint dwCampID = msg.ReadUInt32();
        if (FindCampByID(dwCampID) is not { } camp)
            return;
        List<InstanceTrainingCampBuffStatus> buffs = [];
        InstanceTrainingCampMember record = NewMemberRecord(msg, dwCampID, buffs);
        camp.AddMemberAndNotify(record, buffs);
        _campsByChar.TryAdd((uint)record.CharID, camp);
        if (_game.FindPlayerByCharID((uint)record.CharID) is not { } pc)
            return;
        camp.AttachPC(pc);
        if (pc.AllocClientMsg(TrainingCampOpcodes.Notice) is { } notice)
        {
            notice.WriteByte(TrainingCampNotice.JoinAnswer).WriteByte(1);
            camp.WriteToMsg(notice, 0xFF);
            pc.SendClientMsg(notice);
        }
        camp.OnMemberMoved(pc);
        _game.Services.Log.LogChar(null, pc, 106, dwCampID, 0);
    }

    /// <summary>sub_5E0630 (kind 3): camp ID, CharID, reason; the camp's OnMemberDeleted, then the CharID leaves the map +0x20.</summary>
    private void OnMemberDeletedMsg(Msg msg)
    {
        uint dwCampID = msg.ReadUInt32();
        uint dwCharID = msg.ReadUInt32();
        byte byReason = msg.ReadByte();
        if (FindCampByID(dwCampID) is not { } camp)
            return;
        camp.OnMemberDeleted(dwCharID, byReason);
        RemoveCampByChar(dwCharID);
    }

    /// <summary>sub_5E0680 (kind 4): camp ID, CharID, flag; the camp's OnMemberGraduated, then the CharID leaves the map +0x20.</summary>
    private void OnMemberGraduatedMsg(Msg msg)
    {
        uint dwCampID = msg.ReadUInt32();
        uint dwCharID = msg.ReadUInt32();
        byte byFlag = msg.ReadByte();
        if (FindCampByID(dwCampID) is not { } camp)
            return;
        camp.OnMemberGraduated(dwCharID, byFlag);
        RemoveCampByChar(dwCharID);
    }

    /// <summary>sub_5E03C0 (kind 6): camp ID, type, name, text; the camp's SendChatToLocal. An unknown camp skips the packet.</summary>
    private void OnChat(Msg msg)
    {
        if (FindCampByID(msg.ReadUInt32()) is not { } camp)
        {
            msg.SkipRemaining();
            return;
        }
        byte byType = msg.ReadByte();
        string name = msg.ReadString();
        string text = msg.ReadString();
        camp.SendChatToLocal(text, name, byType);
    }

    /// <summary>sub_5E0940 (kind 20): JID, two BYTEs; 0xB47E {both} to the player of the JID; the packet is skipped.</summary>
    private void OnRequestAnswer(Msg msg)
    {
        uint dwJID = msg.ReadUInt32();
        byte byValue1 = msg.ReadByte();
        byte byValue2 = msg.ReadByte();
        if (_game.FindPlayerByJID(dwJID) is { } pc && pc.AllocClientMsg(TrainingCampOpcodes.ApplyAck) is { } ack)
        {
            ack.WriteByte(byValue1).WriteByte(byValue2);
            pc.SendClientMsg(ack);
        }
        msg.SkipRemaining();
    }

    /// <summary>
    /// sub_5E0C80 (kind 9): camp ID, CharID, name; a name CheckSqlInjection refuses skips the
    /// rest; the camp's (asserted) SetMemberName.
    /// </summary>
    private void OnMemberNameUpdated(Msg msg)
    {
        uint dwCampID = msg.ReadUInt32();
        uint dwCharID = msg.ReadUInt32();
        string name = msg.ReadString();
        if (ShardDb.CheckSqlInjection(name, out _) == 1)
        {
            msg.SkipRemaining();
            return;
        }
        if (FindCampByID(dwCampID) is not { } camp)
        {
            Diagnostics.AssertFail("CTrainingCampManager::OnMemberNameUpdated: no camp");
            return;
        }
        camp.SetMemberName(dwCharID, name);
    }

    // -- the honor ranks ----------------------------------------------------------------------------

    /// <summary>
    /// sub_5E0E80: an AQ_TrainingCampQuery of kind 0 (the honor ranks) on the first overlap task;
    /// false ("Failed TO Post AQ_TrainingCamp!") when it cannot be posted.
    /// </summary>
    public bool PostHonorRankQuery()
    {
        TrainingCampQueryJob job = NewQueryJob();
        if (job.Init(TrainingCampQueryJob.KindHonorRanks, 0, 0, 0, string.Empty, -1))
        {
            if (QueryPoster(job, 0))
                return true;
        }
        else
        {
            job.ReturnToPool();
        }
        Diagnostics.Log(LogFlags.Warning, "Failed TO Post AQ_TrainingCamp!");
        return false;
    }

    /// <summary>sub_5E1390: OnQueryCompleted on success, else the failure of the kind is logged.</summary>
    public void OnQueryDone(TrainingCampQueryJob job, bool bSucceeded)
    {
        if (bSucceeded)
            OnQueryCompleted(job);
        else
            job.LogUpdateFailure();
    }

    /// <summary>
    /// sub_5E16A0: kind 0 UpdateHonorRanks, then the ranking board packet is built again: the
    /// count, then the ranking entry of every record of a known camp (the count byte set to the
    /// written ones); more than 255 records are logged ("trainingcamp rank max count error [%d]")
    /// and asserted; "TrainingCamp Ranking Updated!!". Kinds 1 / 2: the char log 114 / 115 of the
    /// CharID (the description, the buff type) unless the buff type is 10.
    /// </summary>
    public void OnQueryCompleted(TrainingCampQueryJob job)
    {
        switch (job.Kind)
        {
            case TrainingCampQueryJob.KindHonorRanks:
            {
                List<InstanceTrainingCampHonorRank> list = job.HonorRanks;
                UpdateHonorRanks(list);
                BoardMsg = null;
                if (list.Count > 0xFF)
                {
                    Diagnostics.Log(LogFlags.FatalToFile, $"trainingcamp rank max count error [{list.Count}]");
                    Diagnostics.AssertFail("CTrainingCampManager::OnQueryCompleted: rank count");
                    return;
                }
                byte byCount = (byte)list.Count;
                Msg entries = new();
                foreach (InstanceTrainingCampHonorRank rank in list)
                {
                    if (FindCampByID((uint)rank.CampID) is { } camp)
                        camp.WriteRankingEntry(entries, (uint)rank.Ranking, rank.Rank);
                    else
                        --byCount;
                }
                Msg board = new(0xFFFF);
                board.WriteByte(byCount);
                board.WriteBytes(entries.PayloadSpan);
                BoardMsg = board;
                Diagnostics.Log(LogFlags.Warning, "TrainingCamp Ranking Updated!!");
                break;
            }
            case TrainingCampQueryJob.KindSaveUpBuff:
                if (job.BuffType != TrainingCampBuffKind.Save)
                    _game.Services.Log.LogCharByID(job.Description, job.CharID, 114, job.BuffType, 0);
                break;
            case TrainingCampQueryJob.KindExpBuff:
                if (job.BuffType != TrainingCampBuffKind.Save)
                    _game.Services.Log.LogCharByID(job.Description, job.CharID, 115, job.BuffType, 0);
                break;
        }
    }

    /// <summary>
    /// sub_5E1410: the camps that have a rank (below 5) are collected; every record sets its rank
    /// on its camp (a collected camp only when it changes, then it leaves the collection; another
    /// one by the ID when it is not 0); the camps left lose their rank (5).
    /// </summary>
    public void UpdateHonorRanks(List<InstanceTrainingCampHonorRank> list)
    {
        SortedDictionary<uint, TrainingCamp> ranked = [];
        foreach ((uint dwID, TrainingCampCommon camp) in Camps)
        {
            if (camp is TrainingCamp gameCamp && gameCamp.GetRank() < 5)
                ranked.TryAdd(dwID, gameCamp);
        }
        foreach (InstanceTrainingCampHonorRank rank in list)
        {
            uint dwCampID = (uint)rank.CampID;
            if (!ranked.TryGetValue(dwCampID, out TrainingCamp? rankedCamp))
            {
                if (dwCampID != 0 && FindCampByID(dwCampID) is { } camp)
                    camp.SetHonorRank(rank.Rank);
            }
            else
            {
                if (rankedCamp.GetRank() != rank.Rank)
                    rankedCamp.SetHonorRank(rank.Rank);
                ranked.Remove(dwCampID);
            }
        }
        foreach (TrainingCamp camp in ranked.Values)
        {
            if (camp.GetRank() != 5)
                camp.SetHonorRank(5);
        }
    }

    /// <summary>
    /// sub_5DF010 (the 0xB478 request at a camp NPC): 0xB478 {1, the ranking board payload}; 1.
    /// </summary>
    public ushort SendRecruitBoard(PlayerCharacter pc)
    {
        if (pc.AllocClientMsg(TrainingCampOpcodes.BoardAck) is { } ack)
        {
            ack.WriteByte(1);
            if (BoardMsg != null)
                ack.WriteBytes(BoardMsg.PayloadSpan);
            pc.SendClientMsg(ack);
        }
        return 1;
    }
}

/// <summary>
/// Query type 9 of trs_wait_response: the camp invitation (CTrainingCampManager::Invite). The
/// question carries the requester's character name ("" when he is gone); the answer goes to
/// <see cref="TrainingCampManager.OnWaitResponse"/>; the timeout fails with 0x680E; a failure (a
/// gone target: 3) to <see cref="TrainingCampManager.OnTrsFailed"/>.
/// </summary>
public sealed class TrainingCampWaitQuery(TrainingCampManager manager) : IWaitResponseQuery
{
    /// <inheritdoc/>
    public ushort TimeoutError => TrainingCampError.TimedOut;

    /// <inheritdoc/>
    public bool WriteQuestion(Game game, WaitResponse job, PlayerCharacter target, Msg msg)
    {
        string name = game.FindObject(job.Requester) is PlayerCharacter requester ? requester.Name : string.Empty;
        msg.WriteString(name);
        return true;
    }

    /// <inheritdoc/>
    public void OnAnswer(Game game, WaitResponse job, CharacterObject target, byte byAnswer) => manager.OnWaitResponse(job, byAnswer);

    /// <inheritdoc/>
    public void OnFailed(Game game, WaitResponse job, ushort wError) => manager.OnTrsFailed(job, wError);
}
