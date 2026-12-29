using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Records;

namespace JmxVsro.GameServer.Objects.TimedJobs;

/// <summary>
/// CTJ_OpenMarketTicketKeeper (TJ_OpenMarketTicketKeeper.cpp, category 11): the open market
/// ticket of a player; the JobID is the service's RefObjID, the TimeToKeep the end time.
/// </summary>
public sealed class OpenMarketTicketKeeper(TimedJobClock clock) : TimedJob
{
    /// <summary>The start {JobID, seconds left}.</summary>
    public const ushort MsgStart = 0x3530;
    /// <summary>The end {JobID}.</summary>
    public const ushort MsgEnd = 0x3532;
    /// <summary>The item log of the end.</summary>
    public const byte LogOpenMarketTicket = 0xA9;

    /// <summary>
    /// CTJ_OpenMarketTicketKeeper::vf03: CTimedJob's slot 3 (with 0); a missing argument is logged
    /// ("CTJ_OpenMarketTicketKeeper::Create() Parameter has NULL Pointer") and asserted (false).
    /// </summary>
    public override bool Initialize(TimedJobManager manager, CharacterObject owner, TimedJobRecord record, int nArg4)
    {
        if (manager != null && owner != null && record != null)
            return base.Initialize(manager, owner, record, 0);
        Diagnostics.Log(LogFlags.FatalToFile, "CTJ_OpenMarketTicketKeeper::Create() Parameter has NULL Pointer");
        Diagnostics.AssertFail("CTJ_OpenMarketTicketKeeper::Initialize");
        return false;
    }

    /// <summary>CTJ_OpenMarketTicketKeeper::vf08: true before the end time (unsigned); then <see cref="End"/> (false when it ends).</summary>
    public override bool Update(Game game, float fElapsed)
    {
        if (unchecked((uint)clock.Now) < unchecked((uint)Record!.TimeToKeep))
        {
            Elapsed += fElapsed;
            return true;
        }
        return !End(game);
    }

    /// <summary>CTJ_OpenMarketTicketKeeper::vf12: 0x3530 {JobID, seconds left}; false without a message.</summary>
    public override bool Start(Game game)
    {
        if (Manager!.AllocMsg(MsgStart) is not { } msg)
            return false;
        int nRemain = GetRemainSeconds(Record!.TimeToKeep, clock.Now);
        msg.WriteInt32(Record.JobID).WriteInt32(nRemain);
        Manager.SendMsg(msg);
        return true;
    }

    /// <summary>
    /// sub_655670: the goods of the service are updated (COpenMarketMgr::UpdateOpenMarketGoods
    /// with the owner's JID), 0x3532 {JobID} (asserted without a message), item log 0xA9 with the
    /// record. False (asserted) without an owner.
    /// </summary>
    public bool End(Game game)
    {
        if (Owner == null)
        {
            Diagnostics.AssertFail("CTJ_OpenMarketTicketKeeper::End: no owner");
            return false;
        }
        TimedJobRecord record = Record!;
        game.OpenMarket.UpdateOpenMarketGoods(unchecked((uint)record.JobID), (Owner as PlayerObject)?.JID ?? 0);
        if (Manager!.AllocMsg(MsgEnd) is { } msg)
        {
            msg.WriteInt32(record.JobID);
            Manager.SendMsg(msg);
        }
        else
        {
            Diagnostics.AssertFail("CTJ_OpenMarketTicketKeeper::End: no message");
        }
        game.Services.Log.LogItem(Owner as PlayerCharacter, null, LogOpenMarketTicket, 0xFF, 0xFF, 0, 0, null, record, 0);
        return true;
    }
}
