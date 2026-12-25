using JmxVsro.GameServer.Items;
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

    /// <summary>The links of the skill levels (built on first use from the reference data).</summary>
    public SkillLevels SkillLevels => _skillLevels ??= new SkillLevels(_services.RefData);
    private SkillLevels? _skillLevels;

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
    /// </remarks>
    public PlayerCharacter? CreatePlayer(uint dwJID, CharacterData data)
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
        PlayerLoadContext context = new(_services.RefData, SkillLevels, _services.Config.PCSpeedRatio, LocalNow(), _services.GMLevels);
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
    /// The party rejoin of modes 2 / 3, the passive skills, the character stats, the body mode, the
    /// guild, the harmony skills of a GM, the equipment check of OnEnteredWorld and the character log
    /// come with the subsystems that own them (PLAN.md).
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

        player.PartyMatchingID = entry.PartyMatchingID;
        byte byFlag = entry.GetEnterFlag();
        if (!player.EnterWorld(wWorldID, wLayerID, place, place, fEntry, byFlag))
        {
            ushort wRegion = place.Region.Value;
            Diagnostics.Log(LogFlags.FatalToFile, FormattableString.Invariant(
                $"CGame::EnterWorld() => CGObj::EnterWorld() Failed!!!\t{name}\t[JID:{player.JID}, CharID:{player.CharID}][rid: 0x{wRegion:x}(x:{wRegion & 0xFF}, y:{wRegion >> 8})][worldid : {wWorldID}, pos: {place.Position.X:F3}, {place.Position.Y:F3}, {place.Position.Z:F3}]"));
            return false;
        }
        if (!ActivatePlayer(player))
        {
            Diagnostics.Log(LogFlags.Fatal, $"CGame::EnterWorld() -> ActivatePC() Failed!! [JID: {entry.Info.JID}]");
            return false;
        }

        _playersByCharID.TryAdd(player.CharID, player);
        _playersByJID.TryAdd(entry.Info.JID, player);
        _objects.TryAdd(player.GameID, player);
        _playersByName.TryAdd(name, player);
        if (player.IsGM)
            _gameMasters.TryAdd(player.GameID, player);
        entry.Player = null;
        return true;
    }

    /// <summary>
    /// CGObjPC::OnTownGuardCreated (0x4E3B60): the player is in the world for its client and its
    /// command source in the dispatcher. 0 (asserted) without a command source.
    /// </summary>
    private bool ActivatePlayer(PlayerCharacter player)
    {
        if (player.CommandSource is not { } source)
        {
            Diagnostics.AssertFail("CGObjPC::OnTownGuardCreated: no command source");
            return false;
        }
        player.WorldState = PlayerWorldState.InWorld;
        Commands.Add(source);
        return true;
    }

    /// <summary>
    /// sub_417090 (CGame::RemoveObject): the object leaves the world and lets its game ID go; a
    /// player's command source is destroyed with it (~CGObjPC). The removal event comes with the
    /// event handlers.
    /// </summary>
    public void RemoveObject(GameObject obj)
    {
        uint dwGameID = obj.GameID;
        if (obj is PlayerCharacter player)
            player.DetachCommandSource()?.Destroy(Commands);
        obj.Release(ObjectIds);
        if (dwGameID > 0)
            _objects.Remove(dwGameID);
    }

    /// <summary>
    /// The player asks to leave the game (life state 3, CGObjPC::Disconnect): it is taken out of the
    /// game with the next frame (<see cref="UpdateObjects"/>). Only a player in the world (state 1)
    /// leaves; its state becomes 2 / 3 / 5 by the reason and its command source unregisters.
    /// </summary>
    /// <remarks>
    /// The place a player logs in again, the inventory checks, the battle arena, the open market and
    /// the members (party, guild, training camp, trade, stall, COS) come with their subsystems.
    /// </remarks>
    public void DisconnectPlayer(PlayerCharacter player, byte byReason)
    {
        if (player.WorldState != PlayerWorldState.InWorld)
            return;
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
        // CGameWorldMgr::OnPCLeave: the player leaves the users of its world layer.
        player.World?.OnPlayerLeave(player, player.LayerID);
        player.LeaveWorld();
        _playersByCharID.Remove(player.CharID);
        _playersByJID.Remove(dwJID);
        _objects.Remove(player.GameID);
        _gameMasters.Remove(player.GameID);
        _playersByName.Remove(player.Name);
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
}
