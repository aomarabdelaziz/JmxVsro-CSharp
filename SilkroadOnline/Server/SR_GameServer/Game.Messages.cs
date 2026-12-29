using JmxVsro.GameServer.Protocol;
using JmxVsro.GameServer.Schedules;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer;

/// <summary>
/// The packets the main process has no handler for (CGame::OnUnhandledMsg, sub_414260): the
/// shard manager's notices and answers, and the players' commands (the rest goes to the command
/// dispatcher).
/// </summary>
public sealed partial class Game
{
    /// <summary>
    /// The shard manager's packets the port skips on purpose: 0x3C03 (the shard's time, see the
    /// remarks of OnUnhandledMsg). The packet does not reach the command dispatcher (the original
    /// never sends it there).
    /// </summary>
    private static readonly HashSet<ushort> s_skippedOpcodes =
    [
        0x3C03,
    ];

    /// <summary>
    /// CGame::OnUnhandledMsg (sub_414260, from CMainProcess::OnUnhandledMsg): the shard manager's
    /// game world layers (0xBC10), package flags (0x34BA) and climate times (0x3809); every
    /// opcode the original handles here is handled (0x3C03 is skipped); anything else goes to
    /// <see cref="Commands"/>. An exception skips the rest of the packet and is logged
    /// (" An Exception occurred in CGame::ProcessMessage() MsgID : %x").
    /// </summary>
    /// <remarks>
    /// 0x3C03 sets the machine's clock to the shard's time (SetLocalTime) in the original. The port
    /// does not change the system clock: the server runs on the host's own synchronised time.
    /// The relay job results (0xB866 party, 0xB8F7 guild, 0xBB06 messenger, 0xBC14 game world,
    /// 0xBC80 training camp: DWORD job ID, then COverlappedJobMgr::OnJobResult) go to
    /// <see cref="Transactions"/>.
    /// </remarks>
    public void OnUnhandledMsg(Msg msg)
    {
        try
        {
            switch (msg.Opcode)
            {
                case GameOpcodes.GameWorldList:
                    OnGameWorldList(msg);
                    break;
                case GameOpcodes.PackageFlag:
                    OnPackageFlag(msg);
                    break;
                case World.Instances.AssociationReputations.MsgState:
                    Worlds.Reputations.OnShardMsg(msg);
                    break;
                case GameOpcodes.ClimateTimes:
                    Map.OnShardMsg(msg);
                    break;
                case Social.CallUser.CallUserOpcodes.ShardNotice:
                    CallUsers.OnShardMsg(msg);
                    break;
                case JmxVsro.GameServer.ServerEvents.ServerEventMiddleman.MsgServerEvent:
                    ServerEvents.OnMsg34F2(this, msg);
                    break;
                case Social.TrainingCamps.TrainingCampOpcodes.Notice:
                    TrainingCamps.OnShardMsg(msg);
                    break;
                case Social.TrainingCamps.TrainingCampOpcodes.MentorExpBuff:
                    TrainingCamps.OnMentorExpBuff(msg);
                    break;
                case Items.Mall.Shop.MsgStockSold:
                    OnShardStockSold(msg);
                    break;
                case Social.Parties.PartyOpcodes.ShardNotice:
                    Parties.OnShardMsg(msg);
                    break;
                case Social.Messenger.MessengerOpcodes.Notify:
                    Messengers.OnShardMsg(msg);
                    break;
                case Social.Guilds.GuildOpcodes.Notify:
                    Guilds.OnShardMsg(msg);
                    break;
                case Social.Guilds.GuildOpcodes.VoteNotify:
                    Votes.OnShardMsg(msg);
                    break;
                case 0x3C15:
                case 0x3C92:
                case 0x3CDE:
                case 0x3CE8:
                case 0xBCE6:
                case 0xBD1B:
                    OnInstanceShardMsg(msg);
                    break;
                case World.FlagEvent.FlagWorldManager.MsgNotify:      // 0x34B1
                    Worlds.FlagWorlds.OnMsg34B1(this, msg);
                    break;
                case 0x34D2:
                    Worlds.BattleArenas.OnMsg34D2(this, msg);
                    break;
                case 0x74B7:
                    World.FlagEvent.FlagWorldManager.OnParticipantLevelsReq(this, msg);
                    break;
                case 0x74D1:
                    Worlds.BattleArenas.OnJoinCheckReq(this, msg);
                    break;
                case 0xB4B0:
                    Worlds.FlagWorlds.OnParticipationResult(this, msg);
                    break;
                case 0xB4D0:
                    Worlds.BattleArenas.OnMsgB4D0(this, msg);
                    break;
                case 0x3542:
                    Siege.OnIntroductionMsg(msg);
                    break;
                case 0x3122:
                    OnShardPlayTime(msg);
                    break;
                case 0x34BB:
                    OnShardSpawnMonster(msg);
                    break;
                case 0x38E9:
                    OnShardSpecialGoodsSale(msg);
                    break;
                case 0x3C01:
                    OnShardAuthorizeFailed(msg);
                    break;
                case 0x3C04:
                    OnShardPunishment(msg);
                    break;
                case 0x3C90:
                    OnShardExpRatioEvent(msg);
                    break;
                case 0x3CC3:
                    OnShardSuspectedUser(msg);
                    break;
                case 0x780B:
                    OnShardGmCommand(msg);
                    break;
                case 0x7C00:
                    OnShardAuthorizeReq(msg);
                    break;
                case 0xB11B:
                    OnShardRelayToClient(msg);
                    break;
                case 0xB808:
                    OnShardSubMsg(msg);
                    break;
                case GameScheduleExecutor.MsgScheduleNotify:
                    Schedules.OnMsg34FE(msg);
                    break;
                case World.Siege.SiegeFortress.MsgSiegeNotify:
                    Siege.OnShardMsg(msg);
                    break;
                case 0xB866:
                case 0xB8F7:
                case 0xBB06:
                case 0xBC14:
                case 0xBC80:
                    Transactions.OnJobResult(msg.ReadUInt32(), msg);
                    break;
                default:
                    if (s_skippedOpcodes.Contains(msg.Opcode))
                        msg.SkipRemaining();
                    else
                        Commands.Dispatch(msg);
                    break;
            }
        }
        catch (Exception)
        {
            msg.SkipRemaining();
            Diagnostics.Log(LogFlags.FatalToFile, $" An Exception occurred in CGame::ProcessMessage() MsgID : {msg.Opcode:x}");
        }
    }

    /// <summary>
    /// 0xBC10 (CGameWorldMgr::OnMsgBC10): the layers (<see cref="World.GameWorldManager.OnGameWorldList"/>),
    /// then a server in state 3 goes to state 4, then every quest and event object hears event 28
    /// (OnQuestDataJob(0, NULL, 0, NULL, 28, 1), EventArg.cpp:558).
    /// </summary>
    private void OnGameWorldList(Msg msg)
    {
        Worlds.OnGameWorldList(msg);
        if (ServerArch.SelfBody is { State: 3 })
            ServerApp.Current?.SetServerState(4);
        Quests.OnQuestDataJob(0, null, 0, null, 28, true);
    }

    /// <summary>
    /// 0x34BA {DWORD key, BYTE value} (CManager_D6A9B0::OnMsg34BA, sub_614900): a new or changed
    /// value is sent on to every player of every world as 0x34BA {key, value}.
    /// </summary>
    private void OnPackageFlag(Msg msg)
    {
        uint dwKey = msg.ReadUInt32();
        byte byValue = msg.ReadByte();
        if (!PackageFlags.Set(dwKey, byValue))
            return;
        Msg notice = new(GameOpcodes.PackageFlag);
        notice.WriteUInt32(dwKey);
        notice.WriteByte(byValue);
        Worlds.Broadcast(Map.Multicast, notice);
    }
}
