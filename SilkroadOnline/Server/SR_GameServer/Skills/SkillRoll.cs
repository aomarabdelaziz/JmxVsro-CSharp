namespace JmxVsro.GameServer.Skills;

/// <summary>
/// CZoeZoeRnd (ZoeZoeRnd.cpp; the m_Rnd of a skill block): the biased roll of the skill block. A
/// key (the roll kind in the top byte, the skill ID below) keeps a score; a roll hits when the
/// random number 0 .. 100 does not exceed it. A new key starts at twice the chance (100 less after
/// a hit), every later roll adds the chance (100 less after a hit). The rolls of a key so even out
/// over time.
/// </summary>
public sealed class SkillRoll
{
    private readonly Dictionary<uint, int> _bias = [];

    /// <summary>The keys that have a score.</summary>
    public int KeyCount => _bias.Count;

    /// <summary>
    /// CZoeZoeRnd::Roll (sub_599CC0): 0 never, 100 or more always; else the roll of
    /// <paramref name="nRandom"/> (rand() % 101) against the key's score.
    /// </summary>
    public bool Roll(int nChance, uint dwKey, int nRandom)
    {
        if (nChance == 0)
            return false;
        if (nChance >= 100)
            return true;
        if (nChance < 0)
            nChance = 0;
        if (!_bias.TryGetValue(dwKey, out int nBias))
        {
            if (nRandom <= nChance)
            {
                _bias[dwKey] = 2 * nChance - 100;
                return true;
            }
            _bias[dwKey] = 2 * nChance;
            return false;
        }
        if (nRandom > nBias)
        {
            _bias[dwKey] = nBias + nChance;
            return false;
        }
        _bias[dwKey] = nBias + nChance - 100;
        return true;
    }

    /// <summary>CZoeZoeRnd::Roll with rand() % 101.</summary>
    public bool Roll(int nChance, uint dwKey) => Roll(nChance, dwKey, Random.Shared.Next(0x8000) % 101);
}
