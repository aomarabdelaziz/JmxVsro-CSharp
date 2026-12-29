using JmxVsro.GameServer.Login;
using System.Globalization;
using JmxVsro.GameServer.Objects.Params;
using JmxVsro.GameServer.Social.Parties;
using JmxVsro.GameServer.Util;
using JmxVsro.GameServer.World;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Objects.Cos;

/// <summary>
/// The growth (attack) pet (CGObjCOS_GoldPet, GObjCOS_Pet.cpp; TypeID 1-2-3-3; +1E08 m_fHungerLoss):
/// a pet with HGP that falls each second, experience and levels of its own; it dies (and loses
/// experience) like an NPC.
/// </summary>
/// <remarks>
/// CGObjCOS_GoldPet::SendOwnerState (slot 402) drops bit 4 and calls the COS's, which
/// <see cref="CosObject.SendOwnerState"/> already does for a gold pet.
/// </remarks>
public sealed class GoldPetObject(InstanceCOS record) : PetObject(record)
{
    /// <summary>The HGP of a full pet (10000 is 100 %).</summary>
    public const int MaxHgp = 10000;
    /// <summary>The 0x30C9 kind of the experience {game ID, 3, INT64 experience, source}.</summary>
    public const byte NoticeExp = 3;
    /// <summary>The 0x30C9 kind of the HGP {game ID, 4, WORD HGP}.</summary>
    public const byte NoticeHgp = 4;
    /// <summary>The 0x30C9 kind of a changed reference object {game ID, 7, RefObjID}.</summary>
    public const byte NoticeMutated = 7;
    /// <summary>The level up of a character to the region {game ID} (0x3054).</summary>
    public const ushort MsgLevelUp = 0x3054;

    // The parameters the hunger lowers to 50 % (s_anParam of ApplyHungerPenalty).
    private static readonly ushort[] s_anHungerParams = [13, 14, 15, 16, 5, 6, 11, 9];

    // The reference data PostInitialize reads the level data from (the singleton of the original).
    private ReferenceData? _refData;

    /// <summary>+1E08 m_fHungerLoss: the HGP lost since the last whole point.</summary>
    public float HungerLoss { get; private set; }

    /// <summary>COS_GetHGPPercent: the HGP (a WORD) in percent, as a float.</summary>
    public static float GetHgpPercent(ushort wHGP) => (float)((wHGP * 100) / 10000.0);

    /// <summary>
    /// CGObjCOS_GoldPet::Initialize (slot 212): the pet's initialisation; no hunger loss; body mode
    /// 2 (CGObjChar::SetBodyMode (2, 0, 6.0, 0): the next state 0 with 6 s is no state change of a
    /// COS, see the remarks of <see cref="CosObject.SetBodyMode"/>).
    /// </summary>
    /// <remarks>
    /// Deviation: SetBodyMode (2, 0, 6.0, 0) also starts a state changer job (the body mode 0 after
    /// 6 s, AJStateChanger slot 198); the port's COS body mode has no timed change, so the pet keeps
    /// body mode 2.
    /// </remarks>
    public override bool Initialize(Game game, GameMap map, uint dwGameID, ushort wWorldID, ushort wLayerID, CosData data)
    {
        _refData = game.Services.RefData;
        if (!base.Initialize(game, map, dwGameID, wWorldID, wLayerID, data))
            return false;
        HungerLoss = 0f;
        SetBodyMode(2);
        return true;
    }

    /// <summary>
    /// CGObjCOS_GoldPet::PostInitialize (slot 213): the character's, the level data of the level
    /// (asserted), and below 30 % HGP the hunger penalty.
    /// </summary>
    protected override void PostInitialize()
    {
        base.PostInitialize();
        LevelData = _refData?.GetLevelData(Level);
        if (LevelData == null)
            Diagnostics.AssertFail("CGObjCOS_GoldPet::PostInitialize: no level data");
        if (GetHgpPercent(unchecked((ushort)Record.HGP)) < 30.0)
            ApplyHungerPenalty();
    }

    /// <summary>
    /// CGObjCOS_GoldPet::ApplyHungerPenalty: the parameters 13, 14, 15, 16, 5, 6, 11 and 9 at 50 %
    /// (category 3, key 0), then the update.
    /// </summary>
    public void ApplyHungerPenalty()
    {
        foreach (ushort wParam in s_anHungerParams)
            Params.Set(wParam, ParamCategory.Percent, 0, 50.0f);
        Params.Update();
    }

    /// <summary>
    /// CGObjCOS_GoldPet::Update: with an owner the reference's HGP loss a second (asserted above
    /// 0.000001) adds up; each whole point leaves the HGP. A loss of all the HGP sets it to 0 and the
    /// pet despawns. Otherwise when the percent leaves a 10 % step (the old one on it, the new one
    /// not), below 30 % the hunger penalty starts, the HGP group (9) goes to the database (a brutal
    /// query) and the owner gets 0x30C9 {game ID, 4, WORD HGP}.
    /// </summary>
    protected override void UpdatePet(Game game, float fElapsed)
    {
        if (Owner is not { } owner)
            return;
        float fPerSec = RefChar?.DecreaseHGPPerSec ?? 0f;
        if (!(0.000001f < fPerSec))
            Diagnostics.AssertFail("CGObjCOS_GoldPet::Update: DecreaseHGPPerSec");
        HungerLoss += fPerSec * fElapsed;
        if (!(1.0f <= HungerLoss))
            return;
        uint dwLoss = unchecked((uint)(long)HungerLoss);
        HungerLoss -= dwLoss;

        ushort wHGP = unchecked((ushort)Record.HGP);
        if (dwLoss >= wHGP)
        {
            Record.HGP = 0;
            Despawn(game);
            return;
        }
        float fOldPercent = GetHgpPercent(wHGP);
        Record.HGP = unchecked((short)(ushort)(wHGP - dwLoss));
        float fNewPercent = GetHgpPercent(unchecked((ushort)Record.HGP));
        // The HGP goes to the database and the owner each time it falls below a 10 % step.
        if ((int)fOldPercent % 10 != 0)
            return;
        if ((int)fNewPercent % 10 == 0)
            return;
        if (fOldPercent >= 30.0 && fNewPercent < 30.0)
            ApplyHungerPenalty();
        if (Record.BuildUpdate(out string sql, CosRecordGroup.Hgp) == 1 && !game.PostTimedJobBrutalQuery(sql))
            Diagnostics.AssertFail("CGObjCOS_GoldPet::Update: HGP query");
        if (owner.AllocClientMsg(MsgCosNotice) is not { } msg)
            return;
        msg.WriteUInt32(GameID).WriteByte(NoticeHgp).WriteUInt16(unchecked((ushort)Record.HGP));
        owner.SendClientMsg(msg);
    }

    /// <summary>
    /// CGObjCOS_GoldPet::WriteVitalInfo (slot 310): the mode without bit 1, the HP (bit 0), the HGP
    /// WORD (bit 3), the abnormal states (bit 2).
    /// </summary>
    protected override void WriteVitalInfo(byte byMode, Msg msg)
    {
        byMode &= unchecked((byte)~2);
        msg.WriteByte(byMode);
        if ((byMode & 1) != 0)
            msg.WriteUInt32(unchecked((uint)CurHP));
        if ((byMode & 8) != 0)
            msg.WriteUInt16(unchecked((ushort)Record.HGP));
        if ((byMode & 4) != 0)
            WriteAbnormalVitalInfo(msg);
    }

    // SendExpChange: 0x30C9 {game ID, 3, INT64 experience, source} to the owner.
    private void SendExpChange(long nExp, uint dwSource)
    {
        if (Owner?.AllocClientMsg(MsgCosNotice) is not { } msg)
            return;
        msg.WriteUInt32(GameID).WriteByte(NoticeExp).WriteUInt64(unchecked((ulong)nExp)).WriteUInt32(dwSource);
        Owner.SendClientMsg(msg);
    }

    /// <summary>
    /// The owner's CGObjPC::BackupData (8, the pet's game ID): the save statements of the pet's
    /// record (part 8).
    /// </summary>
    /// <remarks>
    /// Deviation: the original makes one AQ_CharDataSaver job of the owner for them; the port posts
    /// each statement as a brutal query (the port's player save has no COS part).
    /// </remarks>
    private void BackupByOwner(Game game)
    {
        List<string> queries = [];
        CollectSaveQueries(queries, 8);
        foreach (string sql in queries)
            game.PostTimedJobBrutalQuery(sql);
    }

    /// <summary>
    /// CGObjCOS_GoldPet::OffsetExpPoint (slot 92): the owner's drop rate (0: nothing) scales the
    /// gains. A pet at level 110 or the owner's level stops one short of the next level (an
    /// unchanged experience: nothing; else the experience, 0x30C9 kind 3, the owner's save). Nothing
    /// without gains. Below level 140 the experience raises the level (each passed level leads to the
    /// reference of DescStrID128 and its level data; <see cref="LevelUp"/>); a changed percent or
    /// level saves and logs 0xD6 ("%I64d,%d" of the COS ID and level, old and new percent); 0x30C9
    /// kind 3 to the owner.
    /// </summary>
    public void OffsetExpPoint(Game game, uint dwSource, long nExp, long nSkillExp)
    {
        if (Owner is { } owner0)
        {
            float fRate = owner0.DropRate;
            if (fRate == 0.0f)
                return;
            if (nExp > 0)
                nExp = (int)(nExp * (double)fRate);
            if (nSkillExp > 0)
                nSkillExp = (int)(fRate * (double)nSkillExp);
        }
        RefLevel? levelData = LevelData;
        if (levelData == null)
        {
            Diagnostics.AssertFail("CGObjCOS_GoldPet::OffsetExpPoint: no level data");
            return;
        }

        if (nExp > 0 && Owner is { } owner && (Record.Lvl >= 110 || Record.Lvl >= owner.Level))
        {
            // The pet does not pass the level of its owner (or 110).
            long nNewExp = Record.ExpOffset + nExp;
            long nMax = levelData.Exp_C;
            if (nNewExp >= nMax)
            {
                nNewExp = nMax - 1;
                nExp = unchecked((int)((uint)nNewExp - (uint)Record.ExpOffset));
            }
            if (nExp > 0)
            {
                if (Record.ExpOffset == nNewExp)
                    return;
                Record.ExpOffset = nNewExp;
                SendExpChange(nExp, dwSource);
                BackupByOwner(game);
                return;
            }
        }

        if (nExp == 0 && nSkillExp == 0)
            return;

        byte byOldLevel = Level;
        int nLevel = byOldLevel;
        int nOldPercent = (int)(Record.ExpOffset * 100 / levelData.Exp_C);
        int nNewPercent = nOldPercent;
        if (byOldLevel < 140)
        {
            long nNew = Record.ExpOffset + nExp;
            if (nNew >= 0)
            {
                RefObjCommon? refObj = RefChar;
                if (refObj == null)
                    Diagnostics.AssertFail("CGObjCOS_GoldPet::OffsetExpPoint: no reference");
                if (refObj != null)
                {
                    while (levelData != null && nNew >= levelData.Exp_C)
                    {
                        nNew -= levelData.Exp_C;
                        ++nLevel;
                        if (refObj.DescStrID128.Length != 0)
                            refObj = game.Services.RefData.FindRefObjByCodeName(refObj.DescStrID128);
                        if (refObj == null)
                            break;
                        levelData = game.Services.RefData.GetLevelData(((RefObjChar)refObj).Lvl);
                    }
                }
                if (nNew < 0)
                    nNew = 0;
            }
            else
            {
                nNew = 0;
            }
            Record.ExpOffset = nNew;
            if (nLevel != byOldLevel)
            {
                if (nLevel <= byOldLevel)
                    Diagnostics.AssertFail("CGObjCOS_GoldPet::OffsetExpPoint: level");
                LevelUp(game, byOldLevel, unchecked((byte)nLevel));
            }
        }
        if (levelData != null)
            nNewPercent = (int)(Record.ExpOffset * 100 / levelData.Exp_C);

        if (Owner is not { } owner2)
            return;
        if (nOldPercent != nNewPercent || byOldLevel != nLevel)
        {
            BackupByOwner(game);
            string desc = string.Create(CultureInfo.InvariantCulture, $"{ID64},{Level}");
            game.Services.Log.LogChar(desc, owner2, 0xD6, unchecked((uint)nOldPercent), unchecked((uint)nNewPercent));
        }
        if (Owner != null)
            SendExpChange(nExp, dwSource);
    }

    /// <summary>
    /// CGObjCOS_GoldPet::LevelUp: a new level not above the old one asserts; the record's level;
    /// the reference of the new level (one DescStrID128 step a level; an empty name keeps it); the
    /// pet changes into it (<see cref="MutateCos"/>; failed: "Mutate COS Failed!!! COS[%d]
    /// Lvl[%d -&gt; %d]"); the level data, 0x3054 {game ID} to the region and the relations hear 8.
    /// </summary>
    public void LevelUp(Game game, byte byOldLevel, byte byNewLevel)
    {
        if (byOldLevel >= byNewLevel)
        {
            Diagnostics.AssertFail("CGObjCOS_GoldPet::LevelUp: level");
            return;
        }
        Record.Lvl = byNewLevel;
        RefObjCommon? oldRef = Ref;
        if (oldRef == null)
        {
            Diagnostics.AssertFail("CGObjCOS_GoldPet::LevelUp: no reference");
            return;
        }
        RefObjCommon? newRef = oldRef;
        int nSteps = unchecked((byte)(byNewLevel - byOldLevel));
        do
        {
            if (newRef!.DescStrID128.Length != 0)
                newRef = game.Services.RefData.FindRefObjByCodeName(newRef.DescStrID128);
        }
        while (--nSteps != 0 && newRef != null);
        if (newRef == null)
            return;

        if (MutateCos(game, newRef as RefObjChar) != 1)
        {
            Diagnostics.Log(LogFlags.Fatal, $"Mutate COS Failed!!! COS[{oldRef.ID}] Lvl[{byOldLevel} -> {byNewLevel}]");
            return;
        }
        LevelData = game.Services.RefData.GetLevelData(byNewLevel);
        Msg msg = new(MsgLevelUp);
        msg.WriteUInt32(GameID);
        SendToBlock(msg);
        NotifyRelations(8);
    }

    /// <summary>
    /// CGObjPC::MutateCOS (sub_4EFD10, GObjPC.cpp:10036): the pet becomes another reference of the
    /// same TypeID and gender (else 5): its RefCharID, level, HP / MP of the reference, HGP 10000;
    /// the owner saves (8), the parameters start again, the skills are the reference's default
    /// ones and the tactics sets them up again; 0x30C9 {game ID, 7, RefObjID} to the region. 1.
    /// </summary>
    public ushort MutateCos(Game game, RefObjChar? newRef)
    {
        if (newRef == null || RefChar is not { } curRef)
            return 5;
        if (ReferenceEquals(curRef, newRef) || newRef.TypeID != curRef.TypeID || curRef.CharGender != newRef.CharGender)
            return 5;
        Record.RefCharID = newRef.ID;
        Record.ResolveRefObj(game.Services.RefData);
        Ref = newRef;
        Record.Lvl = newRef.Lvl;
        Record.HP = newRef.MaxHP;
        Record.MP = newRef.MaxMP;
        Record.HGP = MaxHgp;
        if (Owner != null)
            BackupByOwner(game);
        InitParams();
        ResetDefaultSkills(game.Skills);
        Tactics?.SetupSkills();
        Msg msg = new(MsgCosNotice);
        msg.WriteUInt32(GameID).WriteByte(NoticeMutated).WriteInt32(newRef.ID);
        SendToBlock(msg);
        return 1;
    }

    /// <summary>
    /// CGObjCOS_GoldPet::LoseExpOnDeath: nothing without a killer or for the abnormal PvP values 2
    /// / 6 of the killer against the owner. A player killer takes 2 % of the level's experience at
    /// most (GUST_Mob_Exp x100) from the pet of a murderer (PK state 2), else 0.4 % (x20); another
    /// killer 2 % (x100), or 6 % (x300) from a murderer's pet; the most is halved and the loss
    /// clamped to 1 .. most (CLAMP of line 1637, logged when the most is below 1).
    /// </summary>
    public void LoseExpOnDeath(Game game, CharacterObject? killer)
    {
        if (killer == null)
            return;
        byte byPvP = PlayerCharacter.GetAbnormalPvPValue(game, killer, Owner);
        if (byPvP is 2 or 6)
            return;
        bool bMurderer = Owner != null && Owner.PKState == 2;
        RefLevel? levelData = LevelData;
        if (levelData == null)
            return;
        int nMax, nLoss;
        if (killer.IsPlayer)
        {
            if (bMurderer)
            {
                nMax = (int)(levelData.Exp_C * 0.019999999552965164);
                nLoss = levelData.GUST_Mob_Exp * 100;
            }
            else
            {
                nMax = (int)(levelData.Exp_C * 0.004000000189989805);
                nLoss = levelData.GUST_Mob_Exp * 20;
            }
        }
        else if (!bMurderer)
        {
            nMax = (int)(levelData.Exp_C * 0.019999999552965164);
            nLoss = levelData.GUST_Mob_Exp * 100;
        }
        else
        {
            nMax = (int)(levelData.Exp_C * 0.05999999865889549);
            nLoss = levelData.GUST_Mob_Exp * 300;
        }
        nMax /= 2;

        // CLAMP(nLoss, 1, nMax) of GObjCOS_Pet.cpp line 1637.
        if (nMax < 1)
        {
            Diagnostics.Log(LogFlags.Fatal, string.Create(CultureInfo.InvariantCulture,
                $"CLAMP() ==> min({1.0:F3}) exceeded max({(double)nMax:F3}) value), File: {GObjCosPetFile}, Line: 1637"));
            nLoss = 1;
            if (nLoss >= nMax)
                nLoss = nMax;
        }
        else if (nLoss < 1)
        {
            nLoss = 1;
        }
        else if (nLoss >= nMax)
        {
            nLoss = nMax;
        }
        if (nLoss <= 0)
            return;
        OffsetExpPoint(game, GameID, -nLoss, 0);
    }

    /// <summary>
    /// CGObjCOS_GoldPet::OnDeath (slot 311): only when dead; the experience goes to the attackers
    /// (<see cref="DistributeExpOfPet"/>), a player killer's kill follows, then the pet's loss.
    /// </summary>
    protected override void OnDeath(Game game, ref uint dwResult)
    {
        if (LifeState != 2)
            return;
        CharacterObject? killer = DistributeExpOfPet(game, ref dwResult);
        if (killer is PlayerCharacter pc)
            pc.OnKillNPC(game, this);
        LoseExpOnDeath(game, killer);
    }

    // COS_EXP_SHARE: the share of one attacker (or a party that shares the experience).
    private sealed class PetExpShare(CharacterObject? chr, Party? party, uint dwDamage, CharacterObject top)
    {
        public CharacterObject? Char { get; } = chr;
        public Party? Party { get; } = party;
        public uint Damage { get; set; } = dwDamage;
        public CharacterObject Top { get; set; } = top;
        public uint TopDamage { get; set; } = dwDamage;
    }

    /// <summary>
    /// CGObjCOS_GoldPet::DistributeExp (slot 399): the damage of every attacker into its share: a
    /// COS counts for its owner, a player of a party that shares the experience for the party, any
    /// other attacker for itself; each share keeps its top attacker. The top attacker of the share
    /// with the most damage is the killer (any character). A party share goes to
    /// <see cref="Party.ShareKillExp"/> (its member count into <paramref name="dwResult"/>); a
    /// player's gets GainKillExp with the rate 1 + 0.03 a further party member (all flags).
    /// </summary>
    /// <remarks>
    /// The original keys the shares by pointer (the heap's order); the port goes by the characters'
    /// ascending game IDs, then the parties' ascending IDs, the first share of the maximum winning.
    /// </remarks>
    private CharacterObject? DistributeExpOfPet(Game game, ref uint dwResult)
    {
        Dictionary<object, PetExpShare> byKey = [];
        foreach ((uint dwAttackerID, uint dwDamage) in DamageMap)
        {
            if (dwDamage == 0)
                continue;
            if (game.FindObject(dwAttackerID) is not CharacterObject chr)
                continue;
            if (chr is CosObject cos)
            {
                if (cos.Owner is not { } cosOwner)
                    continue;
                chr = cosOwner;
            }
            Party? party = chr is PlayerCharacter { Party: { } p } && (p.Type & Party.TypeShareExp) != 0 ? p : null;
            object key = (object?)party ?? chr;
            if (!byKey.TryGetValue(key, out PetExpShare? share))
            {
                byKey.Add(key, new PetExpShare(party == null ? chr : null, party, dwDamage, chr));
                continue;
            }
            share.Damage += dwDamage;
            if (share.TopDamage < dwDamage)
            {
                share.Top = chr;
                share.TopDamage = dwDamage;
            }
        }
        List<PetExpShare> shares = [.. byKey.Values];
        shares.Sort(static (a, b) =>
        {
            if ((a.Party == null) != (b.Party == null))
                return a.Party == null ? -1 : 1;
            return a.Party == null ? a.Char!.GameID.CompareTo(b.Char!.GameID) : a.Party.ID.CompareTo(b.Party!.ID);
        });
        PetExpShare? best = null;
        uint dwMax = 0;
        foreach (PetExpShare share in shares)
        {
            if (share.Damage > dwMax)
            {
                best = share;
                dwMax = share.Damage;
            }
        }
        CharacterObject? top = best?.Top;
        foreach (PetExpShare share in shares)
        {
            if (share.Party != null)
            {
                share.Party.ShareKillExp(top, this, share.Damage, out ushort wCount);
                dwResult = (dwResult & 0xFFFF0000) | wCount;
                continue;
            }
            if (share.Char is not PlayerCharacter pc)
                continue;
            float fRate = 1.0f;
            if (pc.Party != null)
                fRate = (float)((pc.GetPartyMemberCount() - 1) * 0.029999999329447746 + 1.0);
            pc.GainKillExp(game, this, share.Damage, fRate, -1);
        }
        return top;
    }
}
