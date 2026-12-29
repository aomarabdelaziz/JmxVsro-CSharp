using System.Numerics;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Params;
using JmxVsro.GameServer.Skills;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.World.Arena;

/// <summary>
/// SBattleArenaNPCData (BattleArena.h, 0x4C bytes): an NPC data record of an arena (the reference
/// data map +0xAA4 under the code name of the arena's game world, CReferenceData::FindAA4ByName).
/// Only the fields the arena code reads are kept.
/// </summary>
public sealed record BattleArenaNpcData(
    string CodeName,        // +00 the monster's code name
    ushort RegionID,        // +1C
    short X,                // +1E
    short Y,                // +20
    short Z,                // +22
    uint Team,              // +24 compared with BattleArenaInfo.Level (m_by30)
    uint Points,            // +28 the points of a kill
    uint Count,             // +2C the monsters spawned at the start
    uint RespawnSeconds,    // +30 the respawn delay of a killed monster
    byte KindFlags,         // +34
    uint Radius);           // +38

/// <summary>
/// CBattleArenaInfo (BattleArenaInfo.cpp; vftable 0xB05898, 0x60 bytes): one arena of the battle
/// arena, the world / layer of a play. The occupy, point and flag arenas derive from it. The
/// arena keeps its members (+04), the team of each JID (+10) and the revivals that wait (+1C).
/// </summary>
/// <remarks>
/// The original reaches the manager and the game through singletons; here the arena keeps its
/// <see cref="Manager"/> and the methods that reach players take the <see cref="Game"/>.
/// </remarks>
public class BattleArenaInfo
{
    /// <summary>The 0x34D2 notices of the arena (MSG_BATTLE_ARENA_NOTIFY).</summary>
    public const ushort MsgNotify = 0x34D2;

    private readonly List<uint> _members = [];                  // +04 m_listMember
    private readonly SortedDictionary<uint, byte> _teams = [];  // +10 m_mapTeamByJID
    private readonly SortedDictionary<uint, uint> _respawns = []; // +1C m_mapRespawnTick
    private readonly float[] _rates = [1f, 1f, 1f];             // +34 m_afRate
    private byte _playTimeCount;                                // +28 m_by28

    /// <summary>sub_661FC0: world 1 / layer 1, the rates 1.0, the ticket drop rate 1.</summary>
    public BattleArenaInfo(BattleArenaManager manager)
    {
        Manager = manager;
    }

    /// <summary>The manager of the arena (the original's g_pBattleArenaManager).</summary>
    public BattleArenaManager Manager { get; }
    /// <summary>+2C m_w2C: the world of the arena (1 after the ctor).</summary>
    public ushort WorldID { get; private set; } = 1;
    /// <summary>+2E m_w2E: the layer of the arena (1 after the ctor).</summary>
    public ushort LayerID { get; private set; } = 1;
    /// <summary>+30 m_by30: the level of the arena (SetTeamAndInitialize; the team of its NPC data).</summary>
    public byte Level { get; private set; }
    /// <summary>+31 m_byKind: the kind (0 random, 1 party, 2 guild, 3 job); the row of the manager's tables.</summary>
    public byte Kind { get; private set; }
    /// <summary>+32 m_by32: the type (0 occupy, 1 point, 2 flag); the column of the manager's tables.</summary>
    public byte Type { get; private set; }
    /// <summary>+40 m_byTicketDropRate (1; BATTLE_ARENA_TICKET_DROP_RATE).</summary>
    public byte TicketDropRate { get; protected set; } = 1;
    /// <summary>+44 m_Rnd: the ticket roll (key 1111).</summary>
    public SkillRoll TicketRoll { get; } = new();
    /// <summary>+54 m_dw54: the play time of the last <see cref="UpdatePlayTime"/>.</summary>
    public uint PlayTime { get; private set; }
    /// <summary>+58 m_dw58.</summary>
    public uint Value58 { get; private set; }
    /// <summary>+5C m_dwPlayStarted: the shard manager knows the play began.</summary>
    public bool IsPlayStarted { get; private set; }
    /// <summary>The DWORD +0x2C (world | layer &lt;&lt; 16), the key of the manager's map.</summary>
    public uint WorldKey => WorldID | (uint)LayerID << 16;
    /// <summary>+04 the members (JIDs).</summary>
    public IReadOnlyList<uint> Members => _members;
    /// <summary>+10 the team of each JID.</summary>
    public IReadOnlyDictionary<uint, byte> Teams => _teams;
    /// <summary>+1C the revival tick of each JID.</summary>
    public IReadOnlyDictionary<uint, uint> Respawns => _respawns;

    /// <summary>GetTickCount on the manager's tick source.</summary>
    protected uint Now => Manager.TickCount;

    /// <summary>Slot 1 (0x66B100): the set-up for a play; nothing here.</summary>
    public virtual void Initialize(Game game)
    {
    }

    /// <summary>Slot 2 (0x66B100): a pending score goes out; nothing here.</summary>
    public virtual void FlushScore(Game game)
    {
    }

    /// <summary>Slot 3 (0x9A7320, "mov al, 2"): the winning team, 2 for a draw.</summary>
    public virtual byte GetWinner() => 2;

    /// <summary>
    /// CBattleArenaInfo::vf04 (0x662A20): unless the manager's m_dw110 is set, every revival whose
    /// tick has passed is erased; a dead player of it goes to town (ReturnToTown 1), gets HP / MP to
    /// the maximum (Recover flags 8, SendVitalChange) and moves to the gate of his team (mode 2;
    /// asserted without a gate).
    /// </summary>
    public virtual void Update(Game game)
    {
        if (Manager.Value110 != 0)
            return;
        foreach (uint dwJID in _respawns.Keys.ToArray())
        {
            if (_respawns[dwJID] > Now)
                continue;
            if (game.FindPlayerByJID(dwJID) is { LifeState: 2 } pc)
            {
                pc.ReturnToTown(game, 1);
                int nHP = (int)pc.GetParam(ParamID.MaxHP);
                int nMP = (int)pc.GetParam(ParamID.MaxMP);
                pc.Recover(nHP, nMP, 8);
                pc.SendVitalChange();
                byte byTeam = GetTeam(dwJID);
                if (GetGatePosition(game, byTeam, out ushort wRegion, out Vector3 pos))
                    game.MovePlayer(pc, WorldID, LayerID, wRegion, pos, 2);
                else
                    Diagnostics.AssertFail("CBattleArenaInfo::Update: no gate");
            }
            _respawns.Remove(dwJID);
        }
    }

    /// <summary>
    /// CBattleArenaInfo::vf05 (0x662C40): event 4 of a player: the JID leaves the members and,
    /// when it has a team, the team map with the char log 239 / 8 (kind &lt;&lt; 16 | type).
    /// </summary>
    public virtual void OnMemberEvent(Game game, GameObject obj, byte byEvent)
    {
        if (byEvent != 4 || obj is not PlayerCharacter pc)
            return;
        uint dwJID = pc.JID;
        RemoveMember(dwJID);
        if (!_teams.Remove(dwJID))
            return;
        game.Services.Log.LogChar(null, pc, 239, 8, (uint)Kind << 16 | Type);
    }

    /// <summary>Slot 6 (0x9371F0, empty here): a player touches an object (the flag arena's slot).</summary>
    public virtual void OnTouch(Game game, PlayerCharacter pc, GameObject obj)
    {
    }

    /// <summary>Slot 7 (0x9371F0, empty here): a player was killed.</summary>
    public virtual void OnPlayerKilled(Game game, CharacterObject victim, CharacterObject killer)
    {
    }

    /// <summary>Slot 8 (0x9371F0, empty here): a monster of the arena was killed.</summary>
    public virtual void OnMonsterKilled(Game game, CharacterObject monster, CharacterObject killer)
    {
    }

    /// <summary>
    /// Slot 9 (0x934DA0, empty here): an object enters (1) or leaves an event zone (the occupy
    /// arena's slot). The caller of the slot is not identified (see <see cref="BattleArenaInfoOccupy"/>).
    /// </summary>
    public virtual void OnZoneEvent(GameObject obj, string zoneCodeName, int nEnter)
    {
    }

    /// <summary>sub_662160: m_dwPlayStarted 1. Returns the arena.</summary>
    public BattleArenaInfo SetPlayStarted()
    {
        IsPlayStarted = true;
        return this;
    }

    /// <summary>sub_662230: the first entry of the JID leaves the members.</summary>
    public void RemoveMember(uint dwJID) => _members.Remove(dwJID);

    /// <summary>sub_6621B0: the JID joins the members; a JID there already asserts.</summary>
    public void AddMember(uint dwJID)
    {
        if (_members.Contains(dwJID))
        {
            Diagnostics.AssertFail("CBattleArenaInfo::AddMember " + dwJID);
            return;
        }
        _members.Add(dwJID);
    }

    /// <summary>sub_662180: the JID's team into the map (nothing when the JID is there).</summary>
    public void AddTeamMember(uint dwJID, byte byTeam) => _teams.TryAdd(dwJID, byTeam);

    /// <summary>sub_662290: the team of the JID, 0xFF without one.</summary>
    public byte GetTeam(uint dwJID) => _teams.TryGetValue(dwJID, out byte byTeam) ? byTeam : (byte)0xFF;

    /// <summary>sub_662830: the rate of the index, 1.0 for an index of 3 or more.</summary>
    public float GetRate(byte byIndex) => byIndex >= 3 ? 1f : _rates[byIndex];

    /// <summary>
    /// CReferenceData::GetParamFloat (sub_4252B0) into a rate: the FLOAT32 parameter of the group
    /// (atof); the rate stays without one.
    /// </summary>
    internal void SetRateFromParam(Game game, string name, string group, int nIndex)
    {
        if (game.RefData.FindGameWorldParam(group, name, "FLOAT32") is { } value)
            _rates[nIndex] = (float)Atof(value);
    }

    /// <summary>The ticket drop rate (BATTLE_ARENA_TICKET_DROP_RATE).</summary>
    internal void SetTicketDropRate(byte byRate) => TicketDropRate = byRate;

    /// <summary>atof: the leading number of the text (leading blanks skipped), 0 without one.</summary>
    internal static double Atof(string text)
    {
        string trimmed = text.TrimStart(' ', '\t', '\n', '\r', '\v', '\f');
        for (int nLength = trimmed.Length; nLength > 0; --nLength)
        {
            if (double.TryParse(trimmed.AsSpan(0, nLength), System.Globalization.NumberStyles.Float,
                                System.Globalization.CultureInfo.InvariantCulture, out double value))
                return value;
        }
        return 0.0;
    }

    /// <summary>sub_6622F0: the kind and the type. Returns the arena.</summary>
    public BattleArenaInfo SetKind(byte byKind, byte byType)
    {
        Kind = byKind;
        Type = byType;
        return this;
    }

    /// <summary>sub_662300: the world and the layer. Returns the arena.</summary>
    public BattleArenaInfo SetWorld(ushort wWorldID, ushort wLayerID)
    {
        WorldID = wWorldID;
        LayerID = wLayerID;
        return this;
    }

    /// <summary>sub_662150: the DWORD +0x58. Returns the arena.</summary>
    public BattleArenaInfo Set58(uint dwValue)
    {
        Value58 = dwValue;
        return this;
    }

    /// <summary>sub_6627E0: the level (asserted above 6), then slot 1 (<see cref="Initialize"/>).</summary>
    public void SetTeamAndInitialize(Game game, byte byValue)
    {
        if (byValue > 6)
            Diagnostics.AssertFail("CBattleArenaInfo::SetTeamAndInitialize " + byValue);
        Level = byValue;
        Initialize(game);
    }

    /// <summary>sub_662770: a player's JID leaves the revivals.</summary>
    public void EraseRespawnTick(GameObject obj)
    {
        if (obj is PlayerCharacter pc)
            _respawns.Remove(pc.JID);
    }

    /// <summary>
    /// sub_662320: the reference of the arena's game world (CGameWorldMgr::FindWorld); null with
    /// the log "Failed to find GameWorld in Battle Arena %d!!" without the world.
    /// </summary>
    public RefGameWorld? GetGameWorldRef()
    {
        if (Manager.Worlds.FindWorld(WorldID) is { } world)
            return world.Ref;
        Diagnostics.Log(LogFlags.Fatal, $"Failed to find GameWorld in Battle Arena {WorldID}!!");
        return null;
    }

    /// <summary>
    /// sub_662380: the teleport the parameter REF_TELEPORT_BATTLE_ARENA_A_GATE (team 0) / _B_GATE
    /// (team 1) of the world's config group names: its region, and its position spread on x / z by
    /// up to the area radius ((rand() / 32767 * 2 - 1) * radius). False with a log line for no world,
    /// another team, no teleport row or a teleport without a region.
    /// </summary>
    public bool GetGatePosition(Game game, byte byTeam, out ushort wRegion, out Vector3 pos)
    {
        wRegion = 0;
        pos = default;
        if (GetGameWorldRef() is not { } refWorld)
        {
            Diagnostics.Log(LogFlags.Fatal, $"Invalid RefGameWorld in Battle Arena {WorldID}!!");
            return false;
        }
        string strTeleport;
        if (byTeam == 0)
            strTeleport = game.RefData.GetGameWorldParamString("REF_TELEPORT_BATTLE_ARENA_A_GATE", refWorld.ConfigGroupCodeName128) ?? string.Empty;
        else if (byTeam == 1)
            strTeleport = game.RefData.GetGameWorldParamString("REF_TELEPORT_BATTLE_ARENA_B_GATE", refWorld.ConfigGroupCodeName128) ?? string.Empty;
        else
        {
            Diagnostics.Log(LogFlags.Fatal, $"Invalid Team in Battle Arena >> No.{byTeam} Team!!");
            return false;
        }
        if (game.RefData.FindTeleportByCodeName(strTeleport) is not { } teleport)
        {
            Diagnostics.Log(LogFlags.Fatal, $"No RefTeleport in Battle Arena {strTeleport}!!");
            return false;
        }
        if (teleport.GenRegion is not { } region)
        {
            Diagnostics.Log(LogFlags.Fatal, $"Invalid Teleport Region in Battle Arena {teleport.CodeName128}!!");
            return false;
        }
        wRegion = region.RegionID;
        float r = (float)(BattleArenaManager.Rand() / 32767.0);
        float fOffsetX = (float)((r + r - 1.0) * teleport.GenAreaRadius);
        r = (float)(BattleArenaManager.Rand() / 32767.0);
        float fOffsetZ = (float)((r + r - 1.0) * teleport.GenAreaRadius);
        pos = new Vector3((float)(teleport.GenPosX + (double)fOffsetX), teleport.GenPosY, (float)(teleport.GenPosZ + (double)fOffsetZ));
        return true;
    }

    /// <summary>
    /// sub_662D00 (CBattleArenaManager::BeginPlay): when the world manager has the arena's world
    /// (BattleArena_HasGameWorld), every member online gets 0x34D2 {8, m_dw58}.
    /// </summary>
    public void SendBeginPlay(Game game)
    {
        if (!Manager.HasGameWorld(WorldID))
            return;
        foreach (uint dwJID in _members)
        {
            if (game.FindPlayerByJID(dwJID) is not { } pc || pc.AllocClientMsg(MsgNotify) is not { } msg)
                continue;
            msg.WriteByte(8);
            msg.WriteUInt32(Value58);
            pc.SendClientMsg(msg);
        }
    }

    /// <summary>
    /// sub_662890 (CBattleArenaManager::UpdateArena): the play time of the slot (GetSlotElapsed of
    /// kind, type): 0 when it did not move on by more than 1000 ms (unsigned); else it is kept and
    /// every tenth time each team member online gets 0x34D2 {0xFF, 0xF0, m_dw58, the play time,
    /// kind, type}. 1.
    /// </summary>
    public int UpdatePlayTime(Game game)
    {
        uint dwElapsed = Manager.GetSlotElapsed(Kind, Type);
        if (unchecked(dwElapsed - PlayTime) <= 1000)
            return 0;
        ++_playTimeCount;
        PlayTime = dwElapsed;
        if (_playTimeCount >= 10)
        {
            foreach (uint dwJID in _teams.Keys)
            {
                if (game.FindPlayerByJID(dwJID) is not { } pc || pc.AllocClientMsg(MsgNotify) is not { } msg)
                    continue;
                msg.WriteByte(0xFF);
                msg.WriteByte(0xF0);
                msg.WriteUInt32(Value58);
                msg.WriteUInt32(PlayTime);
                msg.WriteByte(Kind);
                msg.WriteByte(Type);
                pc.SendClientMsg(msg);
            }
            _playTimeCount = 0;
        }
        return 1;
    }

    /// <summary>
    /// sub_662680 (CBattleArenaManager::OnResurrect): a player of a team without a revival entry
    /// gets one (now + 10000) and the notice 0xF1.
    /// </summary>
    public void OnMemberResurrect(GameObject obj)
    {
        if (obj is not PlayerCharacter pc)
            return;
        if (!_teams.ContainsKey(pc.JID) || _respawns.ContainsKey(pc.JID))
            return;
        _respawns.Add(pc.JID, unchecked(Now + 10000));
        SendNotify(pc, 0xF1);
    }

    /// <summary>
    /// sub_662840: the ticket roll (chance <see cref="TicketDropRate"/>, key 1111); a hit drops one
    /// ITEM_ETC_BATTLE_ARENA_TICKET at the victim for the killer (CGObjChar::ForceDropItem, the
    /// killer's game ID as the owner, the other arguments 0); true when it dropped.
    /// </summary>
    public bool DropTicket(Game game, CharacterObject victim, CharacterObject killer)
    {
        if (!TicketRoll.Roll(TicketDropRate, 1111))
            return false;
        uint dwOwnerID = killer.GameID;
        return victim.ForceDropItem(game, TicketCodeName, 1, dwOwnerID, 0, false, false, 0, null) != 0;
    }

    /// <summary>The code name of the ticket <see cref="DropTicket"/> drops.</summary>
    public const string TicketCodeName = "ITEM_ETC_BATTLE_ARENA_TICKET";
    /// <summary>The code name of the coins <see cref="GiveReward"/> adds.</summary>
    public const string CoinCodeName = "ITEM_ETC_ARENA_COIN";

    /// <summary>sub_662DD0: the name the arena shows: the nickname for the kind 3 (job), else the character name.</summary>
    public string GetMemberName(PlayerCharacter pc) => Kind == 3 ? pc.NickName : pc.Name;

    /// <summary>
    /// sub_669070 (CBattleArenaManager::FinishArenas): the reward of a member: the rate of the
    /// result times the level's GUST_Mob_Exp (truncated), the coins (won: 5 for the kinds 0 / 1, else
    /// 7; lost or draw: 1 / 2) and the reward go into the message; the coins
    /// (ITEM_ETC_ARENA_COIN, CGObjPC::AddItem_EXT to the inventory, answer kind 1, a new stack) are
    /// added (0x1807: the notice 0xF2, 0 coins logged); the experience is offset (as skill
    /// experience: OffsetExpPoint(0, 0, 0, reward, 0, 0)); the log 0xEF / 5 "%d %d" (result, coins)
    /// with the reward.
    /// </summary>
    public void GiveReward(Game game, PlayerCharacter pc, byte byResult, Msg msg)
    {
        uint dwReward = 0;
        if (game.RefData.GetLevelData(pc.Level) is { } levelData)
        {
            float fRate = GetRate(byResult);
            double dExp = unchecked((uint)levelData.GUST_Mob_Exp);
            dwReward = unchecked((uint)(long)(fRate * dExp));
        }
        byte byCoins;
        if (byResult != 0)
            byCoins = Kind == 0 || Kind == 1 ? (byte)1 : (byte)2;
        else
            byCoins = Kind == 0 || Kind == 1 ? (byte)5 : (byte)7;
        msg.WriteByte(byCoins);
        msg.WriteUInt32(dwReward);
        byte byLogged = byCoins;
        pc.AddItemExt(game, Items.Enchant.InventoryOps.KindInventory, CoinCodeName, byCoins, out ushort wResult, 1, bNewStack: true);
        if (wResult == 0x1807)
        {
            SendNotify(pc, 0xF2);
            byLogged = 0;
        }
        pc.OffsetExpPoint(game, 0, 0, dwReward, false);
        game.Services.Log.LogChar($"{byResult} {byLogged}", pc, 0xEF, 5, dwReward);
    }

    /// <summary>sub_669270: 0x34D2 {0xFF, value} to the player; nothing without one.</summary>
    public static void SendNotify(PlayerCharacter? pc, byte byValue)
    {
        if (pc?.AllocClientMsg(MsgNotify) is not { } msg)
            return;
        msg.WriteByte(0xFF);
        msg.WriteByte(byValue);
        pc.SendClientMsg(msg);
    }

    /// <summary>sub_6692D0: 0x34D2 {0xFF, 0, value 1, value 2} to the player; nothing without one.</summary>
    public static void SendNotify2(PlayerCharacter? pc, byte byValue1, byte byValue2)
    {
        if (pc?.AllocClientMsg(MsgNotify) is not { } msg)
            return;
        msg.WriteByte(0xFF);
        msg.WriteByte(0);
        msg.WriteByte(byValue1);
        msg.WriteByte(byValue2);
        pc.SendClientMsg(msg);
    }
}
