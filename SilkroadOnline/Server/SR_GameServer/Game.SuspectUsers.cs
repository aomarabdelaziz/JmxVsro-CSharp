using JmxVsro.GameServer.Logging;

namespace JmxVsro.GameServer;

public sealed partial class Game
{
    /// <summary>
    /// g_pSuspectUserManager (CUserMsgDumpMgr, 0xD6A964): the message abusers. Its files go to the
    /// current directory, as the original's fopen of a bare file name.
    /// </summary>
    public SuspectUserManager SuspectUsers { get; } = new(string.Empty);
}
