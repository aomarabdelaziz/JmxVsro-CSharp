using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Objects.TimedJobs;

/// <summary>
/// CTJ_CoolTimeKeeper (TJ_CoolTimeKeeper.cpp, category 6): a record of the long cool times of a
/// player (JobID 100: items, 200: skills; the TimeToKeep is the mask of the used slots). The cool
/// times themselves run in the player's <see cref="Player.CoolTimeBlock"/>.
/// </summary>
public sealed class CoolTimeKeeper : TimedJob
{
    /// <summary>CTJ_CoolTimeKeeper::vf12: PC_BLOCK_1F40::RestoreFromRecord of the record (false without a player: asserted).</summary>
    public override bool Start(Game game)
    {
        if (Owner is not PlayerCharacter pc)
        {
            Diagnostics.AssertFail("CTJ_CoolTimeKeeper::GetCoolTimeBlock: not a player");
            return false;
        }
        return pc.CoolTimes.RestoreFromRecord(game, Record!);
    }

    /// <summary>CTJ_CoolTimeKeeper::vf08: the job runs while a slot of the record is used.</summary>
    public override bool Update(Game game, float fElapsed) => Record!.TimeToKeep != 0;
}
