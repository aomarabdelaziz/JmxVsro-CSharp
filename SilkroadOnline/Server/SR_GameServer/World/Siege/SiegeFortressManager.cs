using System.Globalization;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;
using JmxVsro.NavMesh.Zones;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;
using JmxVsro.ServerCommon.Shard;

namespace JmxVsro.GameServer.World.Siege;

/// <summary>
/// CSiegeFortressMgr (SiegeFortressMgr.cpp, g_SiegeFortressMgr 0xD158C8): the fortresses of the
/// shard by FortressID (+04), the flag +10 (the fortresses of this server are ready for the running
/// siege) and +3C (1 by the ctor; 0 while the war period of the shard runs). The siege state lives
/// in the main process's shard information.
/// </summary>
/// <remarks>
/// The manager keeps the game (as the training camps do). Deviations: the fortress of a siege
/// world is bound by <see cref="BindWorlds"/> right after the worlds are made (the original does it
/// in CGameWorldMgr::Initialize); a game without its main process (tests) keeps its own shard information.
/// Not ported yet (noted once): the siege quests (the vector +14 of the 7 quest types and the
/// maps +24 / +30; Phase 8).
/// </remarks>
public sealed partial class SiegeFortressManager
{
    private static int s_nQuestNoted;

    private readonly Game _game;
    private readonly SortedDictionary<uint, SiegeFortress> _fortresses = [];
    private readonly ShardInfo _localShardInfo = new();
    private uint _dw10;

    /// <summary>The manager of the game; its store is the shard DB's.</summary>
    public SiegeFortressManager(Game game)
    {
        _game = game;
        Store = new ShardSiegeStore(game.Services.Db);
        QueryPoster = PostToOverlapTask;
    }

    /// <summary>The game of the manager (the siege rules of the world context controller have no game).</summary>
    internal Game Game => _game;

    /// <summary>The shard DB of the fortresses (tests replace it before <see cref="Initialize"/>).</summary>
    public ISiegeStore Store { get; set; }

    /// <summary>
    /// CMainProcess::PostJobToTask (job, m_apOverlapTask[1]) of the siege queries; false when it is
    /// not posted. Tests run the job by hand.
    /// </summary>
    public Func<SiegeQueryJob, bool> QueryPoster { get; set; }

    /// <summary>g_pSelfBody-&gt;wID: the server body of this game server (tests set it).</summary>
    public Func<ushort>? SelfBodyProvider { get; set; }

    /// <summary>+3C m_dw3C: 1 by the ctor and at the siege end; 0 from the war period's begin (kind 1).</summary>
    public uint Dw3C { get; private set; } = 1;
    /// <summary>+10 m_dw10: the fortresses of this server are ready for the running siege.</summary>
    public uint Dw10 => _dw10;

    /// <summary>The fortresses by FortressID (m_mapFortress).</summary>
    public IReadOnlyDictionary<uint, SiegeFortress> Fortresses => _fortresses;

    /// <summary>CMainProcess::m_ShardInfo: the shard information (the siege state); a game without its main process keeps its own.</summary>
    public ShardInfo ShardInfo => _game.Services.HasMain ? _game.Services.Main.ShardInfo : _localShardInfo;

    /// <summary>sub_62EB50 (IsSiegeRunning): bSiegeRunning == 1.</summary>
    public bool IsSiegeRunning => ShardInfo.SiegeRunning == 1;
    /// <summary>sub_62EB80 (IsRequestPeriod): bRequestPeriod == 1.</summary>
    public bool IsRequestPeriod => ShardInfo.RequestPeriod == 1;
    /// <summary>sub_62EBB0 (IsTaxPeriod): bTaxPeriod == 1.</summary>
    public bool IsTaxPeriod => ShardInfo.TaxPeriod == 1;

    /// <summary>g_pSelfBody-&gt;wID of the fortress test IsOnThisServer.</summary>
    public ushort SelfBodyID(Game game) => SelfBodyProvider?.Invoke() ?? ServerArch.SelfBody?.Id ?? 0;

    private bool PostToOverlapTask(SiegeQueryJob job)
    {
        GameServices services = _game.Services;
        if (!services.HasMain)
            return false;
        ProcessTask? task = services.Main.OverlapTasks[1];
        if (task == null)
        {
            Diagnostics.AssertFail("CSiegeFortressMgr: no overlap task 1");
            return false;
        }
        return services.Main.PostJobToTask(job, task);
    }

    /// <summary>
    /// The post of a siege query: OnPost marks its player, then <see cref="QueryPoster"/>; a job that
    /// is not posted lets the player go and goes back to its pool.
    /// </summary>
    /// <remarks>The original's job framework runs OnPost / OnUnpost itself; the port calls them around the post.</remarks>
    public bool PostQuery(SiegeQueryJob job)
    {
        job.OnPost();
        if (QueryPoster(job))
            return true;
        job.OnUnpost();
        job.ReturnToPool();
        return false;
    }

    // -- set-up --------------------------------------------------------------------------------------

    /// <summary>
    /// CSiegeFortressMgr::vf01 (Initialize): the fortresses (<see cref="LoadFortresses"/>), then
    /// the quest maps (AddSlot14). The fortress log jobs go to the fifth overlap task.
    /// </summary>
    public bool Initialize()
    {
        if (!LoadFortresses())
            return false;
        Note(ref s_nQuestNoted, "the siege quests of the fortresses (CSiegeFortressMgr::AddSlot14 and the quest kill / damage maps, GetSiegeQuestType, OnQuestKill)");
        GameServices services = _game.Services;
        if (services.HasMain && services.Log.SiegeFortressPoster == null)
        {
            GameMainProcess main = services.Main;
            services.Log.SiegeFortressPoster = job => main.OverlapTasks[4] is { } task && main.PostJobToTask(job, task);
        }
        return true;
    }

    /// <summary>
    /// sub_62E680 (LoadFortresses): every record of the table 0x25 (SelectAll, connection 6)
    /// becomes a fortress by FortressID ("Can't find Siege Fortress Instance Table", "Failed to
    /// Load Siege Fortress Instance Table"; a fortress whose SetRecord fails logs "Failed to
    /// Create Siege Fortress Instance" and the records from it on go back); then the sub records of
    /// each (sub_62EAD0 LoadFortressData; a failed Load asserts and fails).
    /// </summary>
    public bool LoadFortresses()
    {
        if (!Store.HasTable(ShardTableSlot.SiegeFortress))
        {
            Diagnostics.Log(LogFlags.Fatal, "Can't find Siege Fortress Instance Table");
            return false;
        }
        List<InstanceSiegeFortress> records = [];
        if (!Store.SelectAll(ShardTableSlot.SiegeFortress, records))
        {
            Diagnostics.Log(LogFlags.Fatal, "Failed to Load Siege Fortress Instance Table");
            return false;
        }
        for (int i = 0; i < records.Count; ++i)
        {
            SiegeFortress fortress = new(this);
            if (!fortress.SetRecord(_game, records[i]))
            {
                Diagnostics.Log(LogFlags.Fatal, "Failed to Create Siege Fortress Instance");
                for (; i < records.Count; ++i)
                    Store.FreeRecord(ShardTableSlot.SiegeFortress, records[i]);
                return false;
            }
            _fortresses.TryAdd(fortress.FortressID, fortress);
        }
        foreach (SiegeFortress fortress in _fortresses.Values)
        {
            if (!fortress.Load(Store))
            {
                Diagnostics.AssertFail("CSiegeFortressMgr::LoadFortressData: " + fortress.FortressID);
                return false;
            }
        }
        return true;
    }

    /// <summary>
    /// The fortress part of CGameWorldMgr::Initialize (EventArg.cpp): a world whose config group
    /// names a fortress (REF_SIEGE_FORTRESS, CReferenceData::FindFortressID, the case ignored) and an
    /// association server (REF_REGION_BIND_ASSOC_SERVER) gets the fortress (an unknown one asserts),
    /// the fortress its world and server, the world its timers reset. The siege controllers of the
    /// worlds learn the manager (their slots have no game).
    /// </summary>
    public void BindWorlds()
    {
        ReferenceData refData = _game.Services.RefData;
        foreach (GameWorld world in _game.Worlds.Worlds.Values)
        {
            if (world.Controller is Controllers.SiegeWorldContextController controller)
                controller.Siege = this;
            string group = world.Ref.ConfigGroupCodeName128;
            uint dwFortressID = 0;
            int nAssocServer = 0;
            if (refData.GetGameWorldParamString("REF_SIEGE_FORTRESS", group) is { } fortressName)
                dwFortressID = FindFortressID(refData, fortressName);
            if (refData.GetGameWorldParamString("REF_REGION_BIND_ASSOC_SERVER", group) is { } assoc)
                nAssocServer = refData.FindAssocServerByAreaName(assoc);
            if (dwFortressID == 0 || nAssocServer == 0)
                continue;
            if (FindFortress(dwFortressID) is not { } fortress || world is not SiegeGameWorld siege)
            {
                Diagnostics.AssertFail("CGameWorldMgr::Initialize: fortress " + dwFortressID);
                continue;
            }
            siege.SetFortress(fortress);
            fortress.SetWorldAndServer(world.ID, unchecked((uint)nAssocServer));
            siege.ResetTimers(_game.TickCount);
        }
    }

    /// <summary>CReferenceData::FindFortressID (GObj.cpp): the FortressID of the code name (the case ignored), 0 without one.</summary>
    public static uint FindFortressID(ReferenceData refData, string codeName)
    {
        foreach (RefSiegeFortress row in refData.SiegeFortresses)
        {
            if (string.Equals(row.CodeName128, codeName, StringComparison.OrdinalIgnoreCase))
                return unchecked((uint)row.FortressID);
        }
        return 0;
    }

    /// <summary>
    /// sub_62E980 (OnGameWorldsCreated): with the siege running and +10 still 0, every fortress of
    /// this server is ready (OnSiegeServerReady) and +10 becomes 1; with no siege running every
    /// fortress of this server with a temporal owner ends its siege (ApplySiegeFinished).
    /// </summary>
    public void OnGameWorldsCreated()
    {
        byte bySiege = ShardInfo.SiegeRunning;
        if (bySiege == 1 && _dw10 == 0)
        {
            foreach (SiegeFortress fortress in _fortresses.Values)
            {
                if (fortress.IsOnThisServer(_game))
                    fortress.OnSiegeServerReady(_game);
            }
            _dw10 = 1;
            SetMemberCC(true);
            return;
        }
        if (bySiege != 0)
            return;
        foreach (SiegeFortress fortress in _fortresses.Values)
        {
            if (!fortress.IsOnThisServer(_game))
                continue;
            if (fortress.TempGuildID != 0)
                fortress.ApplySiegeFinished(_game);
        }
        SetMemberCC(false);
    }

    /// <summary>
    /// IRegionManager::SetMemberCC: the zone callback of the moves without an object is
    /// <see cref="OnZoneEvent"/> while a siege runs, none otherwise.
    /// </summary>
    private void SetMemberCC(bool bSiege) =>
        _game.Map.Navigation.NoObjectZoneCallback = bSiege ? OnZoneEvent : null;

    /// <summary>
    /// sub_62E640 (OnZoneEvent, the SetMemberCC callback): a zone of flag 1 (+0x2C, the flag
    /// CMap::Initialize gives every event zone object) answers CGame::IsRef0D0FortressFree with the
    /// zone's ID (+0x04): 1 (the move collides) for a spot entry of kind 3 (Params[0], +0x3C) whose
    /// structure (by the spot ID) is not active; else 0.
    /// </summary>
    private uint OnZoneEvent(NavZone zone, int nEnter)
    {
        if (zone.Flag != 1)
            return 0;
        return IsRef0D0FortressFree(zone.ZoneId) ? 1u : 0u;
    }

    /// <summary>
    /// CGame::IsRef0D0FortressFree (sub_418170): a spot entry of kind 3 (Params[0]) whose structure
    /// is not active (<see cref="HasActiveStruct"/> with the spot ID).
    /// </summary>
    public bool IsRef0D0FortressFree(uint dwRefID)
    {
        if (_game.Services.RefData.EventZones.GetValueOrDefault(dwRefID) is not { } spot || spot.Params[0] != 3)
            return false;
        return !HasActiveStruct(spot.ID);
    }

    // -- lookups -------------------------------------------------------------------------------------

    /// <summary>sub_456E20 (FindFortress): the fortress of the ID, null without one.</summary>
    public SiegeFortress? FindFortress(uint dwFortressID) => _fortresses.GetValueOrDefault(dwFortressID);

    /// <summary>sub_5C32D0 (FindFortressOfGuild): the first fortress whose holder (TempGuildID, else GuildID) is the guild.</summary>
    public SiegeFortress? FindFortressOfGuild(uint dwGuildID)
    {
        foreach (SiegeFortress fortress in _fortresses.Values)
        {
            if (fortress.HolderGuildID == dwGuildID)
                return fortress;
        }
        return null;
    }

    /// <summary>sub_5C3380 (FindRequestOfGuild): the guild's request at the first fortress that has one.</summary>
    public InstanceSiegeFortressRequest? FindRequestOfGuild(uint dwGuildID)
    {
        foreach (SiegeFortress fortress in _fortresses.Values)
        {
            if (fortress.FindRequest(dwGuildID) is { } request)
                return request;
        }
        return null;
    }

    /// <summary>CGuild::HasFortress (sub_5C5730): a fortress is held by the guild.</summary>
    public bool HasFortress(uint dwGuildID) => FindFortressOfGuild(dwGuildID) != null;

    /// <summary>
    /// CGuild::IsInSiege (sub_5C5760): while a siege runs, the guild holds a fortress or has a
    /// request at one.
    /// </summary>
    public bool IsInSiege(uint dwGuildID)
    {
        if (!IsSiegeRunning)
            return false;
        if (HasFortress(dwGuildID))
            return true;
        return FindRequestOfGuild(dwGuildID) != null;
    }

    /// <summary>sub_635470: false when a fortress has the guild in its siege (IsSiegeGuild).</summary>
    public bool Sub635470(uint dwGuildID)
    {
        foreach (SiegeFortress fortress in _fortresses.Values)
        {
            if (fortress.IsSiegeGuild(dwGuildID))
                return false;
        }
        return true;
    }

    /// <summary>PC_PassesSiegeGuild (GObjPC_MsgHandler.cpp): no running siege, or <see cref="Sub635470"/> of the guild.</summary>
    public bool PassesSiegeGuild(uint dwGuildID) => !IsSiegeRunning || Sub635470(dwGuildID);

    /// <summary>sub_635370: the fortress's CheckGuildMember; false without the fortress.</summary>
    public bool Sub635370(uint dwID, out ushort wResult, PlayerCharacter pc)
    {
        wResult = 0;
        return FindFortress(dwID) is { } fortress && fortress.CheckGuildMember(pc, out wResult);
    }

    /// <summary>sub_6353C0: the fortress's TestNPCHired of the kind; false without the fortress.</summary>
    public bool Sub6353C0(uint dwFortressID, int nKind) =>
        FindFortress(dwFortressID) is { } fortress && fortress.TestNPCHired(unchecked((byte)nKind)) != 0;

    /// <summary>sub_6353F0: the guild (not 0) is the fortress's owner guild.</summary>
    public bool Sub6353F0(uint dwFortressID, uint dwGuildID)
    {
        if (dwGuildID == 0)
            return false;
        return FindFortress(dwFortressID)?.GetOwnerGuild(_game) is { } guild && guild.GetID() == dwGuildID;
    }

    /// <summary>sub_635440: the guild (not 0) belongs to the alliance of the fortress's owner.</summary>
    public bool Sub635440(uint dwFortressID, uint dwGuildID) =>
        dwGuildID != 0 && FindFortress(dwFortressID) is { } fortress && fortress.IsAllianceGuild(_game, dwGuildID);

    /// <summary>sub_635340 (CanPassGate): the fortress's CheckAdmission; false without the fortress.</summary>
    public bool CanPassGate(uint dwFortressID, PlayerCharacter pc, out ushort wError)
    {
        wError = 0;
        return FindFortress(dwFortressID) is { } fortress && fortress.CheckAdmission(_game, pc, out wError);
    }

    /// <summary>
    /// CGameWorldMgr::OnLoginInSiegeWorld (sub_5F8920): the FortressID of a siege world (slot 32),
    /// 0 for another world.
    /// </summary>
    public uint FortressIDOfWorld(ushort wWorldID) =>
        _game.Worlds.FindWorld(wWorldID) is SiegeGameWorld siege ? siege.FortressID : 0;

    /// <summary>
    /// g_pRegionManager-&gt;CanSee(own place, target place, 1) of the siege attack rules: the target
    /// is in sight of the character (the controller slots have no game).
    /// </summary>
    /// <remarks>Deviation: the navigation's CanSee has no flag argument (the original passes 1).</remarks>
    public bool CanSee(CharacterObject chr, CharacterObject target)
    {
        NavPlace own = chr.Place;
        return _game.Map.Navigation.CanSee(ref own, in target.Place);
    }

    /// <summary>
    /// sub_635290: the death of a player killed by a player in the fortress
    /// (<see cref="SiegeFortress.OnBattleDeath"/>); nothing without the fortress.
    /// </summary>
    /// <remarks>The original casts both to CGObjPC unchecked; its caller passes players only, the port tests it.</remarks>
    public void Sub635290(uint dwFortressID, CharacterObject attacker, CharacterObject chr)
    {
        if (FindFortress(dwFortressID) is { } fortress && chr is PlayerCharacter victim && attacker is PlayerCharacter killer)
            fortress.OnBattleDeath(_game, victim, killer);
    }

    /// <summary>
    /// CSiegeFortressMgr::WriteGuildInfo: BYTE 0, BYTE count, each fortress's guild info, BYTE flags (1
    /// the siege runs, 2 the request period, 4 the tax period), DWORD the FortressID of the guild.
    /// </summary>
    public void WriteGuildInfo(Msg msg, uint dwGuildID)
    {
        uint dwCollected = 0;
        msg.WriteByte(0);
        msg.WriteByte(unchecked((byte)_fortresses.Count));
        foreach (SiegeFortress fortress in _fortresses.Values)
            fortress.WriteGuildInfo(_game, msg, dwGuildID, ref dwCollected);
        uint dwFlags = IsSiegeRunning ? 1u : 0u;
        if (IsRequestPeriod)
            dwFlags |= 2;
        if (IsTaxPeriod)
            dwFlags |= 4;
        msg.WriteByte(unchecked((byte)dwFlags));
        msg.WriteUInt32(dwCollected);
    }

    /// <summary>NoOp_11 (0x62ED40, Broadcast): CGameWorldMgr::Broadcast of the message (consumed).</summary>
    public void Broadcast(Game game, Msg msg) => game.Worlds.Broadcast(game.Map.Multicast, msg);

    /// <summary>sub_631FB0 (SetIntroduction): the fortress's introduction (an unknown fortress asserts).</summary>
    public void SetIntroduction(uint dwID, string text)
    {
        if (FindFortress(dwID) is { } fortress)
            fortress.SetIntroduction(text);
        else
            Diagnostics.AssertFail("CSiegeFortressMgr::SetIntroduction: " + dwID);
    }

    /// <summary>sub_631FE0 (SetIntroductionPermission): IntroductionModificationPermission of the record (asserted without fortress or record).</summary>
    public void SetIntroductionPermission(uint dwID, byte byValue)
    {
        if (FindFortress(dwID) is not { } fortress || fortress.Record is not { } record)
        {
            Diagnostics.AssertFail("CSiegeFortressMgr::SetIntroductionPermission: " + dwID);
            return;
        }
        record.IntroductionModificationPermission = byValue;
    }

    /// <summary>
    /// sub_6351F0 (OnServerClosed): every fortress of this server saves its tax
    /// (PostTaxAccumulate) and logs "At Shutdown Server, Save Siege data :: CurrentTax = %I64d".
    /// </summary>
    public void OnServerClosed()
    {
        foreach (SiegeFortress fortress in _fortresses.Values)
        {
            if (!fortress.IsOnThisServer(_game))
                continue;
            fortress.PostTaxAccumulate(_game);
            Diagnostics.Log(LogFlags.FatalToFile, $"At Shutdown Server, Save Siege data :: CurrentTax = {fortress.Tax}");
        }
    }

    /// <summary>
    /// SiegeFortressRequest::BuildAdd (sub_626BD0): "{?=CALL _SiegeFortressRequestSiege(%d,%d,%d,%d)}"
    /// (CharID, FortressID, type, the fortress's RequestFee for type 0 else 0).
    /// </summary>
    public string? BuildRequestAdd(InstanceSiegeFortressRequest request, uint dwCharID)
    {
        int nFee = 0;
        if (request.RequestType == 0)
            nFee = FindFortress(unchecked((uint)request.FortressID))?.GetRef(_game.Services.RefData)?.RequestFee ?? 0;
        return string.Create(CultureInfo.InvariantCulture,
            $"{{?=CALL _SiegeFortressRequestSiege({unchecked((int)dwCharID)},{request.FortressID},{request.RequestType},{nFee})}}");
    }

    /// <summary>DB_Delete_SiegeFortressRequest (0x627DE0): "DELETE _SiegeFortressRequest WHERE FortressID = %d AND GuildID = %d".</summary>
    public static string BuildRequestRemove(InstanceSiegeFortressRequest request) =>
        string.Create(CultureInfo.InvariantCulture, $"DELETE _SiegeFortressRequest WHERE FortressID = {request.FortressID} AND GuildID = {request.GuildID}");

    // -- notes ---------------------------------------------------------------------------------------


    private static void Note(ref int nNoted, string text)
    {
        if (Interlocked.Exchange(ref nNoted, 1) == 0)
            Diagnostics.Log(LogFlags.Notify, "Not ported yet: " + text);
    }
}
