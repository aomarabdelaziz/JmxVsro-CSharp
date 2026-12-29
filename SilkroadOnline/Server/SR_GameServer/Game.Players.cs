using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Logging;
using JmxVsro.GameServer.Login;
using JmxVsro.GameServer.Net;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Skills;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.GameServer;

/// <summary>The objects of the game and its players (CGame m_mapObject, m_mapPCByJID, ...).</summary>
public sealed partial class Game
{
    private readonly Dictionary<uint, GameObject> _objects = [];
    private readonly Dictionary<uint, PlayerCharacter> _playersByJID = [];
    private readonly Dictionary<uint, PlayerCharacter> _playersByCharID = [];
    private readonly Dictionary<string, PlayerCharacter> _playersByName = new(StringComparer.Ordinal);
    private readonly Dictionary<string, PlayerCharacter> _playersByName2 = new(StringComparer.Ordinal);   // m_mapPCByName2
    private readonly Dictionary<uint, PlayerCharacter> _gameMasters = [];   // m_map22A8, by game ID
    private readonly List<PlayerCharacter> _removedPlayers = [];

    /// <summary>The game IDs (CGObjFactory's allocator, GObjIDAllocator).</summary>
    public GameObjectIds ObjectIds { get; } = new();
    /// <summary>The command sources of the players (CCmdDispatcher).</summary>
    public CommandDispatcher Commands { get; } = new();
    /// <summary>The objects in the world by game ID.</summary>
    public int ObjectCount => _objects.Count;
    /// <summary>The players in the world.</summary>
    public int PlayerCount => _playersByJID.Count;
    /// <summary>The players in the world (the GUI lists them).</summary>
    public IReadOnlyCollection<PlayerCharacter> Players => _playersByJID.Values;

    /// <summary>CGame::FindObject: the object of the game ID, null without one.</summary>
    public GameObject? FindObject(uint dwGameID) => _objects.GetValueOrDefault(dwGameID);
    /// <summary>CGame::FindPCByJID: the player of the account in the world, null without one.</summary>
    public PlayerCharacter? FindPlayerByJID(uint dwJID) => _playersByJID.GetValueOrDefault(dwJID);
    /// <summary>The player of the character ID in the world (m_mapPCByCharID).</summary>
    public PlayerCharacter? FindPlayerByCharID(uint dwCharID) => _playersByCharID.GetValueOrDefault(dwCharID);
    /// <summary>The player of the character name in the world (m_mapPCByName; case sensitive as std::string).</summary>
    public PlayerCharacter? FindPlayerByName(string name) => _playersByName.GetValueOrDefault(name);
    /// <summary>The player of the second name, the nickname (m_mapPCByName2, CGObjPC::GetName2), in the world.</summary>
    public PlayerCharacter? FindPlayerByName2(string name) => _playersByName2.GetValueOrDefault(name);

    /// <summary>Tests: the player is found by its name without the lobby's EnterWorld.</summary>
    internal void IndexPlayerName(PlayerCharacter player) => _playersByName.TryAdd(player.Name, player);

    /// <summary>Tests: the player in the JID index (as CGame::EnterWorld adds it).</summary>
    internal void IndexPlayerJID(PlayerCharacter player) => _playersByJID.TryAdd(player.JID, player);

    /// <summary>Tests: the player becomes findable by its CharID as CGame::EnterWorld makes it.</summary>
    internal void IndexPlayerCharID(PlayerCharacter player) => _playersByCharID.TryAdd(player.CharID, player);

    /// <summary>The links of the skill levels (built on first use from the reference data).</summary>
    public SkillLevels SkillLevels => _skillLevels ??= new SkillLevels(_services.RefData);

    private SkillTable? _skillTable;

    /// <summary>
    /// The skill system's data (sub_5893E0 SkillSystem_Initialize: the parsed parameters, the links,
    /// the basic attacks), made at start-up (or when first used).
    /// </summary>
    public SkillTable Skills => _skillTable ??= SkillTable.Build(_services.RefData);
    /// <summary>CFormulae (g_pFormulae): the combat and experience formulas.</summary>
    public Formulae Formulae => _formulae ??= new Formulae(_services.RefData);
    private Formulae? _formulae;
    /// <summary>The skill engine: the casts, the actions and their checks (CGCharSkillBlock's behaviour).</summary>
    public SkillEngine SkillEngine => _skillEngine ??= new SkillEngine(this);
    private SkillEngine? _skillEngine;
    private SkillLevels? _skillLevels;

    /// <summary>Tests: the level links are built again after reference skills were added.</summary>
    internal void ResetSkillLevelsForTests() => _skillLevels = null;

    /// <summary>CManager_D6A9B0: the package item flags of the shard manager.</summary>
    public PackageFlags PackageFlags { get; } = new();

    /// <summary>
    /// g_PCDataBuffer (0xC66A00): the buffer the character data of a player is written to before it is
    /// sent in parts. One buffer serves the game loop (the original reserves 10 000 000 bytes; 1 MiB
    /// is far more than a character's data).
    /// </summary>
    public ByteStream PlayerDataBuffer { get; } = new(1 << 20);

    /// <summary>
    /// CGObjFactory::CreateNPC (0x00010001) for a character record: a game ID, the reference object
    /// of the record, the world of the record on layer 1 and the place of the record, then the
    /// player takes the character data (<see cref="PlayerCharacter.Load"/>). Null when the reference
    /// object is unknown or the load fails. The character is not yet an object of the game; that
    /// happens when it enters the world.
    /// </summary>
    /// <remarks>
    /// The original keeps the game ID of a player whose Initialize failed taken; the port gives it back.
    /// <paramref name="moveState"/> is the 0x7802 packet of the lobby entry after the login data
    /// (<see cref="PlayerCharacter.ReadMoveState"/>).
    /// </remarks>
    public PlayerCharacter? CreatePlayer(uint dwJID, CharacterData data, Msg? moveState = null)
    {
        InstancePC record = data.Record ?? throw new ArgumentException("character data without a record", nameof(data));
        if (_services.RefData.FindRefObj(record.RefObjID) is not { } refObj)
        {
            Diagnostics.Log(LogFlags.Warning, $"CreatePC:: unknown RefObjID {record.RefObjID} [JID: {dwJID}, CharID: {record.CharID}]");
            return null;
        }
        PlayerCharacter player = new(dwJID, record);
        player.Initialize(Map, ObjectIds.Allocate(), refObj, player.RecordWorldID, PlayerCharacter.EnterLayer);
        player.Place = player.RecordPlace;
        PlayerLoadContext context = new(_services.RefData, SkillLevels, _services.Config.PCSpeedRatio, LocalNow(), _services.GMLevels, Skills, this, moveState);
        if (!player.Load(data, context))
        {
            ObjectIds.Release(player.GameID);
            return null;
        }
        return player;
    }

    /// <summary>
    /// CGame::EnterWorld (0x417240): the player of the lobby entry enters the world. It must be in none
    /// of the maps yet (the integrity counter: by name 1, by JID 2, by game ID 4). The world is the
    /// record's on layer 1 when the player can return to its world, the player's own otherwise. Then
    /// the player is in the maps of the game, in the dispatcher (CGObjPC::OnTownGuardCreated) and no
    /// longer belongs to the entry.
    /// </summary>
    /// <remarks>
    /// The party rejoin of modes 2 / 3, the harmony skills of a GM and OnEnteredWorld (the two-handed
    /// weapon taken off a shield, the loaded COS, the enter-world event) come with the subsystems
    /// that own them (PLAN.md). The character log of the entry (operation 9) is written.
    /// </remarks>
    public bool EnterWorld(LobbyEntry entry)
    {
        PlayerCharacter player = entry.Player ?? throw new InvalidOperationException("CGame::EnterWorld without a player");
        string name = player.Name;

        int nIntegrity = 0;
        if (!_playersByName.ContainsKey(name))
            nIntegrity = 1;
        if (!_playersByJID.ContainsKey(entry.Info.JID))
            nIntegrity += 2;
        if (!_objects.ContainsKey(player.GameID))
            nIntegrity += 4;
        if (nIntegrity != 7)
        {
            Diagnostics.Log(LogFlags.Fatal, $"CGame::EnterWorld() failed! (incorrect integrity counter[expected: 0x07, but: 0x{nIntegrity:x}]) [JID: {entry.Info.JID}]");
            Diagnostics.AssertFail("CGame::EnterWorld: integrity");
            return false;
        }

        float fEntry = player.PrepareWorldEntry();
        var place = player.Place;
        ushort wWorldID = player.WorldID;
        ushort wLayerID = player.LayerID;
        if (Worlds.CanReturnTo(player.WorldID))
        {
            wWorldID = player.RecordWorldID;
            wLayerID = PlayerCharacter.EnterLayer;
        }

        if (entry.Mode is LoginMode.Move or LoginMode.MoveDirect)
            Parties.RejoinParty(entry.PartyID, player);
        player.PartyMatchingID = entry.PartyMatchingID;
        byte byFlag = entry.GetEnterFlag();
        if (!player.EnterWorld(wWorldID, wLayerID, place, place, fEntry, byFlag))
        {
            ushort wRegion = place.Region.Value;
            Diagnostics.Log(LogFlags.FatalToFile, FormattableString.Invariant(
                $"CGame::EnterWorld() => CGObj::EnterWorld() Failed!!!\t{name}\t[JID:{player.JID}, CharID:{player.CharID}][rid: 0x{wRegion:x}(x:{wRegion & 0xFF}, y:{wRegion >> 8})][worldid : {wWorldID}, pos: {place.Position.X:F3}, {place.Position.Y:F3}, {place.Position.Z:F3}]"));
            return false;
        }
        // CGObjChar::EnterWorld: the place the region saw the player at.
        player.SaveLastPlace();
        if (!ActivatePlayer(player))
        {
            Diagnostics.Log(LogFlags.Fatal, $"CGame::EnterWorld() -> ActivatePC() Failed!! [JID: {entry.Info.JID}]");
            return false;
        }

        _playersByCharID.TryAdd(player.CharID, player);
        _playersByJID.TryAdd(entry.Info.JID, player);
        _objects.TryAdd(player.GameID, player);
        _playersByName.TryAdd(name, player);
        if (player.NickName.Length > 0)
            _playersByName2.TryAdd(player.NickName, player);
        if (player.IsGM)
            _gameMasters.TryAdd(player.GameID, player);
        // CGObjPC::OnEnteredWorld: the loaded COS are spawned (CGObjPC_COSManager::SpawnLoaded).
        player.CosMgr.SpawnLoaded(this);
        // The enter event 23 of kind 1 {player}, then the quest event 30 (RaiseEvent2).
        player.FireObjectEvent(Events.GameEvents.KindNotify, Events.GameEvents.EnterGame);
        player.RaiseEvent2(30, 0, null);
        entry.Player = null;
        player.Inventory.UpdateLogger = _services.Log.LogStorageUpdate;
        _services.Log.LogChar(null, player, CharLogOperation.EnterWorld, 0, 0);
        return true;
    }

    /// <summary>
    /// CGObjPC::OnTownGuardCreated (slot 391, 0x4DF9E0): the player is in the world for its client
    /// and its command source in the dispatcher; then the safe trade state of a trader (0x34D5,
    /// mask 0x51) and the association icon (0x34E1). 0 (asserted) without a command source.
    /// </summary>
    /// <remarks>
    /// First the passive skills are engaged (EngagePassiveSkills) and, once the command source is
    /// registered, the character stats sent. Then the body mode (a GM invisible, others untouchable
    /// for the world's entry time), the guild (EnterGuild) and the training camp, sends the
    /// siege fortress notices (<see cref="PlayerCharacter.SendFortressNoticesOnEnter"/>) and queries the silk (<see cref="SilkSelectJob"/>). The timed
    /// jobs start after it, then the safe trade state and the AP icon are sent.
    /// </remarks>
    private bool ActivatePlayer(PlayerCharacter player)
    {
        if (player.CommandSource is not { } source)
        {
            Diagnostics.AssertFail("CGObjPC::OnTownGuardCreated: no command source");
            return false;
        }
        SkillEngine.EngagePassiveSkills(player);
        player.WorldState = PlayerWorldState.InWorld;
        Commands.Add(source);
        player.SendCharStats();
        // A GM enters invisible (body mode 4); everyone else untouchable for the world's entry
        // time (6 s when the world is not found, asserted).
        if (player.IsGM)
        {
            player.SetBodyMode(4, 0xFF, 0.0f, 0);
        }
        else if (Worlds.FindWorld(player.WorldID) is { } world)
        {
            player.SetBodyMode(2, 0, world.EntryUntouchableTime, 0);
        }
        else
        {
            Diagnostics.AssertFail("CGObjPC::OnTownGuardCreated: no world");
            player.SetBodyMode(2, 0, 6.0f, 0);
        }
        // The guild of the record: the member entry takes the player and the guild data is sent.
        player.EnterGuild(this);
        // The attack rule reads m_ShardInfo.bTeenage as a flag (CGObjPC::CheckAttackableDefault).
        player.TeenageShard = _services.HasMain && _services.Main.ShardInfo.Teenage != 0;
        // The training camp: its data, the leader's honor buffs and the member's exp buffs.
        if (!TrainingCamps.OnPlayerLogin(player))
            return false;
        // The siege fortress notices (0x385F).
        player.SendFortressNoticesOnEnter(this);
        // The silk of the player from the billing pages (AQ_GDBSelector, GObjPC.cpp:2899).
        SilkSelectJob.Post(this, player.JID);
        // The timed jobs start, the recorded cool times go out (0x3077), then the safe trade state and the AP icon (GObjPC.cpp:2911).
        player.TimedJobMgr.Start(this);
        player.CoolTimes.OnEnterWorld(player);
        player.SendTrijobState(0x51, _services.RefData);
        bool bTeenage = _services.HasMain && _services.Main.ShardInfo.Teenage == 1;
        player.NotifyApIconStatus(bTeenage, _services.RefData, Quests);
        return true;
    }

    /// <summary>
    /// sub_417090 (CGame::RemoveObject): the removal event (kind 0, event 1 {object, 0}; fired
    /// without the blocked test), then the object leaves the world and lets its game ID go; a
    /// player's command source is destroyed with it (~CGObjPC).
    /// </summary>
    public void RemoveObject(GameObject obj) => RemoveObject(obj, false);

    private void RemoveObject(GameObject obj, bool bClosing)
    {
        obj.FireEvent(Events.GameEvents.KindBefore, Events.GameEvents.Removed, new Events.GameEventArg().WriteObject(obj).WriteUInt32(0));
        uint dwGameID = obj.GameID;
        if (obj is PlayerCharacter player)
            player.DetachCommandSource()?.Destroy(Commands);
        else if (obj is Items.Ground.GroundItem item)
            RemoveItem(item);
        else if (obj is StructObject structure)
            _structs.Remove(structure);
        else if (obj is SkillObject skillObject)
            ReleaseSkillObject(skillObject);
        obj.Release(ObjectIds, bClosing);
        if (dwGameID > 0)
            _objects.Remove(dwGameID);
    }

    /// <summary>
    /// The end of the logout countdown (CGObjPC::vf415): the shard manager gets 0x7808 {0x300A,
    /// JID} and the player is disconnected (reason 4).
    /// </summary>
    public void FinishLogout(PlayerCharacter player)
    {
        Msg msg = new(Protocol.GameOpcodes.ShardRelay);
        msg.WriteUInt16(Protocol.GameOpcodes.LogoutNotice).WriteUInt32(player.JID);
        ShardManagerSender(msg);
        DisconnectPlayer(player, 4);
    }

    /// <summary>
    /// CGObjPC::BackupData (<paramref name="nMask"/>, 0): the save job of the parts
    /// (<see cref="PlayerCharacter.SaveParts"/>, -1 every part); false when there is no saver or
    /// nothing to save.
    /// </summary>
    public bool BackupPlayer(PlayerCharacter player, int nMask) => _services.Saver?.Backup(player, nMask) ?? false;

    /// <summary>
    /// CGObjPC::Disconnect (sub_4DF050): a player in the world (world state 1, or 4 while its logout
    /// counts down) leaves the game. For reason 4 (a logout or a lost connection) the place to log
    /// in again goes into the record; the members leave (a save of the parts 12, the COS); life
    /// state 3 and the record's dirty bit 6 when it is clean; then the world state becomes 2 / 3 / 5
    /// by the reason and the command source unregisters. The next frame takes the player out of
    /// the game (<see cref="UpdateObjects"/>).
    /// </summary>
    /// <remarks>
    /// The equipment and avatar sets are checked (logged). A logout (reason 4) in a no-scroll world
    /// tells the battle arena (OnMemberEvent 4); the open market search ends; a dead player's record
    /// gets its return point (<see cref="PlayerCharacter.StoreLogoutPlace(Game, byte)"/>).
    /// The COS leave the player (CGObjPC_COSManager::RemoveAll) after the backup. The guild lets the player go (LeaveGuild) before the party is left.
    /// </remarks>
    public void DisconnectPlayer(PlayerCharacter player, byte byReason)
    {
        if (player.WorldState is not (PlayerWorldState.InWorld or PlayerWorldState.LoggingOut))
        {
            Messengers.Logout(player);
            return;
        }
        DateTime now = LocalNow();
        if (!player.CheckEquipsetIntegrity(_services.RefData, now))
            Diagnostics.Log(LogFlags.Fatal, " CheckEquipsetIntegrity is failed!!!");
        if (!player.CheckAvatarsetIntegrity(_services.RefData, now))
            Diagnostics.Log(LogFlags.Fatal, " CheckAvatarsetIntegrity is failed!!!");
        // CGameWorldMgr::Sub5F6C90: a logout from an arena world is the arena's member event 4.
        if (byReason == 4 && IsNoScrollWorld(player.WorldID))
            Worlds.BattleArenas.OnMemberEvent(this, player, 4);
        // The open market: the search ends and the goods are let go. The original clears state
        // byte 6 here whatever it holds, which would turn a stall owner into a visitor before
        // CloseTradeAndStall (its 0x3C15 close then unreachable); the port ends a search only.
        if (player.StallState == Protocol.OpenMarketOpcodes.StateSearch)
            EndOpenMarketSearch(player);
        player.OpenMarket.Clear();
        player.StoreLogoutPlace(this, byReason);
        // LeaveWorldMembers: the party is left (mode 3, 1 for a logout), the trade and the stall
        // close, then BackupData (12, 0) saves the COS of the parts 4 / 8.
        // The guild: the gathered skill points go to the guild and the member entry lets go.
        player.LeaveGuild(this);
        player.LeaveParty(this, (byte)(2 * (byReason != 4 ? 1 : 0) + 1));
        TrainingCamps.OnPlayerLeave(player);
        CloseTradeAndStall(player);
        _services.Saver?.Backup(player, 12);
        // CGObjPC_COSManager::RemoveAll: the COS leave the player.
        player.CosMgr.RemoveAll(this, byReason);
        player.MarkLeaving();
        if (byReason is not (2 or 3 or 4))
            Diagnostics.AssertFail("CGObjPC::Disconnect: reason " + byReason);
        player.WorldState = byReason switch
        {
            2 => PlayerWorldState.Moving,
            3 => PlayerWorldState.MovingDirect,
            _ => PlayerWorldState.LoggedOut,
        };
        Commands.Remove(player.JID);
        if (!_removedPlayers.Contains(player))
            _removedPlayers.Add(player);
        // The end of CGObjPC::Disconnect, also for a player not in the world: CMessengerMgr::Logout.
        Messengers.Logout(player);
    }

    /// <summary>
    /// sub_4177D0 (CGame::OnPCDisconnected): the player leaves the maps of the game (it must have left
    /// the lobby) and the lobby saves its data (<see cref="Lobby.OnPlayerLeftWorld"/>).
    /// </summary>
    public bool OnPlayerDisconnected(PlayerCharacter player)
    {
        uint dwJID = player.JID;
        Lobby? lobby = _services.Lobby;
        if (lobby?.Find(dwJID) != null)
            Diagnostics.AssertFail("CGame::OnPCDisconnected: in the lobby");
        // CGameWorldMgr::OnPCLeave: the player leaves the users of its world layer (a world with
        // event handlers adds its own part).
        if (player.World is JmxVsro.GameServer.World.IWorldEventHooks hooks)
            hooks.OnPlayerLeave(this, player, player.LayerID);
        else
            player.World?.OnPlayerLeave(player, player.LayerID);
        player.LeaveWorld();
        _playersByCharID.Remove(player.CharID);
        _playersByJID.Remove(dwJID);
        _objects.Remove(player.GameID);
        _gameMasters.Remove(player.GameID);
        _playersByName.Remove(player.Name);
        if (player.NickName.Length > 0)
            _playersByName2.Remove(player.NickName);
        return lobby?.OnPlayerLeftWorld(player) ?? false;
    }

    // The players that asked to leave are taken out of the game (the life state 3 checks of
    // UpdateObjects).
    private void RemoveDisconnectedPlayers()
    {
        if (_removedPlayers.Count == 0)
            return;
        PlayerCharacter[] removed = [.. _removedPlayers];
        _removedPlayers.Clear();
        foreach (PlayerCharacter player in removed)
            OnPlayerDisconnected(player);
    }

    // -- the shutdown ---------------------------------------------------------------------------

    /// <summary>
    /// CGame::CollectCharDataQueries (sub_417E10): the save statements of every part of every
    /// player in the world (the original walks the linked characters, the players among them).
    /// </summary>
    private void CollectCharDataQueries(List<string> queries)
    {
        foreach (PlayerCharacter player in _playersByJID.Values)
            player.CollectSaveQueries(queries, PlayerCharacter.SaveParts.All);
    }

    /// <summary>
    /// CGame::RunCharDataQueries (sub_417E80): the statements on connection 0, at once, with a
    /// progress line every hundredth of them (every 100 below 100 statements); an error is logged,
    /// an empty statement asserts. The list is emptied.
    /// </summary>
    internal void RunCharDataQueries(List<string> queries)
    {
        int nCount = queries.Count;
        int nStep = nCount / 100;
        if (nStep == 0)
            nStep = 100;
        Diagnostics.Log(LogFlags.Fatal, $"Start CharactorData Backup! [Query count: {nCount}]");
        int nSinceLog = 0, nPercent = 0, nDone = 0;
        foreach (string sql in queries)
        {
            if (sql.Length != 0)
            {
                int nResult = _services.Queries.Execute(sql);
                if ((nResult & ~1) != 0)
                    Diagnostics.Log(LogFlags.Fatal, $"DB Query Error({nResult}): {sql}");
                ++nDone;
                if (nSinceLog >= nStep)
                {
                    Diagnostics.Log(LogFlags.Fatal, $"Saving CharData [{++nPercent} % progress...]");
                    nSinceLog = 0;
                }
            }
            else
            {
                Diagnostics.AssertFail("CGame::RunCharDataQueries: empty statement");
            }
            ++nSinceLog;
        }
        Diagnostics.Log(LogFlags.Fatal, $"CharData Backup completed!!! [Done/Total ==> {nDone}/{nCount}]");
        queries.Clear();
    }

    /// <summary>
    /// The objects of CGame::Shutdown (sub_4129F0): the save statements of the players are taken,
    /// the players and then every other object are removed (closing: no visibility messages), the
    /// statements run, and the maps of the players are emptied.
    /// </summary>
    private void ShutdownObjects()
    {
        List<string> queries = [];
        CollectCharDataQueries(queries);
        foreach (PlayerCharacter player in _playersByJID.Values.ToArray())
            RemoveObject(player, true);
        while (_objects.Count > 0)
        {
            uint dwGameID = _objects.Keys.First();
            GameObject obj = _objects[dwGameID];
            _objects.Remove(dwGameID);
            RemoveObject(obj, true);
        }
        RunCharDataQueries(queries);
        _playersByCharID.Clear();
        _playersByJID.Clear();
        _playersByName.Clear();
        _playersByName2.Clear();
        _gameMasters.Clear();
        _removedPlayers.Clear();
        _npcs.Clear();
    }
}
