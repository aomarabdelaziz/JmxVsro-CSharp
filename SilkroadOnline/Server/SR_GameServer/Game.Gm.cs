using JmxVsro.GameServer.Objects;

namespace JmxVsro.GameServer;

// The object lookups of the GM commands (Game.cpp).
public sealed partial class Game
{
    /// <summary>
    /// CGame::FindObjectByCodeName (Game.cpp:2999): the first object of the game (in the order of
    /// the game IDs, as the original's map) whose reference code name is
    /// <paramref name="codeName"/> (case sensitive); null without one.
    /// </summary>
    public GameObject? FindObjectByCodeName(string codeName)
    {
        GameObject? found = null;
        foreach (GameObject obj in _objects.Values)
        {
            if (obj.Ref is not { } refObj || !string.Equals(refObj.CodeName128, codeName, StringComparison.Ordinal))
                continue;
            if (found == null || obj.GameID < found.GameID)
                found = obj;
        }
        return found;
    }
}
