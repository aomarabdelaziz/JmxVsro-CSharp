using ShardParty = OpenVSRO.ShardManager.Parties.Party;
using OpenVSRO.ShardManager.Protocol;

namespace OpenVSRO.ShardManager.Arena;

/// <summary>
/// The battle arena (CBattleArenaMgr, BattleArena.cpp; 0x338 bytes, g_pBattleArenaMgr). Four
/// arena kinds (0 random, 1 party, 2 guild, 3 job), each with registrations per match type (0
/// occupy, 1 score / point, 2 flag; the match schedule jobs switch a match type on and off); the
/// layers come in three sizes (1..3: 8, 16 and 32 players). The game servers register the
/// players (0x74D0); the schedule jobs (<see cref="BattleArenaParticipationJob"/>,
/// <see cref="BattleArenaGameJob"/>, <see cref="BattleArenaMatchJob"/>) open and close the
/// participation, check the registered players (0x74D1 / 0xB4D1), build the teams, open the arena
/// layers and tell the game servers (0x34D2).
/// </summary>
/// <remarks>
/// Split by topic: this file has the state, the 0x74D0 requests and the notices;
/// <c>BattleArenaManager.Check.cs</c> the check of the registered players and its answers;
/// <c>BattleArenaManager.Teams.cs</c> the team building and the arena layers.
/// </remarks>
public sealed partial class BattleArenaManager
{
    /// <summary>BATTLEARENA_KIND_COUNT: 0 random, 1 party, 2 guild, 3 job.</summary>
    public const int KindCount = 4;
    /// <summary>BATTLEARENA_MATCH_COUNT: 0 occupy, 1 score, 2 flag.</summary>
    public const int MatchCount = 3;

    /// <summary>The kinds of the arena.</summary>
    public const byte KindRandom = 0;
    public const byte KindParty = 1;
    public const byte KindGuild = 2;
    public const byte KindJob = 3;

    private readonly ShardServices _services;

    /// <summary>CBattleArenaMgr::StaticInit (0x66db70): <see cref="Reset"/>.</summary>
    public BattleArenaManager(ShardServices services)
    {
        _services = services;
        for (int i = 0; i < KindCount; ++i)
        {
            for (int j = 0; j < MatchCount; ++j)
                Teams[i, j] = [];
        }
        for (int i = 0; i < MatchCount; ++i)
        {
            Random[i] = [];
            Party[i] = [];
            Guild[i] = [];
            JobA[i] = [];
            JobB[i] = [];
            PartyMember[i] = [];
            PartyOfUser[i] = [];
            PartyLevel[i] = [];
            PartyList[i] = [];
            GuildMemberList[i] = [];
            GuildMember[i] = [];
            GuildOfUser[i] = [];
            GuildLevel[i] = [];
            GuildList[i] = [];
        }
        Reset();
    }

    /// <summary>The services of the shard.</summary>
    public ShardServices Services => _services;

    /// <summary>+4 m_avecTeam: the teams per kind and match type.</summary>
    public List<BattleArenaTeam>[,] Teams { get; } = new List<BattleArenaTeam>[KindCount, MatchCount];
    /// <summary>+C4 m_amapRandom: JID -&gt; level.</summary>
    public SortedDictionary<uint, byte>[] Random { get; } = new SortedDictionary<uint, byte>[MatchCount];
    /// <summary>+E8 m_amapParty: JID -&gt; party ID.</summary>
    public SortedDictionary<uint, uint>[] Party { get; } = new SortedDictionary<uint, uint>[MatchCount];
    /// <summary>+10C m_amapGuild: JID -&gt; guild ID.</summary>
    public SortedDictionary<uint, uint>[] Guild { get; } = new SortedDictionary<uint, uint>[MatchCount];
    /// <summary>+130 m_amapJobA: JID -&gt; level (jobs 0 and 2).</summary>
    public SortedDictionary<uint, byte>[] JobA { get; } = new SortedDictionary<uint, byte>[MatchCount];
    /// <summary>+154 m_amapJobB: JID -&gt; level (jobs 1 and 3).</summary>
    public SortedDictionary<uint, byte>[] JobB { get; } = new SortedDictionary<uint, byte>[MatchCount];
    /// <summary>+178 m_amapPartyMember: party -&gt; JID -&gt; level.</summary>
    public SortedDictionary<uint, SortedDictionary<uint, byte>>[] PartyMember { get; } = new SortedDictionary<uint, SortedDictionary<uint, byte>>[MatchCount];
    /// <summary>+19C m_amapPartyOfUser: member JID -&gt; party.</summary>
    public SortedDictionary<uint, uint>[] PartyOfUser { get; } = new SortedDictionary<uint, uint>[MatchCount];
    /// <summary>+1C0 m_amapPartyLevel: party -&gt; highest level.</summary>
    public SortedDictionary<uint, byte>[] PartyLevel { get; } = new SortedDictionary<uint, byte>[MatchCount];
    /// <summary>+1E4 m_alistParty: {party, level}.</summary>
    public List<ArenaLevelEntry>[] PartyList { get; } = new List<ArenaLevelEntry>[MatchCount];
    /// <summary>+208 m_amapGuildMemberList: guild -&gt; the char IDs of the registration.</summary>
    public SortedDictionary<uint, List<uint>>[] GuildMemberList { get; } = new SortedDictionary<uint, List<uint>>[MatchCount];
    /// <summary>+22C m_amapGuildMember: guild -&gt; JID -&gt; level.</summary>
    public SortedDictionary<uint, SortedDictionary<uint, byte>>[] GuildMember { get; } = new SortedDictionary<uint, SortedDictionary<uint, byte>>[MatchCount];
    /// <summary>+250 m_amapGuildOfUser: member JID -&gt; guild.</summary>
    public SortedDictionary<uint, uint>[] GuildOfUser { get; } = new SortedDictionary<uint, uint>[MatchCount];
    /// <summary>+274 m_amapGuildLevel: guild -&gt; highest level.</summary>
    public SortedDictionary<uint, byte>[] GuildLevel { get; } = new SortedDictionary<uint, byte>[MatchCount];
    /// <summary>+298 m_alistGuild: {guild, level}.</summary>
    public List<ArenaLevelEntry>[] GuildList { get; } = new List<ArenaLevelEntry>[MatchCount];
    /// <summary>+2BC m_dwParticipationTime: the play time in ms (0x74D0 type 8).</summary>
    public uint ParticipationTime { get; private set; }
    /// <summary>+2C0 m_adwCheckCount: the outstanding 0xB4D1 answers per kind and match type.</summary>
    public uint[,] CheckCount { get; } = new uint[KindCount, MatchCount];
    /// <summary>+2F0 m_adwParticipation: 1 while the participation of the kind runs.</summary>
    public uint[] Participation { get; } = new uint[KindCount];
    /// <summary>+300 m_adwMatchActive: set by the match schedule jobs.</summary>
    public uint[] MatchActive { get; } = new uint[MatchCount];
    /// <summary>+30C m_dtParticipationBegin (time32).</summary>
    public uint ParticipationBegin { get; private set; }
    /// <summary>+334 m_abClosed: the layers of the kind are closed.</summary>
    public byte[] Closed { get; } = new byte[KindCount];

    /// <summary>CDateTime::GetCurrent (time32). Not in the original: a test hook.</summary>
    internal Func<uint> Now { get; set; } = static () => (uint)DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    /// <summary>rand(). Not in the original: a test hook.</summary>
    internal Func<int> Rand { get; set; } = static () => System.Random.Shared.Next(0x8000);

    /// <summary>Every message sent, with its session (0: the broadcast to the game servers). Not in the original: an observer for the tests.</summary>
    internal Action<uint, Msg>? SentMessages { get; set; }

    /// <summary>BroadcastToGameServers (BattleArena.cpp): to the running game servers of the shard.</summary>
    internal void Broadcast(Msg msg)
    {
        SentMessages?.Invoke(0, msg);
        if (!_services.HasMain)
        {
            Diagnostics.AssertFail("CBattleArenaMgr: no main process");
            return;
        }
        _services.Main.BroadcastToGameServers(msg, 0);
    }

    /// <summary>g_pBSNet->SendMsg: the message to one session.</summary>
    internal void Send(uint dwSessionID, Msg msg)
    {
        SentMessages?.Invoke(dwSessionID, msg);
        if (_services.HasMain)
            _services.Main.SendToSession(dwSessionID, msg);
    }

    /// <summary>CBattleArenaMgr::Reset (0x66e050, slot 1): no participation, no match, every kind closed.</summary>
    public void Reset()
    {
        for (int i = 0; i < KindCount; ++i)
        {
            Participation[i] = 0;
            Closed[i] = 1;
        }
        MatchActive[0] = 0;
        MatchActive[1] = 0;
        MatchActive[2] = 0;
    }

    /// <summary>CBattleArenaMgr::Clear (0x66e0a0, slot 2): no participation, no match.</summary>
    public void Clear()
    {
        for (int i = 0; i < KindCount; ++i)
            Participation[i] = 0;
        MatchActive[0] = 0;
        MatchActive[1] = 0;
        MatchActive[2] = 0;
    }

    /// <summary>CShard_BattleArenaSchedule::SetField_0x2BC (0x66f4d0): the play time in ms.</summary>
    public void SetParticipationTime(uint dwTime) => ParticipationTime = dwTime;

    /// <summary>BattleArenaSchedule_SetArenaSlot (0x66e5a0): the match schedule jobs switch a match type.</summary>
    public void SetMatchActive(byte byMatch, uint dwActive) => MatchActive[byMatch] = dwActive;

    /// <summary>CBattleArenaMgr::GetActiveMatchFlags (0x66e5b0): 0x10 &lt;&lt; match type for each active match type.</summary>
    public ushort GetActiveMatchFlags()
    {
        ushort wFlags = 0;
        if (MatchActive[0] != 0)
            wFlags = 0x10;
        if (MatchActive[1] != 0)
            wFlags |= 0x20;
        if (MatchActive[2] != 0)
            wFlags |= 0x40;
        return wFlags;
    }

    // -------------------------------------------------------------------------------------------
    // 0x74D0

    /// <summary>
    /// CBattleArenaMgr::OnMsg_74D0 (0x66e5e0) {BYTE type, ...}: 1 / 2 register / unregister, 3
    /// the GM commands {BYTE event, ...} (6 / 7 register / unregister, others
    /// <see cref="OnScheduleEvent"/> {kind}), 8 the participation time {JID}, 9 the end of the play
    /// {kind}, 0x11 closes the layers of a kind {kind}.
    /// </summary>
    public void OnMsg_74D0(Msg msg)
    {
        byte byType = msg.ReadByte();
        switch (byType)
        {
            case 1:
            case 2:
                OnRegisterReq(msg, byType);
                break;
            case 3:
            {
                byte byEvent = msg.ReadByte();
                if (byEvent == 6)
                {
                    OnRegisterReq(msg, 1);
                }
                else if (byEvent == 7)
                {
                    OnRegisterReq(msg, 2);
                }
                else
                {
                    byte byKind = msg.ReadByte();
                    OnScheduleEvent(byKind, byEvent);
                }
                break;
            }
            case 8:
            {
                uint dwJID = msg.ReadUInt32();
                Broadcast(BattleArenaMessages.ParticipationTime(dwJID, ParticipationTime));
                break;
            }
            case 9:
                SendEndPlay(msg.ReadByte());
                break;
            case 0x11:
                CloseArenaOnce(msg.ReadByte());
                break;
        }
    }

    /// <summary>
    /// CBattleArenaMgr::OnRegisterReq (0x66e990) {JID, kind, match, ...}: <paramref name="byAction"/>
    /// 1 registers (random {value}, party {party ID; 5 members at least}, guild {guild ID, up to 16
    /// member char IDs; 40 bytes at least}, job {value, job}), 2 unregisters. Errors: 1 a bad kind,
    /// match or a match switched off in Server.cfg, 4 the participation or the match type is not
    /// running.
    /// </summary>
    public void OnRegisterReq(Msg msg, byte byAction)
    {
        uint dwJID = msg.ReadUInt32();
        byte byKind = msg.ReadByte();
        byte byMatch = msg.ReadByte();

        byte byError = 0;
        if (byKind >= KindCount || byMatch >= MatchCount)
        {
            byError = BattleArenaResults.Invalid;
        }
        else if (Participation[byKind] == 0 || MatchActive[byMatch] == 0)
        {
            byError = BattleArenaResults.NotOpen;
        }
        else
        {
            if (!_services.HasMain)
                Diagnostics.AssertFail("CBattleArenaMgr::OnRegisterReq: no main process");
            else if (byMatch <= 2 && _services.Main.IsArenaMatchOpen(byMatch) == 0)
                byError = BattleArenaResults.Invalid;
        }
        if (byError != 0)
        {
            msg.SkipRemaining();
            SendRegisterAckError(byAction, dwJID, byError);
            return;
        }

        if (byAction == 2)
        {
            OnUnregisterReq(byKind, dwJID, byMatch);
            return;
        }
        if (byAction != 1)
            return;

        switch (byKind)
        {
            case KindRandom:
            {
                byte byValue = msg.ReadByte();
                if (IsUserRegistered(byMatch, byKind, dwJID))
                    break;
                Random[byMatch].TryAdd(dwJID, byValue);
                SendRegisterAckOk(1, dwJID, byKind, byMatch);
                break;
            }
            case KindParty:
            {
                uint dwPartyID = msg.ReadUInt32();
                if (IsUserRegistered(byMatch, byKind, dwJID))
                    break;
                ShardParty? party = _services.Parties.FindParty(dwPartyID);
                if (party == null)
                {
                    SendRegisterAckError(1, dwJID, BattleArenaResults.Invalid);
                    break;
                }
                if (party.MemberCount < 5)
                {
                    SendRegisterAckError(1, dwJID, BattleArenaResults.PartySize);
                    break;
                }
                Party[byMatch].TryAdd(dwJID, dwPartyID);
                SendRegisterAckOk(1, dwJID, byKind, byMatch);
                break;
            }
            case KindGuild:
            {
                uint dwGuildID = msg.ReadUInt32();
                if (IsUserRegistered(byMatch, byKind, dwJID))
                    break;
                if (msg.UnreadSize < 40)
                {
                    msg.SkipRemaining();
                    SendRegisterAckError(1, dwJID, BattleArenaResults.GuildList);
                    break;
                }
                Guild[byMatch].TryAdd(dwJID, dwGuildID);
                SendRegisterAckOk(1, dwJID, byKind, byMatch);

                List<uint> members = [];
                byte byCount = 0;
                if (msg.UnreadSize >= 4)
                {
                    for (;;)
                    {
                        members.Add(msg.ReadUInt32());
                        ++byCount;
                        if (byCount >= 16)
                        {
                            msg.SkipRemaining();
                            break;
                        }
                        if (msg.UnreadSize < 4)
                            break;
                    }
                }
                GuildMemberList[byMatch].TryAdd(dwGuildID, members);
                break;
            }
            case KindJob:
            {
                byte byValue = msg.ReadByte();
                byte byJob = msg.ReadByte();
                if (IsUserRegistered(byMatch, byKind, dwJID))
                    break;
                if (byJob is 1 or 3)
                    JobB[byMatch].TryAdd(dwJID, byValue);
                else
                    JobA[byMatch].TryAdd(dwJID, byValue);
                SendRegisterAckOk(1, dwJID, byKind, byMatch);
                break;
            }
        }
    }

    /// <summary>
    /// CBattleArenaMgr::IsUserRegistered (0x66ee50): true (and the error 2 sent) when the JID is
    /// registered for the kind and match type already.
    /// </summary>
    public bool IsUserRegistered(byte byMatch, byte byKind, uint dwJID)
    {
        bool bFound;
        switch (byKind)
        {
            case KindRandom:
                bFound = Random[byMatch].ContainsKey(dwJID);
                break;
            case KindParty:
                bFound = Party[byMatch].ContainsKey(dwJID);
                break;
            case KindGuild:
                bFound = Guild[byMatch].ContainsKey(dwJID);
                break;
            case KindJob:
                bFound = JobB[byMatch].ContainsKey(dwJID) || JobA[byMatch].ContainsKey(dwJID);
                break;
            default:
                return false;
        }
        if (!bFound)
            return false;
        SendRegisterAckError(1, dwJID, BattleArenaResults.Registered);
        return true;
    }

    /// <summary>
    /// CBattleArenaMgr::OnUnregisterReq (0x66ef90): the registration goes (a guild's member list
    /// with it) with 0xB4D0 {2, JID, 0, kind, match}; error 3 when there is none.
    /// </summary>
    public bool OnUnregisterReq(byte byKind, uint dwJID, byte byMatch)
    {
        switch (byKind)
        {
            case KindRandom:
                if (!Random[byMatch].Remove(dwJID))
                    break;
                SendRegisterAckOk(2, dwJID, KindRandom, byMatch);
                return true;
            case KindParty:
                if (!Party[byMatch].Remove(dwJID))
                    break;
                SendRegisterAckOk(2, dwJID, KindParty, byMatch);
                return true;
            case KindGuild:
            {
                if (!Guild[byMatch].Remove(dwJID, out uint dwGuildID))
                    break;
                SendRegisterAckOk(2, dwJID, KindGuild, byMatch);
                if (!GuildMemberList[byMatch].Remove(dwGuildID))
                    Diagnostics.AssertFail("CBattleArenaMgr::OnUnregisterReq: no guild member list");
                return true;
            }
            case KindJob:
                if (!JobB[byMatch].Remove(dwJID) && !JobA[byMatch].Remove(dwJID))
                    break;
                SendRegisterAckOk(2, dwJID, KindJob, byMatch);
                return true;
        }
        SendRegisterAckError(2, dwJID, BattleArenaResults.NotRegistered);
        return false;
    }

    /// <summary>
    /// CBattleArenaMgr::OnScheduleEvent (0x66f270): the GM commands of 0x74D0 type 3: 1 starts
    /// the participation (20 minutes of play), 2 ends it, 3 checks and goes, 4 ends the play, 5
    /// ends the game.
    /// </summary>
    public void OnScheduleEvent(byte byKind, byte byEvent)
    {
        switch (byEvent)
        {
            case 1:
                ParticipationTime = 1200000;
                SendParticipationStarted(byKind);
                break;
            case 2:
                SendParticipationEnded(byKind);
                break;
            case 3:
                CheckAndGo(byKind);
                break;
            case 4:
                SendEndPlay(byKind);
                break;
            case 5:
                OnGameEnded(byKind);
                break;
        }
    }

    // -------------------------------------------------------------------------------------------
    // 0xB4D0 / 0x34D2 to the game servers

    /// <summary>CBattleArenaMgr::SendRegisterAck_OK (0x66e800).</summary>
    public void SendRegisterAckOk(byte byAction, uint dwJID, byte byKind, byte byMatch) =>
        Broadcast(BattleArenaMessages.RegisterAckOk(byAction, dwJID, byKind, byMatch));

    /// <summary>CBattleArenaMgr::SendRegisterAck_Error (0x66e8a0).</summary>
    public void SendRegisterAckError(byte byAction, uint dwJID, byte byError) =>
        Broadcast(BattleArenaMessages.RegisterAckError(byAction, dwJID, byError));

    /// <summary>CBattleArenaMgr::SendKickUser (0x66e910): 0x34D2 {0xFF, JID, reason}.</summary>
    public void SendKickUser(uint dwJID, byte byReason) => Broadcast(BattleArenaMessages.Kick(dwJID, byReason));

    /// <summary>CBattleArenaMgr::SendParticipationStarted (0x66f2d0): the participation of the kind begins with 0x34D2 {2, kind, time, flags}.</summary>
    public void SendParticipationStarted(byte byKind)
    {
        if (Participation[byKind] != 0)
            return;
        ParticipationBegin = Now();
        Log.Printf(LogFlags.Notify, $"BattleArena: Participation started : {byKind}");
        Participation[byKind] = 1;
        ushort wFlags = GetActiveMatchFlags();
        Broadcast(BattleArenaMessages.WriteParticipationBegin(new Msg(ArenaOpcodes.BattleArenaNotice), byKind, ParticipationBegin, wFlags));
    }

    /// <summary>CBattleArenaMgr::SendParticipationEnded (0x66f3c0): the running participation ends with 0x34D2 {3, kind}.</summary>
    public void SendParticipationEnded(byte byKind)
    {
        if (Participation[byKind] != 1)
            return;
        Log.Printf(LogFlags.Notify, $"BattleArena: Participation ended : {byKind}");
        Participation[byKind] = 0;
        Broadcast(BattleArenaMessages.TypeAndKind(BattleArenaNoticeTypes.ParticipationEnd, byKind));
    }

    /// <summary>CBattleArenaMgr::SendEndPlay (0x66f450): 0x34D2 {9, kind}.</summary>
    public void SendEndPlay(byte byKind)
    {
        Log.Printf(LogFlags.Notify, $"BattleArena: End Play {byKind}");
        Broadcast(BattleArenaMessages.TypeAndKind(BattleArenaNoticeTypes.EndPlay, byKind));
    }

    // -------------------------------------------------------------------------------------------
    // The schedule jobs write into their 0x34FE notice

    /// <summary>CBattleArenaMgr::WriteParticipationStarted (0x66f4e0).</summary>
    public void WriteParticipationStarted(Msg msg, byte byKind)
    {
        if (Participation[byKind] != 0)
            return;
        ParticipationBegin = Now();
        Participation[byKind] = 1;
        ushort wFlags = GetActiveMatchFlags();
        BattleArenaMessages.WriteParticipationBegin(msg, byKind, ParticipationBegin, wFlags);
        Log.Printf(LogFlags.Notify, $"BattleArena: Participation started : {byKind}");
    }

    /// <summary>CBattleArenaMgr::WriteParticipationEnded (0x66f5c0).</summary>
    public void WriteParticipationEnded(Msg msg, byte byKind)
    {
        if (Participation[byKind] != 1)
            return;
        Participation[byKind] = 0;
        BattleArenaMessages.WriteTypeAndKind(msg, BattleArenaNoticeTypes.ParticipationEnd, byKind);
        Log.Printf(LogFlags.Notify, $"BattleArena: Participation ended : {byKind}");
    }

    /// <summary>CBattleArenaMgr::WriteLetsParticipate (0x66f630).</summary>
    public static void WriteLetsParticipate(Msg msg, byte byKind)
    {
        BattleArenaMessages.WriteTypeAndKind(msg, BattleArenaNoticeTypes.LetsParticipate, byKind);
        Log.Printf(LogFlags.Notify, $"BattleArena: Let's Participate Battle Arena {byKind}!");
    }

    /// <summary>CBattleArenaMgr::Write5MinRemain (0x66f680).</summary>
    public static void Write5MinRemain(Msg msg, byte byKind)
    {
        BattleArenaMessages.WriteTypeAndKind(msg, BattleArenaNoticeTypes.FiveMinLeft, byKind);
        Log.Printf(LogFlags.Notify, $"BattleArena: 5 Minute remains to begin game : {byKind}");
    }

    /// <summary>CBattleArenaMgr::Write1MinRemain (0x66f6d0).</summary>
    public static void Write1MinRemain(Msg msg, byte byKind)
    {
        BattleArenaMessages.WriteTypeAndKind(msg, BattleArenaNoticeTypes.OneMinLeft, byKind);
        Log.Printf(LogFlags.Notify, $"BattleArena: 1 Minute remains to begin game : {byKind}");
    }

    /// <summary>CBattleArenaMgr::WriteEndPlay (0x66f710).</summary>
    public static void WriteEndPlay(Msg msg, byte byKind)
    {
        BattleArenaMessages.WriteTypeAndKind(msg, BattleArenaNoticeTypes.EndPlay, byKind);
        Log.Printf(LogFlags.Notify, $"BattleArena: End Play {byKind}");
    }

    /// <summary>CBattleArenaMgr::WriteStopResurrect (0x66fb80).</summary>
    public static void WriteStopResurrect(Msg msg, byte byKind)
    {
        BattleArenaMessages.WriteTypeAndKind(msg, BattleArenaNoticeTypes.StopResurrect, byKind);
        Log.Printf(LogFlags.Notify, $"BattleArena: Stop Resurrect {byKind}");
    }

    /// <summary>
    /// CBattleArenaMgr::OnScheduledGameEnd (0x66f750): the participation ends (with its own
    /// notice), the registrations of the kind are dropped, {5, kind} into the notice.
    /// </summary>
    public void OnScheduledGameEnd(Msg msg, byte byKind)
    {
        SendParticipationEnded(byKind);
        ClearRegistrations(byKind);
        BattleArenaMessages.WriteTypeAndKind(msg, BattleArenaNoticeTypes.GameEnd, byKind);
        Log.Printf(LogFlags.Notify, $"BattleArena: Game Ended : {byKind}");
    }

    /// <summary>
    /// CBattleArenaMgr::OnGameEnded (0x674c70): the GM end of the game: participation ended,
    /// registrations of the kind dropped, 0x34D2 {5, kind}.
    /// </summary>
    public void OnGameEnded(byte byKind)
    {
        Log.Printf(LogFlags.Notify, $"BattleArena: Game Ended : {byKind}");
        SendParticipationEnded(byKind);
        ClearRegistrations(byKind);
        Broadcast(BattleArenaMessages.TypeAndKind(BattleArenaNoticeTypes.GameEnd, byKind));
    }

    /// <summary>The registrations of the kind are dropped (OnScheduledGameEnd, OnGameEnded).</summary>
    private void ClearRegistrations(byte byKind)
    {
        switch (byKind)
        {
            case KindRandom:
                for (int i = 0; i < MatchCount; ++i)
                    Random[i].Clear();
                break;
            case KindParty:
                for (int i = 0; i < MatchCount; ++i)
                {
                    Party[i].Clear();
                    PartyOfUser[i].Clear();
                    PartyLevel[i].Clear();
                    PartyList[i].Clear();
                    PartyMember[i].Clear();
                }
                break;
            case KindGuild:
                for (int i = 0; i < MatchCount; ++i)
                {
                    Guild[i].Clear();
                    GuildOfUser[i].Clear();
                    GuildLevel[i].Clear();
                    GuildList[i].Clear();
                    GuildMember[i].Clear();
                    GuildMemberList[i].Clear();
                }
                break;
            case KindJob:
                for (int i = 0; i < MatchCount; ++i)
                {
                    JobB[i].Clear();
                    JobA[i].Clear();
                }
                break;
        }
    }
}
