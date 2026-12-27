namespace JmxVsro.GameServer.Objects.Cos;

// The experience of the gold pets (GObjPC_COSManager.cpp: ShareExpWithGoldPet, ShareGoldExp).
public sealed partial class CosManager
{
    /// <summary>
    /// CGObjPC_COSManager::ShareExpWithGoldPet (GObjPC_COSManager.cpp:1234; CGObjPC::GainKillExp):
    /// the first gold pet of the COS gets the experience and skill experience of the damage on the
    /// target (CalcExp / CalcSkillExp with the pet as the receiver): with a rate above 0 scaled by
    /// it, flag 2 adding the party experience ratio (g_fExpRatio2) of 1.01 or more; without a rate
    /// flag 2 adds the experience ratio (g_fExpRatio). The bonuses in percent and the pet's
    /// parameter 0xBA follow (none below 0), then <see cref="GoldPetObject.OffsetExpPoint"/> with the
    /// target as the source.
    /// </summary>
    public void ShareExpWithGoldPet(Game game, CharacterObject? target, uint dwDamage, float fRate, int nExpBonus,
                                    int nSpBonus, byte byFlags)
    {
        if (target == null || dwDamage == 0)
            return;
        GoldPetObject? pet = null;
        foreach (CosEntry entry in _cos.Values)
        {
            if (entry.Cos is GoldPetObject gold)
            {
                pet = gold;
                break;
            }
        }
        if (pet == null)
            return;

        float fDamage = dwDamage;
        long nExp = unchecked((long)game.Formulae.CalcExp(target, out _, pet, fDamage));
        int nSp = game.Formulae.CalcSkillExp(pet, target, fDamage);
        if (nExp <= 0 && nSp <= 0)
            return;

        int nEventExp = 0, nEventSp = 0;
        GameConfig config = game.Services.Config;
        if (fRate > 0.0f)
        {
            nExp = (int)(long)(nExp * (double)fRate);
            nSp = (int)(long)(fRate * (double)nSp);
            if ((byFlags & 2) != 0)
            {
                float fEvent = config.ExpRatioParty;
                if (fEvent >= 1.01f)
                {
                    nEventExp = (int)(long)(nExp * (fEvent - 1.0));
                    nEventSp = (int)(long)((fEvent - 1.0) * nSp);
                }
            }
        }
        else if ((byFlags & 2) != 0)
        {
            float fEvent = config.ExpRatio;
            if (fEvent >= 1.01f)
            {
                nEventExp = (int)(long)(nExp * (fEvent - 1.0));
                nEventSp = (int)(long)((fEvent - 1.0) * nSp);
            }
        }

        int nBonusExp = 0, nBonusSp = 0;
        if (nExpBonus > 0 || nSpBonus > 0)
        {
            nBonusExp = (int)(long)(nExpBonus / 100.0 * nExp);
            nBonusSp = (int)(long)(nSpBonus / 100.0 * nSp);
        }
        float fParam = (float)(pet.GetParam(0xBA) / 100.0);
        if (fParam > 0.0f)
        {
            nBonusExp += (int)(long)(nExp * (double)fParam);
            nBonusSp += (int)(long)(fParam * (double)nSp);
        }
        nEventExp = Math.Max(nEventExp, 0);
        nEventSp = Math.Max(nEventSp, 0);
        nBonusExp = Math.Max(nBonusExp, 0);
        nBonusSp = Math.Max(nBonusSp, 0);
        long nTotalExp = nExp + nEventExp + nBonusExp;
        long nTotalSp = unchecked(nSp + nBonusSp + nEventSp);
        pet.OffsetExpPoint(game, target.GameID, nTotalExp, nTotalSp);
    }

    /// <summary>
    /// CGObjPC_COSManager::ShareGoldExp (GObjPC_COSManager.cpp:1323; CGObjPC::vf421): for a killed
    /// player every gold pet gets the GUST_Mob_Exp of the lower of its and the killed player's
    /// level (twice for a murderer, PK state 2) with the killed player as the source.
    /// </summary>
    public void ShareGoldExp(Game game, CharacterObject? killed)
    {
        if (killed is not PlayerCharacter killedPC)
            return;
        foreach (CosEntry entry in _cos.Values.ToList())
        {
            if (entry.Cos is not GoldPetObject pet)
                continue;
            byte byLevel = pet.Level >= killedPC.Level ? killedPC.Level : pet.Level;
            int nExp = game.Services.RefData.GetLevelData(byLevel)?.GUST_Mob_Exp ?? 0;
            if (nExp == 0)
                continue;
            if (killedPC.PKState == 2)
                nExp *= 2;
            pet.OffsetExpPoint(game, killedPC.GameID, nExp, 0);
        }
    }
}
