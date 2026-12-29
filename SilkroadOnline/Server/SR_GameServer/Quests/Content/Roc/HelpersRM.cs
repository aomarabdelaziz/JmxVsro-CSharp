using JmxVsro.GameServer.Objects;

namespace JmxVsro.GameServer.Quests.Content.Roc;

/// <summary>The small helpers the QNO_RM_* classes share (area ContentB, tag RM).</summary>
internal static class HelpersRM
{
    /// <summary>
    /// IGObj::GetWorldID's DWORD as Quest::CGameServer::SpawnMonster reads it: the game world ID in
    /// the low WORD, the layer in the high WORD.
    /// </summary>
    public static uint WorldInstanceOf(GameObject obj) => obj.WorldID | ((uint)obj.LayerID << 16);

    /// <summary>(float)((double)rand() / 32767.0): a random unit of the quest server's rand().</summary>
    public static float RandUnit(Game game) => (float)(game.Quests.Server.Rand() / 32767.0);
}
