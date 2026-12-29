using JmxVsro.GameServer.Ai;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Skills;
using JmxVsro.NavMesh;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.Tests;

// Phase 4 slice c step 3a: the hit of a skill (HitTargets, ApplyHitResult), the damage taken and
// the biased roll of the skill block.
internal static partial class GameServerTests
{
    private const int HitSkillID = 9201, KnockSkillID = 9202, HitMobRef = 9210;

    public static void SkillRolls()
    {
        // CZoeZoeRnd::Roll: 0 never, 100 always; a key's score starts at 2 x chance (- 100 after a
        // hit) and every later roll adds the chance (- 100 after a hit).
        SkillRoll roll = new();
        Check(!roll.Roll(0, 1, 0) && roll.Roll(100, 1, 100) && roll.KeyCount == 0, "0 / 100 need no score");
        Check(roll.Roll(30, 7, 10), "a first hit (10 <= 30)");
        Check(!roll.Roll(30, 7, 0), "score -40: a miss, then -10");
        Check(!roll.Roll(30, 7, 0), "score -10: a miss, then 20");
        Check(roll.Roll(30, 7, 15), "score 20: a hit (15 <= 20)");
        Check(!roll.Roll(30, 8, 50) && roll.Roll(30, 8, 60), "another key: a miss scores 60");
        Check(roll.KeyCount == 2, "two keys");
    }

    public static void SkillHitDamage()
    {
        if (!HasLocalMapData())
            return;
        using DiagScope diag = new();
        uint dwNow = 100000;
        var (game, services, _, blocks, _) = TradeGame(() => dwNow);
        ReferenceData refData = services.RefData;
        RefSkill hitSkill = SkillWithParams(HitSkillID, 0, C("att"), 4, 0, 0, 0, 0);
        hitSkill.BasicCode = "SKILL_TEST_HIT";
        hitSkill.BasicActivity = 1;
        hitSkill.TargetRequired = 1;
        hitSkill.TargetGroupEnemyM = 1;
        refData.AddSkill(hitSkill);
        RefSkill knockSkill = SkillWithParams(KnockSkillID, 0, C("att"), 4, 0, 0, 0, 0, C("kb"), 100, 30);
        knockSkill.BasicCode = "SKILL_TEST_KNOCK";
        knockSkill.BasicActivity = 1;
        knockSkill.TargetRequired = 1;
        knockSkill.TargetGroupEnemyM = 1;
        refData.AddSkill(knockSkill);
        RefObjChar mobRef = new() { ID = HitMobRef, CodeName128 = "MOB_CH_HIT", TypeID = RefTypeID.Pack(0, 1, 1, 2, 1, 1), Lvl = 1, MaxHP = 100000 };
        mobRef.Knockdown = 3;
        refData.AddRefObj(mobRef);

        TradePlayer who = TradeEnter(game, services, 1, "Hitter", 100f, 0);
        PlayerCharacter pc = who.Pc;
        pc.UseSkillTable(game.Skills);
        Check(pc.Skills.Load([new InstanceSkill { SkillID = HitSkillID }, new InstanceSkill { SkillID = KnockSkillID }], [], refData, game.SkillLevels, 0, 1), "learned skills");
        pc.Record.HP = 500;
        pc.Record.MP = 500;
        pc.Params.Set(141, GameServer.Objects.Params.ParamCategory.Base, 0, 100f);
        pc.Params.Set(GameServer.Objects.Params.ParamID.MaxHP, GameServer.Objects.Params.ParamCategory.Base, 0, 800f);
        pc.Params.Set(GameServer.Objects.Params.ParamID.MaxMP, GameServer.Objects.Params.ParamCategory.Base, 0, 800f);
        pc.Params.Update();

        NavPlace place = pc.Place;
        RefTactics tactics = new() { TacticsID = 9300, Dw04 = HitMobRef };
        MonsterObject mob = (MonsterObject)game.SpawnObject(1, 1, mobRef, null, tactics, place, 0f, 0)!;
        Check(mob.LifeState == 1 && mob.CurHP > 0, "the monster lives");
        TradeBlocks(blocks);
        TradeClient(who);

        static byte[] Request(int nSkillID, uint dwTarget) => Concat(Bytes((uint)nSkillID), [1], Bytes(dwTarget));

        // The hit: 0xB070 {1, 0x3002, skill, caster, action, target, flags 1, the hit result}; the
        // result: 1 hit, 1 target, the target, kind 0, flags | damage << 8, the states.
        int nHPBefore = mob.CurHP;
        TradeSend(game, who, 0x7070, Request(HitSkillID, mob.GameID));
        byte[] cast = Only(TradeBlocks(blocks).Select(m => (m.Opcode, m.Payload)).ToList(), SkillEngine.MsgCast, "the hit");
        Check(cast[0] == 1 && BitConverter.ToUInt16(cast, 1) == 0x3002, "the cast start " + Convert.ToHexString(cast));
        Check(BitConverter.ToUInt32(cast, 15) == mob.GameID && cast[19] == 1, "the target and the hit flag");
        Check(cast[20] == 1 && cast[21] == 1 && BitConverter.ToUInt32(cast, 22) == mob.GameID, "one hit on one target");
        byte byKind = cast[26];
        uint dwValue = BitConverter.ToUInt32(cast, 27);
        uint dwDamage = dwValue >> 8;
        if (byKind == 0)
        {
            Check(dwDamage >= 1 && (dwValue & 0xFF) is 1 or 2, "a damage of at least 1");
            Check(mob.CurHP == nHPBefore - (int)dwDamage, "the monster lost the damage");
            Check(mob.LastAttackerID == pc.GameID && mob.DamageMap[pc.GameID] == dwDamage, "the last attacker and the damage map");
            Check(pc.State0D == 1 && pc.CombatSeconds == 20, "the attacker is in combat");
        }
        else
        {
            Check(byKind == 2 && mob.CurHP == nHPBefore, "a blocked hit takes nothing");
        }

        // The knock back ('kb' 100 %, 30): kind 5 with the new place 30 away; the monster moves
        // towards it and is in motion 16.
        dwNow += 5000;
        mob.MoveBy(new System.Numerics.Vector3(10f, 0f, 0f));
        System.Numerics.Vector3 before = mob.Place.Position;
        Check((before - pc.Place.Position).Length() > 0.5f, "the monster stands apart from the caster");
        TradeSend(game, who, 0x7070, Request(KnockSkillID, mob.GameID));
        cast = Only(TradeBlocks(blocks).Select(m => (m.Opcode, m.Payload)).ToList(), SkillEngine.MsgCast, "the knock");
        byKind = cast[26];
        if (byKind == 5)
        {
            Check(mob.MotionState == 16, "knocked back: motion 16");
            // The place of the hit: 30 away along X / Z (region-local, truncated).
            bool bSameRegion = BitConverter.ToUInt16(cast, 35) == mob.Place.Region.Value;
            float fDX = BitConverter.ToInt32(cast, 37) - before.X, fDZ = BitConverter.ToInt32(cast, 45) - before.Z;
            float fPlaced = MathF.Sqrt(fDX * fDX + fDZ * fDZ);
            Check(!bSameRegion || (fPlaced > 28f && fPlaced < 32f), "the knock place is 30 away: " + fPlaced);
            // The move itself follows the navigation mesh (CGObjChar::MoveBy).
            Check((mob.Place.Position - before).Length() > 1f, "the monster moved");
        }
        else
        {
            Check(byKind == 2, "the knock was blocked");
        }
        TradeClient(who);
    }
}
