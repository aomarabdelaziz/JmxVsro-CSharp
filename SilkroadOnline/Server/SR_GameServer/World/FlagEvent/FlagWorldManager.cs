using System.Numerics;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Util;
using JmxVsro.GameServer.World.Arena;
using JmxVsro.NavMesh;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.World.FlagEvent;

/// <summary>
/// CFlagWorldManager (TriggeredActor.cpp; the static object 0xD15948, g_pFlagWorldManager): capture
/// the flag of the flag event (INS_EVENT_RANDOMMATCH). The shard manager opens the matches (one
/// per layer, <see cref="FlagWorldMatch"/>), puts the players into teams and runs the schedule; the
/// teams take the flag from the poles and bring it home.
/// </summary>
/// <remarks>
/// <para>
/// One per <see cref="GameWorldManager"/> (<see cref="GameWorldManager.FlagWorlds"/>) instead of the
/// static object; the methods that reach players or the shard manager take the <see cref="Game"/>.
/// The clock is the world manager's tick source.
/// </para>
/// <para>
/// Not ported yet (each logs once): the gate structure positions of <see cref="Initialize"/>
/// (STRUCTURE_POS_EVENT_GATE_BLUE / _RED of the reference map +0xD0, which the reference data of
/// the port does not load: the gate list stays empty, so <see cref="GetGateTeamScore"/> takes the
/// first score and <see cref="OnGateSelected"/> sends gate 0); the flag world schedule jobs
/// (CGameSJ_FlagWorld*) that call <see cref="BeginParticipation"/>, <see cref="EndParticipation"/>
/// and <see cref="FinishFlagWorld"/>.
/// </para>
/// </remarks>
public sealed class FlagWorldManager
{
    /// <summary>The flag world notices (0x34B1).</summary>
    public const ushort MsgNotify = 0x34B1;
    /// <summary>The requests to the shard manager (0x74B0).</summary>
    public const ushort MsgShard = 0x74B0;
    /// <summary>The answer of the participant check (0x74B7).</summary>
    public const ushort MsgParticipantAck = 0xB4B7;

    /// <summary>The trophy of the flag event.</summary>
    public const string TrophyCodeName = "ITEM_ETC_E080723_ICETROPHY";

    private static int s_nGateNoted;

    private readonly Dictionary<uint, FlagWorldMatch> _matches = [];   // +08 m_mapMatch
    private readonly List<uint> _participants = [];                    // +34 m_listParticipant
    private readonly List<uint> _gatePositions = [];                   // +40 m_vecGatePos (first DWORD of each)

    /// <summary>sub_644AF0: m_bEntryOpen 0, the region 0x8009, m_dwTickBase -1, no skills.</summary>
    public FlagWorldManager(GameWorldManager worlds)
    {
        Worlds = worlds;
    }

    /// <summary>The game worlds (the original's g_pGameWorldMgr).</summary>
    public GameWorldManager Worlds { get; }
    /// <summary>GetTickCount on the world manager's tick source.</summary>
    public uint TickCount => Worlds.TickSource();
    /// <summary>+00 m_dwState: 0 while no flag world runs.</summary>
    public uint State { get; private set; }
    /// <summary>+04 m_bEntryOpen.</summary>
    public uint EntryOpen { get; private set; }
    /// <summary>+30 m_wRegionID: the region of the flag world (0x8009).</summary>
    public ushort RegionID { get; } = 0x8009;
    /// <summary>+50 m_dwTickBase: the tick of the start (-1 after the ctor).</summary>
    public uint TickBase { get; private set; } = uint.MaxValue;
    /// <summary>+54 m_dwLastTick.</summary>
    public uint LastTick { get; private set; }
    /// <summary>+58 / +5C SKILL_EVENT_FLAG_GET_01 (the same skill twice).</summary>
    public RefSkill? FlagSkill1 { get; private set; }
    /// <inheritdoc cref="FlagSkill1"/>
    public RefSkill? FlagSkill2 { get; private set; }
    /// <summary>+60 m_dt60: the time of the event (the 0x34B1 kind 2), logged with the participants.</summary>
    public uint EventTime { get; private set; }
    /// <summary>+08 the matches by world / layer.</summary>
    public IReadOnlyDictionary<uint, FlagWorldMatch> Matches => _matches;
    /// <summary>+34 the participants (JIDs).</summary>
    public IReadOnlyList<uint> Participants => _participants;

    /// <summary>The world / layer DWORD of an object (GetWorldID).</summary>
    public static uint WorldKeyOf(GameObject obj) => obj.WorldID | (uint)obj.LayerID << 16;

    /// <summary>The match of the world / layer, null without one.</summary>
    public FlagWorldMatch? FindMatch(uint dwWorldLayer) => _matches.GetValueOrDefault(dwWorldLayer);

    /// <summary>sub_648220: the map has the world / layer.</summary>
    public bool HasWorld(uint dwWorldLayer) => _matches.ContainsKey(dwWorldLayer);

    // 0x34B1 {0xFF, byKind} to the player (FlagWorld_SendNotice).
    internal static void SendNotice(PlayerCharacter? pc, byte byKind)
    {
        if (pc?.AllocClientMsg(MsgNotify) is not { } msg)
            return;
        msg.WriteByte(0xFF);
        msg.WriteByte(byKind);
        pc.SendClientMsg(msg);
    }

    /// <summary>
    /// sub_644CB0 (Game.cpp while the shard's flag event is on): the gate structure positions (the
    /// event zones of the reference map +0xD0, in ID order, named STRUCTURE_POS_EVENT_GATE_BLUE or
    /// _RED, the case ignored; their first DWORD, the ID, is kept) and the skill
    /// SKILL_EVENT_FLAG_GET_01 (looked up twice). False with "Flag world skill effect not
    /// available!!" without the skill.
    /// </summary>
    public bool Initialize(ReferenceData refData)
    {
        foreach (RefEventZone zone in refData.EventZones.Values)
        {
            if (string.Equals(zone.CodeName128, "STRUCTURE_POS_EVENT_GATE_BLUE", StringComparison.OrdinalIgnoreCase)
                || string.Equals(zone.CodeName128, "STRUCTURE_POS_EVENT_GATE_RED", StringComparison.OrdinalIgnoreCase))
            {
                _gatePositions.Add(zone.ID);
            }
        }
        FlagSkill1 = refData.FindSkillByCodeName("SKILL_EVENT_FLAG_GET_01");
        FlagSkill2 = refData.FindSkillByCodeName("SKILL_EVENT_FLAG_GET_01");
        if (FlagSkill1 != null && FlagSkill2 != null)
            return true;
        Diagnostics.Log(LogFlags.FatalToFile, "Flag world skill effect not available!!");
        return false;
    }

    /// <summary>sub_645740: the start of a team: 0 (2104, 0, -8), 1 (-183, 0, 5), otherwise the origin.</summary>
    public static Vector3 GetTeamPosition(byte byTeam) => byTeam switch
    {
        0 => new Vector3(2104f, 0f, -8f),
        1 => new Vector3(-183f, 0f, 5f),
        _ => Vector3.Zero,
    };

    /// <summary>
    /// sub_644630: the code name of the pole of the team (0 white, 1 red, 2 blue): kind 0 the waving
    /// pole NPC_EVENT_FLAGWAR_FLAP_FLAGPOLE_*, kind 1 the bare pole NPC_EVENT_FLAGWAR_FLAGPOLE_*.
    /// Another team or kind asserts: "".
    /// </summary>
    public static string GetFlagPoleCodeName(int nTeam, int nKind)
    {
        if (nKind == 0)
        {
            switch (nTeam)
            {
                case 0: return "NPC_EVENT_FLAGWAR_FLAP_FLAGPOLE_WHITE";
                case 1: return "NPC_EVENT_FLAGWAR_FLAP_FLAGPOLE_RED";
                case 2: return "NPC_EVENT_FLAGWAR_FLAP_FLAGPOLE_BLUE";
            }
        }
        else if (nKind == 1)
        {
            switch (nTeam)
            {
                case 0: return "NPC_EVENT_FLAGWAR_FLAGPOLE_WHITE";
                case 1: return "NPC_EVENT_FLAGWAR_FLAGPOLE_RED";
                case 2: return "NPC_EVENT_FLAGWAR_FLAGPOLE_BLUE";
            }
        }
        Diagnostics.AssertFail("CFlagWorldManager::GetFlagPoleCodeName");
        return string.Empty;
    }

    /// <summary>sub_6447A0: the spawn place of the event monsters: region 0x8009, (1314, 0, 255) for 0, (607, 0, 200) otherwise.</summary>
    public static NavPlace GetEventMonsterPlace(int nSecond) =>
        new((RegionId)0x8009, nSecond != 0 ? new Vector3(607f, 0f, 200f) : new Vector3(1314f, 0f, 255f));

    // ---------------------------------------------------------------------------------------------
    // The shard manager's messages.

    /// <summary>
    /// sub_644FA0 (0x34B1) by the BYTE kind: 1 a member's team (the move to the team's start; a
    /// failed move gets {0xFF, 1}; else the level class (asserted above 6), the team and the log 0xEA
    /// {2, level}; a team above 1 is logged "Abnormal Team Number!!. TeamNo : %d"), 2 the event time,
    /// 3 EndParticipation, 4 OnStarted, 5 OnFinished, 6 CreateMatch, 7 AddMatchMember, 8
    /// SendRandomMatchWorld, 9 AwardWinners, 11 RemoveMatchMember, 12 the entry time over, 13 / 14
    /// relayed to every game world, 0xFF {JID, notice} to the player. Another kind asserts.
    /// </summary>
    public void OnMsg34B1(Game game, Msg msg)
    {
        byte byKind = msg.ReadByte();
        switch (byKind)
        {
            case 1:
            {
                uint dwJID = msg.ReadUInt32();
                ushort wWorld = msg.ReadUInt16();
                ushort wLayer = msg.ReadUInt16();
                byte byTeam = msg.ReadByte();
                byte byLevelClass = msg.ReadByte();
                if (byTeam != 0 && byTeam != 1)
                {
                    Diagnostics.AssertFail("CFlagWorldManager::OnMsg34B1: team " + byTeam);
                    Diagnostics.Log(LogFlags.FatalToFile, $"Abnormal Team Number!!. TeamNo : {byTeam}");
                    return;
                }
                uint dwWorldLayer = wWorld | (uint)wLayer << 16;
                int nResult = MovePlayerToTeam(game, dwJID, dwWorldLayer, byTeam);
                if (nResult == 1)
                {
                    SendNotice(game.FindPlayerByJID(dwJID), 1);
                    return;
                }
                if (FindMatch(dwWorldLayer) is not { } match)
                {
                    Diagnostics.AssertFail("CFlagWorldManager::OnMsg34B1: no match");
                    return;
                }
                if (byLevelClass > 6)
                    Diagnostics.AssertFail("CFlagWorldManager::OnMsg34B1: level class " + byLevelClass);
                match.LevelClass = byLevelClass;
                match.SetTeamOfJID(dwJID, byTeam);
                if (game.FindPlayerByJID(dwJID) is { } pc)
                    game.Services.Log.LogChar(null, pc, 0xEA, EventTime, (uint)pc.Level << 8 | 2);
                return;
            }
            case 2:
                EventTime = msg.ReadUInt32();
                OnMsgKind2(game);
                return;
            case 3:
                EndParticipation(game);
                return;
            case 4:
                OnStarted(game);
                return;
            case 5:
                OnFinished(game);
                return;
            case 6:
                CreateMatch(msg);
                return;
            case 7:
                AddMatchMember(msg);
                return;
            case 8:
                SendRandomMatchWorld(game);
                return;
            case 9:
                AwardWinners(game);
                return;
            case 11:
                RemoveMatchMember(msg);
                return;
            case 12:
                TickBase = unchecked(TickCount - 1210000);
                return;
            case 13:
            case 14:
                SendKindToWorlds(game, byKind);
                return;
            case 0xFF:
            {
                uint dwJID = msg.ReadUInt32();
                byte byNotice = msg.ReadByte();
                SendNotice(game.FindPlayerByJID(dwJID), byNotice);
                return;
            }
            default:
                Diagnostics.AssertFail("CFlagWorldManager::OnMsg34B1: kind " + byKind);
                msg.SkipRemaining();
                return;
        }
    }

    /// <summary>sub_648550: 0x34B1 {byKind} to every game world.</summary>
    public static void SendKindToWorlds(Game game, byte byKind)
    {
        Msg msg = new(MsgNotify);
        msg.WriteByte(byKind);
        game.Worlds.Broadcast(game.Map.Multicast, msg);
    }

    /// <summary>sub_645450: m_dwLastTick 0, {2} to every world.</summary>
    public void OnMsgKind2(Game game)
    {
        LastTick = 0;
        SendKindToWorlds(game, 2);
    }

    /// <summary>sub_6484E0 (CGameSJ_FlagWorldParticipation::vf05): the entry state, then <see cref="OnMsgKind2"/>.</summary>
    public void BeginParticipation(Game game, uint dwEntryOpen)
    {
        EntryOpen = dwEntryOpen;
        OnMsgKind2(game);
    }

    /// <summary>sub_6484F0: the participants emptied, then {3} to every world.</summary>
    public void EndParticipation(Game game)
    {
        _participants.Clear();
        SendKindToWorlds(game, 3);
    }

    /// <summary>sub_645EA0: the state 1, the tick base now, {4} to every world.</summary>
    public void OnStarted(Game game)
    {
        State = 1;
        TickBase = TickCount;
        SendKindToWorlds(game, 4);
    }

    /// <summary>
    /// sub_645F10: the entry closed, the state 0, {5} to every world; the players of every match
    /// layer leave the world (slot 183) and every match is dropped. 1.
    /// </summary>
    public int OnFinished(Game game)
    {
        EntryOpen = 0;
        State = 0;
        SendKindToWorlds(game, 5);
        foreach (FlagWorldMatch match in _matches.Values)
        {
            if (game.Worlds.FindWorld(match.WorldID)?.GetLayer(match.LayerID) is not { } layer)
                continue;
            // CGObj::LeaveWorldReq (slot 183) of every user of the layer; the leave changes the
            // layer's users, so they are taken first.
            foreach (PlayerObject user in layer.Users.Values.ToArray())
            {
                if (user is PlayerCharacter pc)
                    game.Worlds.LeaveWorld(pc);
            }
        }
        _matches.Clear();
        return 1;
    }

    /// <summary>sub_6485A0 (CGameSJ_FlagWorld::vf07): <see cref="OnFinished"/>.</summary>
    public void FinishFlagWorld(Game game) => OnFinished(game);

    /// <summary>sub_646AC0 (kind 8): {8, WORD the world ID of INS_EVENT_RANDOMMATCH} to every world (the reference asserted).</summary>
    public static void SendRandomMatchWorld(Game game)
    {
        RefGameWorld? world = game.RefData.FindGameWorldByCodeName("INS_EVENT_RANDOMMATCH");
        if (world == null)
        {
            Diagnostics.AssertFail("CFlagWorldManager::SendRandomMatchWorld: no world");
            return;
        }
        Msg msg = new(MsgNotify);
        msg.WriteByte(8);
        msg.WriteUInt16(unchecked((ushort)world.ID));
        game.Worlds.Broadcast(game.Map.Multicast, msg);
    }

    /// <summary>sub_645520 (kind 6): a match for the world / layer of the packet.</summary>
    public void CreateMatch(Msg msg)
    {
        FlagWorldMatch match = new() { WorldID = msg.ReadUInt16(), LayerID = msg.ReadUInt16() };
        _matches.TryAdd(match.WorldKey, match);
    }

    /// <summary>sub_645600 (kind 7): the JID joins the match of the world / layer.</summary>
    public void AddMatchMember(Msg msg)
    {
        uint dwWorldLayer = msg.ReadUInt16() | (uint)msg.ReadUInt16() << 16;
        uint dwJID = msg.ReadUInt32();
        FindMatch(dwWorldLayer)?.AddMember(dwJID);
    }

    /// <summary>sub_6456A0 (kind 11): the JID leaves the match of the world / layer.</summary>
    public void RemoveMatchMember(Msg msg)
    {
        uint dwWorldLayer = msg.ReadUInt16() | (uint)msg.ReadUInt16() << 16;
        uint dwJID = msg.ReadUInt32();
        FindMatch(dwWorldLayer)?.RemoveMember(dwJID);
    }

    /// <summary>
    /// sub_6454B0: the player of the JID moves to the start of the team in the flag world's region
    /// (mode 2). 2 without the player, else 1 when the move failed and 0 when it worked.
    /// </summary>
    public int MovePlayerToTeam(Game game, uint dwJID, uint dwWorldLayer, byte byTeam)
    {
        if (game.FindPlayerByJID(dwJID) is not { } pc)
            return 2;
        Vector3 pos = GetTeamPosition(byTeam);
        return game.MovePlayer(pc, unchecked((ushort)dwWorldLayer), (ushort)(dwWorldLayer >> 16), RegionID, pos, 2) ? 0 : 1;
    }

    /// <summary>
    /// sub_645910 (0xB4B0): kind 1 / 2 with a JID and a result; a result of 0 adds / removes the JID
    /// in the participants, then 0x34B1 {0xFF, result} to the player. Other kinds are ignored.
    /// </summary>
    public void OnParticipationResult(Game game, Msg msg)
    {
        byte byKind = msg.ReadByte();
        if (byKind != 1 && byKind != 2)
        {
            msg.SkipRemaining();
            return;
        }
        uint dwJID = msg.ReadUInt32();
        byte byResult = msg.ReadByte();
        if (byResult == 0)
        {
            if (byKind == 1)
            {
                if (!_participants.Contains(dwJID))
                    _participants.Add(dwJID);
            }
            else
            {
                _participants.Remove(dwJID);
            }
        }
        SendNotice(game.FindPlayerByJID(dwJID), byResult);
    }

    /// <summary>sub_645C40: the JID is a participant.</summary>
    public bool IsParticipant(uint dwJID) => _participants.Contains(dwJID);

    /// <summary>
    /// sub_648270: the player of the JID may take part: online, alive, stall state not 2 / 4 / 6 /
    /// 7, the job state 4, not in a free battle team, no hostile guild count, a region (asserted)
    /// that is not a battle field and quest block 0x40000 not set.
    /// </summary>
    public static bool CanParticipate(Game game, uint dwJID)
    {
        if (game.FindPlayerByJID(dwJID) is not { } pc)
            return false;
        if (pc.LifeState != 1)
            return false;
        if (pc.StallState is 7 or 4 or 6 or 2 || pc.GetJobState() != 4 || pc.IsInFreeBattleTeam || pc.GuildHostileCount != 0)
            return false;
        if (game.Map.FindRegion(pc.WorldID, pc.Place.Region.Value) is not { } region)
        {
            Diagnostics.AssertFail("CFlagWorldManager::CanParticipate: no region");
            return false;
        }
        if (region.Ref?.IsBattleField == 1)
            return false;
        return !pc.IsQuestBlocked(0x40000);
    }

    /// <summary>
    /// sub_648360 (0x74B7): 0xB4B7 to the shard manager with per JID of the packet {JID, 1 / 0
    /// (CanParticipate)}, or {JID, 2} for a player that is not online.
    /// </summary>
    public static void OnParticipantLevelsReq(Game game, Msg msg)
    {
        Msg ack = new(MsgParticipantAck);
        while (msg.UnreadSize >= 4)
        {
            uint dwJID = msg.ReadUInt32();
            ack.WriteUInt32(dwJID);
            if (game.FindPlayerByJID(dwJID) == null)
                ack.WriteByte(2);
            else
                ack.WriteByte(CanParticipate(game, dwJID) ? (byte)1 : (byte)0);
        }
        game.ShardManagerSender(ack);
    }

    /// <summary>
    /// sub_645790 (CGObjChar::WriteAvailableInteractions): for an NPC whose code name holds
    /// NPC_CH_EVENT_KISAENG1 and a player while the shard's flag event runs: 1 when the player is not
    /// a participant (offer join), else 2 (offer cancel); 0 otherwise.
    /// </summary>
    public byte GetKisaengFlag(Game game, CharacterObject? npc, CharacterObject? pc)
    {
        if (npc == null || pc is not PlayerCharacter player || !npc.IsNpcNpc)
            return 0;
        if (!game.Services.HasMain || game.Services.Main.ShardInfo.FlagEvent == 0)
            return 0;
        if (npc.Ref?.CodeName128.Contains("NPC_CH_EVENT_KISAENG1", StringComparison.Ordinal) != true)
            return 0;
        return _participants.Contains(player.JID) ? (byte)2 : (byte)1;
    }

    /// <summary>sub_645E80 (CGObjPC::OnFlagWorldParticipationReq): a participant cancels (0x74B0 {2, JID}), anyone else requests.</summary>
    public int OnParticipationReq(Game game, uint dwJID)
    {
        if (IsParticipant(dwJID))
            return SendShardResult74B0(game, dwJID) ? 1 : 0;
        return RequestParticipation(game, dwJID);
    }

    /// <summary>sub_645E20: 0x74B0 {2, value} to the shard manager. True.</summary>
    public static bool SendShardResult74B0(Game game, uint dwValue)
    {
        Msg msg = new(MsgShard);
        msg.WriteByte(2).WriteUInt32(dwValue);
        game.ShardManagerSender(msg);
        return true;
    }

    /// <summary>
    /// sub_645C90: the participation request of an online player: below max level 20 0x34B1 {0xFF,
    /// 5}; a player that may not take part {0xFF, 0x15}; else the log 0xEA (the event time, {1,
    /// level}) and 0x74B0 {1, JID, max level} to the shard manager: 1. 0 otherwise.
    /// </summary>
    public int RequestParticipation(Game game, uint dwJID)
    {
        if (game.FindPlayerByJID(dwJID) is not { } pc)
            return 0;
        byte byMaxLevel = pc.GetMaxLevel();
        if (byMaxLevel < 20)
        {
            SendNotice(pc, 5);
            return 0;
        }
        if (!CanParticipate(game, dwJID))
        {
            SendNotice(pc, 0x15);
            return 0;
        }
        game.Services.Log.LogChar(null, pc, 0xEA, EventTime, (uint)pc.Level << 8 | 1);
        Msg msg = new(MsgShard);
        msg.WriteByte(1).WriteUInt32(dwJID).WriteByte(byMaxLevel);
        game.ShardManagerSender(msg);
        return 1;
    }

    /// <summary>sub_646A70: while the entry is open, 0x74B0 {9} to the shard manager and the entry closed.</summary>
    public void CloseEntry(Game game)
    {
        if (EntryOpen == 0)
            return;
        Msg msg = new(MsgShard);
        msg.WriteByte(9);
        game.ShardManagerSender(msg);
        EntryOpen = 0;
    }

    /// <summary>sub_646A20: unless the entry is open (1), 0x74B0 {8} to the shard manager and the entry open.</summary>
    public void OpenEntry(Game game)
    {
        if (EntryOpen == 1)
            return;
        Msg msg = new(MsgShard);
        msg.WriteByte(8);
        game.ShardManagerSender(msg);
        EntryOpen = 1;
    }

    /// <summary>
    /// GetTickCount_wrap_11 (0x648230): true once now - 10000 - the tick base is more than 10000 ms
    /// past the last tick (which then takes that value).
    /// </summary>
    public bool IsIntervalElapsed()
    {
        uint dwTick = unchecked(TickCount - 10000 - TickBase);
        if (unchecked(dwTick - LastTick) <= 10000)
            return false;
        LastTick = dwTick;
        return true;
    }

    /// <summary>
    /// DB_AddFlagEventParticipant (0x6480E0; the flag event item): exec _AddFlagEventParticipant of
    /// the player's JID (AQ_BrutalQuery), then 0x34B1 {0xFF, 0x0C}. False for no player.
    /// </summary>
    public static bool AddEventParticipant(Game game, PlayerCharacter? pc)
    {
        if (pc == null)
            return false;
        game.PostTimedJobBrutalQuery($"exec _AddFlagEventParticipant {unchecked((int)pc.JID)}");
        SendNotice(pc, 0x0C);
        return true;
    }

    // ---------------------------------------------------------------------------------------------
    // The players of a match.

    /// <summary>
    /// sub_6460C0 (OnEventZoneEntered): the index of the gate position whose first DWORD is the
    /// zone's, counted from the back (the count when there is none), picks the score of the match of
    /// the world / layer (an index past the scores throws out_of_range); 0 without a match.
    /// </summary>
    public uint GetGateTeamScore(uint dwWorldLayer, uint dwZone)
    {
        int nIndex = 0;
        for (int i = _gatePositions.Count - 1; i >= 0; --i, ++nIndex)
        {
            if (_gatePositions[i] == dwZone)
                break;
        }
        if (FindMatch(dwWorldLayer) is not { } match)
            return 0;
        return match.Scores[nIndex];
    }

    /// <summary>sub_648030 (OnResurrectMyChar): a player gets the revival wait of the match of his world / layer.</summary>
    public void OnResurrect(GameObject obj)
    {
        if (obj is PlayerCharacter pc && FindMatch(WorldKeyOf(pc)) is { } match)
            match.OnMemberResurrect(pc, TickCount);
    }

    /// <summary>
    /// sub_648080 (CGameWorld_Flag::OnPCLeave): a player leaving drops the flag (OnPlayerDead,
    /// ReleaseFlag) and leaves the revivals of the match of his world / layer.
    /// </summary>
    public void OnPlayerLeave(Game game, GameObject obj)
    {
        if (obj is not PlayerCharacter pc)
            return;
        OnPlayerDead(game, pc);
        ReleaseFlag(game, pc);
        FindMatch(WorldKeyOf(pc))?.RemovePlayer(pc);
    }

    /// <summary>
    /// sub_646160: the two are enemies in a match: both at the same world / layer with a match, one
    /// of them a monster, or both players of different teams.
    /// </summary>
    public bool AreEnemies(CharacterObject owner, CharacterObject caster)
    {
        if (WorldKeyOf(caster) != WorldKeyOf(owner))
            return false;
        if (FindMatch(WorldKeyOf(caster)) is not { } match)
            return false;
        if (caster.IsMonster || owner.IsMonster)
            return true;
        if (caster is PlayerCharacter pcCaster && owner is PlayerCharacter pcOwner)
            return match.GetTeamOfJID(pcCaster.JID) != match.GetTeamOfJID(pcOwner.JID);
        return false;
    }

    /// <summary>
    /// sub_645B70 (CGObjPC::WriteStateToStream): the team BYTE of the player in the match of his
    /// world / layer, 0xFF in world 1 or without a match; nothing for no player.
    /// </summary>
    public void WriteToStream(ServerCommon.Util.ByteStream stream, PlayerCharacter? pc)
    {
        if (pc == null)
            return;
        if (pc.WorldID != 1 && FindMatch(WorldKeyOf(pc)) is { } match)
        {
            stream.WriteByte(match.GetTeamOfJID(pc.JID));
            return;
        }
        stream.WriteByte(0xFF);
    }

    /// <summary>
    /// sub_646EA0: the team of the player in the match of his world / layer scores (its score 1;
    /// asserted without a match); then 0x34B1 {0xFF, 0x0B, the gate counted from the back by the team
    /// (0 without one), the team, the player's name} to every player of the match's teams in its
    /// world / layer.
    /// </summary>
    public void OnGateSelected(Game game, PlayerCharacter pc)
    {
        if (FindMatch(WorldKeyOf(pc)) is not { } match)
        {
            Diagnostics.AssertFail("CFlagWorldManager::OnGateSelected: no match");
            return;
        }
        byte byTeam = match.GetTeamOfJID(pc.JID);
        if (byTeam >= match.Scores.Length)
            throw new ArgumentOutOfRangeException(nameof(pc), "invalid vector<T> subscript");
        match.Scores[byTeam] = 1;
        uint dwGate = 0;
        int nIndex = 0;
        for (int i = _gatePositions.Count - 1; i >= 0; --i, ++nIndex)
        {
            if (nIndex == byTeam)
            {
                dwGate = _gatePositions[i];
                break;
            }
        }
        foreach (uint dwJID in match.Teams.Keys)
        {
            if (game.FindPlayerByJID(dwJID) is not { } member || WorldKeyOf(member) != match.WorldKey)
                continue;
            if (member.AllocClientMsg(MsgNotify) is not { } msg)
                continue;
            msg.WriteByte(0xFF).WriteByte(0x0B).WriteUInt32(dwGate).WriteByte(byTeam);
            msg.WriteString(pc.Name);
            member.SendClientMsg(msg);
        }
    }

    /// <summary>
    /// sub_6473B0: for a player in a match without a holder, every team state with a take running
    /// whose taker is none or the player is reset ({.., 1, 0, 0}); then the player's lock is cleared
    /// and his actions stop.
    /// </summary>
    public void ReleaseFlag(Game game, GameObject? obj)
    {
        if (obj is not PlayerCharacter pc || FindMatch(WorldKeyOf(pc)) is not { } match)
            return;
        if (match.HolderJID != 0)
            return;
        foreach (FlagWorldTeamState state in match.States)
        {
            if (state.Dw0C != 0 && (state.Dw08 == 0 || state.Dw08 == pc.JID))
            {
                state.Dw0C = 0;
                state.Dw04 = 1;
                state.Dw08 = 0;
            }
        }
        pc.SetAsyncQueryPending(0);
        pc.StopActions(game.SkillEngine);
    }

    /// <summary>
    /// sub_6470A0: a player selecting the flag NPC: a blocked way from the NPC to the player gets
    /// 0x34B1 {0xFF, 0x18}; else the NPC leaves, the player becomes the holder and stops.
    /// </summary>
    public void TakeFlagNPC(Game game, GameObject npc, PlayerCharacter pc)
    {
        if (!npc.IsNpc)
            return;
        NavPlace from = npc.Place;
        NavPlace place = pc.Place;
        if (game.Map.Navigation.ResolveMove(1, 1, ref from, ref place) == NavMoveResult.Collided)
        {
            SendNotice(pc, 0x18);
            return;
        }
        (npc as CharacterObject)?.SetLifeState(3);
        if (FindMatch(WorldKeyOf(pc)) == null)
        {
            Diagnostics.AssertFail("CFlagWorldManager::TakeFlagNPC: no match");
            return;
        }
        SetFlagHolder(game, WorldKeyOf(pc), pc.JID);
        pc.StopActions(game.SkillEngine);
    }

    /// <summary>
    /// sub_6471D0: when the dead player holds the flag of his match, the flag NPC NPC_EVENT_FLAGWAR_FLAG
    /// appears at his place (asserted and stopped when it does not), the holder is cleared, the three
    /// team states reset and every player of the match's teams in its world / layer gets 0x34B1
    /// {0xFF, 0x0F}.
    /// </summary>
    public void OnPlayerDead(Game game, GameObject? obj)
    {
        if (obj is not PlayerCharacter pc || FindMatch(WorldKeyOf(pc)) is not { } match)
            return;
        if (match.HolderJID != pc.JID)
            return;
        if (SpawnMonsterAt(game, "NPC_EVENT_FLAGWAR_FLAG", pc.Place, pc.WorldID, pc.LayerID, 0f) == null)
        {
            Diagnostics.AssertFail("CFlagWorldManager::OnPlayerDead: flag spawn");
            return;
        }
        SetFlagHolder(game, WorldKeyOf(pc), 0);
        foreach (FlagWorldTeamState state in match.States)
        {
            state.Dw0C = 0;
            state.Dw08 = 0;
            state.Dw04 = 1;
        }
        foreach (uint dwJID in match.Teams.Keys)
        {
            if (game.FindPlayerByJID(dwJID) is { } member && WorldKeyOf(member) == match.WorldKey)
                SendNotice(member, 0x0F);
        }
    }

    /// <summary>
    /// sub_647D40: the flag holder of the match changes. 0: the old holder (online) loses the flag
    /// buff of his team (a team above 1 is logged "Abnormal Team Number!!. TeamNo : %d" and asserted:
    /// the holder stays), the hold tick 0 and his lock. A new holder (online, not the old one) gets
    /// the buff of his team ("Abnormal TeamNumber for Flagworld!!. TeamNo : %d" for a team above 1,
    /// "EngageBuffSkill Failed. m_pSkillEffect[ %d ] == NULL" without the skill: logged and asserted,
    /// the holder stays), the hold tick, and every player of the match's teams in its world / layer
    /// gets 0x34B1 {0xFF, 9, the holder's name} (his team) or {0xFF, 10}; then his lock is cleared.
    /// A missing match is asserted.
    /// </summary>
    public void SetFlagHolder(Game game, uint dwWorldLayer, uint dwJID)
    {
        if (FindMatch(dwWorldLayer) is not { } match)
        {
            Diagnostics.AssertFail("CFlagWorldManager::SetFlagHolder: no match");
            return;
        }
        if (dwJID == 0)
        {
            if (match.HolderJID != 0 && game.FindPlayerByJID(match.HolderJID) is { } old)
            {
                byte byOldTeam = match.GetTeamOfJID(match.HolderJID);
                if (byOldTeam > 1)
                {
                    Diagnostics.AssertFail("CFlagWorldManager::SetFlagHolder: team " + byOldTeam);
                    Diagnostics.Log(LogFlags.FatalToFile, $"Abnormal Team Number!!. TeamNo : {byOldTeam}");
                    return;
                }
                match.HoldTick = 0;
                RefSkill? oldSkill = byOldTeam != 0 ? FlagSkill2 : FlagSkill1;
                if (oldSkill != null)
                    old.SkillBlock.FindBuff(unchecked((uint)oldSkill.ID), 0)?.End(1);
                old.SetAsyncQueryPending(0);
            }
            match.SetHolderJID(dwJID);
            return;
        }
        if (dwJID == match.HolderJID || game.FindPlayerByJID(dwJID) is not { } pc)
        {
            match.SetHolderJID(dwJID);
            return;
        }
        byte byTeam = match.GetTeamOfJID(dwJID);
        if (byTeam > 1)
        {
            Diagnostics.Log(LogFlags.FatalToFile, $"Abnormal TeamNumber for Flagworld!!. TeamNo : {byTeam}");
            Diagnostics.AssertFail("CFlagWorldManager::SetFlagHolder: team " + byTeam);
            return;
        }
        RefSkill? skill = byTeam != 0 ? FlagSkill2 : FlagSkill1;
        if (skill == null)
        {
            Diagnostics.Log(LogFlags.FatalToFile, $"EngageBuffSkill Failed. m_pSkillEffect[ {byTeam} ] == NULL");
            Diagnostics.AssertFail("CFlagWorldManager::SetFlagHolder: no skill");
            return;
        }
        if (!game.SkillEngine.UseSkill(pc, unchecked((uint)skill.ID), 0, 0))
        {
            Diagnostics.Log(LogFlags.FatalToFile, $"EngageBuffSkill Failed( {skill.BasicCode}). TeamNo : {byTeam}");
            Diagnostics.AssertFail("CFlagWorldManager::SetFlagHolder: UseSkill");
            return;
        }
        match.HoldTick = TickCount;
        foreach ((uint dwMember, byte byMemberTeam) in match.Teams)
        {
            if (game.FindPlayerByJID(dwMember) is not { } member || WorldKeyOf(member) != match.WorldKey)
                continue;
            if (member.AllocClientMsg(MsgNotify) is not { } msg)
                continue;
            msg.WriteByte(0xFF);
            if (byMemberTeam == byTeam)
            {
                msg.WriteByte(9);
                msg.WriteString(pc.Name);
            }
            else
            {
                msg.WriteByte(10);
            }
            member.SendClientMsg(msg);
        }
        pc.SetAsyncQueryPending(0);
        match.SetHolderJID(dwJID);
    }

    /// <summary>
    /// sub_647460: the flag of the team whose pole object the player selected (team object 1 needs a
    /// player of team 1, team object 2 one of team 0; none asserts). With the pole a waving one
    /// (state 0): a take running sends 0x34B1 {0xFF, 0x12}; a player within 15 of the flag takes it
    /// (every player of his layer gets 0x34B1 {0x0A, his game ID}; the take ends in 5 s, kind 1, the
    /// taker his JID; he is locked and stops); a player farther away is sent to 10 from the flag.
    /// </summary>
    public void TakeFlag(Game game, GameObject flag, PlayerCharacter pc)
    {
        if (FindMatch(WorldKeyOf(pc)) is not { } match)
            return;
        int nTeam = FindTeamOfObject(match, flag);
        switch (nTeam)
        {
            case 0:
                break;
            case 1:
                if (match.GetTeamOfJID(pc.JID) != 1)
                    return;
                break;
            case 2:
                if (match.GetTeamOfJID(pc.JID) != 0)
                    return;
                break;
            default:
                Diagnostics.AssertFail("CFlagWorldManager::TakeFlag: no team object");
                return;
        }
        FlagWorldTeamState state = match.States[nTeam];
        if (state.Dw00 != 0)
            return;
        if (state.Dw0C != 0)
        {
            SendNotice(pc, 0x12);
            return;
        }
        if (!BattleArenaManager.IsInRange(pc, flag, 15f))
        {
            BattleArenaManager.PushMoveNear(pc, flag, 10f);
            return;
        }
        NotifyLayer(pc);
        state.Dw0C = unchecked(TickCount + 5000);
        state.Dw04 = 1;
        state.Dw08 = pc.JID;
        pc.SetAsyncQueryPending(1);
        pc.StopActions(game.SkillEngine);
    }

    /// <summary>
    /// sub_647880: as <see cref="TakeFlag"/> for the holder of the match: team object 0 returns, 1
    /// needs team 0 and 2 team 1, the pole a bare one (state 1), the busy notice {0xFF, 0x13}, and the
    /// state becomes a return (kind 0, no taker).
    /// </summary>
    public void ReturnFlag(Game game, GameObject flag, PlayerCharacter pc)
    {
        if (FindMatch(WorldKeyOf(pc)) is not { } match)
            return;
        if (pc.JID != match.HolderJID)
            return;
        int nTeam = FindTeamOfObject(match, flag);
        switch (nTeam)
        {
            case 0:
                return;
            case 1:
                if (match.GetTeamOfJID(pc.JID) != 0)
                    return;
                break;
            case 2:
                if (match.GetTeamOfJID(pc.JID) != 1)
                    return;
                break;
            default:
                Diagnostics.AssertFail("CFlagWorldManager::ReturnFlag: no team object");
                return;
        }
        FlagWorldTeamState state = match.States[nTeam];
        if (state.Dw00 != 1)
            return;
        if (state.Dw0C != 0)
        {
            SendNotice(pc, 0x13);
            return;
        }
        if (!BattleArenaManager.IsInRange(pc, flag, 15f))
        {
            BattleArenaManager.PushMoveNear(pc, flag, 10f);
            return;
        }
        NotifyLayer(pc);
        state.Dw0C = unchecked(TickCount + 5000);
        state.Dw04 = 0;
        state.Dw08 = 0;
        pc.SetAsyncQueryPending(1);
        pc.StopActions(game.SkillEngine);
    }

    // The team whose pole object has the flag's game ID (3 without one; the original reads a
    // missing team object through null).
    private static int FindTeamOfObject(FlagWorldMatch match, GameObject flag)
    {
        int nTeam = 0;
        for (; nTeam < 3; ++nTeam)
        {
            if (match.GetTeamObject(nTeam)?.GameID == flag.GameID)
                break;
        }
        return nTeam;
    }

    // Every player of the layer of pc gets 0x34B1 {0x0A, the game ID of pc} (FlagWorld_NotifyLayer).
    private static void NotifyLayer(PlayerCharacter pc)
    {
        if (pc.Layer is not { } layer)
            return;
        foreach (PlayerObject user in layer.Users.Values)
        {
            if (user.AllocClientMsg(MsgNotify) is not { } msg)
                continue;
            msg.WriteByte(0x0A).WriteUInt32(pc.GameID);
            user.SendClientMsg(msg);
        }
    }

    // ---------------------------------------------------------------------------------------------
    // The objects of a match.

    /// <summary>
    /// sub_646230: a monster of the code name within the radius of the place (the flags and the
    /// tactics of the reference's rarity). Null (asserted) for an unknown code name or world, null
    /// for a place outside an online region or without a cell.
    /// </summary>
    public static NpcObject? SpawnMonsterAt(Game game, string codeName, NavPlace place, ushort wWorldID, ushort wLayerID, float fRadius)
    {
        if (game.RefData.FindRefObjByCodeName(codeName) is not RefObjChar refChar)
        {
            Diagnostics.AssertFail("CFlagWorldManager::SpawnMonsterAt: " + codeName);
            return null;
        }
        if (game.Worlds.FindWorld(wWorldID) == null)
        {
            Diagnostics.AssertFail("CFlagWorldManager::SpawnMonsterAt: no world " + wWorldID);
            return null;
        }
        if (game.Map.FindRegion(wWorldID, place.Region.Value) is not { CanEnterFlag: true })
            return null;
        if (place.Cell == null && !game.Map.Navigation.ResolveCell(ref place))
            return null;
        float fRandom = (float)(BattleArenaManager.Rand() / 32767.0);
        byte byFlags = refChar.Rarity;
        double dDegrees = fRandom * 360.0;
        float fAngle = (float)(dDegrees * (Math.PI / 180.0));
        RefTactics? tactics = game.AI.FindForRef(refChar, byFlags != 0);
        return game.SpawnMonster(place, wWorldID, wLayerID, refChar, null, tactics, fAngle, fRadius, (byte)(byFlags & 0x0F), out _, true);
    }

    /// <summary>
    /// sub_646510 (OnUpdate_OnPlayStarted): for both spawn places of the match of the world / layer,
    /// ten event monsters of its level class within 300 of the place; each gets the OnDead_Monster
    /// handler, one random monster of each place also the master key handler (OnDead_Monster_Key).
    /// A failed spawn is asserted and skipped. 1.
    /// </summary>
    public int SpawnEventMonsters(Game game, uint dwWorldLayer)
    {
        for (int nPlace = 0; nPlace < 2; ++nPlace)
        {
            if (FindMatch(dwWorldLayer) is not { } match)
                break;
            int nKeyIndex = BattleArenaManager.Rand() % 10;
            for (int i = 0; i < 10; ++i)
            {
                NpcObject? monster = SpawnMonsterAt(game, match.GetEventMonsterCodeName(), GetEventMonsterPlace(nPlace),
                                                    unchecked((ushort)dwWorldLayer), (ushort)(dwWorldLayer >> 16), 300f);
                if (monster == null)
                {
                    Diagnostics.AssertFail("CFlagWorldManager::SpawnEventMonsters: spawn");
                    continue;
                }
                if (i == nKeyIndex)
                    _keyMonsters.Add(monster);
                _eventMonsters.Add(monster);
            }
        }
        return 1;
    }

    private readonly HashSet<GameObject> _eventMonsters = [];   // the monsters with OnDead_Monster
    private readonly HashSet<GameObject> _keyMonsters = [];     // the monsters with OnDead_Monster_Key

    /// <summary>
    /// The kill events (kind 0 / 2, event 2) of the event monsters: OnDead_Monster_Key (kind 0): the
    /// master key NPC_EVENT_FLAGWAR_MASTERKEY appears at the monster's place and the handler unlinks
    /// (0); a failed spawn asserts (2). OnDead_Monster (kind 2): 3 for a character (a non-character
    /// asserts, 2). 2 for any other monster.
    /// </summary>
    public int OnMonsterKilled(Game game, CharacterObject monster, CharacterObject? killer, int nKind)
    {
        if (killer == null)
            return 2;
        if (nKind == 0)
        {
            if (!_keyMonsters.Remove(monster))
                return 2;
            if (SpawnMonsterAt(game, "NPC_EVENT_FLAGWAR_MASTERKEY", monster.Place, monster.WorldID, monster.LayerID, 0f) != null)
                return 0;
            Diagnostics.AssertFail("OnDead_Monster_Key: spawn");
            return 2;
        }
        return _eventMonsters.Remove(monster) ? 3 : 2;
    }

    /// <summary>
    /// sub_646860: every pole of the match of the world / layer is replaced: an existing one leaves
    /// (its state 1), then a new pole at the team's spot: the waving pole for the team when
    /// <paramref name="nKind"/> is 1 (state 0), the bare pole otherwise (state 1). A failed spawn
    /// asserts (no pole); a missing match asserts.
    /// </summary>
    public void ResetFlagPoles(Game game, uint dwWorldLayer, int nTeam, int nKind)
    {
        if (FindMatch(dwWorldLayer) is not { } match)
        {
            Diagnostics.AssertFail("CFlagWorldManager::ResetFlagPoles: no match");
            return;
        }
        for (int i = 0; i < 3; ++i)
        {
            int nPoleKind = i == nTeam && nKind == 1 ? 0 : 1;
            if (match.GetTeamObject(i) is { } old)
            {
                (old as CharacterObject)?.SetLifeState(3);
                match.SetTeamObject(i, null);
                match.States[i].Dw00 = 1;
            }
            (ushort wRegion, Vector3 pos) = FlagWorldMatch.GetTeamSpot(i);
            NpcObject? pole = SpawnMonsterAt(game, GetFlagPoleCodeName(i, nPoleKind), new NavPlace((RegionId)wRegion, pos),
                                             unchecked((ushort)dwWorldLayer), (ushort)(dwWorldLayer >> 16), 0f);
            if (pole == null)
                Diagnostics.AssertFail("CFlagWorldManager::ResetFlagPoles: spawn");
            match.SetTeamObject(i, pole);
            match.States[i].Dw00 = (uint)nPoleKind;
        }
    }

    /// <summary>sub_646850 (OnUpdate_InitialSpawn): the poles of team 0, kind 1. 1.</summary>
    public int SpawnInitialFlagPoles(Game game, uint dwWorldLayer)
    {
        ResetFlagPoles(game, dwWorldLayer, 0, 1);
        return 1;
    }

    /// <summary>sub_647CA0: the first team whose pole is the waving pole (case ignored), -1 without one; a missing match asserts: -1.</summary>
    public int GetWinningTeam(uint dwWorldLayer)
    {
        if (FindMatch(dwWorldLayer) is not { } match)
        {
            Diagnostics.AssertFail("CFlagWorldManager::GetWinningTeam: no match");
            return -1;
        }
        for (int i = 0; i < 3; ++i)
        {
            if (match.GetTeamObject(i) is not { } pole)
                continue;
            if (string.Equals(pole.Ref?.CodeName128, GetFlagPoleCodeName(i, 0), StringComparison.OrdinalIgnoreCase))
                return i;
        }
        return -1;
    }

    /// <summary>
    /// sub_646BE0 (kind 9): 0x34B1 {9} to every world, the entry closed; then per match the winners
    /// (team 0 for a waving pole of team 1, team 1 for team 2) in the match's world / layer get the
    /// trophy, the log 0xEA (the event time, {4, level}) and 0x34B1 {0xFF, 0x11}; every other player
    /// there gets {0xFF, 0x16} (a winner exists) or {0xFF, 0x17} and leaves the world.
    /// </summary>
    public void AwardWinners(Game game)
    {
        SendKindToWorlds(game, 9);
        EntryOpen = 0;
        foreach (FlagWorldMatch match in _matches.Values)
        {
            int nWinner = GetWinningTeam(match.WorldKey);
            byte byWinnerTeam = nWinner switch { 1 => 0, 2 => 1, _ => 0xFF };
            foreach (uint dwJID in match.Teams.Keys.ToArray())
            {
                if (game.FindPlayerByJID(dwJID) is not { } pc || WorldKeyOf(pc) != match.WorldKey)
                    continue;
                if (byWinnerTeam == match.GetTeamOfJID(pc.JID))
                {
                    pc.AddItemExt(game, Items.Enchant.InventoryOps.KindInventory, TrophyCodeName, 1, out _, 1, bNewStack: true);
                    game.Services.Log.LogChar(null, pc, 0xEA, EventTime, (uint)pc.Level << 8 | 4);
                    SendNotice(pc, 0x11);
                }
                else
                {
                    SendNotice(pc, nWinner is 1 or 2 ? (byte)0x16 : (byte)0x17);
                    game.Worlds.LeaveWorld(pc);
                }
            }
        }
    }

    /// <summary>
    /// FLAG_WORLD_EVENT_HANDLERS::OnDead (kind 0, event 2) of a player: the holder drops the flag
    /// (OnPlayerDead, ReleaseFlag); a killing player whose level is at most 9 from the victim's gets
    /// a trophy (logged 0xEA {3, level} when the add worked). 1; 2 without a killer or for a victim
    /// that is no player.
    /// </summary>
    public int OnPlayerKilled(Game game, CharacterObject victim, CharacterObject? killer)
    {
        if (killer == null || victim is not PlayerCharacter)
            return 2;
        OnPlayerDead(game, victim);
        ReleaseFlag(game, victim);
        byte byLow = Math.Min(killer.Level, victim.Level);
        byte byHigh = Math.Max(killer.Level, victim.Level);
        if (killer is PlayerCharacter pc && byHigh - byLow <= 9)
        {
            pc.AddItemExt(game, Items.Enchant.InventoryOps.KindInventory, TrophyCodeName, 1, out ushort wResult, 1, bNewStack: true);
            if (wResult == 1)
                game.Services.Log.LogChar(null, pc, 0xEA, EventTime, (uint)pc.Level << 8 | 3);
        }
        return 1;
    }

    /// <summary>
    /// FLAG_WORLD_EVENT_HANDLERS::OnSelectObj (0x5F1BB0, kind 0, event 28): the master key NPC scores
    /// the player's gate and leaves; the flag NPC is taken; otherwise the match of the player's world
    /// / layer (asserted: 2) checks the three poles: without a holder the waving pole of a team takes
    /// the flag, with a holder the bare pole returns it. 0; 2 for a target that is no NPC.
    /// </summary>
    public int OnSelectObject(Game game, PlayerCharacter pc, GameObject npc)
    {
        if (!npc.IsNpc)
            return 2;
        string code = npc.Ref?.CodeName128 ?? string.Empty;
        if (string.Equals(code, "NPC_EVENT_FLAGWAR_MASTERKEY", StringComparison.OrdinalIgnoreCase))
        {
            OnGateSelected(game, pc);
            (npc as CharacterObject)?.SetLifeState(3);
            return 0;
        }
        if (string.Equals(code, "NPC_EVENT_FLAGWAR_FLAG", StringComparison.OrdinalIgnoreCase))
        {
            TakeFlagNPC(game, npc, pc);
            return 0;
        }
        if (FindMatch(WorldKeyOf(pc)) is not { } match)
        {
            Diagnostics.AssertFail("FLAG_WORLD_EVENT_HANDLERS::OnSelectObj: no match");
            return 2;
        }
        for (int i = 0; i < 3; ++i)
        {
            if (match.HolderJID == 0)
            {
                if (string.Equals(code, GetFlagPoleCodeName(i, 0), StringComparison.OrdinalIgnoreCase))
                {
                    TakeFlag(game, npc, pc);
                    continue;
                }
                if (match.HolderJID == 0)
                    continue;
            }
            if (string.Equals(code, GetFlagPoleCodeName(i, 1), StringComparison.OrdinalIgnoreCase))
                ReturnFlag(game, npc, pc);
        }
        return 0;
    }

    /// <summary>
    /// FLAG_WORLD_EVENT_HANDLERS::OnUpdate_FlagChecker::vf01 (0x5F0D40) for the first player of a
    /// layer, while the flag world runs (2 otherwise or without a match):
    /// 1. every due revival: a dead player in the layer goes to town, recovers and moves to his
    ///    team's start in region 0x8009; a player elsewhere or alive leaves the revivals, which ends
    ///    the walk.
    /// 2. before 10 s after the start: 2. After 1210 s: the entry closes and the handler unlinks: 0.
    ///    Every 10 s the players of the match in the layer get 0x34B1 {0xFF, 0x0E, the last tick}.
    /// 3. per team state with a take that is due: the players of the match in its world / layer get
    ///    {0xFF, 0x10, the holder's team, his name} (a take), {0xFF, 9, the holder's name} (the
    ///    taker's team) or {0xFF, 10} while the holder is online; then the poles reset, the taker
    ///    becomes the holder and the state is {kind, 1, 0, 0}.
    /// 4. a holder in the layer who carried the flag for 60 s drops it.
    /// Then 2.
    /// </summary>
    /// <remarks>
    /// The revival walk of the original keeps a due entry of a revived player (it only erases on a
    /// player elsewhere or alive); a revived player is alive on the next walk and leaves then.
    /// </remarks>
    public int UpdateFlagChecker(Game game, PlayerCharacter first)
    {
        if (State == 0)
            return 2;
        uint dwFirstKey = WorldKeyOf(first);
        if (FindMatch(dwFirstKey) is not { } match)
            return 2;
        uint dwNow = TickCount;
        foreach ((uint dwJID, uint dwTick) in match.Respawns.ToArray())
        {
            if (dwTick > dwNow)
                continue;
            if (game.FindPlayerByJID(dwJID) is not { } pc)
                continue;
            if (dwFirstKey != WorldKeyOf(pc) || pc.LifeState != 2)
            {
                match.RemovePlayer(pc);
                break;
            }
            pc.ReturnToTown(game, 1);
            int nHP = (int)pc.GetParam(Objects.Params.ParamID.MaxHP);
            int nMP = (int)pc.GetParam(Objects.Params.ParamID.MaxMP);
            pc.Recover(nHP, nMP, 8);
            pc.SendVitalChange();
            Vector3 pos = GetTeamPosition(match.GetTeamOfJID(dwJID));
            game.MovePlayer(pc, match.WorldID, match.LayerID, 0x8009, pos, 2);
        }
        if (unchecked(TickBase + 10000) > dwNow)
            return 2;
        if (unchecked(TickBase + 1210000) <= dwNow)
        {
            CloseEntry(game);
            return 0;
        }
        if (IsIntervalElapsed())
        {
            foreach (uint dwJID in match.Teams.Keys)
            {
                if (game.FindPlayerByJID(dwJID) is not { } pc || WorldKeyOf(pc) != dwFirstKey)
                    continue;
                if (pc.AllocClientMsg(MsgNotify) is not { } msg)
                    continue;
                msg.WriteByte(0xFF).WriteByte(0x0E).WriteUInt32(LastTick);
                pc.SendClientMsg(msg);
            }
        }
        for (int nTeam = 0; nTeam < 3; ++nTeam)
        {
            FlagWorldTeamState state = match.States[nTeam];
            if (state.Dw0C == 0 || state.Dw0C > TickCount)
                continue;
            if (game.FindPlayerByJID(match.HolderJID) is { } holder)
            {
                foreach (uint dwJID in match.Teams.Keys)
                {
                    if (game.FindPlayerByJID(dwJID) is not { } pc || match.WorldKey != WorldKeyOf(pc))
                        continue;
                    if (pc.AllocClientMsg(MsgNotify) is not { } msg)
                        continue;
                    msg.WriteByte(0xFF);
                    if (state.Dw04 == 0)
                    {
                        msg.WriteByte(0x10).WriteByte(match.GetTeamOfJID(holder.JID));
                        msg.WriteString(holder.Name);
                    }
                    else if (match.GetTeamOfJID(pc.JID) == match.GetTeamOfJID(state.Dw08))
                    {
                        msg.WriteByte(9);
                        msg.WriteString(holder.Name);
                    }
                    else
                    {
                        msg.WriteByte(10);
                    }
                    pc.SendClientMsg(msg);
                }
            }
            int nKind = state.Dw04 == 0 ? 1 : 0;
            ResetFlagPoles(game, dwFirstKey, nTeam, nKind);
            SetFlagHolder(game, dwFirstKey, state.Dw08);
            state.Dw00 = state.Dw04;
            state.Dw04 = 1;
            state.Dw0C = 0;
            state.Dw08 = 0;
        }
        if (match.HoldTick == 0)
            return 2;
        foreach (uint dwJID in match.Teams.Keys.ToArray())
        {
            if (game.FindPlayerByJID(dwJID) is not { } pc || WorldKeyOf(pc) != dwFirstKey)
                continue;
            if (match.HolderJID != pc.JID || unchecked(match.HoldTick + 60000) > TickCount)
                continue;
            OnPlayerDead(game, pc);
            ReleaseFlag(game, pc);
        }
        return 2;
    }
}
