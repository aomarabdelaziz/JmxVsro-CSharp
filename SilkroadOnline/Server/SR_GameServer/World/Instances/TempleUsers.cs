using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.World.Instances;

/// <summary>
/// The temple association users (CAssociationReputationMgr's m_listMerchant / m_listThief /
/// m_listHunter, AssociationReputationMgr.cpp): the players in a data driven world with
/// USER_COUNTING_ON_TEMPLE_ASSOCIATION, by their job type.
/// </summary>
/// <remarks>
/// Deviation: the lists are kept by <see cref="GameWorldManager"/>; the rest of the association
/// reputation manager (the reputations, 0x7CDC / 0xBCDC) is not ported yet. A job type above 3
/// (the original crashes on a NULL list) adds and removes nobody.
/// </remarks>
public sealed class TempleUsers
{
    private readonly List<PlayerCharacter> _merchants = [];
    private readonly List<PlayerCharacter> _thieves = [];
    private readonly List<PlayerCharacter> _hunters = [];

    /// <summary>The traders (job type 1).</summary>
    public int MerchantCount => _merchants.Count;
    /// <summary>The thieves (job type 2).</summary>
    public int ThiefCount => _thieves.Count;
    /// <summary>The hunters (job type 3).</summary>
    public int HunterCount => _hunters.Count;

    /// <summary>CAssociationReputationMgr::AddTempleUser (sub_5B9880): the end of the list of the job; false for job 0.</summary>
    public bool Add(PlayerCharacter pc)
    {
        if (ListOf(pc) is not { } list)
            return false;
        list.Add(pc);
        return true;
    }

    /// <summary>CAssociationReputationMgr::RemoveTempleUser (sub_5B9910): the first entry of the player's game ID goes.</summary>
    public bool Remove(PlayerCharacter pc)
    {
        if (ListOf(pc) is not { } list)
            return false;
        int nIndex = list.FindIndex(p => p.GameID == pc.GameID);
        if (nIndex < 0)
            return false;
        list.RemoveAt(nIndex);
        return true;
    }

    /// <summary>Every list empties (the worlds' reset).</summary>
    public void Clear()
    {
        _merchants.Clear();
        _thieves.Clear();
        _hunters.Clear();
    }

    private List<PlayerCharacter>? ListOf(PlayerCharacter pc)
    {
        switch (pc.TrijobJobType)
        {
            case 0:
                return null;
            case 1:
                return _merchants;
            case 2:
                return _thieves;
            case 3:
                return _hunters;
            default:
                Diagnostics.AssertFail("CAssociationReputationMgr: job type " + pc.TrijobJobType);
                return null;
        }
    }
}
