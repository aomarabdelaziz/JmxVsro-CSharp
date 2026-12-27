using JmxVsro.BSNet;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Records;

namespace JmxVsro.GameServer.Objects.TimedJobs;

/// <summary>
/// CTJ_SpecialTradeKeeper (TJ_SpecialTradeKeeper.cpp; vftable 0xB0509C, category 7): the special
/// trade time of a player. Job ID 0 lasts 36500 days and a minute, job ID 1 ten minutes; any other
/// job ID asserts.
/// </summary>
/// <remarks>
/// The original keeps the jobs in a pool (g_TJSpecialTradeKeeperPool, 0xD15B18); the port makes one
/// per record. It keeps the game's clock (<see cref="Game.UnixNow"/>, the original's time(NULL)) for
/// <see cref="Initialize"/>, which gets no game.
/// </remarks>
public sealed class SpecialTradeKeeper(Func<long> unixNow) : TimedJob
{
    /// <summary>MSG_SPECIAL_TRADE_TIME: the seconds left of the special trade (0x320C {7, seconds}).</summary>
    public const ushort MsgSpecialTradeTime = 0x320C;
    /// <summary>SPECIAL_TRADE_TIME_KIND.</summary>
    public const byte SpecialTradeTimeKind = 7;

    /// <summary>The seconds of job ID 0 (CTimeSpan(36500, 0, 1, 0)).</summary>
    public const long LongTime = 36500L * 86400 + 60;
    /// <summary>The seconds of job ID 1 (CTimeSpan(0, 0, 10, 0)).</summary>
    public const long ShortTime = 600;

    /// <summary>Registers the keeper of category 7 (CTimedJobManager::vf01, 0x651870) in the factory.</summary>
    public static void Register(TimedJobFactory factory) =>
        factory.Register(TimedJobCategory.SpecialTrade, static (game, _, _) =>
            new SpecialTradeKeeper(game != null ? game.UnixNow : static () => DateTimeOffset.UtcNow.ToUnixTimeSeconds()));

    /// <summary>
    /// CTJ_SpecialTradeKeeper::vf03 (0x6518C0): the base with 0; with <paramref name="nArg4"/> (its
    /// BYTE) 1 the record's TimeToKeep becomes now plus the time of the job ID (another job ID asserts:
    /// false).
    /// </summary>
    public override bool Initialize(TimedJobManager manager, CharacterObject owner, TimedJobRecord record, int nArg4)
    {
        if (!base.Initialize(manager, owner, record, 0))
            return false;
        if (unchecked((byte)nArg4) != 1)
            return true;
        long nAdd;
        switch (record.JobID)
        {
            case 0:
                nAdd = LongTime;
                break;
            case 1:
                nAdd = ShortTime;
                break;
            default:
                Diagnostics.AssertFail("CTJ_SpecialTradeKeeper::Initialize: job ID " + record.JobID);
                return false;
        }
        record.TimeToKeep = unchecked((int)(unixNow() + nAdd));
        return true;
    }

    /// <summary>
    /// CTJ_SpecialTradeKeeper::vf08 (0x651A30): the time adds up; every 10 seconds a job ID 1 ends
    /// (false) once its TimeToKeep is reached, else 10 is taken off. Another job ID asserts (false).
    /// </summary>
    public override bool Update(Game game, float fElapsed)
    {
        float fSum = fElapsed + Elapsed;
        Elapsed = fSum;
        if (fSum >= 10.0)
        {
            switch (Record?.JobID)
            {
                case 0:
                    break;
                case 1:
                    if (Record.TimeToKeep - game.UnixNow() <= 0)
                        return false;
                    break;
                default:
                    Diagnostics.AssertFail("CTJ_SpecialTradeKeeper::Update: job ID " + Record?.JobID);
                    return false;
            }
            Elapsed -= 10.0f;
        }
        return true;
    }

    /// <summary>
    /// CTJ_SpecialTradeKeeper::vf12 (0x651970): job ID 1 sends 0x320C {7, the seconds to the
    /// TimeToKeep} to the owner; job ID 0 nothing; another asserts (false).
    /// </summary>
    public override bool Start(Game game)
    {
        switch (Record?.JobID)
        {
            case 0:
                return true;
            case 1:
                break;
            default:
                Diagnostics.AssertFail("CTJ_SpecialTradeKeeper::Start: job ID " + Record?.JobID);
                return false;
        }
        int nSeconds = unchecked((int)(Record.TimeToKeep - game.UnixNow()));
        if (Manager?.AllocMsg(MsgSpecialTradeTime) is not { } msg)
            return true;
        msg.WriteByte(SpecialTradeTimeKind).WriteUInt32(unchecked((uint)nSeconds));
        Manager.SendMsg(msg);
        return true;
    }
}
