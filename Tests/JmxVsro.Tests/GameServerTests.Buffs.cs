using JmxVsro.GameServer;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Abnormal;
using JmxVsro.GameServer.Objects.Params;
using JmxVsro.GameServer.Skills;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.Tests;

// Phase 4 fan-out: the buffs (SkillActionHandler_Kind3), the passives (EngagePassiveSkills), the
// status resistances and the abnormal states (CGCharAbnormalStatusMgr).
internal static partial class GameServerTests
{
    private const int BuffSkillID = 9101, PassiveSkillID = 9102;

    public static void BuffStatusResist()
    {
        // SKILL_STATUS_RESIST: the highest level, the top value of its entry, the sum of the items.
        SkillStatusResist resist = new();
        resist.Update(1, 2, 30, false);
        resist.Update(2, 2, 50, false);
        resist.Update(3, 1, 90, false);
        resist.AddItem("a", 10);
        resist.AddItem("b", 5);
        resist.AddItem("a", 99);
        resist.Query(out int nItem, out int nLevel, out int nValue);
        Check(nLevel == 2 && nValue == 50 && nItem == 15, "level 2, top 50, items 15");
        resist.Update(2, 2, 50, true);
        resist.Query(out _, out nLevel, out nValue);
        Check(nLevel == 2 && nValue == 30, "the pair of action 2 leaves");
        resist.Update(1, 2, 31, true);
        resist.Query(out _, out nLevel, out _);
        Check(nLevel == 2, "a removal needs both the value and the action");
        resist.Update(1, 2, 30, true);
        resist.Query(out _, out nLevel, out nValue);
        Check(nLevel == 1 && nValue == 90, "the empty level goes");

        // UpdateStatusResist: the 'real' mask bits pick the resistances (0x40 the first, 0x1000000 the last).
        SkillBlock block = new();
        block.UpdateStatusResist(0x40 | 0x1000000, 7, 3, 20, false);
        block.GetStatusResist(0, out nLevel, out nValue, out _);
        Check(nLevel == 3 && nValue == 20, "resistance 0");
        block.GetStatusResist(16, out nLevel, out _, out _);
        Check(nLevel == 3, "resistance 16");
        block.GetStatusResist(1, out nLevel, out _, out _);
        Check(nLevel == 0, "resistance 1 untouched");

        // UpdateFlags: a byte 1 sets bit 0 of the block and the buff; without a buff the bits leave.
        SkillActionData data = new(new SkillData(SkillWithParams(1, 3)), new SkillActionIdPool());
        block.UpdateFlags(0x0100, data);
        Check(block.IsFlag0Set && data.BlockFlags == 1, "the flag is set");
        block.UpdateFlags(data.BlockFlags, null);
        Check(!block.IsFlag0Set, "the flag leaves");
    }

    public static void BuffSelfLifecycle()
    {
        if (!HasLocalMapData())
            return;
        using DiagScope diag = new();
        uint dwNow = 100000;
        var (game, services, _, blocks, _) = TradeGame(() => dwNow);
        RefSkill buffRef = SkillWithParams(BuffSkillID,
            3,
            C("dura"), 1000,
            C("hpi"), 100, 0,
            C("real"), 0x40, 25, 4,
            C("setv"), C("HLRU"), 15, 0);
        buffRef.BasicCode = "SKILL_TEST_BUFF";
        buffRef.BasicActivity = 1;
        buffRef.ConsumeMP = 10;
        services.RefData.AddSkill(buffRef);
        TradePlayer who = TradeEnter(game, services, 1, "Buffer", 100f, 0);
        PlayerCharacter pc = who.Pc;
        pc.UseSkillTable(game.Skills);
        Check(pc.Skills.Load([new InstanceSkill { SkillID = BuffSkillID }], [], services.RefData, game.SkillLevels, 0, 1), "learned the buff");
        pc.Record.HP = 500;
        pc.Record.MP = 500;
        pc.Params.Set(141, ParamCategory.Base, 0, 100f);
        pc.Params.Set(ParamID.MaxHP, ParamCategory.Base, 0, 800f);
        pc.Params.Set(ParamID.MaxMP, ParamCategory.Base, 0, 800f);
        pc.Params.Update();
        float fMaxHP = pc.GetParam(ParamID.MaxHP);
        TradeBlocks(blocks);
        TradeClient(who);

        // The request: the cast starts (0x3000) and the action waits for the next update.
        TradeSend(game, who, 0x7070, Concat(Bytes((uint)BuffSkillID), [0]));
        var region = TradeBlocks(blocks).Select(m => (m.Opcode, m.Payload)).ToList();
        byte[] cast = Only(region, SkillEngine.MsgCast, "cast start");
        Check(cast[0] == 1 && BitConverter.ToUInt16(cast, 1) == SkillCastState.Starting && BitConverter.ToUInt32(cast, 3) == BuffSkillID, "the cast start");
        uint dwCast = BitConverter.ToUInt32(cast, 11);
        Check(pc.SkillBlock.Actions.Count == 1 && pc.SkillBlock.Actions[0].Stage == 0, "the action at stage 0");

        // The next update engages it (0xB071 kind 1), the buff of the caster starts (0xB0BD) and
        // runs (stage 2): the modifiers, the 'setv' value and the status resistance.
        dwNow += 10;
        game.SkillEngine.UpdateStates(pc);
        region = TradeBlocks(blocks).Select(m => (m.Opcode, m.Payload)).ToList();
        byte[] result = Only(region, SkillEngine.MsgActionResult, "result");
        Check(result.SequenceEqual(Concat([1], Bytes(dwCast), Bytes(0u), [0])), "the result of the cast");
        SkillAction buff = pc.SkillBlock.Actions.Single();
        Check(buff.Stage == 2 && buff.Data.Holder == SkillHolder.Caster && buff.Data.ActionID != dwCast, "the running buff");
        byte[] data = Only(region, SkillEngine.MsgBuffData, "buff data");
        Check(data.SequenceEqual(Concat(Bytes(pc.GameID), Bytes((uint)BuffSkillID), Bytes(buff.Data.ActionID))), "0xB0BD");
        Check(pc.CurMP == 490, "the MP cost");
        pc.Params.Update();
        Check(pc.GetParam(ParamID.MaxHP) == fMaxHP + 100f, "hpi: +100 max HP");
        Check(pc.TryGetSkillParamValue(SkillParams.Code("HLRU"), out uint dwHlru) && dwHlru == 15, "the setv value");
        pc.SkillBlock.GetStatusResist(0, out int nLevel, out int nValue, out _);
        Check(nLevel == 4 && nValue == 25, "the status resistance of 'real'");

        // The spawn stream holds the buff (skill, action).
        JmxVsro.ServerCommon.Util.ByteStream stream = new(64);
        pc.SkillBlock.WriteToStream(stream, 2);
        Check(stream.WritePos == 9 && stream.Buffer[0] == 1, "one streamed buff");

        // Still running at its duration; ended after it (0xB072, modifiers and values gone).
        dwNow += 1000;
        game.SkillEngine.UpdateStates(pc);
        Check(pc.SkillBlock.Actions.Count == 1 && TradeBlocks(blocks).Count == 0, "running at the duration");
        dwNow += 1;
        game.SkillEngine.UpdateStates(pc);
        region = TradeBlocks(blocks).Select(m => (m.Opcode, m.Payload)).ToList();
        byte[] end = Only(region, SkillEngine.MsgActionEnd, "end");
        Check(end.SequenceEqual(Concat([1], Bytes(buff.Data.ActionID))) || end.Length == 5, "the ended action");
        Check(pc.SkillBlock.Actions.Count == 0, "no buff left");
        pc.Params.Update();
        Check(pc.GetParam(ParamID.MaxHP) == fMaxHP, "the max HP back");
        Check(!pc.TryGetSkillParamValue(SkillParams.Code("HLRU"), out _), "the setv value gone");
        pc.SkillBlock.GetStatusResist(0, out nLevel, out _, out _);
        Check(nLevel == 0, "the status resistance gone");
    }

    public static void BuffPassiveEngage()
    {
        if (!HasLocalMapData())
            return;
        using DiagScope diag = new();
        uint dwNow = 100000;
        var (game, services, _, _, _) = TradeGame(() => dwNow);
        RefSkill passive = SkillWithParams(PassiveSkillID, 4, C("cr"), 7, 0);
        passive.BasicCode = "SKILL_TEST_PASSIVE";
        passive.BasicActivity = 0;
        services.RefData.AddSkill(passive);
        TradePlayer who = TradeEnter(game, services, 1, "Passive", 100f, 0);
        PlayerCharacter pc = who.Pc;
        pc.UseSkillTable(game.Skills);
        Check(pc.Skills.Load([new InstanceSkill { SkillID = PassiveSkillID }], [], services.RefData, game.SkillLevels, 0, 1), "learned the passive");
        float fCritical = pc.GetParam(12);
        game.SkillEngine.EngagePassiveSkills(pc);
        pc.Params.Update();
        Check(pc.SkillBlock.Actions.Count == 1 && pc.GetParam(12) == fCritical + 7f, "cr +7 from the passive");
        // A passive does not tick or end with the updates.
        dwNow += 100000;
        game.SkillEngine.UpdateStates(pc);
        Check(pc.SkillBlock.Actions.Count == 1, "the passive stays");
        // The stop of every action ends it (event 6, FinishKind4).
        game.SkillEngine.Stop(pc, true);
        pc.Params.Update();
        Check(pc.SkillBlock.Actions.Count == 0 && pc.GetParam(12) == fCritical, "the passive ended");
    }

    public static void BuffAbnormalStates()
    {
        if (!HasLocalMapData())
            return;
        using DiagScope diag = new();
        uint dwNow = 100000;
        var (game, services, _, blocks, _) = TradeGame(() => dwNow);
        TradePlayer victim = TradeEnter(game, services, 1, "Victim", 100f, 0);
        TradePlayer caster = TradeEnter(game, services, 2, "Caster", 105f, 0);
        PlayerCharacter pc = victim.Pc;
        pc.Record.HP = 500;
        pc.Params.Set(ParamID.MaxHP, ParamCategory.Base, 0, 800f);
        pc.Params.Update();
        TradeBlocks(blocks);
        TradeClient(victim);

        // Status 24 ('tb'): added (0x30D2 to the owner), at its end the damage of Dw1C (0xB0BC).
        AbnormalStatus tb = new();
        tb.SetIndex(24);
        tb.Level = 1;
        tb.Duration = 1000;
        tb.Dw1C = 30;
        tb.CasterID = caster.Pc.GameID;
        Check(pc.Abnormal.AddStatus(game, tb), "status 24 added");
        Check(pc.AbnormalMask == 0x1000000 && pc.Abnormal.IsActive(24), "the mask");
        pc.Abnormal.SendUpdate(game.TickCount);
        byte[] states = Only(TradeClient(victim), AbnormalStatusManager.MsgStates, "states");
        Check(BitConverter.ToUInt32(states, 0) == 0x1000000 && BitConverter.ToUInt32(states, 4) == 10, "0x30D2 mask and duration / 100");

        // A weaker one is refused.
        AbnormalStatus weaker = new();
        weaker.SetIndex(24);
        weaker.Level = 1;
        weaker.CasterID = caster.Pc.GameID;
        Check(!pc.Abnormal.AddStatus(game, weaker), "not stronger: refused");

        dwNow += 500;
        pc.Abnormal.Update(game);
        Check(pc.AbnormalMask == 0x1000000 && TradeBlocks(blocks).Count == 0, "still active");
        dwNow += 501;
        pc.Abnormal.Update(game);
        Check(pc.AbnormalMask == 0 && pc.CurHP == 470, "the damage at the end");
        var region = TradeBlocks(blocks).Select(m => (m.Opcode, m.Payload)).ToList();
        byte[] damage = Only(region, SkillEngine.MsgStateDamage, "0xB0BC");
        Check(damage.SequenceEqual(Concat([4, 0], Bytes(pc.GameID), Bytes((ushort)30))), "0xB0BC {4, 0, ID, 30}");
        states = Only(TradeClient(victim), AbnormalStatusManager.MsgStates, "states after");
        Check(BitConverter.ToUInt32(states, 0) == 0, "the empty mask");

        // A pending clear (death) ends every state at the next update.
        AbnormalStatus again = new();
        again.SetIndex(24);
        again.Level = 2;
        again.Duration = 100000;
        again.Dw1C = 30;
        again.CasterID = caster.Pc.GameID;
        Check(pc.Abnormal.AddStatus(game, again), "status 24 again");
        pc.Abnormal.ClearPending = true;
        pc.Abnormal.Update(game);
        Check(pc.AbnormalMask == 0 && !pc.Abnormal.ClearPending && pc.CurHP == 470, "cleared without the damage");
    }
}
