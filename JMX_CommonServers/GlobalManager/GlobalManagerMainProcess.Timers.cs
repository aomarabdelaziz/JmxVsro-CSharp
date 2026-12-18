using OpenVSRO.BSNet;
using OpenVSRO.GlobalManager.Jobs;
using OpenVSRO.GlobalManager.Users;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.GlobalManager;

// The periodic work of the main process and the daily play time reset.
public sealed partial class GlobalManagerMainProcess
{
    private const byte TimerShardUserCount = 0x1E;  // 1 s: user counts to the GatewayServers
    private const byte TimerWebSilk = 0x1F;         // 5 s: silk changes of the web
    private const byte TimerShardStatus = 0x20;     // 10 s: shard state into _Shard
    private const byte TimerShardUser = 0x21;       // 5 min: shard user counts into the division DB
    private const byte TimerPunishment = 0x22;      // 1 min: punishments start and end
    private const byte TimerPlayTimeReset = 0x23;   // at midnight
    private const byte TimerValidationDay = 0x28;   // 1 s: the day of the failed validations

    private const int SecondsPerDay = 86400;

    /// <summary>The time (Unix seconds) of the last daily play time reset, read at start.</summary>
    public int LastPlayTimeReset { get; set; }

    private void RegisterTimers()
    {
        RegisterTimer(TimerShardUserCount, 1000, WhenCertified(SendShardUserCounts));
        RegisterTimer(TimerWebSilk, 5000, WhenCertified(() =>
            SendOverlapJob(ApplyWebSilkChangesJob.Create(Owner, jid => Users.Find(jid)?.ShardId), null)));
        RegisterTimer(TimerShardStatus, 10000, WhenCertified(() => SendOverlapJob(SaveShardStatusJob.Create(Owner), null)));
        RegisterTimer(TimerShardUser, 300000, WhenCertified(() => SendOverlapJob(SaveShardUserCountJob.Create(Owner), null)));
        RegisterTimer(TimerPlayTimeReset, MillisecondsUntilMidnight(), OnPlayTimeResetTimer);
        RegisterTimer(TimerValidationDay, 1000, WhenCertified(Validation.CheckDayChange));
    }

    /// <summary>The punishment timer, registered once the punishments are loaded.</summary>
    public void StartPunishmentTimer() => RegisterTimer(TimerPunishment, 60000, WhenCertified(Punishments.Tick));

    // The work runs once this server is certified; the timer keeps running.
    private static ProcessTimerHandler WhenCertified(Action work) => _ =>
    {
        if (ServerArch.SelfBody is not null)
            work();
        return true;
    };

    /// <summary>0x6105 {shard user counts} to every GatewayServer in state 4 or 5.</summary>
    private void SendShardUserCounts()
    {
        Users.UpdateShardCounts();
        CertModule? gateway = ServerArch.FindModuleByName("GatewayServer");
        foreach (ServerBody body in ServerArch.Bodies ?? [])
        {
            if (body.Module != gateway || body.State is not (4 or 5))
                continue;
            // One message per GatewayServer (a sent message is not reused).
            Msg counts = new(GlobalOpcodes.ShardUserCounts);
            ContentUserRegistry.WriteShardCounts(counts);
            ServerArch.SendToBody(body.Id, counts);
        }
    }

    // ---------------------------------------------------------------------------------------
    // Daily play time reset

    private static uint MillisecondsUntilMidnight()
    {
        DateTime now = DateTime.Now;
        return (uint)(1000 * (SecondsPerDay - (int)now.TimeOfDay.TotalSeconds));
    }

    /// <summary>The last reset was not today.</summary>
    public bool IsPlayTimeResetDue() => GmUtil.LocalOf(LastPlayTimeReset).Date != DateTime.Now.Date;

    /// <summary>
    /// The daily reset: the play times of the account DB (job), of the users here, and of the
    /// shards (0x231F {WORD seconds since midnight} to every shard manager).
    /// </summary>
    private bool OnPlayTimeResetTimer(byte timerId)
    {
        SetTimerPeriod(TimerPlayTimeReset, MillisecondsUntilMidnight());
        int now = GmUtil.Now32();
        LastPlayTimeReset = now;
        SendOverlapJob(PlayTimeResetJob.CreateWrite(Owner, now), null);
        Users.ResetPlayTimes();

        ushort sinceMidnight = (ushort)Math.Min((int)DateTime.Now.TimeOfDay.TotalSeconds, 0xFFFF);
        foreach (CertShard shard in ServerArch.Shards ?? [])
            RelayMsgToBody(new Msg(GlobalOpcodes.PlayTimeReset).WriteUInt16(sinceMidnight), shard.ManagerId, 0, 0, 0);
        return true;
    }
}
