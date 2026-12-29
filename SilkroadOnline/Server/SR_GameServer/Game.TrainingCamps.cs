using JmxVsro.GameServer.Social.CallUser;
using JmxVsro.GameServer.Social.TrainingCamps;

namespace JmxVsro.GameServer;

/// <summary>The training camps (CTrainingCampManager, 0xD01154) and the call user manager (CCallUserMgr, 0xCE2EC8) of the game.</summary>
public sealed partial class Game
{
    private TrainingCampManager? _trainingCamps;
    private CallUserManager? _callUsers;

    /// <summary>CTrainingCampManager: the camps of the shard (made on first use; it registers the invitation query 9).</summary>
    public TrainingCampManager TrainingCamps => _trainingCamps ??= new TrainingCampManager(this);

    /// <summary>CCallUserMgr: the party call (made on first use).</summary>
    public CallUserManager CallUsers => _callUsers ??= new CallUserManager(this);
}
