using JmxVsro.GameServer.Social.Parties;

namespace JmxVsro.GameServer;

/// <summary>The parties of the game (CPartyManager, the singleton 0xD6A990).</summary>
public sealed partial class Game
{
    private PartyManager? _parties;

    /// <summary>CPartyManager: the parties of the players here (made on first use; it registers the invitation queries).</summary>
    public PartyManager Parties => _parties ??= new PartyManager(this);
}
