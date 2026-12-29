using JmxVsro.GameServer.Social.Messenger;

namespace JmxVsro.GameServer;

/// <summary>The messengers of the game (CMessengerMgr, the object 0xD6A998).</summary>
public sealed partial class Game
{
    private MessengerManager? _messengers;

    /// <summary>CMessengerMgr: the messengers of the players here (made on first use).</summary>
    public MessengerManager Messengers => _messengers ??= new MessengerManager(this);
}
