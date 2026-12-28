using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.World.Arena;

/// <summary>
/// CBattleArenaInfoFlag (BattleArenaInfoFlag.cpp; vftable 0xB0591C, 0x94 bytes): the flag arena.
/// Each team has flag poles; a flap (the flag on a pole) of the other team is captured by standing
/// at it for 5 seconds; its carrier (the buff SKILL_BATTLE_ARENA_FLAG_GET_01) brings it to a pole
/// of his own team. A captured flap / pole respawns as the other kind. The score is the kill score
/// plus 1000 per flap a team holds.
/// </summary>
/// <remarks>
/// The flag map is keyed by the object as the original's (its order is the order of the
/// pointers there, the order of registration here). Not ported yet: the carrier buff
/// (CGCharSkillBlock::UseSkill of an item / transaction skill) is logged once and taken as given.
/// </remarks>
public sealed class BattleArenaInfoFlag(BattleArenaManager manager) : BattleArenaInfo(manager)
{
    // The kinds of the 0x34D2 notices of the flag arena (after the 0xFF).
    private const byte NotifyTakenOwn = 0x80;       // + the carrier's name
    private const byte NotifyTakenOther = 0x81;
    private const byte NotifyCapture = 0x82;
    private const byte NotifyDropped = 0x83;
    private const byte NotifyDelivered = 0x84;      // + team, name
    private const byte NotifyFlapBusy = 0x85;
    private const byte NotifyPoleBusy = 0x86;
    private const byte NotifyBlocked = 0x87;
    private const byte NotifyScore = 0x88;          // + red, blue score
    private const byte NotifyHasFlag = 0x89;

    /// <summary>FLAG_KIND_FLAP / FLAG_KIND_POLE.</summary>
    public const uint KindFlap = 1, KindPole = 2;

    /// <summary>The dropped flag (NPC_BATTLE_ARENA_FLAGWAR_FLAG).</summary>
    public const string DroppedFlagCodeName = "NPC_BATTLE_ARENA_FLAGWAR_FLAG";

    private static int s_nSkillNoted;

    /// <summary>FLAG_ENTRY (0x10 bytes): a flap or a pole of the arena.</summary>
    public sealed class FlagEntry
    {
        /// <summary>+00 0 red, 1 blue, 2 white.</summary>
        public uint Team;
        /// <summary>+04 the tick the capture ends, 0 without one.</summary>
        public uint CaptureTick;
        /// <summary>+08 1 flap, 2 pole.</summary>
        public uint Kind;
        /// <summary>+0C the capturing player.</summary>
        public uint CaptureJID;
    }

    private readonly Dictionary<GameObject, FlagEntry> _flags = [];    // +64 m_mapFlag
    private readonly SortedDictionary<uint, uint> _carriers = [];      // +70 m_mapCarrier
    private readonly List<GameObject> _dropped = [];                    // +7C m_listDropped
    private uint _scoreTick;                                            // +88 m_dwScoreTick
    private bool _scorePending;                                         // +8C m_bScorePending

    /// <summary>+60 SKILL_BATTLE_ARENA_FLAG_GET_01.</summary>
    public RefSkill? FlagSkill { get; private set; }
    /// <summary>+8E the red (team 0) kill score.</summary>
    public ushort RedScore { get; private set; }
    /// <summary>+90 the blue (team 1) kill score.</summary>
    public ushort BlueScore { get; private set; }
    /// <summary>+64 the flaps and poles.</summary>
    public IReadOnlyDictionary<GameObject, FlagEntry> Flags => _flags;
    /// <summary>+70 the carriers by JID (the tick of the pick-up).</summary>
    public IReadOnlyDictionary<uint, uint> Carriers => _carriers;
    /// <summary>+7C the dropped flags.</summary>
    public IReadOnlyList<GameObject> Dropped => _dropped;

    /// <summary>
    /// CBattleArenaInfoFlag::vf01 (0x6641E0): the scores reset, the carrier buff skill (asserted
    /// without it); for a world of the battle arena the reward rates and the ticket drop rate, then
    /// every NPC data record of the world's code name spawns ("No NPC Data in Battle Arena %s!!"
    /// asserted without any) and the flaps / poles among them are registered.
    /// </summary>
    public override void Initialize(Game game)
    {
        _scoreTick = 0;
        _scorePending = false;
        BlueScore = 0;
        RedScore = 0;
        FlagSkill = game.RefData.FindSkillByCodeName("SKILL_BATTLE_ARENA_FLAG_GET_01");
        if (FlagSkill == null)
            Diagnostics.AssertFail("CBattleArenaInfoFlag::Initialize: no flag skill");
        if (!Manager.HasGameWorld(WorldID))
            return;
        if (!BattleArenaInfoPoint.LoadArenaParameters(this, game, out string worldCodeName))
            return;
        if (Manager.FindNpcData(worldCodeName) is not { } npcs)
        {
            Diagnostics.Log(LogFlags.Fatal, $"No NPC Data in Battle Arena {worldCodeName}!!");
            Diagnostics.AssertFail("CBattleArenaInfoFlag::Initialize: no NPC data");
            return;
        }
        foreach (BattleArenaNpcData data in npcs)
        {
            NavPlace place = new((RegionId)data.RegionID, new System.Numerics.Vector3(data.X, data.Y, data.Z));
            if (BattleArenaManager.SpawnArenaMonster(game, data.CodeName, place, WorldID, LayerID, 0f, 0xFF) is { } flag)
                RegisterFlag(flag);
        }
    }

    /// <summary>
    /// sub_6656A0: a carrier drops his flag: a flag object (radius 0, flags 0xFF) spawns at his place
    /// (asserted when it fails) and joins the dropped flags, the JID leaves the carriers, every
    /// member online gets 0x34D2 {0xFF, 0x83}.
    /// </summary>
    public void DropFlag(Game game, PlayerCharacter? pc)
    {
        if (pc == null || !_carriers.ContainsKey(pc.JID))
            return;
        if (BattleArenaManager.SpawnArenaMonster(game, DroppedFlagCodeName, pc.Place, WorldID, LayerID, 0f, 0xFF) is not { } flag)
        {
            Diagnostics.AssertFail("CBattleArenaInfoFlag::DropFlag: spawn");
            return;
        }
        _dropped.Add(flag);
        _carriers.Remove(pc.JID);
        foreach (uint dwJID in Members)
            SendFlagNotify(game.FindPlayerByJID(dwJID), NotifyDropped);
    }

    /// <summary>
    /// sub_665510: the carriers who are gone leave the carriers; the ones who carried their flag for
    /// more than 60 seconds drop it and their capture ends.
    /// </summary>
    public void DropExpiredFlags(Game game)
    {
        List<PlayerCharacter> expired = [];
        foreach ((uint dwJID, uint dwTick) in _carriers.ToArray())
        {
            if (game.FindPlayerByJID(dwJID) is not { } pc)
            {
                _carriers.Remove(dwJID);
                continue;
            }
            if (unchecked(Now - dwTick) > 60000)
                expired.Add(pc);
        }
        foreach (PlayerCharacter pc in expired)
        {
            DropFlag(game, pc);
            CancelCapture(game, pc);
        }
    }

    /// <summary>
    /// CBattleArenaInfoFlag::vf04 (0x664FB0): for a world of the battle arena: the base update, the
    /// captures, the expired carriers, then a pending score (at most every 3 seconds).
    /// </summary>
    public override void Update(Game game)
    {
        if (!Manager.HasGameWorld(WorldID))
            return;
        base.Update(game);
        UpdateCaptures(game);
        DropExpiredFlags(game);
        if (_scorePending)
        {
            uint dwTick = Now;
            if (unchecked(dwTick - _scoreTick) > 3000)
            {
                SendScore(game);
                _scoreTick = dwTick;
                _scorePending = false;
            }
        }
    }

    /// <summary>CBattleArenaInfoFlag::vf05 (0x6658B0): event 4 goes to the base; another event drops the flag and ends the capture.</summary>
    public override void OnMemberEvent(Game game, GameObject obj, byte byEvent)
    {
        if (byEvent == 4)
        {
            base.OnMemberEvent(game, obj, 4);
            return;
        }
        DropFlag(game, obj as PlayerCharacter);
        CancelCapture(game, obj as PlayerCharacter);
    }

    /// <summary>
    /// CBattleArenaInfoFlag::vf07 (0x665BD0): a killed player drops his flag and ends his capture;
    /// the ticket roll (with a drop rate); the other team scores; the score goes out at most every
    /// 3 seconds (else it is marked pending).
    /// </summary>
    public override void OnPlayerKilled(Game game, CharacterObject victim, CharacterObject killer)
    {
        if (victim is not PlayerCharacter pc)
            return;
        DropFlag(game, pc);
        CancelCapture(game, pc);
        if (TicketDropRate != 0)
            DropTicket(victim, killer);
        byte byTeam = GetTeam(pc.JID);
        if (byTeam == 0)
            ++BlueScore;
        else if (byTeam == 1)
            ++RedScore;
        uint dwTick = Now;
        if (unchecked(dwTick - _scoreTick) <= 3000)
        {
            _scorePending = true;
        }
        else
        {
            SendScore(game);
            _scoreTick = dwTick;
        }
    }

    /// <summary>
    /// sub_6647E0: the player takes a flag: the carrier buff ("EngageBuffSkill Failed (%s)" when it
    /// fails), a body mode 4 / 6 / 7 ends, the JID joins the carriers; every team member online gets
    /// 0x34D2 {0xFF, 0x80, the carrier's name} (own team) or {0xFF, 0x81}; the carrier's lock is
    /// cleared. 1, or 0 without the player or team (asserted).
    /// </summary>
    public byte PickUpFlag(Game game, uint dwJID)
    {
        if (game.FindPlayerByJID(dwJID) is not { } carrier)
            return 0;
        byte byTeam = GetTeam(dwJID);
        if (byTeam == 0xFF)
        {
            Diagnostics.AssertFail("CBattleArenaInfoFlag::PickUpFlag: no team");
            return 0;
        }
        if (FlagSkill != null)
            BattleArenaManager.NoteOnce(ref s_nSkillNoted, "the flag carrier buff of the battle arena (CGCharSkillBlock::UseSkill of SKILL_BATTLE_ARENA_FLAG_GET_01)");
        if (carrier.BodyMode is 4 or 7 or 6)
            carrier.SetBodyMode(0, 0xFF, 0f, 0);
        _carriers.TryAdd(dwJID, Now);
        foreach ((uint dwMember, byte byMemberTeam) in Teams)
        {
            if (game.FindPlayerByJID(dwMember) is not { } pc || pc.AllocClientMsg(MsgNotify) is not { } msg)
                continue;
            msg.WriteByte(0xFF);
            if (byMemberTeam == byTeam)
            {
                msg.WriteByte(NotifyTakenOwn);
                msg.WriteString(GetMemberName(carrier));
            }
            else
            {
                msg.WriteByte(NotifyTakenOther);
            }
            pc.SendClientMsg(msg);
        }
        carrier.SetAsyncQueryPending(0);
        return 1;
    }

    /// <summary>
    /// sub_664A00: an object of the six flap / pole code names joins the flags (no capture); the
    /// first four names compare with CompareStringA (case ignored), the last two with
    /// Util_StrCmpNoCase; other names are left out.
    /// </summary>
    public void RegisterFlag(GameObject obj)
    {
        string code = obj.Ref?.CodeName128 ?? string.Empty;
        uint dwKind, dwTeam;
        if (Is(code, "NPC_BATTLE_ARENA_FLAGWAR_FLAP_FLAGPOLE_WHITE"))
            (dwKind, dwTeam) = (KindFlap, 2);
        else if (Is(code, "NPC_BATTLE_ARENA_FLAGWAR_FLAP_FLAGPOLE_RED"))
            (dwKind, dwTeam) = (KindFlap, 0);
        else if (Is(code, "NPC_BATTLE_ARENA_FLAGWAR_FLAP_FLAGPOLE_BLUE"))
            (dwKind, dwTeam) = (KindFlap, 1);
        else if (Is(code, "NPC_BATTLE_ARENA_FLAGWAR_FLAGPOLE_WHITE"))
            (dwKind, dwTeam) = (KindPole, 2);
        else if (Is(code, "NPC_BATTLE_ARENA_FLAGWAR_FLAGPOLE_RED"))
            (dwKind, dwTeam) = (KindPole, 0);
        else if (Is(code, "NPC_BATTLE_ARENA_FLAGWAR_FLAGPOLE_BLUE"))
            (dwKind, dwTeam) = (KindPole, 1);
        else
            return;
        _flags.TryAdd(obj, new FlagEntry { Team = dwTeam, Kind = dwKind });
    }

    private static bool Is(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// sub_6652A0: the carrier brings the flag home: the buff ends, the lock is cleared and the JID
    /// leaves the carriers (asserted when it is not there); every member online gets 0x34D2 {0xFF,
    /// 0x84, the carrier's team, the carrier's name}.
    /// </summary>
    public void DeliverFlag(Game game, PlayerCharacter pc)
    {
        if (FlagSkill == null)
            Diagnostics.AssertFail("CBattleArenaInfoFlag::DeliverFlag: no flag skill");
        else
            pc.SkillBlock.FindBuff(unchecked((uint)FlagSkill.ID), 0)?.End(1);
        pc.SetAsyncQueryPending(0);
        if (!_carriers.Remove(pc.JID))
        {
            Diagnostics.AssertFail("CBattleArenaInfoFlag::DeliverFlag: not a carrier");
            return;
        }
        foreach (uint dwJID in Members)
        {
            if (game.FindPlayerByJID(dwJID) is not { } member || member.AllocClientMsg(MsgNotify) is not { } msg)
                continue;
            msg.WriteByte(0xFF);
            msg.WriteByte(NotifyDelivered);
            msg.WriteByte(GetTeam(pc.JID));
            msg.WriteString(GetMemberName(pc));
            member.SendClientMsg(msg);
        }
    }

    /// <summary>sub_6654C0: the code name of a flap (kind 1) / pole (kind 2) of the team, "" for anything else.</summary>
    public static string GetFlagCodeName(uint dwTeam, uint dwKind)
    {
        if (dwKind == KindFlap)
        {
            return dwTeam switch
            {
                0 => "NPC_BATTLE_ARENA_FLAGWAR_FLAP_FLAGPOLE_RED",
                1 => "NPC_BATTLE_ARENA_FLAGWAR_FLAP_FLAGPOLE_BLUE",
                2 => "NPC_BATTLE_ARENA_FLAGWAR_FLAP_FLAGPOLE_WHITE",
                _ => string.Empty,
            };
        }
        if (dwKind != KindPole)
            return string.Empty;
        return dwTeam switch
        {
            0 => "NPC_BATTLE_ARENA_FLAGWAR_FLAGPOLE_RED",
            1 => "NPC_BATTLE_ARENA_FLAGWAR_FLAGPOLE_BLUE",
            2 => "NPC_BATTLE_ARENA_FLAGWAR_FLAGPOLE_WHITE",
            _ => string.Empty,
        };
    }

    /// <summary>sub_6658F0: the flaps of each team.</summary>
    public void CountFlaps(out byte byRed, out byte byBlue)
    {
        byRed = 0;
        byBlue = 0;
        foreach (FlagEntry entry in _flags.Values)
        {
            if (entry.Kind != KindFlap)
                continue;
            if (entry.Team == 0)
                ++byRed;
            else if (entry.Team == 1)
                ++byBlue;
        }
    }

    /// <summary>The score of a team: its kill score plus 1000 per flap it holds.</summary>
    public uint TotalScore(int nTeam)
    {
        CountFlaps(out byte byRed, out byte byBlue);
        return nTeam == 0 ? (uint)(RedScore + 1000 * byRed) : (uint)(BlueScore + 1000 * byBlue);
    }

    /// <summary>sub_665990: every member online gets 0x34D2 {0xFF, 0x88, red score, blue score}.</summary>
    public void SendScore(Game game)
    {
        uint dwRed = TotalScore(0);
        uint dwBlue = TotalScore(1);
        foreach (uint dwJID in Members)
        {
            if (game.FindPlayerByJID(dwJID) is not { } pc || pc.AllocClientMsg(MsgNotify) is not { } msg)
                continue;
            msg.WriteByte(0xFF);
            msg.WriteByte(NotifyScore);
            msg.WriteUInt32(dwRed);
            msg.WriteUInt32(dwBlue);
            pc.SendClientMsg(msg);
        }
    }

    /// <summary>CBattleArenaInfoFlag::vf03 (0x665B80): 0 red, 1 blue, 2 a draw.</summary>
    public override byte GetWinner()
    {
        uint dwRed = TotalScore(0);
        uint dwBlue = TotalScore(1);
        if (dwRed > dwBlue)
            return 0;
        return dwRed < dwBlue ? (byte)1 : (byte)2;
    }

    /// <summary>
    /// sub_665430: the other kind of flag object of the entry's team spawns at the old one's place
    /// (radius 0, flags 0xFF), the old one leaves (life state 3). The new object, null when the
    /// spawn failed.
    /// </summary>
    public GameObject? RespawnFlag(Game game, FlagEntry entry, GameObject old)
    {
        uint dwKind = entry.Kind == KindFlap ? KindPole : KindFlap;
        NpcObject? obj = BattleArenaManager.SpawnArenaMonster(game, GetFlagCodeName(entry.Team, dwKind), old.Place, WorldID, LayerID, 0f, 0xFF);
        (old as CharacterObject)?.SetLifeState(3);
        return obj;
    }

    /// <summary>
    /// sub_664600: a dropped flag is taken when the player carries none (else notice 0x89), the way
    /// to it is free (else 0x34D2 {0xFF, 0x87}) and he is near it (PullToFlag 10): his actions stop,
    /// he picks the flag up and the flag object leaves.
    /// </summary>
    public void OnTouchDroppedFlag(Game game, PlayerCharacter pc, GameObject flag)
    {
        if (!flag.IsNpc)
            return;
        if (_carriers.ContainsKey(pc.JID))
        {
            SendNotify(pc, NotifyHasFlag);
            return;
        }
        NavPlace from = flag.Place;
        NavPlace place = pc.Place;
        if (game.Map.Navigation.ResolveMove(1, 1, ref from, ref place) == NavMoveResult.Collided)
        {
            SendFlagNotify(pc, NotifyBlocked);
            return;
        }
        int nAt = _dropped.IndexOf(flag);
        if (nAt < 0 || !BattleArenaManager.PullToFlag(pc, flag, 10f))
            return;
        BattleArenaManager.StopPCActions(game, pc);
        if (PickUpFlag(game, pc.JID) != 0)
        {
            _dropped.RemoveAt(nAt);
            (flag as CharacterObject)?.SetLifeState(3);
        }
    }

    /// <summary>sub_664F10: the capture starts: 0x34D2 {0xFF, 0x82}, it ends in 5 seconds, the player is locked and stops.</summary>
    private void BeginCapture(Game game, FlagEntry entry, PlayerCharacter pc)
    {
        SendFlagNotify(pc, NotifyCapture);
        entry.CaptureTick = unchecked(Now + 5000);
        entry.CaptureJID = pc.JID;
        pc.SetAsyncQueryPending(1);
        BattleArenaManager.StopPCActions(game, pc);
    }

    /// <summary>
    /// sub_664B90: a player without a flag at a flap of another team: {0xFF, 0x85} while it is being
    /// captured, else the capture starts when he is near.
    /// </summary>
    private void TouchFlap(Game game, FlagEntry entry, PlayerCharacter pc, GameObject flag)
    {
        if (entry.Kind != KindFlap || entry.Team == GetTeam(pc.JID))
            return;
        if (entry.CaptureTick != 0)
            SendFlagNotify(pc, NotifyFlapBusy);
        else if (BattleArenaManager.PullToFlag(pc, flag, 10f))
            BeginCapture(game, entry, pc);
    }

    /// <summary>
    /// sub_664C70: a carrier at a pole of his team: {0xFF, 0x86} while it is being captured, else
    /// the capture starts when he is near; at a flap the notice 0x89.
    /// </summary>
    private void TouchPole(Game game, FlagEntry entry, PlayerCharacter pc, GameObject flag)
    {
        if (entry.Kind != KindPole)
        {
            SendNotify(pc, NotifyHasFlag);
            return;
        }
        if (entry.Team != GetTeam(pc.JID))
            return;
        if (entry.CaptureTick != 0)
            SendFlagNotify(pc, NotifyPoleBusy);
        else if (BattleArenaManager.PullToFlag(pc, flag, 10f))
            BeginCapture(game, entry, pc);
    }

    /// <summary>
    /// CBattleArenaInfoFlag::vf06 (0x6644C0): a player (not in body mode 2) selects an object: a
    /// dropped flag, or a flap / pole of the map (by whether he carries a flag).
    /// </summary>
    public override void OnTouch(Game game, PlayerCharacter pc, GameObject obj)
    {
        if (pc.BodyMode == 2)
            return;
        if (Is(obj.Ref?.CodeName128 ?? string.Empty, DroppedFlagCodeName))
        {
            OnTouchDroppedFlag(game, pc, obj);
            return;
        }
        if (!_flags.TryGetValue(obj, out FlagEntry? entry))
            return;
        if (!_carriers.ContainsKey(pc.JID))
            TouchFlap(game, entry, pc, obj);
        else
            TouchPole(game, entry, pc, obj);
    }

    /// <summary>
    /// sub_665030: the captures that ended: the player stops and takes the flap or delivers his
    /// flag, and the object respawns as the other kind (a player who is gone ends the capture); the
    /// new objects are registered after the walk and the score goes out (at most every 3 seconds,
    /// else it is marked pending). 0.
    /// </summary>
    public int UpdateCaptures(Game game)
    {
        List<GameObject> created = [];
        foreach ((GameObject old, FlagEntry entry) in _flags.ToArray())
        {
            if (entry.CaptureTick == 0 || entry.CaptureTick > Now)
                continue;
            if (game.FindPlayerByJID(entry.CaptureJID) is { } pc)
            {
                BattleArenaManager.StopPCActions(game, pc);
                if (entry.Kind == KindFlap)
                    PickUpFlag(game, pc.JID);
                else if (entry.Kind == KindPole)
                    DeliverFlag(game, pc);
                else
                    Diagnostics.AssertFail("CBattleArenaInfoFlag::UpdateCaptures: kind " + entry.Kind);
                if (RespawnFlag(game, entry, old) is { } created1)
                {
                    created.Add(created1);
                    _flags.Remove(old);
                    continue;
                }
                Diagnostics.AssertFail("CBattleArenaInfoFlag::UpdateCaptures: respawn");
            }
            else
            {
                entry.CaptureTick = 0;
                entry.CaptureJID = 0;
            }
        }
        foreach (GameObject obj in created)
            RegisterFlag(obj);
        if (created.Count != 0)
        {
            uint dwTick = Now;
            if (unchecked(dwTick - _scoreTick) <= 3000)
            {
                _scorePending = true;
            }
            else
            {
                SendScore(game);
                _scoreTick = dwTick;
            }
        }
        return 0;
    }

    /// <summary>sub_665810: the first capture of the player ends, his lock is cleared and he stops.</summary>
    public void CancelCapture(Game game, PlayerCharacter? pc)
    {
        if (pc == null)
            return;
        foreach (FlagEntry entry in _flags.Values)
        {
            if (entry.CaptureJID == pc.JID)
            {
                entry.CaptureJID = 0;
                entry.CaptureTick = 0;
                break;
            }
        }
        pc.SetAsyncQueryPending(0);
        BattleArenaManager.StopPCActions(game, pc);
    }

    /// <summary>
    /// CBattleArenaInfoFlag::vf02 (0x665AB0): a pending score goes out; the first entry with a
    /// capturing player ends its capture (the player online is unlocked and stops).
    /// </summary>
    public override void FlushScore(Game game)
    {
        if (_scorePending)
        {
            SendScore(game);
            _scoreTick = Now;
            _scorePending = false;
        }
        foreach (FlagEntry entry in _flags.Values)
        {
            if (entry.CaptureJID == 0)
                continue;
            if (game.FindPlayerByJID(entry.CaptureJID) is { } pc)
            {
                pc.SetAsyncQueryPending(0);
                BattleArenaManager.StopPCActions(game, pc);
            }
            entry.CaptureJID = 0;
            entry.CaptureTick = 0;
            return;
        }
    }

    // 0x34D2 {0xFF, byKind} to the player.
    private static void SendFlagNotify(PlayerCharacter? pc, byte byKind) => SendNotify(pc, byKind);
}
