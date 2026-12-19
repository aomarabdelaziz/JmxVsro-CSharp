using OpenVSRO.ShardManager.Protocol;
using OpenVSRO.ShardManager.Users;

namespace OpenVSRO.ShardManager;

// The handler table (vf06 0x40d190, g_aMainProcessHandler) and the framework hooks.
public sealed partial class ShardMainProcess
{
    /// <summary>A handler of the main process: the message, the relay ID it came with and the context of a relay answer.</summary>
    public delegate void ShardMsgHandler(Msg msg, uint dwRelayID, uint dwContext);

    private readonly List<(ushort Opcode, MsgHandler Handler)> _extraHandlers = [];

    /// <summary>
    /// Registers a further handler (a subsystem's own opcode); called before the process is
    /// initialised (the tasks are registered), it is added after the table of the original.
    /// </summary>
    public void AddHandler(ushort wOpcode, MsgHandler handler) => _extraHandlers.Add((wOpcode, handler));

    /// <summary>A packet handler; a massive message with the opcode is unhandled.</summary>
    private void On(ushort wOpcode, ShardMsgHandler handler) =>
        RegisterHandler(wOpcode, (msg, relayId, context, massive) =>
        {
            if (msg != null)
                handler(msg, relayId, context);
            else
                OnUnhandledMsg(null, relayId, context, massive);
        });

    /// <summary>CServerProcessMain::OnMsg_2002: an answer that needs nothing (skipped).</summary>
    private void Ignore(ushort wOpcode) => RegisterHandler(wOpcode, (msg, _, _, _) => msg?.SkipRemaining());

    /// <summary>
    /// vf06 (0x40d190): the framework's handlers, then g_aMainProcessHandler in its order.
    /// </summary>
    protected override void InitMsgHandlers()
    {
        base.InitMsgHandlers();
        On(ShardOpcodes.PrepareUserReq, OnMsg_6204);
        On(ShardOpcodes.UserLogoutReq, OnMsg_6205);
        On(ShardOpcodes.SwitchSessionAck, OnMsg_A207);
        On(ShardOpcodes.ShardUsersAck, OnMsg_A20C);
        Ignore(ShardOpcodes.CharCreateAck);
        Ignore(ShardOpcodes.CharDeleteAck);
        Ignore(ShardOpcodes.CharRenameAck);
        On(ShardOpcodes.UserInfoAck, OnMsg_A318);
        On(ShardOpcodes.PunishmentNotify, OnMsg_6317);
        On(ShardOpcodes.SelectCharReq, OnMsg_7001);
        On(ShardOpcodes.LogoutGsReq, OnMsg_7005);
        On(ShardOpcodes.PrepareUserGsAck, OnMsg_B002);
        On(ShardOpcodes.EnterGameAck, OnMsg_B003);
        On(ShardOpcodes.LogoutGsAck, OnMsg_B004);
        On(ShardOpcodes.CharLobbyReq, OnMsg_7007);
        On(ShardOpcodes.PartyRequest, (msg, _, _) => _services.Parties.OnPartyRequest(msg));
        On(ShardOpcodes.PartyNotify, (msg, _, _) => _services.Parties.OnPartyNotify(msg));
        On(ShardOpcodes.GuildRequest, (msg, _, _) => _services.Guilds.OnGuildRequest(msg));
        On(ShardOpcodes.MessengerRequest, (msg, _, _) => _services.Messenger.OnMessengerRequest(msg));
        On(ShardOpcodes.VoteBallot, (msg, _, _) => _services.Votes.OnBallot(msg));
        On(ShardOpcodes.GameWorldList, (msg, _, _) => _services.GameWorlds.OnWorldListRequest(msg));
        On(ShardOpcodes.GameWorldOpen, (msg, _, _) => _services.GameWorlds.OnMsg_7C14(msg));
        On(ShardOpcodes.GameWorldClose, (msg, _, _) => _services.GameWorlds.OnMsg_7C16(msg));
        On(ShardOpcodes.TrainingCampReq, (msg, _, _) => _services.TrainingCamps.OnRequest7C80(msg));
        On(ShardOpcodes.TrainingCampReq2, (msg, _, _) => _services.TrainingCamps.OnRequest7C81(msg));
        On(ShardOpcodes.MentorExpBuffReq, OnMsg_7C84);
        // nullsub_3: registered for 0xBC85, does nothing.
        On(ShardOpcodes.MentorExpBuffIgnored, (_, _, _) => { });
        On(ShardOpcodes.CallUserResultAlt, OnMsg_3833);
        On(ShardOpcodes.CallUserResult, OnMsg_3833);
        On(ShardOpcodes.GuildNotify, (msg, _, _) => _services.Guilds.OnGuildNotify(msg));
        On(ShardOpcodes.GameServerRelay, OnMsg_7808);
        On(ShardOpcodes.GMCommandAck, OnMsg_B80B);
        On(ShardOpcodes.AqLogSelector, (msg, relay, _) => StartAdminQueryJob<Admin.LogSelectorQuery>(ShardOpcodes.AqLogSelector, msg, relay));
        On(ShardOpcodes.AqSiegeDataSelector, (msg, relay, _) => StartAdminQueryJob<Admin.SiegeDataSelectorQuery>(ShardOpcodes.AqSiegeDataSelector, msg, relay));
        On(ShardOpcodes.AqSiegeLogSelector, (msg, relay, _) => StartAdminQueryJob<Admin.SiegeLogSelectorQuery>(ShardOpcodes.AqSiegeLogSelector, msg, relay));
        On(ShardOpcodes.AqSiegeDataUpdater, (msg, relay, _) => StartAdminQueryJob<Admin.SiegeDataUpdaterQuery>(ShardOpcodes.AqSiegeDataUpdater, msg, relay));
        On(ShardOpcodes.AqCharDataSelector, (msg, relay, _) => StartAdminQueryJob<Admin.CharDataSelectorQuery>(ShardOpcodes.AqCharDataSelector, msg, relay));
        On(ShardOpcodes.AqNotice, OnMsg_4004);
        On(ShardOpcodes.AqStatistics, (msg, relay, _) => StartAdminQueryJob<Admin.StatisticsQuery>(ShardOpcodes.AqStatistics, msg, relay));
        On(ShardOpcodes.AqCharDataEditor, (msg, relay, _) => StartAdminQueryJob<Admin.CharDataEditorQuery>(ShardOpcodes.AqCharDataEditor, msg, relay));
        On(ShardOpcodes.AqUserDataSelector, (msg, relay, _) => StartAdminQueryJob<Admin.UserDataSelectorQuery>(ShardOpcodes.AqUserDataSelector, msg, relay));
        On(ShardOpcodes.AqCharOnlineStatus, OnMsg_4009);
        On(ShardOpcodes.AqOnlineCharJid, OnMsg_400A);
        On(ShardOpcodes.AqTrijobRanking, (msg, relay, _) => StartAdminQueryJob<Admin.TrijobRankingQuery>(ShardOpcodes.AqTrijobRanking, msg, relay));
        On(ShardOpcodes.AuthorizeReq, OnMsg_7C00);
        On(ShardOpcodes.AuthorizeAck, OnMsg_BC00);
        On(ShardOpcodes.DeletedChar, OnMsg_380E);
        On(ShardOpcodes.BillingEventNotify, OnMsg_6A00);
        On(ShardOpcodes.BillingStartAck, OnMsg_A900);
        On(ShardOpcodes.BillingNotify, OnMsg_6903);
        On(ShardOpcodes.BillingUserDataReq, OnMsg_6904);
        Ignore(ShardOpcodes.BillingUserDataAck);
        Ignore(ShardOpcodes.GMCommandLogAck);
        On(ShardOpcodes.RenameReq, OnMsg_7450);
        On(ShardOpcodes.SilkHistoryGsReq, OnMsg_711B);
        On(ShardOpcodes.SilkHistoryGsResult, OnMsg_B11C);
        On(ShardOpcodes.SilkHistoryAck, OnMsg_A31A);
        On(ShardOpcodes.RelayGameServers, OnMsg_3167);
        On(ShardOpcodes.PlayTimeReset, OnMsg_231F);
        On(ShardOpcodes.SiegeNotify, (msg, _, _) => _services.SiegeFortresses.OnMsg_385F(msg));
        On(ShardOpcodes.UniqueSpawn, OnMsg_34BB);
        On(ShardOpcodes.FlagWorldReq, (msg, _, _) => _services.FlagWorlds.OnMsg_74B0(msg));
        On(ShardOpcodes.FlagWorldLevels, (msg, _, _) => _services.FlagWorlds.OnParticipantLevels(msg));
        On(ShardOpcodes.BattleArenaReq, (msg, _, _) => _services.BattleArenas.OnMsg_74D0(msg));
        On(ShardOpcodes.BattleArenaCheckAck, (msg, _, _) => _services.BattleArenas.OnCheckAndGoAck(msg));
        On(ShardOpcodes.AqSuspectUser, OnMsg_4014);
        On(ShardOpcodes.TempleCount, OnMsg_74DB);
        On(ShardOpcodes.TempleScheduleReq, OnMsg_7CDC);
        On(ShardOpcodes.TempleWorldReq, OnMsg_7CE6);
        On(ShardOpcodes.ServerEventDetecting, (msg, _, _) => _services.ServerEvents.OnDetectingNotify(msg));
        On(ShardOpcodes.AqServerEventLog, (msg, relay, _) => Admin.ServerEventLogQuery.HandleRequest(_services, msg, relay));
        On(ShardOpcodes.AqScheduleInit, OnMsg_4019);
        On(ShardOpcodes.AqScheduleDefine, OnMsg_401A);
        On(ShardOpcodes.AqScheduleChange, OnMsg_401B);
        On(ShardOpcodes.AqOsTimeChange, OnMsg_4021);
        On(ShardOpcodes.AqStandardShardScheduleInfo, OnMsg_4022);
        RegisterHandler(ShardOpcodes.AqScheduleChangeStandardShard, (msg, relay, context, massive) =>
        {
            if (massive != null)
                OnMsg_4023(massive, relay);
            else
                OnUnhandledMsg(msg, relay, context, null);
        });
        On(ShardOpcodes.RelaySmToGs, (msg, _, _) => RelayToUserGameServer(msg, ShardOpcodes.RelaySmToGs, "CMainProcess::OnSR_RELAY_MSG_SM_TO_GS"));
        On(ShardOpcodes.OpenMarketSoldNotice, (msg, _, _) =>
            RelayToUserGameServer(msg, ShardOpcodes.OpenMarketSoldNotice, "CMainProcess::OnSR_RELAY_OPEN_MARKET_SOLD_ITEM_NOTICE"));
        On(ShardOpcodes.AqScheduleLog, OnMsg_4020);

        foreach ((ushort wOpcode, MsgHandler handler) in _extraHandlers)
            RegisterHandler(wOpcode, handler);
    }

    // -------------------------------------------------------------------------------------------
    // Framework hooks

    /// <summary>
    /// vf09 (0x40dda0): an unknown packet of a server is skipped; one of a user (the trailing JID)
    /// disconnects the user.
    /// </summary>
    protected override void OnUnhandledMsg(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        if (msg == null)
        {
            base.OnUnhandledMsg(null, dwRelayId, dwContext, massive);
            return;
        }
        if (ServerArch.FindCordBySession(msg.SessionId) != null)
        {
            Log.Printf(LogFlags.Warning, $"Unhandled msg detected from server! msg_id 0x{msg.Opcode:x}");
            msg.SkipRemaining();
            return;
        }
        uint dwJID = msg.UnreadSize >= 4 ? msg.PopTrailingUInt32() : 0;
        User? user = Users.FindUserByJID(dwJID);
        if (user != null)
        {
            Log.Printf(LogFlags.FatalToFile, $"unknown packet sender detected!!! will be disconnected (account_id: {user.LoginInfo.AccountID})");
            DisconnectUser(dwJID, 0xFF);
        }
        else
        {
            Log.Printf(LogFlags.FatalToFile, "unknown packet sender detected!!! but can't find target... ");
        }
        msg.SkipRemaining();
    }

    /// <summary>vf42 (0x40df00): CClientManager::OnServerDisconnected.</summary>
    protected override void OnCordClosed(ServerCord cord, ServerBody? peer) => Users.OnServerDisconnected(cord, peer);

    /// <summary>
    /// vf17 (0x40f670): a relay started here failed. The enter requests (0x7802 .. 0x7804)
    /// disconnect the user (the context is the JID); the one-by-one processor learns of a failed
    /// 0x631A; the rest is logged, ignored or asserted as in the original.
    /// </summary>
    protected override void OnRelayFailed(ushort wOpcode, uint dwContext)
    {
        switch (wOpcode)
        {
            case ShardOpcodes.MentorExpBuffAck:
                Log.Printf(LogFlags.Warning, "Relay SR_MENTOR_ACTIVATE_EXP_BUFF_ACK failed!!");
                return;
            case ShardOpcodes.MentorExpBuff:
                Log.Printf(LogFlags.Warning, "Relay SR_MENTOR_ACTIVATE_MENTOR_EXP_BUFF_REQ failed!!");
                return;
            case ShardOpcodes.EnterGameReq:
            case ShardOpcodes.SwitchSessionGs:
            case ShardOpcodes.LogoutUserGs:
                DisconnectUser(dwContext, 0xFF);
                return;
            case 0x7483:
                Log.Printf(LogFlags.Warning, "Relay SR_MENTOR_ACTIVATE_EXP_BUFF_REQ failed!!");
                return;
            case ShardOpcodes.BillingUserDataReq:
                Log.Printf(LogFlags.Warning, "Relay Billing Inform UserData Req to division manager failed!!");
                return;
            case ShardOpcodes.BillingStartReq:
                Log.Printf(LogFlags.Warning, "Relay Billing Start Req to division manager failed!!");
                return;
            case ShardOpcodes.UserInfoReq:
                Log.Printf(LogFlags.Warning, "Relay Punishment Req to division manager failed!!");
                return;
            case ShardOpcodes.SilkHistoryReq:
                _services.OneByOne.NotifyRelayFailure(dwContext);
                return;
            case ShardOpcodes.GMCommandLogReq:
                Log.Printf(LogFlags.Warning, "Relay GM Command Log Req to division manager failed!!");
                return;
            case ShardOpcodes.ShardUsersReq:
                Log.Printf(LogFlags.Warning, "failed to relay user Info. to global manager!!");
                return;
            case ShardOpcodes.CharCreateReq:
            case ShardOpcodes.CharDeleteReq:
            case ShardOpcodes.CharRenameReq:
            case ShardOpcodes.SwitchSessionReq:
                return;
            case ShardOpcodes.StartPlayTimeNotify:
                Log.Printf(LogFlags.Warning, "Relay FRAMEWORKMSG_START_PLAYTIME_INGAME_NOTIFY failed!!");
                return;
            case ShardOpcodes.PlayTime:
                Log.Printf(LogFlags.Warning, "Relay SR_PLAYTIME_FOR_METER_RATE_EXP_LIMIT_NOTIFY failed!!");
                return;
            default:
                // 0x620B, 0x620D and every other opcode assert.
                Diagnostics.AssertFail($"CMainProcess::OnRelayFailed: 0x{wOpcode:X4}");
                return;
        }
    }
}
