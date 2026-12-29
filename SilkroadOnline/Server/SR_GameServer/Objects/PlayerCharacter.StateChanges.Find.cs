namespace JmxVsro.GameServer.Objects;

// The lookup of a waiting motion state change (the summon scroll checks it). The summon delay
// +2180 itself is in PlayerCharacter.Murder.cs (StartSummonDelay, counted down by TickPKPartners).
public sealed partial class PlayerCharacter
{
    /// <summary>
    /// m_AsyncJobMgr.FindJob (AJ_STATE_SLOT343) as an AJStateChanger: the next motion state of the
    /// first waiting motion state change (its m_byValue), null without one.
    /// </summary>
    public byte? FindMotionStateChangeValue()
    {
        for (int i = 0; i < _stateChanges.Count; ++i)
        {
            if (_stateChanges[i].Kind == StateChangeKind.Motion)
                return _stateChanges[i].Value;
        }
        return null;
    }
}
