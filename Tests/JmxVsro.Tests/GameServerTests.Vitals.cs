using JmxVsro.BSNet;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Params;

namespace JmxVsro.Tests;

// Phase 4: HP / MP of a character (Recover, ConsumeHpMp, OffsetHPMP), the vital change 0x3057 and
// the regeneration of a player (the 4 s schedule).
internal static partial class GameServerTests
{
    private const uint TestModifierKey = 0x7777;

    public static void Vitals()
    {
        var (game, services, _, blocks, _) = TradeGame(() => 0);
        TradePlayer who = TradeEnter(game, services, 811, "Vital", 1000f, 0);
        PlayerCharacter pc = who.Pc;
        pc.InitParams();
        // The test character's reference gives no maximum: 1000 HP / 800 MP.
        pc.Params.Set(ParamID.MaxHP, ParamCategory.Base, TestModifierKey, 1000f);
        pc.Params.Set(ParamID.MaxMP, ParamCategory.Base, TestModifierKey, 800f);
        int nMaxHP = pc.MaxHP, nMaxMP = pc.MaxMP;
        Check(pc.LifeState == 1 && pc.MotionState == 0 && nMaxHP > 200 && nMaxMP > 200, $"alive and standing: {pc.LifeState} {pc.MotionState} {nMaxHP} {nMaxMP}");

        // Full: the last values are the current ones.
        pc.Record.HP = nMaxHP;
        pc.Record.MP = nMaxMP;
        pc.SendVitalChange();
        TradeClient(who);
        TradeBlocks(blocks);

        // Recover: the amount, less the percent of parameter 143; at most the maximum.
        pc.Record.HP = 10;
        pc.Record.MP = 20;
        Check(pc.Recover(50, 0, VitalFlags.Regen) == VitalFlags.Regen && pc.Record.HP == 60 && pc.VitalDirty == VitalFlags.Regen, "recover 50 HP");
        pc.Params.Set(143, ParamCategory.Base, TestModifierKey, 50f);
        Check(pc.Recover(100, 0, 1) == 1 && pc.Record.HP == 110 && pc.VitalDirty == 0x11, "parameter 143 halves the recovery");
        pc.Params.Remove(143, TestModifierKey); // a neutral Set would be ignored
        Check(pc.Recover(100000, 0, 0) == 0 && pc.Record.HP == nMaxHP, "clamped to the maximum (flags 0)");
        // At the maximum the last HP is not kept, so it still differs from the current value.
        Check(pc.Recover(5, 0, 2) == 2 && pc.Record.HP == nMaxHP, "the original's at-the-maximum quirk");
        Check(pc.Recover(-5, 0, 4) == 0 && pc.Recover(0, 0, 4) == 0, "a negative recovery is 0: nothing");

        // ConsumeHpMp: never below 1 HP; a negative cost is 0.
        Check(pc.ConsumeHpMp(nMaxHP * 2, 5, 0x20) == 0x20 && pc.Record.HP == 1 && pc.Record.MP == 15, "consume");
        Check(pc.ConsumeHpMp(-3, -3, 0x40) == 0, "negative costs");

        // A dead character's HP / MP do not move.
        pc.SetLifeState(2);
        Check(pc.OffsetHPMP(10, 10, 0x80) == 0 && pc.Record.HP == 1, "dead: no change");
        pc.SetLifeState(1);

        // The change goes out with the update: to the client only (no abnormal state for the region).
        ushort wDirty = pc.VitalDirty;
        pc.Update(0f, 0);
        byte[] vital = Only(TradeClient(who), CharacterObject.MsgVitalChange, "0x3057");
        Check(vital.Length == 15 && BitConverter.ToUInt32(vital, 0) == pc.GameID && BitConverter.ToUInt16(vital, 4) == wDirty && vital[6] == 3
              && BitConverter.ToInt32(vital, 7) == 1 && BitConverter.ToInt32(vital, 11) == 15, "0x3057: game ID, dirty, mode 3, HP, MP");
        Check(pc.VitalDirty == 0 && TradeBlocks(blocks).All(m => m.Opcode != CharacterObject.MsgVitalChange), "the region hears nothing; the flags cleared");
        pc.Update(0f, 0);
        Check(TradeClient(who).Count == 0, "nothing more to send");

        // The regeneration: parameter 25 / 26 percent of the maximum, every 4 s.
        pc.Params.Set(ParamID.RegenHP, ParamCategory.Base, TestModifierKey, 5f);
        pc.Params.Set(ParamID.RegenMP, ParamCategory.Base, TestModifierKey, 10f);
        int nRegenHP = (int)(5f * (float)nMaxHP / 100.0), nRegenMP = (int)(10f * (float)nMaxMP / 100.0);
        pc.Update(3.9f, 0);
        Check(pc.Record.HP == 1 && TradeClient(who).All(m => m.Opcode != CharacterObject.MsgVitalChange), "not yet 4 s");
        pc.Update(0.1f, 0);
        vital = Only(TradeClient(who), CharacterObject.MsgVitalChange, "regeneration 0x3057");
        Check(pc.Record.HP == 1 + nRegenHP && pc.Record.MP == 15 + nRegenMP, $"regenerated: {pc.Record.HP} / {pc.Record.MP}");
        Check(BitConverter.ToUInt16(vital, 4) == VitalFlags.Regen && vital[6] == 3 && BitConverter.ToInt32(vital, 7) == pc.Record.HP, "regeneration: flags 0x10, mode 3");

        // No regeneration with penalty points (the town guard's damage comes with combat) or with RegenHP off.
        pc.Record.PKPenaltyPoint = 1;
        pc.Update(4f, 0);
        Check(pc.Record.HP == 1 + nRegenHP && TradeClient(who).All(m => m.Opcode != CharacterObject.MsgVitalChange), "penalty points: no regeneration");
        pc.Record.PKPenaltyPoint = 0;
        pc.RegenHP = false;
        pc.Update(4f, 0);
        Check(pc.Record.HP == 1 + nRegenHP && pc.Record.MP == 15 + 2 * nRegenMP, "RegenHP off: MP only");
        pc.RegenHP = true;
        TradeClient(who);

        // CalcRegen: at least 1, at most half the maximum; ClampToMax logs a negative maximum.
        pc.Params.Remove(ParamID.RegenHP, TestModifierKey);
        Check(PlayerCharacter.CalcRegen(pc.Params, ParamID.RegenHP, 1000, 3577) == 1, "regeneration at least 1");
        pc.Params.Set(ParamID.RegenHP, ParamCategory.Base, TestModifierKey, 80f);
        Check(PlayerCharacter.CalcRegen(pc.Params, ParamID.RegenHP, 1000, 3577) == 500, "regeneration at most half the maximum");
        List<string> logs = [];
        NetEngineLogHandler? old = NetEngineLog.Receiver;
        NetEngineLog.Receiver = (_, t) => logs.Add(t);
        try
        {
            Check(PlayerCharacter.ClampToMax(5, -1, 3586) == -1, "a negative maximum is taken");
        }
        finally
        {
            NetEngineLog.Receiver = old;
        }
        Check(logs.SequenceEqual(["CLAMP() ==> min(0.000) exceeded max(-1.000) value), File: D:\\WORK2005\\Source\\SilkroadOnline\\Server\\SR_GameServer\\GObjPC.cpp, Line: 3586"]),
              "the CLAMP log: " + string.Join(" | ", logs));
    }
}
