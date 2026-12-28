using System.Globalization;
using JmxVsro.BSLib.DB;
using JmxVsro.BSNet;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Social.Guilds;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Records;

namespace JmxVsro.GameServer.World.Siege;

// The queries of a fortress (SiegeFortressCommon.cpp: BuildQuery sub_61CF10, the posts Initialize
// .. Initialize_24, OnQueryDone, OnQuerySucceeded sub_623280, OnQueryFailed sub_626180,
// OnSiegeFinishQueryDone).
public sealed partial class SiegeFortress
{
    /// <summary>The statement buffer of the builders (0xC00 characters with the terminator).</summary>
    private const int QuerySize = 0xC00;

    private static int s_nForgeNoted, s_nRewardsNoted, s_nStructInfoNoted;

    // SiegeQuery_Finish: a statement that does not fit the buffer fails (StringCchPrintfA).
    private static string? Finish(string text)
    {
        if (text.Length >= QuerySize)
        {
            Diagnostics.AssertFail("CSiegeFortress::BuildQuery: statement too long");
            return null;
        }
        return text;
    }

    /// <summary>
    /// CSiegeFortress::BuildQuery (sub_61CF10): the statement of TAX_RATIO, TAX_ACCUMULATE,
    /// TAX_COLLECT, HIRED_NPC (30000 gold, 3000 GP), TEMPORAL_OWNER, MODIFY_GUILD_INTRODUCTION (the
    /// pending introduction, its quotes doubled), 6 (the bless buff), 7, 8 (the dungeon entry) and 9;
    /// null for another kind (asserted).
    /// </summary>
    public string? BuildQuery(int nKind, long nValue, PlayerCharacter? pc)
    {
        int nFortressID = Rec.FortressID;
        int nCharID = unchecked((int)(pc?.CharID ?? 0));
        string text;
        switch (nKind)
        {
            case SiegeQueryJob.KindTaxRatio:
                text = string.Create(CultureInfo.InvariantCulture, $"{{?=CALL _UpdateSiegeFortressTaxRatio({nFortressID},{unchecked((short)nValue)})}}");
                break;
            case SiegeQueryJob.KindTaxAccumulate:
                text = string.Create(CultureInfo.InvariantCulture, $"UPDATE _SiegeFortress SET Tax = {nValue} WHERE FortressID = {nFortressID}");
                break;
            case SiegeQueryJob.KindTaxCollect:
                text = string.Create(CultureInfo.InvariantCulture, $"{{?=CALL _SiegeFortressTaxCollect({nFortressID},{nCharID},{nValue})}}");
                break;
            case SiegeQueryJob.KindHiredNpc:
                text = string.Create(CultureInfo.InvariantCulture, $"{{?=CALL _SiegeFortressHireNPC({nCharID},{nFortressID},{unchecked((byte)nValue)},{30000},{3000})}}");
                break;
            case SiegeQueryJob.KindTemporalOwner:
                text = string.Create(CultureInfo.InvariantCulture, $"UPDATE _SiegeFortress SET TempGuildID = {unchecked((int)(uint)nValue)} WHERE FortressID = {nFortressID}");
                break;
            case SiegeQueryJob.KindModifyIntroduction:
                text = string.Create(CultureInfo.InvariantCulture,
                    $"UPDATE _SiegeFortress SET Introduction = '{PendingIntroduction.Replace("'", "''", StringComparison.Ordinal)}' WHERE FortressID = {nFortressID} AND GuildID = {Rec.GuildID}");
                break;
            case SiegeQueryJob.Kind6:
                text = string.Create(CultureInfo.InvariantCulture, $"{{?=CALL _SiegeFortressEngageBlessBuff({nFortressID},{unchecked((int)(uint)nValue)},{nCharID})}}");
                break;
            case SiegeQueryJob.Kind7:
                text = string.Create(CultureInfo.InvariantCulture,
                    $"UPDATE _SiegeFortress SET CreatedDungeonCount = {Rec.CreatedDungeonCount}, CreatedDungeonTime = GETDATE() WHERE FortressID = {nFortressID}");
                break;
            case SiegeQueryJob.Kind8:
                text = string.Create(CultureInfo.InvariantCulture, $"{{?=CALL _SiegeFortressEntryDungeon({nFortressID},{nCharID})}}");
                break;
            case SiegeQueryJob.Kind9:
                text = string.Create(CultureInfo.InvariantCulture, $"UPDATE _SiegeFortress SET CreatedDungeonCount = 0 WHERE FortressID = {nFortressID}");
                break;
            default:
                Diagnostics.AssertFail("CSiegeFortress::BuildQuery: kind " + nKind);
                return null;
        }
        return Finish(text);
    }

    /// <summary>sub_61E1D0 (BuildFinished): "{?=CALL _SiegeFortressFinished(%d)}".</summary>
    public string? BuildFinished() => Finish(string.Create(CultureInfo.InvariantCulture, $"{{?=CALL _SiegeFortressFinished({Rec.FortressID})}}"));

    /// <summary>sub_61E280 (BuildTempFinished): "{?=CALL _SiegeFortressTempFinished(%d)}".</summary>
    public string? BuildTempFinished() => Finish(string.Create(CultureInfo.InvariantCulture, $"{{?=CALL _SiegeFortressTempFinished({Rec.FortressID})}}"));

    // -- the posts ---------------------------------------------------------------------------------

    /// <summary>
    /// CSiegeFortress::InitAndPostJob: Init (a failure logs the text, or asserts without one, and
    /// gives the job back), then the post to the overlap task 1 (a failed post asserts for the
    /// asserting posts). True when it is posted.
    /// </summary>
    private bool InitAndPost(Game game, object? subject, PlayerCharacter? pc, int nKind, long nValue, string? initLog, bool bAsserting)
    {
        SiegeQueryJob job = SiegeQueryJob.Create(Manager, game);
        if (!job.Init(subject, pc, nKind, FortressID, nValue, 0))
        {
            if (initLog != null)
                Diagnostics.Log(LogFlags.Fatal, initLog);
            job.ReturnToPool();
            if (initLog == null)
                Diagnostics.AssertFail("CSiegeFortress::InitAndPostJob: init " + nKind);
            return false;
        }
        if (!Manager.PostQuery(job))
        {
            if (bAsserting)
                Diagnostics.AssertFail("CSiegeFortress::InitAndPostJob: post " + nKind);
            return false;
        }
        return true;
    }

    /// <summary>Initialize (0x621220, PostTaxRatio): QUERY_SIEGE_TAX_RATIO of the player.</summary>
    public bool PostTaxRatio(Game game, PlayerCharacter pc, short nTaxRatio) =>
        InitAndPost(game, this, pc, SiegeQueryJob.KindTaxRatio, nTaxRatio,
            "Initialize(): Failed To Initialize AQ_Siege::QUERY_SIEGE_TAX_RATIO", false);

    /// <summary>Initialize_2 (0x6212B0, PostTaxAccumulate): QUERY_SIEGE_TAX_ACCUMULATE of the record's Tax.</summary>
    public bool PostTaxAccumulate(Game game) =>
        InitAndPost(game, this, null, SiegeQueryJob.KindTaxAccumulate, Rec.Tax,
            "Initialize(): Failed To Initialize AQ_Siege::QUERY_SIEGE_TAX_ACCUMULATE", false);

    /// <summary>
    /// Initialize_3 (0x621350, PostTaxCollect): QUERY_SIEGE_TAX_COLLECT of the amount, then "Before
    /// QUERY_SIEGE_TAX_COLLECT, UpdateTaxCollect:: CurrentTax = %I64d, OffsetTax = %I64d".
    /// </summary>
    public bool PostTaxCollect(Game game, PlayerCharacter pc, long nOffsetTax)
    {
        if (!InitAndPost(game, this, pc, SiegeQueryJob.KindTaxCollect, nOffsetTax,
                "Initialize(): Failed To Initialize AQ_Siege::QUERY_SIEGE_TAX_COLLECT", false))
            return false;
        Diagnostics.Log(LogFlags.FatalToFile, $"Before QUERY_SIEGE_TAX_COLLECT, UpdateTaxCollect:: CurrentTax = {Rec.Tax}, OffsetTax = {nOffsetTax}");
        return true;
    }

    /// <summary>Initialize_4 (0x621420, PostHiredNPC): QUERY_SIEGE_HIRED_NPC of the new bits.</summary>
    public bool PostHiredNPC(Game game, PlayerCharacter pc, byte byHired) =>
        InitAndPost(game, this, pc, SiegeQueryJob.KindHiredNpc, byHired,
            "Initialize(): Failed To Initialize AQ_Siege::QUERY_SIEGE_HIRED_NPC", false);

    /// <summary>Initialize_5 (0x6214B0, PostTemporalOwner): QUERY_SIEGE_TEMPORAL_OWNER; posted, the guild becomes the TempGuildID.</summary>
    public bool PostTemporalOwner(Game game, uint dwTempGuildID)
    {
        if (!InitAndPost(game, this, null, SiegeQueryJob.KindTemporalOwner, dwTempGuildID,
                "Initialize(): Failed To Initialize AQ_Siege::QUERY_SIEGE_TEMPORAL_OWNER", false))
            return false;
        Rec.TempGuildID = unchecked((int)dwTempGuildID);
        return true;
    }

    /// <summary>
    /// Initialize_6 (0x621550, PostModifyIntroduction): the same text as the pending one is done;
    /// else the text becomes the pending introduction and QUERY_SIEGE_MODIFY_GUILD_INTRODUCTION is
    /// posted (a rejected post asserts and the old text comes back).
    /// </summary>
    public bool PostModifyIntroduction(Game game, PlayerCharacter? pc, string text)
    {
        if (string.Equals(text, PendingIntroduction, StringComparison.Ordinal))
            return true;
        string previous = PendingIntroduction;
        PendingIntroduction = text;
        if (!InitAndPost(game, this, pc, SiegeQueryJob.KindModifyIntroduction, 0,
                "Initialize(): Failed To Initialize AQ_Siege::QUERY_SIEGE_MODIFY_GUILD_INTRODUCTION", true))
        {
            PendingIntroduction = previous;
            return false;
        }
        return true;
    }

    /// <summary>sub_621750 (PostQuery9): CreatedDungeonCount 0, then QUERY_SIEGE_9 (asserting).</summary>
    public bool PostQuery9(Game game)
    {
        if (Record == null)
        {
            Diagnostics.AssertFail("CSiegeFortress::PostQuery9: no record");
            return false;
        }
        if (Record.CreatedDungeonCount != 0)
            Record.CreatedDungeonCount = 0;
        return InitAndPost(game, this, null, SiegeQueryJob.Kind9, 0, null, true);
    }

    /// <summary>
    /// Initialize_7 (0x621820, PostRequestAdd): a request record of the table 0x28 (FortressID,
    /// GuildID, RequestType) and QUERY_SIEGE_REQUEST_ADD with it ("Initialize(): Failed To
    /// Initialize AQ_Siege::QUERY_SIEGE_REQUEST_ADD"); the record goes back when it is not posted.
    /// </summary>
    public bool PostRequestAdd(Game game, uint dwGuildID, PlayerCharacter pc, byte byRequestType)
    {
        InstanceSiegeFortressRequest? request = Manager.Store.CreateRecord<InstanceSiegeFortressRequest>(ShardTableSlot.SiegeFortressRequest);
        if (request == null)
        {
            Diagnostics.AssertFail("CSiegeFortress::PostRequestAdd: no record");
            return false;
        }
        request.FortressID = Rec.FortressID;
        request.GuildID = unchecked((int)dwGuildID);
        request.RequestType = byRequestType;
        SiegeQueryJob job = SiegeQueryJob.Create(Manager, game);
        if (job.Init(request, pc, SiegeQueryJob.KindRequestAdd, FortressID, byRequestType, 0))
        {
            if (Manager.PostQuery(job))
                return true;
        }
        else
        {
            Diagnostics.Log(LogFlags.Fatal, "Initialize(): Failed To Initialize AQ_Siege::QUERY_SIEGE_REQUEST_ADD");
            job.ReturnToPool();
        }
        Manager.Store.FreeRecord(ShardTableSlot.SiegeFortressRequest, request);
        return false;
    }

    /// <summary>Initialize_8 (0x6219D0, PostRequestRemove): QUERY_SIEGE_REQUEST_REMOVE of the guild's request; false without one.</summary>
    public bool PostRequestRemove(Game game, uint dwGuildID, PlayerCharacter? pc)
    {
        if (FindRequest(dwGuildID) is not { } request)
            return false;
        SiegeQueryJob job = SiegeQueryJob.Create(Manager, game);
        if (!job.Init(request, pc, SiegeQueryJob.KindRequestRemove, FortressID, 0, 0))
        {
            Diagnostics.Log(LogFlags.Fatal, "Initialize(): Failed To Initialize AQ_Siege::QUERY_SIEGE_REQUEST_REMOVE");
            job.ReturnToPool();
            return false;
        }
        return Manager.PostQuery(job);
    }

    /// <summary>
    /// Initialize_24 (PostSiegeFinished): QUERY_SIEGE_TEMP_FINISHED, or the final
    /// QUERY_SIEGE_FINISHED (a fortress without a temporal owner, or whose temporal owner is the
    /// owner, saves its structures first: "Failed to Update All Siege Struct!!! FortressID : %d"),
    /// each with the GuildID as its value.
    /// </summary>
    public bool PostSiegeFinished(Game game, bool bFinal)
    {
        SiegeQueryJob job = SiegeQueryJob.Create(Manager, game);
        bool bInit;
        if (!bFinal)
        {
            bInit = job.Init(this, null, SiegeQueryJob.KindTempFinished, FortressID, GuildID, 0);
            if (!bInit)
                Diagnostics.Log(LogFlags.Fatal, "Initialize(): Failed To Initialize AQ_Siege::QUERY_SIEGE_TEMP_FINISHED");
        }
        else
        {
            uint dwTempGuildID = TempGuildID;
            if ((dwTempGuildID == 0 || dwTempGuildID == GuildID) && UpdateAllStructs() == 0)
            {
                Diagnostics.Log(LogFlags.FatalToFile, $"Failed to Update All Siege Struct!!! FortressID : {Rec.FortressID}");
                job.ReturnToPool();
                return false;
            }
            bInit = job.Init(this, null, SiegeQueryJob.KindFinished, FortressID, GuildID, 0);
            if (!bInit)
                Diagnostics.Log(LogFlags.Fatal, "Initialize(): Failed To Initialize AQ_Siege::QUERY_SIEGE_FINISHED");
        }
        if (bInit)
            return Manager.PostQuery(job);
        job.ReturnToPool();
        return false;
    }

    // -- the answers -------------------------------------------------------------------------------

    /// <summary>CSiegeFortress::OnQueryDone: the success or the failure of the job.</summary>
    public void OnQueryDone(Game game, SiegeQueryJob job, bool bSucceeded)
    {
        if (bSucceeded)
            OnQuerySucceeded(game, job);
        else
            OnQueryFailed(game, job);
    }

    // SiegeQuery_SendResult: {kind, result, WORD value} to the player.
    private static void SendResult(PlayerCharacter pc, byte byKind, byte byResult, ushort wValue)
    {
        if (pc.AllocClientMsg(MsgSiegeAnswer) is not { } msg)
            return;
        msg.WriteByte(byKind);
        msg.WriteByte(byResult);
        msg.WriteUInt16(wValue);
        pc.SendClientMsg(msg);
    }

    // SiegeQuery_SendFailure: {kind, 2, WORD 2} to the player of the job; nothing without one.
    private static void SendFailure(SiegeQueryJob job, byte byKind)
    {
        if (job.GetPlayer() is { } pc)
            SendResult(pc, byKind, 2, 2);
    }

    // SiegeQuery_SendRequestToShard: {kind, FortressID, GuildID, RequestType} to the shard manager.
    private static void SendRequestToShard(Game game, InstanceSiegeFortressRequest request, byte byKind, uint dwFortressID)
    {
        Msg msg = new(MsgSiegeNotify);
        msg.WriteByte(byKind);
        msg.WriteUInt32(dwFortressID);
        msg.WriteUInt32(unchecked((uint)request.GuildID));
        msg.WriteByte(request.RequestType);
        game.ShardManagerSender(msg);
    }

    /// <summary>
    /// sub_623280 (OnQuerySucceeded). TAX_RATIO: the ratio, {1, 1, WORD ratio} to the player, 0x385F
    /// {7, FortressID, WORD ratio} to the shard manager, char log 0xE7 "Before Tax:[%d], After
    /// Tax:[%d]". TAX_COLLECT: the tax goes down, is saved (flag 1) and logged ("After
    /// QUERY_SIEGE_TAX_COLLECT :: CurrentTax = %I64d"), the player gets the gold (reason 0x10) and
    /// {2, 1, QWORD amount}, char log 0xE8. HIRED_NPC: the bits, the guild's 3000 GP (reason 2; a
    /// refusal ends the answer), the player's 30000 gold (reason 0x12), {4, 1, bits}, 0x385F {18,
    /// FortressID, bits} to the player's guild in the fortress world, char log 0xE9 of the changed
    /// bits. MODIFY_GUILD_INTRODUCTION: 0x385F {26, FortressID, CharID, text} to the shard manager.
    /// 7: CreatedDungeonTime now. REQUEST_ADD: the request joins the fortress, the player pays the
    /// RequestFee of type 0 (reason 5) and gets {7, 1, FortressID, type}, 0x385F {12, ...} to the
    /// shard manager, fortress log 9. REQUEST_REMOVE: {8, 1, FortressID, type}, 0x385F {13, ...},
    /// fortress log 16, the request goes. The finished kinds: <see cref="OnSiegeFinishQueryDone"/>.
    /// </summary>
    /// <remarks>
    /// Not ported yet (noted): 6 the bless buff and 8 the dungeon entry (their posts are not ported
    /// either), the item forge, object, structure, battle record and stone state kinds. The
    /// HIRED_NPC notice goes to the guild members in layer 1 of the fortress world
    /// (CGameWorldMgr::Sub5F8740, SendToLayerGuild).
    /// </remarks>
    private void OnQuerySucceeded(Game game, SiegeQueryJob job)
    {
        switch (job.Kind)
        {
            case SiegeQueryJob.KindTaxRatio:
            {
                ushort wRatio = unchecked((ushort)job.Value);
                ushort wBefore = TaxRatio;
                Rec.TaxRatio = unchecked((short)wRatio);
                uint dwCharID = 0;
                if (job.GetPlayer() is { } pc)
                {
                    SendResult(pc, 1, 1, wRatio);
                    dwCharID = pc.CharID;
                }
                Msg msg = new(MsgSiegeNotify);
                msg.WriteByte(NotifyTaxRatio);
                msg.WriteUInt32(FortressID);
                msg.WriteUInt16(wRatio);
                game.ShardManagerSender(msg);
                game.Services.Log.LogCharByID($"Before Tax:[{unchecked((short)wBefore)}], After Tax:[{unchecked((short)wRatio)}]", dwCharID, 0xE7, 0, 0);
                return;
            }
            case SiegeQueryJob.KindTaxCollect:
            {
                long nAmount = job.Value;
                AddTaxIncome(-nAmount);
                Save(game, 1);
                Diagnostics.Log(LogFlags.FatalToFile, $"After QUERY_SIEGE_TAX_COLLECT :: CurrentTax = {Tax}");
                uint dwCharID = 0;
                if (job.GetPlayer() is { } pc)
                {
                    pc.OffsetGold(game.Services.Log, nAmount, 0x10, 1, 0);
                    if (pc.AllocClientMsg(MsgSiegeAnswer) is { } msg)
                    {
                        msg.WriteByte(2);
                        msg.WriteByte(1);
                        msg.WriteUInt64(unchecked((ulong)nAmount));
                        pc.SendClientMsg(msg);
                    }
                    dwCharID = pc.CharID;
                }
                game.Services.Log.LogCharByID(nAmount.ToString(CultureInfo.InvariantCulture), dwCharID, 0xE8, 0, 0);
                return;
            }
            case SiegeQueryJob.KindHiredNpc:
            {
                byte byHired = unchecked((byte)job.Value);
                byte byOld = NPCHired;
                Rec.NPCHired = byHired;
                if (game.Guilds.SendGatheredSPChange(2, GuildID, job.JID, -3000) != 1)
                    break;
                uint dwCharID = 0;
                if (job.GetPlayer() is { } pc)
                {
                    pc.OffsetGold(game.Services.Log, -30000, 0x12, 1, 0);
                    if (pc.AllocClientMsg(MsgSiegeAnswer) is { } msg)
                    {
                        msg.WriteByte(4);
                        msg.WriteByte(1);
                        msg.WriteByte(byHired);
                        pc.SendClientMsg(msg);
                    }
                    dwCharID = pc.CharID;
                    Msg notice = new(MsgSiegeNotify);
                    notice.WriteByte(NotifyNpcHired);
                    notice.WriteUInt32(FortressID);
                    notice.WriteByte(NPCHired);
                    SendToFortressGuild(game, pc.GuildID, notice);
                }
                game.Services.Log.LogCharByID(null, dwCharID, 0xE9, unchecked((uint)(byOld ^ byHired)), 0);
                return;
            }
            case SiegeQueryJob.KindModifyIntroduction:
            {
                Msg msg = new(MsgSiegeNotify);
                msg.WriteByte(NotifyIntroduction);
                msg.WriteUInt32(FortressID);
                msg.WriteUInt32(job.CharID);
                msg.WriteString(PendingIntroduction);
                game.ShardManagerSender(msg);
                return;
            }
            case SiegeQueryJob.Kind6:
            case SiegeQueryJob.Kind8:
                Manager.NoteDungeonAndBless();
                return;
            case SiegeQueryJob.Kind7:
                if (Record == null)
                    break;
                Record.CreatedDungeonTime = DBTimestamp.FromDateTime(game.LocalNow());
                return;
            case SiegeQueryJob.KindRequestAdd:
            {
                if (job.Subject is not InstanceSiegeFortressRequest request)
                {
                    Diagnostics.AssertFail("CSiegeFortress::OnQuerySucceeded: no request");
                    return;
                }
                _requests.TryAdd(unchecked((uint)request.GuildID), request);
                uint dwCharID = 0;
                string guildName = string.Empty;
                if (job.GetPlayer() is { } pc)
                {
                    if (unchecked((byte)job.Value) == 0)
                        pc.OffsetGold(game.Services.Log, -(long)unchecked((uint)(GetRef(game.Services.RefData)?.RequestFee ?? 0)), 5, 1, 0);
                    SendRequestAnswer(pc, 7, request);
                    dwCharID = pc.CharID;
                    guildName = pc.Guild?.Name ?? string.Empty;
                }
                SendRequestToShard(game, request, NotifyGuildRequest, FortressID);
                game.Services.Log.LogSiegeFortress(FortressID, guildName, 9, dwCharID, request.RequestType, 0);
                return;
            }
            case SiegeQueryJob.KindRequestRemove:
            {
                if (job.Subject is not InstanceSiegeFortressRequest request)
                {
                    Diagnostics.AssertFail("CSiegeFortress::OnQuerySucceeded: no request");
                    return;
                }
                uint dwCharID = 0;
                string guildName = string.Empty;
                if (job.GetPlayer() is { } pc)
                {
                    SendRequestAnswer(pc, 8, request);
                    dwCharID = pc.CharID;
                    guildName = pc.Guild?.Name ?? string.Empty;
                }
                SendRequestToShard(game, request, NotifyRequestRemoved, FortressID);
                game.Services.Log.LogSiegeFortress(FortressID, guildName, 16, dwCharID, request.RequestType, 0);
                uint dwGuildID = unchecked((uint)request.GuildID);
                _requests.Remove(dwGuildID);
                Manager.Store.FreeRecord(ShardTableSlot.SiegeFortressRequest, request);
                return;
            }
            case SiegeQueryJob.KindTempFinished:
            case SiegeQueryJob.KindFinished:
                OnSiegeFinishQueryDone(game, job);
                return;
            case SiegeQueryJob.KindTaxAccumulate:
            case SiegeQueryJob.KindTemporalOwner:
            case SiegeQueryJob.Kind9:
                return;
            default:
                if (job.Kind is >= 12 and <= 28)
                {
                    NoteForgeAndObjects();
                    return;
                }
                break;
        }
        Diagnostics.AssertFail("CSiegeFortress::OnQuerySucceeded: kind " + job.Kind);
    }

    // {kind, 1, FortressID, RequestType} of REQUEST_ADD / REQUEST_REMOVE to the player.
    private void SendRequestAnswer(PlayerCharacter pc, byte byKind, InstanceSiegeFortressRequest request)
    {
        if (pc.AllocClientMsg(MsgSiegeAnswer) is not { } msg)
            return;
        msg.WriteByte(byKind);
        msg.WriteByte(1);
        msg.WriteUInt32(FortressID);
        msg.WriteByte(request.RequestType);
        pc.SendClientMsg(msg);
    }

    /// <summary>
    /// CSiegeFortress::CallWorldSlot34 (sub_61D190, CGameWorldMgr::Sub5F8740): the message to the
    /// members of the guild in layer 1 of the fortress's world (SendToLayerGuild).
    /// </summary>
    public int SendToFortressGuild(Game game, uint dwGuildID, Msg msg)
    {
        if (WorldID == 0xFFFF)
            Diagnostics.AssertFail("CSiegeFortress::CallWorldSlot34: world 0xFFFF");
        if (GetWorld(game) is not { } world)
        {
            Diagnostics.AssertFail("CGameWorldMgr::Sub5F8740: no world " + WorldID);
            return 0;
        }
        return world.SendToLayerGuild(game, 1, dwGuildID, msg);
    }

    /// <summary>
    /// sub_626180 (OnQueryFailed): TAX_RATIO {1, 2, WORD 2}; TAX_ACCUMULATE "SIEGE_FORTRESS_TAX_ACCUMULATE:
    /// FAILED TO UPDATE TAX ACCUMULAT: FortressID: %d"; TAX_COLLECT / HIRED_NPC "AQ_Siege::... Failed,
    /// ret: %d" and {2 / 4, 2, WORD 2}; TEMPORAL_OWNER "AQ_Siege::QUERY_SIEGE_TEMPORAL_OWNER Failed!
    /// FortressID: %d, TemporalOwnerGuildID: %d" and TempGuildID 0; MODIFY_GUILD_INTRODUCTION the
    /// pending text cleared and {26, 2, WORD 2} (asserted); 6 {28, ...}, 8 {31, ...}, 9 {29, ...}
    /// (asserted); 7 "AQ_Siege[%d] Failed. FortressID[%d]" (asserted); REQUEST_ADD the record goes
    /// back, "AQ_Siege::QUERY_SIEGE_REQUEST_ADD Failed, ret: %d" and {7, 2, WORD 2}; REQUEST_REMOVE
    /// {8, 2, WORD 2}; the finished kinds nothing.
    /// </summary>
    private void OnQueryFailed(Game game, SiegeQueryJob job)
    {
        switch (job.Kind)
        {
            case SiegeQueryJob.KindTaxRatio:
                SendFailure(job, 1);
                return;
            case SiegeQueryJob.KindTaxAccumulate:
                Diagnostics.Log(LogFlags.FatalToFile, $"SIEGE_FORTRESS_TAX_ACCUMULATE: FAILED TO UPDATE TAX ACCUMULAT: FortressID: {Rec.FortressID}");
                return;
            case SiegeQueryJob.KindTaxCollect:
                Diagnostics.Log(LogFlags.Warning, $"AQ_Siege::QUERY_SIEGE_TAX_COLLECT Failed, ret: {job.Result}");
                SendFailure(job, 2);
                return;
            case SiegeQueryJob.KindHiredNpc:
                Diagnostics.Log(LogFlags.Warning, $"AQ_Siege::QUERY_SIEGE_HIRED_NPC Failed, ret: {job.Result}");
                SendFailure(job, 4);
                return;
            case SiegeQueryJob.KindTemporalOwner:
                Diagnostics.Log(LogFlags.Fatal, $"AQ_Siege::QUERY_SIEGE_TEMPORAL_OWNER Failed! FortressID: {Rec.FortressID}, TemporalOwnerGuildID: {unchecked((int)(uint)job.Value)}");
                Rec.TempGuildID = 0;
                return;
            case SiegeQueryJob.KindModifyIntroduction:
                PendingIntroduction = string.Empty;
                SendFailure(job, 26);
                Diagnostics.AssertFail("AQ_Siege::QUERY_SIEGE_MODIFY_GUILD_INTRODUCTION failed");
                return;
            case SiegeQueryJob.Kind6:
                SendFailure(job, 28);
                Diagnostics.AssertFail("AQ_Siege::QUERY_SIEGE_6 failed");
                return;
            case SiegeQueryJob.Kind7:
                Diagnostics.Log(LogFlags.FatalToFile, $"AQ_Siege[{7}] Failed. FortressID[{Rec.FortressID}]");
                Diagnostics.AssertFail("AQ_Siege::QUERY_SIEGE_7 failed");
                return;
            case SiegeQueryJob.Kind8:
                SendFailure(job, 31);
                Diagnostics.AssertFail("AQ_Siege::QUERY_SIEGE_8 failed");
                return;
            case SiegeQueryJob.Kind9:
                SendFailure(job, 29);
                Diagnostics.AssertFail("AQ_Siege::QUERY_SIEGE_9 failed");
                return;
            case SiegeQueryJob.KindRequestAdd:
                if (job.Subject is InstanceSiegeFortressRequest request)
                    Manager.Store.FreeRecord(ShardTableSlot.SiegeFortressRequest, request);
                else
                    Diagnostics.AssertFail("AQ_Siege::QUERY_SIEGE_REQUEST_ADD: no request");
                Diagnostics.Log(LogFlags.Warning, $"AQ_Siege::QUERY_SIEGE_REQUEST_ADD Failed, ret: {job.Result}");
                SendFailure(job, 7);
                return;
            case SiegeQueryJob.KindRequestRemove:
                SendFailure(job, 8);
                return;
            case SiegeQueryJob.KindTempFinished:
            case SiegeQueryJob.KindFinished:
                return;
            default:
                if (job.Kind is >= 12 and <= 28)
                {
                    NoteForgeAndObjects();
                    return;
                }
                Diagnostics.AssertFail("CSiegeFortress::OnQueryFailed: kind " + job.Kind);
                return;
        }
    }

    /// <summary>
    /// CSiegeFortress::OnSiegeFinishQueryDone: the stone states go. FINISHED: a temporal owner
    /// becomes the owner (another guild than the owner loses the item forges: result 2, else 1;
    /// fortress log 3 with the temporal owner's name, NPCHired 0, GuildID, TempGuildID 0); without
    /// one the owner is logged with 1; 0x385F {8, FortressID, 2, GuildID, the job's value}.
    /// TEMP_FINISHED: fortress log 4 of the temporal owner, NPCHired 0, {8, FortressID, 1,
    /// TempGuildID, the value}, the introduction reset (PostModifyIntroduction "") and QUERY_SIEGE_9.
    /// The notice goes to the shard manager.
    /// </summary>
    /// <remarks>
    /// Not ported yet (noted): the objects and structures that die and are loaded and spawned again
    /// (LoadObjects / LoadStructs / SpawnObjects), the rewards of the owner guild (GiveRewards) and
    /// the structure info of the fortress world (CGameWorldMgr::Sub5F8890, slot 37).
    /// </remarks>
    private void OnSiegeFinishQueryDone(Game game, SiegeQueryJob job)
    {
        NoteObjects();
        ClearStoneStates(Manager.Store);
        uint dwValue = unchecked((uint)job.Value);
        Msg msg = new(MsgSiegeNotify);
        if (job.Kind == SiegeQueryJob.KindFinished)
        {
            Guild? guild;
            if (TempGuildID != 0)
            {
                uint byResult = 1;
                if (GuildID != TempGuildID)
                {
                    ClearItemForges(Manager.Store);
                    byResult = 2;
                }
                guild = game.Guilds.FindGuild(TempGuildID);
                game.Services.Log.LogSiegeFortress(FortressID, guild?.Name ?? string.Empty, 3, 0, byResult, 0);
                Rec.NPCHired = 0;
                Rec.GuildID = unchecked((int)TempGuildID);
                Rec.TempGuildID = 0;
            }
            else
            {
                guild = game.Guilds.FindGuild(GuildID);
                game.Services.Log.LogSiegeFortress(FortressID, guild?.Name ?? string.Empty, 3, 0, 1, 0);
            }
            msg.WriteByte(NotifyOwnerGuild);
            msg.WriteUInt32(FortressID);
            msg.WriteByte(2);
            msg.WriteUInt32(GuildID);
            msg.WriteUInt32(dwValue);
            if (guild != null && Interlocked.Exchange(ref s_nRewardsNoted, 1) == 0)
                Diagnostics.Log(LogFlags.Notify, "Not ported yet: the rewards of the fortress's owner guild (CSiegeFortress::GiveRewards)");
        }
        else
        {
            Guild? guild = game.Guilds.FindGuild(TempGuildID);
            game.Services.Log.LogSiegeFortress(FortressID, guild?.Name ?? string.Empty, 4, 0, 1, 0);
            Rec.NPCHired = 0;
            msg.WriteByte(NotifyOwnerGuild);
            msg.WriteUInt32(FortressID);
            msg.WriteByte(1);
            msg.WriteUInt32(TempGuildID);
            msg.WriteUInt32(dwValue);
            PostModifyIntroduction(game, null, string.Empty);
            PostQuery9(game);
        }
        game.ShardManagerSender(msg);
        if (Interlocked.Exchange(ref s_nStructInfoNoted, 1) == 0)
            Diagnostics.Log(LogFlags.Notify, "Not ported yet: the structure info of the fortress world after a siege end (CGameWorldMgr::Sub5F8890, CGameWorld_Siege slot 37)");
    }

    // The query kinds of the item forges, objects, structures, battle records and stone states.
    private static void NoteForgeAndObjects()
    {
        if (Interlocked.Exchange(ref s_nForgeNoted, 1) == 0)
            Diagnostics.Log(LogFlags.Notify, "Not ported yet: the answers of the item forge, object, structure, battle record and stone state queries (AQ_Siege kinds 12 .. 28)");
    }
}
