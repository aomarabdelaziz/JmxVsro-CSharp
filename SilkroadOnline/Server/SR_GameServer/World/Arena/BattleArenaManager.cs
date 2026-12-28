using System.Numerics;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Cos;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.World.Arena;

/// <summary>
/// CBattleArenaManager (BattleArenaInfoFlag.cpp; the static object 0xD15ED8, g_pBattleArenaManager):
/// the battle arena of the game server: the schedule state of each kind (random 0, party 1, guild
/// 2, job 3) and type (occupy 0, point 1, flag 2), the registered players and the arenas by their
/// world / layer.
/// </summary>
/// <remarks>
/// <para>
/// One per <see cref="GameWorldManager"/> (<see cref="GameWorldManager.BattleArenas"/>) instead of
/// the static object; the methods that reach players or the shard manager take the
/// <see cref="Game"/>. The clock is the world manager's tick source.
/// </para>
/// <para>
/// The NPC data of the arenas is the reference map +0xAA4 (_RefGameWorldNPC,
/// CReferenceData::FindAA4ByName); <see cref="NpcDataSource"/> may replace it (the tests).
/// The schedule jobs that also drive the manager (CGame_BattleArenaSchedule,
/// CGameSJ_BattleArenaScheduleParticipation) belong to the schedule jobs; their entry points
/// (<see cref="BeginParticipation"/>, <see cref="OnParticipationEnded"/>, <see cref="CloseArenas"/>,
/// <see cref="FinishArenas"/>, the notices) are here.
/// </para>
/// </remarks>
public sealed class BattleArenaManager
{
    /// <summary>MSG_SHARD_BATTLE_ARENA: the requests to the shard manager.</summary>
    public const ushort MsgShard = 0x74D0;
    /// <summary>The answer of the join check (0x74D1).</summary>
    public const ushort MsgJoinCheckAck = 0xB4D1;

    private readonly byte[] _slotFlags = new byte[0x18];          // +00 m_ab00 [row * 3 + col]
    private readonly byte[,] _table = new byte[4, 3];             // +18 m_abTable
    private readonly Dictionary<uint, BattleArenaInfo> _arenas = []; // +24 m_hmArena
    private readonly SortedDictionary<uint, uint> _registered = []; // +4C m_mapRegistered
    private readonly uint[] _slotTicks = new uint[12];            // +68 m_adw68 [row * 3 + col]
    private readonly uint[,] _counts = new uint[4, 3];            // +98 m_adw98
    private readonly uint[] _participationOpen = new uint[4];     // +D0 m_adwD0

    /// <summary>sub_6673E0: the tables zero, m_w10C 0, m_w10E 4, m_dw114 0.</summary>
    public BattleArenaManager(GameWorldManager worlds)
    {
        Worlds = worlds;
    }

    /// <summary>The game worlds (the original's g_pGameWorldMgr).</summary>
    public GameWorldManager Worlds { get; }
    /// <summary>GetTickCount on the world manager's tick source.</summary>
    public uint TickCount => Worlds.TickSource();
    /// <summary>
    /// The NPC data of an arena world by its code name instead of the reference data's
    /// (<see cref="FindNpcData"/>); null: the reference data.
    /// </summary>
    public Func<string, IReadOnlyList<BattleArenaNpcData>?>? NpcDataSource { get; set; }
    /// <summary>+E0 m_byE0 (OnStartIn10Sec: 0).</summary>
    public byte ValueE0 { get; private set; }
    /// <summary>+108 m_dw108: the DWORD of the participation start.</summary>
    public uint Value108 { get; private set; }
    /// <summary>+10C m_w10C: the WORD of the participation start.</summary>
    public ushort Value10C { get; private set; }
    /// <summary>+10E m_w10E: the kind whose participation is open (4: none).</summary>
    public ushort Value10E { get; private set; } = 4;
    /// <summary>+110 m_dw110 (the 0x34D2 kind 18 sets 1; the arenas' revivals wait while it is set).</summary>
    public uint Value110 { get; private set; }
    /// <summary>+114 m_dw114 (the 0x34D2 kind 8's DWORD; FinishArenas: 0).</summary>
    public uint Value114 { get; private set; }
    /// <summary>+24 the arenas by world / layer.</summary>
    public IReadOnlyDictionary<uint, BattleArenaInfo> Arenas => _arenas;
    /// <summary>+4C the registered JIDs (value 2 | value &lt;&lt; 16).</summary>
    public IReadOnlyDictionary<uint, uint> Registered => _registered;

    /// <summary>The "Not ported yet" log of a part, once per process.</summary>
    internal static void NoteOnce(ref int nNoted, string text)
    {
        if (Interlocked.Exchange(ref nNoted, 1) == 0)
            Diagnostics.Log(LogFlags.Notify, "Not ported yet: " + text);
    }

    /// <summary>rand() of the C runtime (0 .. 0x7FFF).</summary>
    internal static int Rand() => Random.Shared.Next(0x8000);

    /// <summary>sub_669F70 (BattleArena_HasGameWorld): the world manager has the world in its map +0x48.</summary>
    public bool HasGameWorld(ushort wWorldID) => Worlds.ArenaWorlds.ContainsKey(wWorldID);

    /// <summary>
    /// CReferenceData::FindAA4ByName (0x5991A0): the rows of the world code name in the map +0xAA4
    /// (m_mapGameWorldNPC) as the arena's SBattleArenaNPCData (the 0x4C-byte entry: str00 the
    /// code name, aw1C the region and x / y / z, adw24 the team, the points, the count, the
    /// respawn seconds, the BYTE +34 and the radius); null without them.
    /// </summary>
    public IReadOnlyList<BattleArenaNpcData>? FindNpcData(Game game, string worldCodeName)
    {
        if (NpcDataSource != null)
            return NpcDataSource(worldCodeName);
        if (!game.RefData.GameWorldNpcs.TryGetValue(worldCodeName, out List<RefGameWorldNpc>? rows))
            return null;
        List<BattleArenaNpcData> result = new(rows.Count);
        foreach (RefGameWorldNpc row in rows)
        {
            result.Add(new BattleArenaNpcData(row.Name, row.Words[0], unchecked((short)row.Words[1]),
                unchecked((short)row.Words[2]), unchecked((short)row.Words[3]), row.Values[0], row.Values[1],
                row.Values[2], row.Values[3], unchecked((byte)row.Values[4]), row.Values[5]));
        }
        return result;
    }

    /// <summary>sub_6675C0: the arena of the world / layer, null without one.</summary>
    public BattleArenaInfo? FindArena(uint dwWorld) => _arenas.GetValueOrDefault(dwWorld);

    /// <summary>The arena of the object's world / layer.</summary>
    public BattleArenaInfo? FindArena(GameObject obj) => FindArena(WorldKeyOf(obj));

    /// <summary>The world / layer DWORD of an object (GetWorldID).</summary>
    public static uint WorldKeyOf(GameObject obj) => obj.WorldID | (uint)obj.LayerID << 16;

    // ---------------------------------------------------------------------------------------------
    // The slot tables.

    /// <summary>sub_667640: the BYTE of the table +00.</summary>
    public uint GetSlotFlag(byte byRow, byte byColumn) => _slotFlags[byRow * 3 + byColumn];

    /// <summary>sub_667660: with the slot's flag set, 1 when 15 s passed since its tick (unsigned), else 0.</summary>
    public uint IsSlotTimeOver(byte byRow, byte byColumn)
    {
        uint dwFlag = GetSlotFlag(byRow, byColumn);
        if (dwFlag == 0)
            return dwFlag;
        return unchecked(_slotTicks[byRow * 3 + byColumn] + 15000) < TickCount ? 1u : 0u;
    }

    /// <summary>sub_6676A0: the BYTE of the table +0x18.</summary>
    public uint GetTableValue(byte byRow, byte byColumn) => _table[byRow, byColumn];

    /// <summary>sub_669940: now - 15000 - the slot's tick while the slot's flag is set, else 0.</summary>
    public uint GetSlotElapsed(byte byRow, byte byColumn)
    {
        uint dwElapsed = unchecked(TickCount - 15000 - _slotTicks[byRow * 3 + byColumn]);
        return GetSlotFlag(byRow, byColumn) != 0 ? dwElapsed : 0;
    }

    /// <summary>sub_667620: the slot's flag 0 and its tick -1.</summary>
    public void ResetSlot(byte byRow, byte byColumn)
    {
        int nIndex = byRow * 3 + byColumn;
        _slotFlags[nIndex] = 0;
        _slotTicks[nIndex] = uint.MaxValue;
    }

    /// <summary>sub_6676C0: the arena of the world has its slot time over (0 without the arena).</summary>
    public bool IsArenaSlotTimeOver(uint dwWorld) =>
        FindArena(dwWorld) is { } arena && IsSlotTimeOver(arena.Kind, arena.Type) != 0;

    /// <summary>sub_667700: the arena of the world has its slot time over and its table value is not 1.</summary>
    public bool IsArenaInPlay(uint dwWorld)
    {
        if (FindArena(dwWorld) is not { } arena)
            return false;
        if (IsSlotTimeOver(arena.Kind, arena.Type) == 0)
            return false;
        return GetTableValue(arena.Kind, arena.Type) != 1;
    }

    /// <summary>
    /// sub_669980 (OnUpdate_Arena): for the arena of the world whose slot is time over: 0 while the
    /// table value of the slot is set; else, once the play time moved on, the arena's update. 2
    /// otherwise.
    /// </summary>
    public int UpdateArena(Game game, uint dwWorld)
    {
        if (FindArena(dwWorld) is not { } arena)
            return 2;
        if (IsSlotTimeOver(arena.Kind, arena.Type) == 0)
            return 2;
        if (GetTableValue(arena.Kind, arena.Type) != 0)
            return 0;
        if (arena.UpdatePlayTime(game) != 0)
            arena.Update(game);
        return 2;
    }

    // ---------------------------------------------------------------------------------------------
    // The arenas' events.

    /// <summary>sub_669BD0 (OnResurrectMyChar): a player gets the revival wait of the arena of his world / layer.</summary>
    public void OnResurrect(GameObject obj)
    {
        if (obj is PlayerCharacter && FindArena(obj) is { } arena)
            arena.OnMemberResurrect(obj);
    }

    /// <summary>
    /// sub_669C20 (CGameWorld_BattleArena::OnPCLeave with event 2): the arena of the player's world /
    /// layer gets slot 5 and the player leaves its revivals.
    /// </summary>
    public void OnMemberEvent(Game game, GameObject obj, byte byEvent)
    {
        if (obj is not PlayerCharacter || FindArena(obj) is not { } arena)
            return;
        arena.OnMemberEvent(game, obj, byEvent);
        arena.EraseRespawnTick(obj);
    }

    /// <summary>
    /// sub_6698D0 (OnUpdate_OnPlayStarted): the arena of the world reports its play start once:
    /// 0x74D0 {8, world} to the shard manager. 1 when it was reported before, else 0 (the original
    /// returns the low byte of the arena pointer; an unknown world reads through null).
    /// </summary>
    public byte NotifyPlayStarted(Game game, uint dwWorld)
    {
        if (FindArena(dwWorld) is not { } arena)
        {
            Diagnostics.AssertFail("CBattleArenaManager::NotifyPlayStarted: no arena " + dwWorld);
            return 0;
        }
        if (arena.IsPlayStarted)
            return 1;
        Msg msg = new(MsgShard);
        msg.WriteByte(8);
        msg.WriteUInt32(dwWorld);
        game.ShardManagerSender(msg);
        arena.SetPlayStarted();
        return 0;
    }

    /// <summary>
    /// sub_669C80: the two are enemies in an arena: both at the same world / layer with an arena,
    /// one of them a monster (not both), or the JIDs (a COS takes its owner's) in different teams.
    /// </summary>
    public bool AreEnemies(CharacterObject owner, CharacterObject caster)
    {
        if (WorldKeyOf(caster) != WorldKeyOf(owner))
            return false;
        if (FindArena(caster) is not { } arena || (caster.IsMonster && owner.IsMonster))
            return false;
        if (caster.IsMonster || owner.IsMonster)
            return true;
        uint dwCaster = ArenaJID(caster);
        uint dwOwner = ArenaJID(owner);
        if (dwCaster == 0 || dwOwner == 0)
            return false;
        return arena.GetTeam(dwCaster) != arena.GetTeam(dwOwner);
    }

    // The JID AreEnemies uses: a player's own, a COS's owner's (0 without owner), else 0.
    private static uint ArenaJID(CharacterObject chr) => chr switch
    {
        PlayerCharacter pc => pc.JID,
        CosObject { Owner: { } owner } => owner.JID,
        _ => 0,
    };

    /// <summary>
    /// sub_669F00 (CGObjPC::WriteStateToStream): the team BYTE of the player in the arena of his
    /// world / layer. False (nothing written) without an arena.
    /// </summary>
    public bool WriteToStream(PlayerCharacter? pc, ServerCommon.Util.ByteStream stream)
    {
        if (pc == null || FindArena(pc) is not { } arena)
            return false;
        stream.WriteByte(arena.GetTeam(pc.JID));
        return true;
    }

    /// <summary>
    /// sub_669DD0 (CGObjChar::WriteAvailableInteractions): for an NPC whose code name holds
    /// "NPC_BATTLE_ARENA_MANAGER" and a player while the shard has the battle arena: 0x8000 for a
    /// registered JID, else m_w10E | m_w10C. 0 otherwise.
    /// </summary>
    public ushort GetNPCFlags(Game game, CharacterObject? pc, CharacterObject? npc)
    {
        if (npc == null || pc is not PlayerCharacter player || !npc.IsNpcNpc)
            return 0;
        if (!IsBattleArenaEnabled(game))
            return 0;
        if (npc.Ref?.CodeName128.Contains("NPC_BATTLE_ARENA_MANAGER", StringComparison.Ordinal) != true)
            return 0;
        if (_registered.ContainsKey(player.JID))
            return 0x8000;
        return (ushort)(Value10E | Value10C);
    }

    /// <summary>sShardInfo::IsBattleArenaEnabled (sub_426410): one of the four battle arena kinds is on.</summary>
    public static bool IsBattleArenaEnabled(Game game)
    {
        if (!game.Services.HasMain)
            return false;
        ServerCommon.Shard.ShardInfo info = game.Services.Main.ShardInfo;
        return info.BattleArenaRandom != 0 || info.BattleArenaParty != 0 || info.BattleArenaGuild != 0 || info.BattleArenaJob != 0;
    }

    // ---------------------------------------------------------------------------------------------
    // The registration of a player.

    /// <summary>sub_669440: the JID is registered.</summary>
    public bool IsRegistered(uint dwJID) => _registered.ContainsKey(dwJID);

    /// <summary>
    /// sub_669350 (CGObjPC::OnBattleArenaReq): request 1 registers the player (a registered JID gets
    /// the notice 2 and the packet is skipped; else the BYTE kind and value go to
    /// <see cref="RequestRegistration"/>); request 2 cancels it (an unregistered JID gets the notice 1).
    /// </summary>
    public void OnPlayerRequest(Game game, uint dwJID, byte byRequest, Msg msg)
    {
        if (byRequest == 1)
        {
            if (IsRegistered(dwJID))
            {
                BattleArenaInfo.SendNotify(game.FindPlayerByJID(dwJID), 2);
                msg.SkipRemaining();
                return;
            }
            byte byKind = msg.ReadByte();
            byte byValue = msg.ReadByte();
            RequestRegistration(game, msg, dwJID, byKind, byValue);
        }
        else if (byRequest == 2 && SendRegistration(game, dwJID) == 0)
        {
            BattleArenaInfo.SendNotify(game.FindPlayerByJID(dwJID), 1);
        }
    }

    /// <summary>
    /// sub_669480: the registration of an online player: max level 20 (notice 5), the participation
    /// of the kind open (notice 4), kind 1 a party master (11), kind 2 a guild master (12),
    /// <see cref="CanJoin"/> (its code). Then 0x74D0 {1, JID, kind, value, ...} to the shard
    /// manager: kind 0 the max level, 1 the party ID, 2 the guild ID and the DWORDs left in the
    /// packet (fewer than 4 bytes left: notice 1), 3 the max level and the job state. The rest of
    /// the packet is skipped on every path. 1 when sent, else 0.
    /// </summary>
    public int RequestRegistration(Game game, Msg msg, uint dwJID, byte byKind, byte byValue)
    {
        if (game.FindPlayerByJID(dwJID) is not { } pc)
        {
            msg.SkipRemaining();
            return 0;
        }
        byte byMaxLevel = pc.GetMaxLevel();
        if (byMaxLevel < 20)
            return Refuse(pc, msg, 5);
        if (byKind >= 4 || _participationOpen[byKind] == 0)
            return Refuse(pc, msg, 4);
        if (byKind == 1)
        {
            if (!pc.IsPartyMaster)
                return Refuse(pc, msg, 11);
        }
        else if (byKind == 2 && pc.Guild?.IsMemberMaster(pc.CharID) != true)
        {
            return Refuse(pc, msg, 12);
        }
        byte byError = CanJoin(game, dwJID, byKind);
        if (byError != 0)
            return Refuse(pc, msg, byError);
        Msg req = new(MsgShard);
        switch (byKind)
        {
            case 0:
                req.WriteByte(1).WriteUInt32(dwJID).WriteByte(byKind).WriteByte(byValue).WriteByte(byMaxLevel);
                break;
            case 1:
                req.WriteByte(1).WriteUInt32(dwJID).WriteByte(byKind).WriteByte(byValue).WriteUInt32(pc.PartyID);
                break;
            case 2:
                if (msg.UnreadSize < 4)
                {
                    msg.SkipRemaining();
                    BattleArenaInfo.SendNotify(pc, 1);
                    return 0;
                }
                req.WriteByte(1).WriteUInt32(dwJID).WriteByte(byKind).WriteByte(byValue).WriteUInt32(pc.GuildID);
                while (msg.UnreadSize >= 4)
                    req.WriteUInt32(msg.ReadUInt32());
                break;
            case 3:
                req.WriteByte(1).WriteUInt32(dwJID).WriteByte(byKind).WriteByte(byValue).WriteByte(byMaxLevel).WriteByte(pc.GetJobState());
                break;
        }
        game.ShardManagerSender(req);
        msg.SkipRemaining();
        return 1;
    }

    private static int Refuse(PlayerCharacter pc, Msg msg, byte byNotice)
    {
        BattleArenaInfo.SendNotify(pc, byNotice);
        msg.SkipRemaining();
        return 0;
    }

    /// <summary>
    /// sub_6697F0: a registered JID goes to the shard manager (0x74D0 {2, JID, byte 2 of the value,
    /// byte 0 of the value}); 1, else 0.
    /// </summary>
    public int SendRegistration(Game game, uint dwJID)
    {
        if (!_registered.TryGetValue(dwJID, out uint dwValue))
            return 0;
        Msg msg = new(MsgShard);
        msg.WriteByte(2).WriteUInt32(dwJID).WriteByte(unchecked((byte)(dwValue >> 16))).WriteByte(unchecked((byte)dwValue));
        game.ShardManagerSender(msg);
        return 1;
    }

    /// <summary>
    /// sub_668080: 0 when the player of the JID may join an arena of the kind, else 9 (offline, not
    /// alive, in a free battle team, stall state 2 / 4 / 6 / 7, a hostile guild count, no region
    /// (asserted) or a battle field region, riding, a cart, quest block 0x40000) or 13 (the job
    /// state: kind 3 wants 1 / 2 / 3, the others 4).
    /// </summary>
    public static byte CanJoin(Game game, uint dwJID, byte byKind)
    {
        if (game.FindPlayerByJID(dwJID) is not { } pc)
            return 9;
        if (pc.LifeState != 1 || pc.IsInFreeBattleTeam)
            return 9;
        byte byState = pc.StallState;
        if (byState is 7 or 4 or 6 or 2 || pc.GuildHostileCount != 0)
            return 9;
        if (game.Map.FindRegion(pc.WorldID, pc.Place.Region.Value) is not { } region)
        {
            Diagnostics.AssertFail("CBattleArenaManager::CanJoin: no region");
            return 9;
        }
        if (region.Ref?.IsBattleField == 1)
            return 9;
        byte byJob = pc.GetJobState();
        if (byKind == 3)
        {
            if (byJob != 1 && byJob != 3 && byJob != 2)
                return 13;
        }
        else if (byJob != 4)
        {
            return 13;
        }
        if (pc.CosMgr.Ride != null || pc.CosMgr.HasCart)
            return 9;
        return pc.IsQuestBlocked(0x40000) ? (byte)9 : (byte)0;
    }

    // ---------------------------------------------------------------------------------------------
    // The shard manager's messages.

    /// <summary>
    /// sub_667E60 (0x74D1): 0xB4D1 {kind, BYTE} to the shard manager with per JID of the packet
    /// {JID, CanJoin, max level} for an online player, else {JID, 3, 0}.
    /// </summary>
    public void OnJoinCheckReq(Game game, Msg msg)
    {
        byte byKind = msg.ReadByte();
        byte byValue = msg.ReadByte();
        Msg ack = new(MsgJoinCheckAck);
        ack.WriteByte(byKind).WriteByte(byValue);
        while (msg.UnreadSize >= 4)
        {
            uint dwJID = msg.ReadUInt32();
            if (game.FindPlayerByJID(dwJID) is { } pc)
                ack.WriteUInt32(dwJID).WriteByte(CanJoin(game, dwJID, byKind)).WriteByte(pc.GetMaxLevel());
            else
                ack.WriteUInt32(dwJID).WriteByte(3).WriteByte(0);
        }
        game.ShardManagerSender(ack);
    }

    /// <summary>
    /// sub_667B40 (0xB4D0): {BYTE type, JID, BYTE result}; type 1 (registered) / 2 (unregistered)
    /// with result 0 also {BYTE value, BYTE value 2}: the JID goes into / out of the registered JIDs
    /// (value 2 | value &lt;&lt; 16; a JID already there / missing asserts), the online player gets
    /// 0x34D2 {0xFF, 0, type, value} and the log 0xEF / type; another result goes to the player as
    /// its notice. Other types are dropped.
    /// </summary>
    public void OnMsgB4D0(Game game, Msg msg)
    {
        byte byType = msg.ReadByte();
        if (byType != 1 && byType != 2)
        {
            msg.SkipRemaining();
            return;
        }
        uint dwJID = msg.ReadUInt32();
        byte byResult = msg.ReadByte();
        PlayerCharacter? pc = game.FindPlayerByJID(dwJID);
        byte byValue = 0, byValue2 = 0;
        if (byResult == 0)
        {
            byValue = msg.ReadByte();
            byValue2 = msg.ReadByte();
            uint dwRegistration = byValue2 | (uint)byValue << 16;
            if (byType == 1)
            {
                if (_registered.ContainsKey(dwJID))
                    Diagnostics.AssertFail("CBattleArenaManager::OnMsgB4D0: registered twice " + dwJID);
                _registered.TryAdd(dwJID, dwRegistration);
            }
            else if (!_registered.Remove(dwJID))
            {
                Diagnostics.AssertFail("CBattleArenaManager::OnMsgB4D0: not registered " + dwJID);
            }
        }
        if (pc == null)
            return;
        if (byResult != 0)
        {
            BattleArenaInfo.SendNotify(pc, byResult);
            return;
        }
        BattleArenaInfo.SendNotify2(pc, byType, byValue);
        game.Services.Log.LogChar(null, pc, 0xEF, byType, byValue2 | (uint)byValue << 16);
    }

    /// <summary>
    /// sub_667760 (CGame::OnUnhandledMsg 0x34D2): the BYTE kind: 1 OnMemberJoined; 2 {kind, DWORD,
    /// WORD} the participation starts; 3 / 13 / 14 / 15 {kind} the participation ends / 5 minutes
    /// / 1 minute left / participate; 4 {row, column} start in 10 s; 5 {kind} CloseArenas; 6
    /// CreateArena; 7 AddArenaMember; 8 {world, m_dw114} BeginPlay; 9 {kind} FinishArenas; 11
    /// OnMemberRemoved; 16 SetArenaLevel; 18 m_dw110 1 and a BYTE read; 0xFF {JID, notice}: a
    /// notice erases the JID from the registered JIDs, then the player gets the notice. Other kinds
    /// assert.
    /// </summary>
    public void OnMsg34D2(Game game, Msg msg)
    {
        byte byType = msg.ReadByte();
        switch (byType)
        {
            case 1:
                OnMemberJoined(game, msg);
                break;
            case 2:
            {
                byte byKind = msg.ReadByte();
                uint dwValue = msg.ReadUInt32();
                ushort wValue = msg.ReadUInt16();
                BeginParticipation(game, dwValue, byKind, wValue);
                break;
            }
            case 3:
                OnParticipationEnded(game, msg.ReadByte());
                break;
            case 4:
            {
                byte byRow = msg.ReadByte();
                byte byColumn = msg.ReadByte();
                OnStartIn10Sec(game, byRow, byColumn);
                break;
            }
            case 5:
                CloseArenas(game, msg.ReadByte());
                break;
            case 6:
                CreateArena(msg);
                break;
            case 7:
                AddArenaMember(msg);
                break;
            case 8:
            {
                uint dwWorld = msg.ReadUInt32();
                Value114 = msg.ReadUInt32();
                BeginPlay(game, dwWorld);
                break;
            }
            case 9:
                FinishArenas(game, msg.ReadByte());
                break;
            case 11:
                OnMemberRemoved(msg);
                break;
            case 13:
                Notify5MinutesLeft(game, msg.ReadByte());
                break;
            case 14:
                Notify1MinuteLeft(game, msg.ReadByte());
                break;
            case 15:
                NotifyParticipate(game, msg.ReadByte());
                break;
            case 16:
                SetArenaLevel(game, msg);
                break;
            case 18:
                Value110 = 1;
                msg.ReadByte();
                break;
            case 0xFF:
            {
                uint dwJID = msg.ReadUInt32();
                byte byNotice = msg.ReadByte();
                if (byNotice != 0)
                    _registered.Remove(dwJID);
                BattleArenaInfo.SendNotify(game.FindPlayerByJID(dwJID), byNotice);
                break;
            }
            default:
                Diagnostics.AssertFail("CBattleArenaManager::OnMsg34D2: kind " + byType);
                msg.SkipRemaining();
                break;
        }
    }

    // The 0x34D2 notice {type, kind[, WORD]} to every game world (CGameWorldMgr::Broadcast).
    private static void BroadcastNotice(Game game, byte byType, byte byKind, ushort? wValue)
    {
        Msg msg = new(BattleArenaInfo.MsgNotify);
        msg.WriteByte(byType);
        msg.WriteByte(byKind);
        if (wValue is { } w)
            msg.WriteUInt16(w);
        game.Worlds.Broadcast(game.Map.Multicast, msg);
    }

    /// <summary>
    /// sub_669EB0 (CGameSJ_BattleArenaScheduleParticipation::OnBegin, the 0x34D2 kind 2): m_dw108,
    /// m_w10C, m_w10E the kind, m_dw110 0, then <see cref="OnParticipationStarted"/>.
    /// </summary>
    public void BeginParticipation(Game game, uint dwValue, byte byKind, ushort wValue)
    {
        Value108 = dwValue;
        Value10C = wValue;
        Value10E = byKind;
        Value110 = 0;
        OnParticipationStarted(game, byKind);
    }

    /// <summary>
    /// sub_6681D0: the counts of the kind 0, its participation open; 0x34D2 {2, kind, m_w10C} to
    /// every world; "BattleArena : Participation Started %d".
    /// </summary>
    public void OnParticipationStarted(Game game, byte byKind)
    {
        _counts[byKind, 0] = 0;
        _counts[byKind, 1] = 0;
        _counts[byKind, 2] = 0;
        _participationOpen[byKind] = 1;
        BroadcastNotice(game, 2, byKind, Value10C);
        Diagnostics.Log(0, $"BattleArena : Participation Started {byKind}");
    }

    /// <summary>
    /// sub_6682A0: the participation of the kind closed, m_w10C 0, m_w10E 4; 0x34D2 {3, kind,
    /// m_w10C}; "BattleArena : Participation Ended %d".
    /// </summary>
    public void OnParticipationEnded(Game game, byte byKind)
    {
        _participationOpen[byKind] = 0;
        Value10C = 0;
        Value10E = 4;
        BroadcastNotice(game, 3, byKind, Value10C);
        Diagnostics.Log(0, $"BattleArena : Participation Ended {byKind}");
    }

    /// <summary>sub_668350: 0x34D2 {15, kind, m_w10C}; "BattleArena : Let's Participate battle arena %d".</summary>
    public void NotifyParticipate(Game game, byte byKind)
    {
        BroadcastNotice(game, 15, byKind, Value10C);
        Diagnostics.Log(0, $"BattleArena : Let's Participate battle arena {byKind}");
    }

    /// <summary>sub_6683F0: 0x34D2 {13, kind, m_w10C}; "BattleArena : 5 minutes remain, battle arena %d".</summary>
    public void Notify5MinutesLeft(Game game, byte byKind)
    {
        BroadcastNotice(game, 13, byKind, Value10C);
        Diagnostics.Log(0, $"BattleArena : 5 minutes remain, battle arena {byKind}");
    }

    /// <summary>sub_668490: 0x34D2 {14, kind, m_w10C}; "BattleArena : 1 minute remain, battle arena %d".</summary>
    public void Notify1MinuteLeft(Game game, byte byKind)
    {
        BroadcastNotice(game, 14, byKind, Value10C);
        Diagnostics.Log(0, $"BattleArena : 1 minute remain, battle arena {byKind}");
    }

    /// <summary>
    /// sub_668B40: "Battle Arena Start in 10 sec %d %d!!", the slot's flag 1 and tick now, m_byE0 0;
    /// 0x34D2 {4, row, column} to every world.
    /// </summary>
    public void OnStartIn10Sec(Game game, byte byRow, byte byColumn)
    {
        Diagnostics.Log(LogFlags.Fatal, $"Battle Arena Start in 10 sec {byRow} {byColumn}!!");
        int nSlot = byColumn + byRow * 3;
        _slotFlags[nSlot] = 1;
        _slotTicks[nSlot] = TickCount;
        ValueE0 = 0;
        Msg msg = new(BattleArenaInfo.MsgNotify);
        msg.WriteByte(4).WriteByte(byRow).WriteByte(byColumn);
        game.Worlds.Broadcast(game.Map.Multicast, msg);
    }

    /// <summary>
    /// sub_668BF0: m_dw110 0, the registered JIDs cleared, the slots of the rows kind and kind + 4
    /// closed (flags 0, table values 1), the participation of the kind closed; 0x34D2 {5, kind}; every
    /// arena dropped; then 0x74D0 {17, kind} to the shard manager.
    /// </summary>
    public void CloseArenas(Game game, byte byKind)
    {
        Value110 = 0;
        _registered.Clear();
        for (int i = 0; i < 3; ++i)
        {
            _slotFlags[byKind * 3 + 12 + i] = 0;
            _slotFlags[byKind * 3 + i] = 0;
            _table[byKind, i] = 1;
        }
        _participationOpen[byKind] = 0;
        BroadcastNotice(game, 5, byKind, null);
        _arenas.Clear();
        Msg msg = new(MsgShard);
        msg.WriteByte(17).WriteByte(byKind);
        game.ShardManagerSender(msg);
    }

    /// <summary>
    /// sub_668E20: the rows of the kind closed (the flags of row kind + 4 0, the table values 1),
    /// m_dw114 0; then per arena the pending score (slot 2) and the winner (slot 3), and per team
    /// member online in the arena's world / layer 0x34D2 {9, kind, result 1 won / 2 lost / 3 draw,
    /// the reward} with the log 0xEF / 4.
    /// </summary>
    public void FinishArenas(Game game, byte byKind)
    {
        for (int i = 0; i < 3; ++i)
        {
            _slotFlags[(byKind + 4) * 3 + i] = 0;
            _table[byKind, i] = 1;
        }
        Value114 = 0;
        foreach (BattleArenaInfo arena in _arenas.Values)
        {
            arena.FlushScore(game);
            byte byWinner = arena.GetWinner();
            foreach (uint dwJID in arena.Teams.Keys.ToArray())
            {
                if (game.FindPlayerByJID(dwJID) is not { } pc || WorldKeyOf(pc) != arena.WorldKey)
                    continue;
                if (pc.AllocClientMsg(BattleArenaInfo.MsgNotify) is not { } msg)
                    continue;
                msg.WriteByte(9);
                msg.WriteByte(byKind);
                game.Services.Log.LogChar(null, pc, 0xEF, 4, byKind);
                byte byTeam = arena.GetTeam(pc.JID);
                if (byWinner == byTeam)
                {
                    msg.WriteByte(1);
                    arena.GiveReward(game, pc, 0, msg);
                }
                else if (byWinner is 0 or 1)
                {
                    msg.WriteByte(2);
                    arena.GiveReward(game, pc, 1, msg);
                }
                else
                {
                    msg.WriteByte(3);
                    arena.GiveReward(game, pc, 2, msg);
                }
                pc.SendClientMsg(msg);
            }
        }
    }

    /// <summary>
    /// sub_6685E0: {WORD world, WORD layer, BYTE kind, BYTE type}: an occupy (0), point (1) or flag
    /// (2) arena for the world / layer; the table entry of the kind and type is reset and the arena
    /// joins the map. Another type asserts.
    /// </summary>
    public void CreateArena(Msg msg)
    {
        ushort wWorld = msg.ReadUInt16();
        ushort wLayer = msg.ReadUInt16();
        byte byKind = msg.ReadByte();
        byte byType = msg.ReadByte();
        BattleArenaInfo arena;
        switch (byType)
        {
            case 0:
                arena = new BattleArenaInfoOccupy(this);
                break;
            case 1:
                arena = new BattleArenaInfoPoint(this);
                break;
            case 2:
                arena = new BattleArenaInfoFlag(this);
                break;
            default:
                Diagnostics.AssertFail("CBattleArenaManager::CreateArena: type " + byType);
                return;
        }
        arena.SetWorld(wWorld, wLayer);
        arena.SetKind(byKind, byType);
        _table[byKind, byType] = 0;
        ResetSlot(byKind, byType);
        _arenas.TryAdd(arena.WorldKey, arena);
    }

    /// <summary>sub_6687B0: {world, layer, JID}: the JID joins the arena of the world / layer.</summary>
    public void AddArenaMember(Msg msg)
    {
        uint dwWorld = ReadWorldKey(msg);
        uint dwJID = msg.ReadUInt32();
        FindArena(dwWorld)?.AddMember(dwJID);
    }

    /// <summary>sub_668850: {world, layer, JID}: the JID leaves the arena of the world / layer.</summary>
    public void OnMemberRemoved(Msg msg)
    {
        uint dwWorld = ReadWorldKey(msg);
        uint dwJID = msg.ReadUInt32();
        FindArena(dwWorld)?.RemoveMember(dwJID);
    }

    /// <summary>
    /// sub_668A70: {world, layer, BYTE level}: "BattleArena : Level Info %d, LV %d", then the
    /// arena's level and set-up (asserted without the arena).
    /// </summary>
    public void SetArenaLevel(Game game, Msg msg)
    {
        ushort wWorld = msg.ReadUInt16();
        ushort wLayer = msg.ReadUInt16();
        byte byLevel = msg.ReadByte();
        Diagnostics.Log(0, $"BattleArena : Level Info {wWorld}, LV {byLevel}");
        if (FindArena(wWorld | (uint)wLayer << 16) is { } arena)
            arena.SetTeamAndInitialize(game, byLevel);
        else
            Diagnostics.AssertFail("CBattleArenaManager::SetArenaLevel: no arena");
    }

    /// <summary>sub_668DE0: "Battle Arena Begin Play %d!!", the arena of the world gets m_dw114 and sends the begin.</summary>
    public void BeginPlay(Game game, uint dwWorld)
    {
        Diagnostics.Log(LogFlags.Fatal, $"Battle Arena Begin Play {dwWorld}!!");
        FindArena(dwWorld)?.Set58(Value114).SendBeginPlay(game);
    }

    /// <summary>
    /// sub_668530: the player of the JID moves to the gate of the team in the arena of the world
    /// (mode 2). 2 without the player; 1 without the arena, the gate or when the move failed; 0 when
    /// it worked.
    /// </summary>
    public int MovePlayerToGate(Game game, uint dwWorld, uint dwJID, byte byTeam)
    {
        if (game.FindPlayerByJID(dwJID) is not { } pc)
            return 2;
        if (FindArena(dwWorld) is not { } arena)
            return 1;
        if (!arena.GetGatePosition(game, byTeam, out ushort wRegion, out Vector3 pos))
            return 1;
        return game.MovePlayer(pc, unchecked((ushort)dwWorld), (ushort)(dwWorld >> 16), wRegion, pos, 2) ? 0 : 1;
    }

    /// <summary>
    /// sub_6688F0 (0x34D2 kind 1): {JID, world, layer, team}; the player moves to the gate. A failed
    /// move sends him the notice 8. Otherwise (also without the player) the JID joins the team of the
    /// arena (asserted without one) and an online player gets the log 0xEF / 3 (team | world &lt;&lt; 16).
    /// </summary>
    public void OnMemberJoined(Game game, Msg msg)
    {
        uint dwJID = msg.ReadUInt32();
        uint dwWorld = ReadWorldKey(msg);
        byte byTeam = msg.ReadByte();
        int nResult = MovePlayerToGate(game, dwWorld, dwJID, byTeam);
        if (nResult == 1)
        {
            BattleArenaInfo.SendNotify(game.FindPlayerByJID(dwJID), 8);
            return;
        }
        if (FindArena(dwWorld) is not { } arena)
        {
            Diagnostics.AssertFail("CBattleArenaManager::OnMemberJoined: no arena");
            return;
        }
        arena.AddTeamMember(dwJID, byTeam);
        if (game.FindPlayerByJID(dwJID) is { } pc)
            game.Services.Log.LogChar(null, pc, 0xEF, 3, byTeam | (dwWorld & 0xFFFF) << 16);
    }

    private static uint ReadWorldKey(Msg msg)
    {
        ushort wWorld = msg.ReadUInt16();
        ushort wLayer = msg.ReadUInt16();
        return wWorld | (uint)wLayer << 16;
    }

    // ---------------------------------------------------------------------------------------------
    // The objects of the arenas.

    /// <summary>
    /// sub_669A00: a monster of the code name at the place of the world / layer: the world must have
    /// the region online; a place without a cell gets one (or null). The angle is random; the kind
    /// flags are the reference's rarity unless <paramref name="byFlags"/> is not 0xFF; its tactics
    /// and the flags &amp; 0x0F go to CGameWorldMgr::SpawnMonster (the unique notice on). The new
    /// object, null on failure.
    /// </summary>
    public static NpcObject? SpawnArenaMonster(Game game, string codeName, NavPlace place, ushort wWorldID, ushort wLayerID, float fRadius, byte byFlags)
    {
        if (game.RefData.FindRefObjByCodeName(codeName) is not RefObjChar refChar)
            return null;
        if (game.Worlds.FindWorld(wWorldID) == null)
        {
            Diagnostics.AssertFail("CBattleArenaManager::SpawnArenaMonster: no world " + wWorldID);
            return null;
        }
        if (game.Map.FindRegion(wWorldID, place.Region.Value) is not { CanEnterFlag: true })
            return null;
        if (place.Cell == null && !game.Map.Navigation.ResolveCell(ref place))
            return null;
        float fRandom = (float)(Rand() / 32767.0);
        double dDegrees = fRandom * 360.0;
        byte byKindFlags = refChar.Rarity;
        if (byFlags != 0xFF)
            byKindFlags = byFlags;
        RefTactics? tactics = game.AI.FindForRef(refChar, byKindFlags != 0);
        float fAngle = (float)(dDegrees * (Math.PI / 180.0));
        return game.SpawnMonster(place, wWorldID, wLayerID, refChar, null, tactics, fAngle, fRadius,
                                 (byte)(byKindFlags & 0x0F), out _, true);
    }

    /// <summary>sub_669EF0: the player's actions stop (CGObjPC::vf426); nothing for null.</summary>
    public static void StopPCActions(Game game, PlayerCharacter? pc) => pc?.StopActions(game.SkillEngine);

    /// <summary>
    /// sub_664D60 (CBattleArenaInfoFlag::PullToFlag): true when the player is within the range + 5
    /// of the flag; else the player gets the command 0x7021 (run, by destination) to the range from
    /// the flag on the line to him (truncated per axis), and false.
    /// </summary>
    public static bool PullToFlag(PlayerCharacter pc, GameObject flag, float fRange)
    {
        if (IsInRange(pc, flag, fRange + 5f))
            return true;
        PushMoveNear(pc, flag, fRange);
        return false;
    }

    /// <summary>
    /// The move command 0x7021 to <paramref name="fRange"/> from the object on the line from it to
    /// the player (the direction from GetOffsetXZ with the object first, normalised); every product
    /// and sum a float before the cast to int. A refused command is dropped.
    /// </summary>
    public static void PushMoveNear(PlayerCharacter pc, GameObject target, float fRange)
    {
        Vector3 dir = RegionId.OffsetXZ(target.Place.Position, target.Place.Region, pc.Place.Position, pc.Place.Region);
        float fLength = dir.Length();
        if (fLength != 0f)
            dir /= fLength;
        Vector3 basePos = target.Place.Position;
        float fX = dir.X * fRange;
        float fY = dir.Y * fRange;
        float fZ = fRange * dir.Z;
        MoveInfo move = default;
        move.Type = MoveType.ByDestination;
        move.SpeedMode = 1;
        move.RegionID = target.Place.Region.Value;
        move.X = (int)(fX + basePos.X);
        move.Y = (int)(basePos.Y + fY);
        move.Z = (int)(basePos.Z + fZ);
        Msg msg = new(0x7021);
        move.Write(msg, false);
        if (pc.CommandSource?.Push(msg) != true)
            msg.SkipRemaining();
    }

    /// <summary>CGObj::IsInRange: the same world / layer and the X / Z offset within the range.</summary>
    public static bool IsInRange(GameObject a, GameObject b, float fRange)
    {
        if (WorldKeyOf(a) != WorldKeyOf(b))
            return false;
        Vector3 offset = RegionId.OffsetXZ(b.Place.Position, b.Place.Region, a.Place.Position, a.Place.Region);
        float fSquare = offset.Y * offset.Y + offset.X * offset.X + offset.Z * offset.Z;
        return !(fRange < (float)Math.Sqrt(fSquare));
    }
}
