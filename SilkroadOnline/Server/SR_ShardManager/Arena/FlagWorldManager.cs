using OpenVSRO.ShardManager.Protocol;

namespace OpenVSRO.ShardManager.Arena;

/// <summary>
/// The flag world event (CFlagWorldMgr, FlagWorld.cpp; 0x58 bytes, g_pFlagWorldMgr). The game
/// servers register participants (0x74B0) while the participation phase runs; at the game start
/// the shard asks the game servers for the participants' levels (0x74B7 / 0xB4B7), sorts the
/// participants by level into teams of up to 16 members, opens an INS_EVENT_RANDOMMATCH layer per
/// team and tells the game servers the sides (0x34B1). The schedule jobs
/// (<see cref="FlagWorldParticipationJob"/>, <see cref="FlagWorldGameJob"/>) drive the phases.
/// </summary>
/// <remarks>
/// Split by topic: this file has the requests and the phase notices; <c>FlagWorldManager.Game.cs</c>
/// the level request, the team building and the layers.
/// </remarks>
public sealed partial class FlagWorldManager
{
    private readonly ShardServices _services;

    /// <summary>CFlagWorldMgr::StaticInit (0x669420): state 0.</summary>
    public FlagWorldManager(ShardServices services)
    {
        _services = services;
        ResetState();
    }

    /// <summary>The services of the shard.</summary>
    public ShardServices Services => _services;

    /// <summary>+4 m_vecTeam: the teams of the running game.</summary>
    public List<FlagWorldTeam> Teams { get; } = [];
    /// <summary>+14 m_mapParticipant: JID -&gt; the value of the 0x74B0 request (the level after the check).</summary>
    public SortedDictionary<uint, byte> Participants { get; private set; } = [];
    /// <summary>+20 m_mapPending: JID -&gt; the game servers yet to answer the level request.</summary>
    public SortedDictionary<uint, byte> Pending { get; } = [];
    /// <summary>+2C m_nState: 1 while the participation runs.</summary>
    public int State { get; private set; }
    /// <summary>+30 m_dtParticipationBegin (time32).</summary>
    public uint ParticipationBegin { get; private set; }

    /// <summary>CDateTime::GetCurrent (time32). Not in the original: a test hook.</summary>
    internal Func<uint> Now { get; set; } = static () => (uint)DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    /// <summary>rand(). Not in the original: a test hook.</summary>
    internal Func<int> Rand { get; set; } = static () => Random.Shared.Next(0x8000);

    /// <summary>Every message sent, with its session (0: the broadcast to the game servers). Not in the original: an observer for the tests.</summary>
    internal Action<uint, Msg>? SentMessages { get; set; }

    /// <summary>BroadcastToGameServers (FlagWorld.cpp): to the running game servers of the shard.</summary>
    internal void Broadcast(Msg msg)
    {
        SentMessages?.Invoke(0, msg);
        if (!_services.HasMain)
        {
            Diagnostics.AssertFail("CFlagWorldMgr: no main process");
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

    private void BroadcastNoticeByte(byte byType) => Broadcast(FlagWorldMessages.Notice(byType));

    /// <summary>CFlagWorldMgr::vf01 (0x669580): the participation state back to 0; true.</summary>
    public bool ResetState()
    {
        State = 0;
        return true;
    }

    /// <summary>Slot 2 (the same body as slot 1, 0x669580); no caller seen.</summary>
    public bool Slot02()
    {
        State = 0;
        return true;
    }

    /// <summary>
    /// CFlagWorldMgr::OnMsg_74B0 (0x669780) {BYTE type, ...}: 1 registers {JID, value}, 2
    /// unregisters {JID} (both answered with 0xB4B0; 4 outside the participation phase), 3 the GM
    /// commands {DWORD state} (<see cref="ForceState"/>), 8 and 9 go to the game servers as 0x34B1
    /// {type}.
    /// </summary>
    public void OnMsg_74B0(Msg msg)
    {
        byte byType = msg.ReadByte();
        uint dwValue = 0;
        if (byType is >= 1 and <= 2)
        {
            dwValue = msg.ReadUInt32();
            if (State == 0)
            {
                // Not in the participation phase.
                msg.SkipRemaining();
                Broadcast(FlagWorldMessages.RegisterAck(byType, dwValue, FlagWorldResults.NotOpen));
                return;
            }
        }

        switch (byType)
        {
            case 1:
            {
                byte byValue = msg.ReadByte();
                if (Participants.TryAdd(dwValue, byValue))
                    Broadcast(FlagWorldMessages.RegisterAck(byType, dwValue, FlagWorldResults.Ok));
                else
                    Broadcast(FlagWorldMessages.RegisterAck(byType, dwValue, FlagWorldResults.Registered));
                break;
            }
            case 2:
                if (Participants.Remove(dwValue))
                    Broadcast(FlagWorldMessages.RegisterAck(byType, dwValue, FlagWorldResults.Ok));
                else
                    Broadcast(FlagWorldMessages.RegisterAck(byType, dwValue, FlagWorldResults.NotRegistered));
                break;
            case 3:
                dwValue = msg.ReadUInt32();
                ForceState((int)dwValue);
                break;
            case 8:
            case 9:
                BroadcastNoticeByte(byType);
                break;
            default:
                Diagnostics.AssertFail($"CFlagWorldMgr::OnMsg_74B0: type {byType}");
                break;
        }
    }

    /// <summary>
    /// CFlagWorldMgr::ForceState (0x66aaa0): the GM commands of 0x74B0 type 3: 1 begins and 2 ends
    /// the participation, 3 requests the levels (the game start), 4 ends the game, 5 stops the
    /// play (0x34B1 {12}).
    /// </summary>
    public void ForceState(int nState)
    {
        switch (nState)
        {
            case 1:
                BeginParticipationAndNotify();
                break;
            case 2:
                EndParticipationAndNotify();
                break;
            case 3:
                RequestParticipantLevels();
                break;
            case 4:
                EndGameAndNotify();
                break;
            case 5:
                Log.Printf(LogFlags.Notify, "FlagWorld: force stop playing");
                BroadcastNoticeByte(FlagWorldNoticeTypes.ForceStop);
                break;
        }
    }

    // -------------------------------------------------------------------------------------------
    // The phases; the schedule jobs write into their 0x34FE notice

    /// <summary>CFlagWorldMgr::BeginParticipation (0x66a790): outside the phase the phase begins, {2, begin time} into the notice.</summary>
    public void BeginParticipation(Msg msg)
    {
        if (State != 0)
            return;
        ParticipationBegin = Now();
        Log.Printf(LogFlags.Notify, "FlagWorld: Participation started");
        State = 1;
        FlagWorldMessages.WriteParticipationBegin(msg, ParticipationBegin);
    }

    /// <summary>CFlagWorldMgr::EndParticipation (0x66a810): in the phase the phase ends, {3} into the notice.</summary>
    public void EndParticipation(Msg msg)
    {
        if (State != 1)
            return;
        Log.Printf(LogFlags.Notify, "FlagWorld: Participation ended");
        State = 0;
        msg.WriteByte(FlagWorldNoticeTypes.ParticipationEnd);
    }

    /// <summary>CFlagWorldMgr::Notify5MinBeforeGame (0x66a850): {13} into the notice.</summary>
    public void Notify5MinBeforeGame(Msg msg)
    {
        Log.Printf(LogFlags.Notify, "FlagWorld: 5 Minute remains to begin game");
        msg.WriteByte(FlagWorldNoticeTypes.FiveMinLeft);
    }

    /// <summary>CFlagWorldMgr::Notify1MinBeforeGame (0x66a880): {14} into the notice.</summary>
    public void Notify1MinBeforeGame(Msg msg)
    {
        Log.Printf(LogFlags.Notify, "FlagWorld: 1 Minute remains to begin game");
        msg.WriteByte(FlagWorldNoticeTypes.OneMinLeft);
    }

    /// <summary>
    /// CFlagWorldMgr::EndGame (0x66a8b0): the team layers close, the participation ends (with its
    /// own notice), the participants go and {5} goes into the notice.
    /// </summary>
    public void EndGame(Msg msg)
    {
        Log.Printf(LogFlags.Notify, "FlagWorld: game ended");
        CloseTeamLayers();
        EndParticipationAndNotify();
        Participants.Clear();
        msg.WriteByte(FlagWorldNoticeTypes.GameEnd);
    }

    /// <summary>CFlagWorldMgr::BeginParticipationAndNotify (0x66a920): <see cref="BeginParticipation"/> with its own 0x34B1.</summary>
    public void BeginParticipationAndNotify()
    {
        if (State != 0)
            return;
        ParticipationBegin = Now();
        Log.Printf(LogFlags.Notify, "FlagWorld: Participation started");
        State = 1;
        Broadcast(FlagWorldMessages.WriteParticipationBegin(new Msg(ArenaOpcodes.FlagWorldNotice), ParticipationBegin));
    }

    /// <summary>CFlagWorldMgr::EndParticipationAndNotify (0x66a9d0): <see cref="EndParticipation"/> with its own 0x34B1 {3}.</summary>
    public void EndParticipationAndNotify()
    {
        if (State != 1)
            return;
        Log.Printf(LogFlags.Notify, "FlagWorld: Participation ended");
        State = 0;
        BroadcastNoticeByte(FlagWorldNoticeTypes.ParticipationEnd);
    }

    /// <summary>CFlagWorldMgr::EndGameAndNotify (0x66a600): <see cref="EndGame"/> with its own 0x34B1 {5}.</summary>
    public void EndGameAndNotify()
    {
        Log.Printf(LogFlags.Notify, "FlagWorld: game ended");
        CloseTeamLayers();
        EndParticipationAndNotify();
        Participants.Clear();
        BroadcastNoticeByte(FlagWorldNoticeTypes.GameEnd);
    }
}
