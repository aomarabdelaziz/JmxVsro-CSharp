namespace JmxVsro.GameServer.Objects;

// The messenger of a player (GObjPC.h: m_pMessenger +0x1CC8).
public sealed partial class PlayerCharacter
{
    /// <summary>
    /// +0x1CC8 m_pMessenger: the player's friends and memos, set when the shard manager's 0x3B07
    /// kind 1 logs the messenger in (<see cref="Social.Messenger.MessengerManager.OnShardMsg"/>);
    /// null before and after the logout.
    /// </summary>
    public Social.Messenger.Messenger? Messenger { get; internal set; }
}
