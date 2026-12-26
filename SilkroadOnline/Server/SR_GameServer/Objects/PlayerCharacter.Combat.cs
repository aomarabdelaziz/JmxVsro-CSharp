using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects.Player;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Objects;

/// <summary>The player's values of the combat formulas: its level row and its experience / SP rates.</summary>
public sealed partial class PlayerCharacter
{
    /// <summary>m_dw1CB0: the level row of the player's level (set on load and on a level change).</summary>
    public RefLevel? LevelData { get; private set; }
    /// <summary>m_fExpRate (+1CD8): the experience rate of the mastery gap (0.1 .. 1.9).</summary>
    public float ExpRate { get; private set; } = 1f;
    /// <summary>m_fSpRate (+1CDC): the skill point rate of the mastery gap (0.1 .. 1.9).</summary>
    public float SpRate { get; private set; } = 1f;

    /// <summary>CGObjPC::vf332 (0x4E6F30): GUST_Mob_Exp (+0x1C) of the level row; 0 without one.</summary>
    public override int GetRefObjDword250() => LevelData?.GUST_Mob_Exp ?? 0;

    /// <inheritdoc/>
    public override InventoryItem? GetInventoryItem(int nSlot) => Inventory[nSlot];

    /// <summary>CGObjPC::GetJobState (0x4DDC80): the job state byte.</summary>
    public override byte GetJobState() => JobState;

    /// <summary>CGObjPC::GetMaxLevel (0x4EF470): MaxLevel of the record.</summary>
    public override byte GetMaxLevel() => Record.MaxLevel;

    /// <summary>The level row of the player's level (CGObjPC +1CB0 after the load or a level change).</summary>
    internal void UpdateLevelData(ReferenceData refData) => LevelData = refData.GetLevelData(Level);

    /// <summary>
    /// CGObjPC::UpdateExpRates (sub_4E30D0): with the highest usable mastery level up to 120 the
    /// experience rate is 1 - (level - mastery) / 10 and the SP rate 1 - (mastery - level) / 10, each
    /// clamped to 0.1 .. 1.9; a higher mastery level gives 1 for both.
    /// </summary>
    public void UpdateExpRates()
    {
        byte byMastery = Skills.GetMaxMasteryLevel();
        if (byMastery > 120)
        {
            ExpRate = 1f;
            SpRate = 1f;
            return;
        }
        const double dStep = (double)0.1f;
        int nDiff = Level - byMastery;
        float fExp = (float)(1.0 - nDiff * dStep);
        nDiff = byMastery - Level;
        float fSp = (float)(1.0 - nDiff * dStep);

        if (fExp < 0.1f)
            fExp = 0.1f;
        else if (fExp >= (double)1.9f)
            fExp = 1.9f;
        ExpRate = fExp;

        if (fSp < (double)0.1f)
            fSp = 0.1f;
        else if ((double)1.9f <= fSp)
            fSp = 1.9f;
        SpRate = fSp;
    }
}
