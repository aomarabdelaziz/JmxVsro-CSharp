using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Objects.Params;
using JmxVsro.NavMesh;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.Tests;

// Phase 4 slice c step 4: the death of a character (Die, DieDefault, the decay) and the experience
// of a kill (DistributeExp, GainKillExp, OffsetExpPoint, SetLevel).
internal static partial class GameServerTests
{
    private const int DeathMobRef = 9240;

    // The level rows 1 .. 30 of the tests (100 experience a level, GUST_Mob_Exp 10) unless loaded.
    private static void EnsureLevelRows(ReferenceData refData)
    {
        if (refData.Levels.Count != 0)
            return;
        for (byte by = 1; by <= 30; by++)
            refData.AddLevel(new RefLevel { Lvl = by, Exp_C = 100L * by, GUST_Mob_Exp = 10 });
    }

    public static void ExperienceLevelUp()
    {
        if (!HasLocalMapData())
            return;
        using DiagScope diag = new();
        var (game, services, _, blocks, _) = TradeGame(() => 100000);
        EnsureLevelRows(services.RefData);
        TradePlayer who = TradeEnter(game, services, 1, "Learner", 1000f, 0);
        PlayerCharacter pc = who.Pc;
        pc.Record.MaxLevel = 1;
        pc.Params.Set(ParamID.Level, ParamCategory.Base, 0, 1f);
        pc.Params.Update();
        pc.UpdateLevelData(services.RefData);
        long nLevel1 = services.RefData.GetLevelData(1)!.Exp_C;
        long nLevel2 = services.RefData.GetLevelData(2)!.Exp_C;
        Check(pc.Level == 1 && pc.Record.ExpOffset == 0, "level 1 without experience");
        short sStatBefore = pc.Record.RemainStatPoint;
        short sStrBefore = pc.Record.Strength, sIntBefore = pc.Record.Intellect;
        int nSkillBefore = pc.Record.RemainSkillPoint;
        TradeClient(who);
        TradeBlocks(blocks);

        // One level and a half; 2.25 skill points.
        long nGain = nLevel1 + nLevel2 / 2;
        Check(pc.OffsetExpPoint(game, 0x1234, nGain, 900, true), "the experience is taken");
        Check(pc.Record.CurLevel == 2 && pc.Level == 2 && pc.Record.MaxLevel == 2, "level 2");
        Check(pc.Record.ExpOffset == nLevel2 / 2, "the rest of the experience");
        Check(pc.Record.RemainSkillPoint == nSkillBefore + 2 && pc.Record.SExpOffset == 100, "two skill points, 100 left");
        Check(pc.Record.RemainStatPoint == sStatBefore + 3 && pc.Record.Strength == sStrBefore + 1 && pc.Record.Intellect == sIntBefore + 1,
              "five stat points, one each invested");
        Check(pc.LevelData?.Lvl == 2, "the level row follows");

        var region = TradeBlocks(blocks);
        byte[] levelUp = Only(region.Select(m => (m.Opcode, m.Payload)).ToList(), PlayerCharacter.MsgLevelUp, "the level up");
        Check(BitConverter.ToUInt32(levelUp, 0) == pc.GameID, "the level up names the player");
        byte[] exp = Only(TradeClient(who), PlayerCharacter.MsgExp, "the experience");
        Check(exp.Length == 23 && BitConverter.ToUInt32(exp, 0) == 0x1234 && BitConverter.ToInt64(exp, 4) == nGain
              && BitConverter.ToInt64(exp, 12) == 900 && exp[20] == 0 && BitConverter.ToInt16(exp, 21) == pc.Record.RemainStatPoint,
              "0x3056 {source, experience, skill experience, 0, stat points} " + Convert.ToHexString(exp));

        // Without a level: no stat points in 0x3056.
        Check(pc.OffsetExpPoint(game, 0x1234, 1, 0, true), "a small gain");
        exp = Only(TradeClient(who), PlayerCharacter.MsgExp, "the small gain");
        Check(exp.Length == 21 && pc.Record.ExpOffset == nLevel2 / 2 + 1, "no level: 21 bytes");

        // A loss below the level goes one level down with the row's experience added.
        Check(pc.OffsetExpPoint(game, 0, -(nLevel2 / 2 + 2), 0, true), "a loss");
        Check(pc.Record.CurLevel == 1 && pc.Record.ExpOffset == nLevel1 - 1 && pc.Record.MaxLevel == 2, "one level down");
        Check(pc.LostExp == unchecked((uint)-(nLevel2 / 2 + 2)), "the lost experience");

        // Nothing: no message.
        TradeClient(who);
        Check(!pc.OffsetExpPoint(game, 0, 0, 0, true) && TradeClient(who).Count == 0, "nothing changes nothing");

        // Auto invest: bit 1 is refused above MaxLevel 19; a change goes to the region.
        pc.SetAutoInvest(2);
        Check(pc.Record.AutoInvestExp == 2 && TradeBlocks(blocks).Any(m => m.Opcode == PlayerCharacter.MsgAutoInvest), "0xB402");
        pc.SetAutoInvest(2);
        Check(TradeBlocks(blocks).Count == 0, "the same setting sends nothing");
    }

    public static void DeathAndKillExperience()
    {
        if (!HasLocalMapData())
            return;
        using DiagScope diag = new();
        var (game, services, _, blocks, _) = TradeGame(() => 100000);
        ReferenceData refData = services.RefData;
        EnsureLevelRows(refData);
        RefObjChar mobRef = new() { ID = DeathMobRef, CodeName128 = "MOB_CH_DEATH", TypeID = RefTypeID.Pack(0, 1, 1, 2, 1, 1), Lvl = 1, MaxHP = 100, ExpToGive = 40 };
        mobRef.DecayTime = 5f;
        refData.AddRefObj(mobRef);

        TradePlayer who = TradeEnter(game, services, 1, "Killer", 1000f, 0);
        PlayerCharacter pc = who.Pc;
        pc.UpdateLevelData(refData);
        pc.Record.HP = 500;
        pc.Params.Set(ParamID.MaxHP, ParamCategory.Base, 0, 800f);
        pc.Params.Update();

        NavPlace place = pc.Place;
        RefTactics tactics = new() { TacticsID = 9300, Dw04 = DeathMobRef };
        MonsterObject mob = (MonsterObject)game.SpawnObject(1, 1, mobRef, null, tactics, place, 0f, 0)!;
        Check(mob.LifeState == 1 && mob.CurHP == mob.MaxHP, "the monster lives");
        TradeClient(who);
        TradeBlocks(blocks);

        // The kill: life state 2, the experience of the whole HP to the attacker.
        mob.TakeDamage(game, pc, mob.MaxHP, 0, CharacterObject.HitKindSkill);
        Check(mob.LifeState == 2 && mob.CurHP == 0, "the monster is dead");
        Check(mob.DamageMap[pc.GameID] == (uint)mob.MaxHP, "the damage map holds the kill");
        byte[] exp = Only(TradeClient(who), PlayerCharacter.MsgExp, "the kill experience");
        long nExp = BitConverter.ToInt64(exp, 4);
        Check(BitConverter.ToUInt32(exp, 0) == mob.GameID && nExp >= 1 && pc.Record.ExpOffset == nExp,
              "0x3056 from the monster " + Convert.ToHexString(exp));

        // The decay: after DecayTime the monster leaves (state 3).
        mob.Update(2f);
        Check(mob.LifeState == 2 && mob.LifeStateTime >= 2f, "decaying");
        mob.Update(4f);
        Check(mob.LifeState == 3, "decayed: leaving");

        // A player death: state 2 (0x30BF kind 0 to the region), the death notice to the player.
        MonsterObject other = (MonsterObject)game.SpawnObject(1, 1, mobRef, null, tactics, place, 0f, 0)!;
        TradeClient(who);
        TradeBlocks(blocks);
        pc.TakeDamage(game, other, 100000, 0, CharacterObject.HitKindSkill);
        Check(pc.LifeState == 2 && pc.CurHP == 0, "the player is dead");
        byte[] notice = Only(TradeClient(who), PlayerCharacter.MsgDeathNotice, "the death notice");
        Check(notice.Length == 1 && notice[0] == pc.DeathPvPValue, "0x3011 {the PvP value}");
        Check(TradeBlocks(blocks).Any(m => m.Opcode == 0x30BF && BitConverter.ToUInt32(m.Payload, 0) == pc.GameID && m.Payload[4] == 0 && m.Payload[5] == 2),
              "the dead state goes to the region");
        Check(other.DamageMap.Count == 0, "the monster's map is untouched");
    }

    // A player of the level (record, maximum and parameter) with its level row; 700 of 800 HP (below
    // the maximum, so the first hit keeps the last HP: OffsetHPMP).
    private static void SetTestLevel(PlayerCharacter pc, ReferenceData refData, byte byLevel)
    {
        pc.Record.CurLevel = byLevel;
        pc.Record.MaxLevel = byLevel;
        pc.Record.HP = 700;
        pc.Params.Set(ParamID.Level, ParamCategory.Base, 0, byLevel);
        pc.Params.Set(ParamID.MaxHP, ParamCategory.Base, 0, 800f);
        pc.Params.Set(ParamID.MaxMP, ParamCategory.Base, 0, 800f);
        pc.Params.Update();
        pc.UpdateLevelData(refData);
    }

    public static void PlayerKillAndResurrection()
    {
        if (!HasLocalMapData())
            return;
        using DiagScope diag = new();
        uint dwNow = 100000;
        var (game, services, _, blocks, _) = TradeGame(() => dwNow);
        ReferenceData refData = services.RefData;
        EnsureLevelRows(refData);
        TradePlayer killerWho = TradeEnter(game, services, 1, "Murderer", 1000f, 0);
        TradePlayer victimWho = TradeEnter(game, services, 2, "Victim", 1010f, 0);
        PlayerCharacter killer = killerWho.Pc, victim = victimWho.Pc;
        SetTestLevel(killer, refData, 30);
        SetTestLevel(victim, refData, 30);
        victim.Record.ExpOffset = 100;
        TradeClient(killerWho);
        TradeClient(victimWho);
        TradeBlocks(blocks);

        // The kill of a player that did nothing: a murder (PvP value 3).
        Check(PlayerCharacter.GetAbnormalPvPValue(game, killer, victim) == 3, "a plain player kill is PvP value 3");
        victim.TakeDamage(game, killer, 100000, 0, CharacterObject.HitKindSkill);
        Check(victim.LifeState == 2, "the victim is dead");
        Check(killer.Record.TotalPK == 1 && killer.Record.PKPenaltyPoint == 1200 && killer.Record.DailyPK == 1,
              "one murder, 1200 penalty points, one daily murder");
        Check(killer.PKState == PlayerCharacter.PKStatePenalty, "the murderer is in PK state 2");
        var killerMsgs = TradeClient(killerWho);
        Check(BitConverter.ToInt16(Only(killerMsgs, PlayerCharacter.MsgTotalPK, "0x30D3"), 0) == 1, "0x30D3 {1}");
        Check(BitConverter.ToInt32(Only(killerMsgs, PlayerCharacter.MsgPKPenaltyPoint, "0x30CD"), 0) == 1200, "0x30CD {1200}");
        Check(Only(killerMsgs, PlayerCharacter.MsgDailyPK, "0x30CE")[0] == 1, "0x30CE {1}");
        byte[] exp = Only(killerMsgs, PlayerCharacter.MsgExp, "the experience of the kill");
        Check(BitConverter.ToUInt32(exp, 0) == victim.GameID && BitConverter.ToInt64(exp, 4) >= 1, "the killer gets the victim's experience");

        // The victim: PvP value 3 in the death notice, 0.4 % of the level's experience lost (12 of 3000).
        Check(victim.DeathPvPValue == 3, "the victim's PvP value");
        var victimMsgs = TradeClient(victimWho);
        Check(Only(victimMsgs, PlayerCharacter.MsgDeathNotice, "the death notice")[0] == 3, "0x3011 {3}");
        Check(victim.Record.ExpOffset == 88 && victim.Record.CurLevel == 30, "the PvP penalty: 12 experience");

        // A resurrection where the player died: refused above the maximum level 10.
        TradeSend(game, victimWho, 0x3053, 2);
        Check(victim.LifeState == 2, "level 30 may not resurrect where it died");
        victim.Record.MaxLevel = 10;
        victim.UpdateStateChanges(dwNow);
        TradeBlocks(blocks);
        TradeSend(game, victimWho, 0x3053, 2);
        Check(victim.LifeState == 1 && victim.BodyMode == 2, "resurrected, invincible");
        Check(victim.CurHP == 1 + 320 && victim.LastAttackerID == 0 && victim.DeathPvPValue == 0, "1 HP and 40 %, the death cleared");
        var region = TradeBlocks(blocks);
        Check(region.Any(m => m.Opcode == 0x30BF && m.Payload[4] == 0 && m.Payload[5] == 1), "life state 1 to the region");
        Check(region.Any(m => m.Opcode == 0x30BF && m.Payload[4] == 4 && m.Payload[5] == 2), "body mode 2 to the region");
        victim.UpdateStateChanges(dwNow + 5000);
        Check(victim.BodyMode == 2, "still invincible after 5 s");
        victim.UpdateStateChanges(dwNow + 6100);
        Check(victim.BodyMode == 0, "body mode 0 after 6 s");

        // A murderer killing a monster loses penalty points by the level grade (the same level: grade 2, 5).
        RefObjChar mobRef = new() { ID = DeathMobRef + 1, CodeName128 = "MOB_CH_PK", TypeID = RefTypeID.Pack(0, 1, 1, 2, 1, 1), Lvl = 30, MaxHP = 100 };
        refData.AddRefObj(mobRef);
        MonsterObject mob = (MonsterObject)game.SpawnObject(1, 1, mobRef, null, new RefTactics { TacticsID = 9300, Dw04 = DeathMobRef + 1 }, killer.Place, 0f, 0)!;
        int nPointBefore = killer.Record.PKPenaltyPoint;
        mob.TakeDamage(game, killer, 100, 0, CharacterObject.HitKindSkill);
        Check(mob.LifeState == 2 && killer.Record.PKPenaltyPoint == nPointBefore - 5, "the same level (grade 2) lowers the point by 5");
    }

    public static void PKPartnerCountdown()
    {
        if (!HasLocalMapData())
            return;
        using DiagScope diag = new();
        uint dwNow = 100000;
        var (game, services, _, blocks, _) = TradeGame(() => dwNow);
        EnsureLevelRows(services.RefData);
        PlayerCharacter a = TradeEnter(game, services, 1, "Attacker", 1000f, 0).Pc;
        PlayerCharacter b = TradeEnter(game, services, 2, "Victim", 1010f, 0).Pc;
        SetTestLevel(a, services.RefData, 30);
        SetTestLevel(b, services.RefData, 30);
        a.OnAttackPC(b, 1);
        a.SetStateByte0D(1);
        Check(a.PKState == 1 && a.PKPartners[b.GameID] == PlayerCharacter.PKPartnerSeconds && a.CombatSeconds == 20, "PK state 1, 20 s");

        void Tick() { dwNow += 1000; a.Update(1f, dwNow, game); }
        for (int i = 0; i < 18; i++)
            Tick();
        Check(a.PKState == 1 && a.PKPartners[b.GameID] == 2 && a.CombatSeconds == 2, "18 s: still PK state 1");
        Tick();
        Check(a.PKState == 0 && a.PKPartners[b.GameID] == 1, "the last second ends PK state 1");
        Tick();
        Check(a.PKPartners.Count == 0 && a.CombatSeconds == 0, "the partner goes, the combat ends");
        Check(TradeBlocks(blocks).Any(m => m.Opcode == 0x30BF && m.Payload[4] == 8 && m.Payload[5] == 0), "state byte 0x0D 0 to the region");
    }
}
