using OpenVSRO.BSLib.DB;
using OpenVSRO.BSNet;

namespace OpenVSRO.GlobalManager.Jobs;

/// <summary>A user logged out: its play time of the day into TB_USER (account DB, connection 3).</summary>
public sealed class SavePlayTimeJob : GlobalJob
{
    private uint _jid;
    private ushort _seconds;

    public static SavePlayTimeJob Create(ProcessTask? owner, uint jid, ushort seconds)
    {
        SavePlayTimeJob job = Create<SavePlayTimeJob>(owner);
        job._jid = jid;
        job._seconds = seconds;
        return job;
    }

    public override bool Execute()
    {
        DBQuery query = new(GmDB.Account, 3, 1);
        return query.ExecuteFormat(
            $"update TB_USER set AccPlayTime = {_seconds}, LatestUpdateTime_ToPlayTime = {GmUtil.Now32()} where JID = {(int)_jid}") >= 0;
    }
}

/// <summary>
/// The time of the last daily play time reset (_WriteOutResetPlayTime, account DB, connection 3):
/// read at start, written at every reset.
/// </summary>
public sealed class PlayTimeResetJob : GlobalJob
{
    private string _query = string.Empty;
    private bool _read;
    private int _time;
    private Action<int>? _onRead;

    /// <summary>Reads the time; <paramref name="onRead"/> gets it on completion.</summary>
    public static PlayTimeResetJob CreateRead(ProcessTask? owner, Action<int> onRead)
    {
        PlayTimeResetJob job = Create<PlayTimeResetJob>(owner);
        job._read = true;
        job._query = "select * from _WriteOutResetPlayTime";
        job._onRead = onRead;
        return job;
    }

    /// <summary>Writes the time (Unix seconds) of a reset.</summary>
    public static PlayTimeResetJob CreateWrite(ProcessTask? owner, int time)
    {
        PlayTimeResetJob job = Create<PlayTimeResetJob>(owner);
        job._query = $"update _WriteOutResetPlayTime set LatestResetTime = {time}";
        return job;
    }

    public override bool Execute()
    {
        DBQuery query = new(GmDB.Account, 3, 4);
        bool ok = query.ExecuteFormat(_query) >= 0;
        if (_read)
            _time = query.Row().ReadInt32();
        return ok;
    }

    public override bool OnComplete()
    {
        if (_read)
            _onRead?.Invoke(_time);
        return true;
    }
}
