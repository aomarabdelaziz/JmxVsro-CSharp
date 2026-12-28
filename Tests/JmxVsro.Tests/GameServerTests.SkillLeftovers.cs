using JmxVsro.BSNet;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Params;
using JmxVsro.GameServer.Skills;
using JmxVsro.GameServer.Trade;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.Tests;

// The skill engine leftovers: the look an 'msch' buff gives a player (CGObjPC::TransformToRef /
// TransformToObject / EndTransform / SendTransform), the damage returns
// (CGCharSkillBlock::ApplyDamageReturn) and the resurrection question (trs_wait_response 4 / 8).
internal static partial class GameServerTests
{
    private const int TransformMobRef = 9301;

    public static void PlayerTransform()
    {
        if (!HasLocalMapData())
            return;
        using DiagScope diag = new();
        uint dwNow = 100000;
        var (game, services, _, blocks, _) = TradeGame(() => dwNow);
        services.RefData.AddRefObj(new RefObjChar
        {
            ID = TransformMobRef, CodeName128 = "MOB_TEST_LOOK", TypeID = RefTypeID.Pack(0, 1, 1, 2, 1, 0),
            Lvl = 1, MaxHP = 10, Speed1 = 25, Speed2 = 77,
        });
        RefObjCommon mobRef = services.RefData.FindRefObj(TransformMobRef)!;
        PlayerCharacter pc = TradeEnter(game, services, 1, "Looker", 100f, 0).Pc;
        PlayerCharacter other = TradeEnter(game, services, 2, "Model", 110f, 0).Pc;
        float fWalk = pc.WalkSpeed;
        TradeBlocks(blocks);

        // A reference look fixes the speeds and sends 0x3207 {game ID, RefObjID} (a monster: no items).
        pc.TransformToRef(mobRef);
        Check(pc.Transform.RefObj == mobRef && pc.Transform.FixedSpeed == 1, "the reference look is set");
        Check(pc.WalkSpeed == 25f && pc.RunSpeed == 77f, "the speeds of the look");
        var sent = TradeBlocks(blocks).Where(m => m.Opcode == PlayerCharacter.MsgTransform).ToList();
        Check(sent.Count == 1 && sent[0].Payload.SequenceEqual(Bytes(pc.GameID, (uint)TransformMobRef)), "0x3207 {ID, ref}");
        Check(!pc.TransformToObject(other), "no second look while one is set");

        // The end of a monster look restores the speed modifiers and sends 0x3208.
        pc.EndTransform();
        Check(pc.Transform.RefObj == null && pc.Transform.FixedSpeed == 0, "the look is cleared");
        Check(pc.WalkSpeed == pc.GetParam(ParamID.WalkSpeed) && pc.WalkSpeed == fWalk, "the speeds come back");
        Check(TradeBlocks(blocks).Count(m => m.Opcode == PlayerCharacter.MsgTransformEnd) == 1, "0x3208 to the region");

        // A player's look: kind 2, its scale and its worn items; 0x3207 adds the scale and the count.
        Check(pc.TransformToObject(other), "the player look is taken");
        Check(pc.Transform.RefObj == other.Ref && pc.Transform.FixedSpeed == 2 && pc.Transform.Scale == other.Record.Scale, "kind 2 with the scale");
        var look = TradeBlocks(blocks).Where(m => m.Opcode == PlayerCharacter.MsgTransform).ToList();
        int nItems = pc.Transform.Items.Count(dw => dw != 0);
        Check(look.Count == 1 && look[0].Payload.Length == 4 + 4 + 1 + 1 + 4 * nItems
              && look[0].Payload[9] == nItems, "0x3207 with the scale and the item count");
        Check(pc.WalkSpeed == fWalk, "a player look keeps the own speeds");
        pc.EndTransform();
        Check(pc.Transform.RefObj == null, "the player look ends");
    }

    public static void SkillDamageReturns()
    {
        if (!HasLocalMapData())
            return;
        using DiagScope diag = new();
        uint dwNow = 100000;
        var (game, services, _, blocks, _) = TradeGame(() => dwNow);
        PlayerCharacter pc = TradeEnter(game, services, 1, "Returned", 100f, 0).Pc;
        PlayerCharacter source = TradeEnter(game, services, 2, "Source", 110f, 0).Pc;
        pc.Params.Set(ParamID.MaxHP, ParamCategory.Base, 0, 800f);
        pc.Params.Update();
        pc.Record.HP = 500;
        TradeBlocks(blocks);

        // Two amounts of one return: 30 HP, then 0xB0BC {1, skill, 0, ID, 2, 3-byte amounts}.
        SkillDamageReturn data = new() { TargetID = pc.GameID, SkillID = 77, SourceID = source.GameID };
        data.Add(10);
        data.Add(20);
        pc.SkillBlock.DamageReturns.Add(data);
        game.SkillEngine.Update(pc);
        Check(pc.CurHP == 470 && pc.SkillBlock.DamageReturns.Count == 0, "the return takes 30 HP once");
        var sent = TradeBlocks(blocks).Where(m => m.Opcode == SkillEngine.MsgDamageReturn).ToList();
        byte[] expected = [1, 77, 0, 0, 0, 0, .. BitConverter.GetBytes(pc.GameID), 2, 10, 0, 0, 20, 0, 0];
        Check(sent.Count == 1 && sent[0].Payload.SequenceEqual(expected), "0xB0BC with the amounts");

        // A return above the HP is lethal: flag 0x80.
        SkillDamageReturn lethal = new() { TargetID = pc.GameID, SkillID = 77, SourceID = source.GameID };
        lethal.Add(1000);
        pc.SkillBlock.DamageReturns.Add(lethal);
        game.SkillEngine.Update(pc);
        sent = TradeBlocks(blocks).Where(m => m.Opcode == SkillEngine.MsgDamageReturn).ToList();
        Check(pc.CurHP == 0 && sent.Count == 1 && sent[0].Payload[5] == 0x80, "the lethal return");
    }

    public static void SkillResurrection()
    {
        if (!HasLocalMapData())
            return;
        using DiagScope diag = new();
        uint dwNow = 100000;
        var (game, services, _, _, _) = TradeGame(() => dwNow);
        TradePlayer healer = TradeEnter(game, services, 1, "Healer", 100f, 0);
        TradePlayer dead = TradeEnter(game, services, 2, "Fallen", 110f, 0);
        PlayerCharacter pc = dead.Pc;
        EnsureLevelRows(services.RefData);
        SetTestLevel(healer.Pc, services.RefData, 30);
        SetTestLevel(pc, services.RefData, 30);
        _ = game.SkillEngine;    // registers the query types 4 / 8

        // CalcResurrectionExp: 50 % of 1001 lost points, rounded up.
        pc.LostExp = 1001;
        Check(SkillEngine.CalcResurrectionExp(pc, 50) == 501, "the experience back");

        // A living target gets no question.
        TradeClient(dead);
        Check(!WaitResponse.Post(game, SkillEngine.QueryResurrect, 10, pc, healer.Pc.GameID, 0, 0, 0, 0), "no question while alive");
        Check(!TradeClient(dead).Any(m => m.Opcode == 0x3080), "nothing sent");

        // A dead target is asked {4, requester}; its yes brings it back to life.
        pc.TakeDamage(game, healer.Pc, 100000, 0, CharacterObject.HitKindSkill);
        Check(pc.LifeState == 2, "the target is dead");
        TradeClient(dead);
        Check(WaitResponse.Post(game, SkillEngine.QueryResurrect, 10, pc, healer.Pc.GameID, 0, 50, 0, 0), "the question starts");
        Check(Only(TradeClient(dead), 0x3080, "the question").SequenceEqual(Concat(Bytes((byte)4), Id(healer.Pc))), "0x3080 {4, healer}");
        // The answer goes to the transaction itself: the message filter of a dead player (life
        // state 2, GMsgFilterRule.cpp s_aOp0_2) does not list 0x7080.
        Msg answer = new(0x7080);
        answer.WriteByte(1).WriteByte(1);
        answer.ReadPos = Msg.HeaderSize;
        Check(game.Transactions.OnJobResult(pc.GameID, answer), "the answer is taken");
        Check(pc.LifeState == 1 && pc.CurHP >= 50, "the target lives again");
    }
}
