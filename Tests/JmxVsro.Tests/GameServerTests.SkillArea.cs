using JmxVsro.GameServer.Ai;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Objects.Params;
using JmxVsro.GameServer.Skills;
using JmxVsro.NavMesh;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.Tests;

// Phase 4 slice c step 3b: the targets of a skill area (SKILL_AREA::CollectTargets), the move of
// a teleport skill (CalcMoveDest), the PK partners of an attack (OnAttackPC) and the ammunition.
internal static partial class GameServerTests
{
    private const int AreaSkillID = 9221, AreaMaxSkillID = 9222, TeleSkillID = 9223, AreaMobRef = 9230, AmmoArrowRef = 9231, AmmoBowRef = 9232;

    public static void SkillAreaTargets()
    {
        if (!HasLocalMapData())
            return;
        using DiagScope diag = new();
        uint dwNow = 100000;
        var (game, services, _, blocks, _) = TradeGame(() => dwNow);
        ReferenceData refData = services.RefData;
        // 'efr' 1: kind 1 (around the caster), radius 50, any count / 2, share -10, flags 0x18
        // (attackable characters, objects too).
        RefSkill areaSkill = SkillWithParams(AreaSkillID, 0, C("att"), 4, 0, 0, 0, 0, C("efr"), 1, 1, 50, 0, 10, 0x18, 0);
        RefSkill maxSkill = SkillWithParams(AreaMaxSkillID, 0, C("att"), 4, 0, 0, 0, 0, C("efr"), 1, 1, 50, 2, 10, 0x18, 0);
        // 'tel2' with a range of 100.
        RefSkill teleSkill = SkillWithParams(TeleSkillID, 0, C("tel2"), 0, 100);
        foreach (RefSkill skill in (RefSkill[])[areaSkill, maxSkill, teleSkill])
        {
            skill.BasicCode = "SKILL_TEST_AREA_" + skill.ID;
            skill.BasicActivity = 1;
            refData.AddSkill(skill);
        }
        areaSkill.TargetRequired = maxSkill.TargetRequired = 1;
        areaSkill.TargetGroupEnemyM = maxSkill.TargetGroupEnemyM = 1;
        RefObjChar mobRef = new() { ID = AreaMobRef, CodeName128 = "MOB_CH_AREA", TypeID = RefTypeID.Pack(0, 1, 1, 2, 1, 1), Lvl = 1, MaxHP = 100000 };
        refData.AddRefObj(mobRef);

        TradePlayer who = TradeEnter(game, services, 1, "Arear", 1000f, 0);
        PlayerCharacter pc = who.Pc;
        pc.UseSkillTable(game.Skills);
        Check(pc.Skills.Load([new InstanceSkill { SkillID = AreaSkillID }, new InstanceSkill { SkillID = AreaMaxSkillID }, new InstanceSkill { SkillID = TeleSkillID }],
                             [], refData, game.SkillLevels, 0, 1), "learned skills");
        pc.Record.HP = 500;
        pc.Record.MP = 500;
        pc.Params.Set(141, ParamCategory.Base, 0, 100f);
        pc.Params.Set(ParamID.MaxHP, ParamCategory.Base, 0, 800f);
        pc.Params.Set(ParamID.MaxMP, ParamCategory.Base, 0, 800f);
        pc.Params.Update();

        // Three monsters near the caster, one far away.
        NavPlace place = pc.Place;
        MonsterObject Spawn(System.Numerics.Vector3 offset)
        {
            MonsterObject mob = (MonsterObject)game.SpawnObject(1, 1, mobRef, null, new RefTactics { TacticsID = 9300, Dw04 = AreaMobRef }, place, 0f, 0)!;
            if (offset != System.Numerics.Vector3.Zero)
                mob.MoveBy(offset);
            return mob;
        }
        MonsterObject main = Spawn(default), near1 = Spawn(new(10f, 0f, 0f)), near2 = Spawn(new(-10f, 0f, 0f));
        // The far one spawns 150 away (in the same 300 cells, out of the radius of 50).
        NavPlace farPlace = new(place.Region, place.Position + new System.Numerics.Vector3(150f, 0f, 0f));
        Check(game.Map.Navigation.ResolveCell(ref farPlace), "the far place");
        MonsterObject far = (MonsterObject)game.SpawnObject(1, 1, mobRef, null, new RefTactics { TacticsID = 9300, Dw04 = AreaMobRef }, farPlace, 0f, 0)!;
        Check((far.Place.Position - pc.Place.Position).Length() > 60f, "the far monster is out of the area: " + far.Place);
        TradeBlocks(blocks);
        TradeClient(who);

        static byte[] Request(int nSkillID, uint dwTarget) => Concat(Bytes((uint)nSkillID), [1], Bytes(dwTarget));
        static bool HasID(byte[] payload, uint dwID)
        {
            for (int i = 0; i + 4 <= payload.Length; ++i)
            {
                if (BitConverter.ToUInt32(payload, i) == dwID)
                    return true;
            }
            return false;
        }

        // Any count: the main target, then the two near monsters; the far one is not hit.
        int nFarHP = far.CurHP;
        TradeSend(game, who, 0x7070, Request(AreaSkillID, main.GameID));
        byte[] cast = Only(TradeBlocks(blocks).Select(m => (m.Opcode, m.Payload)).ToList(), SkillEngine.MsgCast, "the area hit");
        Check(cast[0] == 1 && cast[19] == 1, "the area cast " + Convert.ToHexString(cast));
        Check(cast[21] == 3 && BitConverter.ToUInt32(cast, 22) == main.GameID, "three targets, the main one first: " + cast[21]);
        Check(HasID(cast, near1.GameID) && HasID(cast, near2.GameID) && !HasID(cast, far.GameID), "the near monsters, not the far one");
        Check(far.CurHP == nFarHP, "the far monster took nothing");
        Check(pc.SkillBlock.LastSkillID == AreaSkillID, "the last skill of the player");

        // A count of 2: the main target and one more.
        dwNow += 5000;
        TradeSend(game, who, 0x7070, Request(AreaMaxSkillID, main.GameID));
        cast = Only(TradeBlocks(blocks).Select(m => (m.Opcode, m.Payload)).ToList(), SkillEngine.MsgCast, "the counted hit");
        Check(cast[21] == 2 && BitConverter.ToUInt32(cast, 22) == main.GameID, "two targets: " + cast[21]);

        // 'tel2': a place 40 away is taken as it is (flag 2 and the move result); one 150 away is
        // cut to the range of 100.
        dwNow += 5000;
        TradeClient(who);
        NavPlace start = pc.Place;
        byte[] TeleRequest(float fDX) => Concat(Bytes((uint)TeleSkillID), [2], Bytes(start.Region.Value),
                                                Bytes(unchecked((uint)(int)(start.Position.X + fDX))), Bytes(unchecked((uint)(int)start.Position.Y)), Bytes(unchecked((uint)(int)start.Position.Z)));
        TradeSend(game, who, 0x7070, TeleRequest(40f));
        cast = Only(TradeBlocks(blocks).Select(m => (m.Opcode, m.Payload)).ToList(), SkillEngine.MsgCast, "the teleport");
        Check(cast[0] == 1 && (cast[19] & 2) != 0, "the move flag " + Convert.ToHexString(cast));
        int nX = BitConverter.ToInt32(cast, 22);
        Check(BitConverter.ToUInt16(cast, 20) == start.Region.Value && Math.Abs(nX - (int)(start.Position.X + 40f)) <= 1, "the move place: " + nX);
        Check(!pc.SkillBlock.MovePending, "the move was made");
        Check(MathF.Abs(pc.Place.Position.X - start.Position.X) > 1f, "the caster moved");

        dwNow += 5000;
        start = pc.Place;
        TradeSend(game, who, 0x7070, TeleRequest(150f));
        cast = Only(TradeBlocks(blocks).Select(m => (m.Opcode, m.Payload)).ToList(), SkillEngine.MsgCast, "the long teleport");
        if (BitConverter.ToUInt16(cast, 20) == start.Region.Value)
        {
            float fMoved = BitConverter.ToInt32(cast, 22) - start.Position.X;
            Check(fMoved > 98f && fMoved < 101f, "cut to the range: " + fMoved);
        }
        TradeClient(who);
    }

    public static void SkillPKPartners()
    {
        if (!HasLocalMapData())
            return;
        using DiagScope diag = new();
        var (game, services, _, blocks, _) = TradeGame(() => 100000);
        PlayerCharacter a = TradeEnter(game, services, 1, "Attacker", 100f, 0).Pc;
        PlayerCharacter b = TradeEnter(game, services, 2, "Victim", 110f, 0).Pc;
        foreach (PlayerCharacter pc in (PlayerCharacter[])[a, b])
        {
            pc.Params.Set(ParamID.Level, ParamCategory.Base, 0, 30f);
            pc.Params.Update();
        }
        TradeBlocks(blocks);

        // Not hostile: the area rule of two players in the plain world.
        Check(!b.IsHostileTo(a), "two players of level 30 are not hostile");

        // Flag 0 (a helping skill) changes nothing.
        a.OnAttackPC(b, 0);
        Check(a.PKState == 0 && a.SelfDefenceCount == 0, "flag 0: nothing");

        // An attack: the victim becomes a partner and the attacker gets PK state 1 (kind 7).
        a.OnAttackPC(b, 1);
        Check(a.PKState == 1 && a.PKPartners.TryGetValue(b.GameID, out int nSeconds) && nSeconds == PlayerCharacter.PKPartnerSeconds,
              "the victim is a partner of the attacker");
        Check(b.PKState == 0 && b.SelfDefenceCount == 0, "the victim has no partner");
        Check(TradeBlocks(blocks).Any(m => m.Opcode == 0x30BF), "the PK state goes to the region");

        // The victim hits back: the attacker has partners, so the victim's attack makes partners too.
        b.OnAttacked(a);
        Check(b.SelfDefenceCount == 0, "a victim in PK state 0 keeps no attacker");
        a.OnAttacked(b);
        Check(a.SelfDefenceCount == 1, "the attacker in PK state 1 keeps the victim once");
        b.OnAttackPC(a, 1);
        Check(b.PKState == 1 && b.PKPartners.ContainsKey(a.GameID), "the hit back makes the victim a partner too");
        Check(b.IsHostileTo(a), "with partners the players are hostile");

        // The hit of a skill calls it through OnDamageDealt.
        PlayerCharacter c = TradeEnter(game, services, 3, "Third", 120f, 0).Pc;
        c.Params.Set(ParamID.Level, ParamCategory.Base, 0, 30f);
        c.Params.Update();
        a.OnDamageDealt(game, c, false);
        Check(a.PKPartners.ContainsKey(c.GameID) && a.SelfDefenceCount == 2, "a dealt damage adds the partner");
    }

    public static void SkillAmmunition()
    {
        if (!HasLocalMapData())
            return;
        using DiagScope diag = new();
        var (game, services, _, blocks, _) = TradeGame(() => 100000);
        services.RefData.AddRefObj(NoReqLevels(new RefObjItem
        {
            ID = AmmoArrowRef, CodeName128 = "ITEM_ETC_AMMO_ARROW_TEST", TypeID = RefTypeID.Pack(0, 0, 3, 3, 4, 1), MaxStack = 250, ReqGender = 2,
        }));
        services.RefData.AddRefObj(NoReqLevels(new RefObjItem
        {
            ID = AmmoBowRef, CodeName128 = "ITEM_CH_BOW_TEST", TypeID = RefTypeID.Pack(0, 0, 3, 1, 6, 6), MaxStack = 1, ReqGender = 2, TwoHanded = 1, Dur = EquipDur,
        }));
        TradePlayer who = TradeEnter(game, services, 1, "Archer", 100f, 0, (300, AmmoBowRef, 40, 6), (301, AmmoArrowRef, 3, 7), (302, AmmoArrowRef, 100, 13));
        PlayerCharacter pc = who.Pc;
        TradeBlocks(blocks);
        TradeClient(who);

        Check(pc.GetAmmo() != null && pc.GetAmmoCount() == 3, "three arrows in the ammunition slot");
        Check(pc.AutoReloadMagazine(game, 2) && pc.GetAmmoCount() == 1, "two used, one left");
        // The last one: the stack of slot 13 is moved into the ammunition slot.
        Check(pc.AutoReloadMagazine(game, 1), "the reload");
        Check(pc.Inventory[7] is { } ammo && ammo.ID64 == 302 && ammo.StockCount == 100, "the next stack is loaded: "
              + string.Join(",", TradeClient(who).Select(m => m.Opcode.ToString("X4") + ":" + Convert.ToHexString(m.Payload))));
        Check(pc.Inventory[13] == null, "slot 13 is empty");
    }
}
