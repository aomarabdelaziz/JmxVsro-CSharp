using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Login;

/// <summary>
/// The character data load of a login on an overlap task (AQ_CharDataLoader, target
/// CHAR_DATA_LOAD_CHAR): <see cref="CharacterLoader.LoadCharacter"/> runs on the task, the answer
/// goes to the lobby on the owner task (the main process).
/// </summary>
public sealed class CharDataLoadJob : OverlapJobLocal
{
    private readonly CharacterLoader _loader;
    private readonly Lobby _lobby;

    private CharDataLoadJob(CharacterLoader loader, Lobby lobby, uint dwJID, uint dwCharID)
    {
        _loader = loader;
        _lobby = lobby;
        JID = dwJID;
        CharID = dwCharID;
    }

    /// <summary>+2C the account.</summary>
    public uint JID { get; }
    /// <summary>+30 the character.</summary>
    public uint CharID { get; }
    /// <summary>+40 the loaded data.</summary>
    public CharacterData Data { get; } = new();

    /// <summary>sub_43D140 (AQ_CharDataLoader::Init): the job of the JID and character (both asserted), owned by the task.</summary>
    public static CharDataLoadJob Create(ProcessTask? owner, CharacterLoader loader, Lobby lobby, uint dwJID, uint dwCharID)
    {
        if (dwJID == 0 || dwCharID == 0)
            Diagnostics.AssertFail("AQ_CharDataLoader::Init: JID / CharID 0");
        CharDataLoadJob job = new(loader, lobby, dwJID, dwCharID);
        job.AcquireId();
        job.Init(owner);
        return job;
    }

    /// <inheritdoc/>
    public override bool Prepare() => true;

    /// <summary>AQ_CharDataLoader::vf06 (0x43d980): the load.</summary>
    public override bool Execute() => _loader.LoadCharacter(JID, CharID, Data);

    /// <summary>
    /// AQ_CharDataLoader::vf07 (0x43e360): the lobby makes the character; the blocked whisperers go to
    /// the character of the entry (logged and asserted without one).
    /// </summary>
    public override bool OnComplete()
    {
        _lobby.OnCharDataLoadingCompleted(JID, CharID, Data, true);
        if (Data.BlockedWhisperers.Count == 0)
            return true;
        string error;
        int nLine;
        if (_lobby.Find(JID) is not { } entry)
        {
            error = "Blocked Whisperer Commit Failed! LobbyEntry is not exists!! ({0})";
            nLine = 1372;
        }
        else if (entry.Player is not { } player)
        {
            error = "Blocked Whisperer Commit Failed! PC is not exists!! ({0})";
            nLine = 1380;
        }
        else
        {
            foreach (var blocked in Data.BlockedWhisperers)
                player.BlockedWhisperers.Add(blocked.TargetName);
            Data.BlockedWhisperers.Clear();
            return true;
        }
        Diagnostics.Log(LogFlags.Fatal, string.Format(error, nLine));
        Diagnostics.AssertFail("AQ_CharDataLoader::OnComplete: blocked whisperers");
        return true;
    }

    /// <summary>AQ_CharDataLoader::vf08 (0x43e510): logged, then the lobby gets the failure.</summary>
    public override bool OnFail()
    {
        Diagnostics.Log(LogFlags.Warning, $"Character Data Loading Failed[JID: {JID}, CharID: {CharID}]");
        _lobby.OnCharDataLoadingCompleted(JID, CharID, Data, false);
        return true;
    }
}
