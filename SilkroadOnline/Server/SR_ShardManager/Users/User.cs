using OpenVSRO.BSNet;
using OpenVSRO.ServerCommon.Parties;
using OpenVSRO.ShardManager.Characters;
using OpenVSRO.ShardManager.Protocol;

namespace OpenVSRO.ShardManager.Users;

/// <summary>
/// A user (account) of the shard (CUser, User.h; 0x270 bytes, pooled by the client manager in the
/// original). The life cycle is here, the characters in <c>User.Characters.cs</c>.
/// </summary>
public sealed partial class User
{
    private readonly ShardServices _services;

    /// <summary>CUser::ctor (0x429500): state MAKELONG(0xFFFF, 0), every value cleared.</summary>
    public User(ShardServices services)
    {
        _services = services;
        GameWorld.Reset();
    }

    /// <summary>+004 the pending 0x7007 create request.</summary>
    public CharCreateData? CreateData { get; set; }
    /// <summary>+008 the party member info (party ID +0x68).</summary>
    public PartyMemberInfo PartyMember { get; } = new();
    /// <summary>+06C the guild of the selected character.</summary>
    public uint GuildID { get; set; }
    /// <summary>+070 the training camp of the selected character.</summary>
    public uint TrainingCampID { get; set; }
    /// <summary>+074 the training camp application.</summary>
    public uint CampRegID { get; set; }
    /// <summary>+078 the login data.</summary>
    public UserLoginInfo LoginInfo { get; } = new();
    /// <summary>+1F0 the game world context.</summary>
    public GameWorldContextEx GameWorld { get; } = new();
    /// <summary>+218 the transactions the user waits for.</summary>
    public PendingJobList JobProxy { get; } = new();
    /// <summary>+230 ms in the state (TickUserTimeouts).</summary>
    public uint StateTime { get; set; }
    /// <summary>+234 the low WORD the state, the high WORD the step (<see cref="UserStates"/>).</summary>
    public uint State { get; set; } = UserStates.Idle;
    /// <summary>+238 the small date time of the login.</summary>
    public uint LoginTime { get; set; }
    /// <summary>+23C the characters of the account.</summary>
    public List<Character> Characters { get; } = [];
    /// <summary>+248 the object of the selected character.</summary>
    public uint RefObjID { get; set; }
    /// <summary>+24C the party matching entry.</summary>
    public uint MatchEntryID { get; set; }
    /// <summary>+250 the country of the selected character's object.</summary>
    public byte Country { get; set; }
    /// <summary>+254 the name a user without party matches with.</summary>
    public string MatchName { get; set; } = string.Empty;

    /// <summary>The state (LOWORD of <see cref="State"/>).</summary>
    public ushort StateKind => (ushort)State;
    public uint JID => LoginInfo.JID;
    public uint CharID => LoginInfo.CharID;
    public string CharName => LoginInfo.CharName;
    /// <summary>The session of the game server.</summary>
    public uint SessionID => LoginInfo.GameServerSession;
    /// <summary>The session of the previous game server.</summary>
    public uint PrevSessionID => LoginInfo.PrevGameServerSession;
    /// <summary>Obj::GetField_0x244 (0x42a2e0): the character count.</summary>
    public int CharCount => Characters.Count;
    /// <summary>The world and layer of the user as one DWORD (+0x1F4).</summary>
    public uint GameWorldID => GameWorld.WorldLayer;

    /// <summary>Sets the state and restarts its time.</summary>
    public void SetState(uint dwState)
    {
        State = dwState;
        StateTime = 0;
    }

    /// <summary>
    /// CUser::Reset (0x4296f0): the user leaves its party, the matching, the training camp
    /// application, its guild and training camp (status refresh), its game world and the
    /// messenger; every value cleared and the characters released.
    /// </summary>
    public void Reset()
    {
        if (PartyMember.PartyID != 0)
            _services.Parties.RemoveMember(PartyMember.PartyID, LoginInfo.JID, 1);
        PartyMember.Clear();
        if (MatchEntryID != 0)
        {
            _services.Parties.OnCharLogout(this, MatchEntryID);
            MatchEntryID = 0;
        }
        if (CampRegID != 0)
        {
            _services.TrainingCamps.UnregisterOnLogout(this);
            CampRegID = 0;
        }
        if (GuildID != 0)
        {
            _services.Guilds.FindGuildT(GuildID)?.RefreshMemberStatus(LoginInfo.CharID, 2, 1, this);
            GuildID = 0;
        }
        if (TrainingCampID != 0)
        {
            _services.TrainingCamps.FindTrainingCamp(TrainingCampID)?.RefreshMemberStatus(LoginInfo.CharID, 1, 1, this);
            TrainingCampID = 0;
        }
        if (LoginInfo.JID != 0)
        {
            _services.GameWorlds.OnUserLogout(this);
            _services.Messenger.OnCharLogout(LoginInfo.JID);
        }
        LoginInfo.Reset();
        State = UserStates.Idle;
        GameWorld.Reset();
        StateTime = 0;
        LoginTime = 0;
        ReleaseAllCharacters();
        CreateData = null;
    }

    // ---------------------------------------------------------------------------------------
    // Pending transactions

    /// <summary>CUser_AddPendingJob (0x42abc0).</summary>
    public bool AddPendingJob(uint dwJID, ushort wOpcode) => JobProxy.Add(dwJID, wOpcode);

    /// <summary>CUser_RemovePendingJob (0x42abd0).</summary>
    public void RemovePendingJob(ushort wOpcode, uint dwJID) => JobProxy.Remove(dwJID, wOpcode);

    /// <summary>CUser_HasPendingJob (0x42abf0).</summary>
    public bool HasPendingJob(ushort wOpcode) => JobProxy.HasOpcode(wOpcode);

    // ---------------------------------------------------------------------------------------
    // State timeouts and play time (ClientManagerWorld1.cpp)

    /// <summary>
    /// CUser::GetStateTimeoutMs (0x4298b0): the ms the user may stay in its state, -1 for no
    /// limit. An unknown state asserts and gives 0.
    /// </summary>
    public int GetStateTimeoutMs() => GetStateTimeoutMs(State);

    /// <summary>The timeout of a state value (see <see cref="GetStateTimeoutMs()"/>).</summary>
    public static int GetStateTimeoutMs(uint dwState)
    {
        ushort wStep = UserStates.Step(dwState);
        switch ((ushort)dwState)
        {
            case 0:
                switch (wStep)
                {
                    case 0:
                    case 6:
                    case 8:
                        return -1;
                    case 5:
                        return 180000;
                }
                break;
            case 1:
                return wStep switch
                {
                    1 => 180000,
                    2 => 420000,
                    4 => 60000,
                    _ => -1,
                };
            case 2:
                return -1;
            case 3:
                if (wStep == 3)
                    return 180000;
                break;
        }
        Diagnostics.AssertFail("CUser::GetStateTimeoutMs");
        return 0;
    }

    /// <summary>
    /// User_GetMeterRateLevel: 0 up to the first threshold (hours), 1 up to the second, 2 above.
    /// </summary>
    public static int GetMeterRateLevel(ushort wPlayTime, byte byFirstHour, byte bySecondHour)
    {
        if (wPlayTime <= 3600 * byFirstHour)
            return 0;
        return wPlayTime > 3600 * bySecondHour ? 2 : 1;
    }

    /// <summary>
    /// CUser::AddPlayTime (0x42ac20): in game only; above the second threshold the play time
    /// stops counting; 0x3122 when the meter rate level changes.
    /// </summary>
    public void AddPlayTime(byte bySeconds)
    {
        if (StateKind != UserStates.StateInGame)
            return;
        byte byFirst = _services.MeterRate.FirstHour;
        byte bySecond = _services.MeterRate.SecondHour;
        int nLevel = GetMeterRateLevel(LoginInfo.PlayTime, byFirst, bySecond);
        if (nLevel != 2)
            LoginInfo.PlayTime = (ushort)(LoginInfo.PlayTime + bySeconds);
        if (GetMeterRateLevel(LoginInfo.PlayTime, byFirst, bySecond) != nLevel)
            SendPlayTime();
    }

    /// <summary>CUser::SendPlayTime_3122 (0x42acd0): {JID, WORD play time} to the game server.</summary>
    public bool SendPlayTime()
    {
        Msg msg = new Msg(ShardOpcodes.PlayTime).WriteUInt32(LoginInfo.JID).WriteUInt16(LoginInfo.PlayTime);
        return _services.Main.SendToServerBody(msg, LoginInfo.GameServerBodyID, 0);
    }

    /// <summary>CUser_SetPlayTimeFlagAndSend (0x42ac00).</summary>
    public bool SetPlayTimeFlagAndSend(ushort wFlag)
    {
        LoginInfo.PlayTime = wFlag;
        return SendPlayTime();
    }

    /// <summary>
    /// CUser::NotifyStartPlayTime_2320 (0x42ad50): {JID} to the GlobalManager; a failed relay
    /// disconnects the user.
    /// </summary>
    public void NotifyStartPlayTime()
    {
        ShardMainProcess main = _services.Main;
        Msg msg = new Msg(ShardOpcodes.StartPlayTimeNotify).WriteUInt32(LoginInfo.JID);
        if (!main.RelayMsgToBody(msg, ShardMainProcess.GlobalManagerID, 0, 0, 0))
        {
            Log.Printf(LogFlags.Notify, "FRAMEWORKMSG_START_PLAYTIME_INGAME_NOTIFY : Invalid GlobalServer");
            main.DisconnectUser(LoginInfo.JID, 0xFF);
        }
    }

    /// <summary>ShardMgr8A894C_CheckByte141 (0x42ab90): the GM level of the account is allowed for the IP.</summary>
    public bool HasGMLevelForIP() => _services.GMLevels.HasGMLevelForIP(LoginInfo.GMLevel);
}
