using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Params;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.Tests;

// Phase 4: the parameters of a character (CParamKeeper, CParam, CParamElementCategory).
internal static partial class GameServerTests
{
    private sealed class ParamOwner(bool bPlayer) : IParamOwner
    {
        public int SpeedUpdates, StatSends;
        public bool IsPlayer => bPlayer;
        public void UpdateSpeed() => ++SpeedUpdates;
        public void SendCharStats() => ++StatSends;
    }

    public static void ParamKeeperMath()
    {
        ParamKeeper keeper = new();
        ParamOwner owner = new(true);
        keeper.Init(owner);

        // No modifier: the base value of the definition, not clamped (level 0 below its minimum 1).
        Check(keeper.GetValue(ParamID.Level) == 0f && keeper.GetValue(34) == 100f, "base values");

        // The base sum replaces the base value; rate adds percent; multiply chains 1 + v / 100; percent scales.
        keeper.Set(5, ParamCategory.Base, 1, 100f);
        keeper.Set(5, ParamCategory.Base, 2, 50f);
        Check(keeper.GetValue(5) == 150f, "base sum");
        keeper.Set(5, ParamCategory.Rate, 1, 20f);
        Check(keeper.GetValue(5) == 180f, "rate");
        keeper.Set(5, ParamCategory.Multiply, 1, 10f);
        keeper.Set(5, ParamCategory.Multiply, 2, 20f);
        Check(Math.Abs(keeper.GetValue(5) - 180f * 1.32f) < 0.001f, "multiply: " + keeper.GetValue(5));
        keeper.Set(5, ParamCategory.Percent, 1, 50f);
        Check(Math.Abs(keeper.GetValue(5) - 90f * 1.32f) < 0.001f, "percent");
        keeper.Remove(5, 1);
        // Left: base 50 (key 2), multiply 20 (key 2), an empty percent category (100).
        Check(Math.Abs(keeper.GetValue(5) - 60f) < 0.001f && owner.StatSends == 1 && owner.SpeedUpdates == 0, "the key's modifiers dropped, the stats sent");
        keeper.Remove(5, 99);
        Check(owner.StatSends == 1, "nothing dropped: no stats");

        // The neutral value is not set (0 for most, -1 for the speeds).
        keeper.Set(6, ParamCategory.Base, 1, 0f);
        Check(keeper.GetValue(6) == 0f && keeper.Find(6) is { } p6 && p6.GetBaseModifier(1) == 0f, "neutral 0 ignored");
        keeper.Set(ParamID.WalkSpeed, ParamCategory.Base, 0, -1f);
        keeper.Set(ParamID.WalkSpeed, ParamCategory.Base, 0, 0f);
        Check(keeper.GetBaseModifier(ParamID.WalkSpeed, 0) == 0f && keeper.Find(ParamID.WalkSpeed)!.Value == 0f, "speed: -1 ignored, 0 set");

        // The clamp of the definition.
        keeper.Set(ParamID.Level, ParamCategory.Base, 0, 200f);
        Check(keeper.GetValue(ParamID.Level) == 140f, "clamped to 140");
        keeper.Set(ParamID.Level, ParamCategory.Rate, 0, -100f);
        Check(keeper.GetValue(ParamID.Level) == 1f, "clamped to 1");

        // A speed change updates the speeds (not for key 6); dropped from all: once each.
        keeper.Set(ParamID.RunSpeed, ParamCategory.Base, 7, 50f);
        keeper.Remove(ParamID.RunSpeed, 7);
        Check(owner.SpeedUpdates == 1 && owner.StatSends == 2, "speed removed: updated");
        keeper.Set(ParamID.RunSpeed, ParamCategory.Base, 6, 50f);
        keeper.Remove(ParamID.RunSpeed, 6);
        Check(owner.SpeedUpdates == 1 && owner.StatSends == 3, "key 6: no speed update");
        keeper.Set(ParamID.WalkSpeed, ParamCategory.Rate, 9, 10f);
        keeper.Set(5, ParamCategory.Base, 9, 10f);
        keeper.Set(6, ParamCategory.Base, 9, 10f);
        keeper.RemoveFromAllAndNotify(9);
        Check(owner.SpeedUpdates == 2 && owner.StatSends == 4 && Math.Abs(keeper.GetValue(5) - 60f) < 0.001f, "removed from all: one update, one send");

        // Links: the value goes on as a modifier of the target, and follows changes and removals.
        ParamKeeper linked = new();
        linked.Init(new ParamOwner(false));
        linked.Link(1, 13, ParamCategory.Base);
        linked.Set(1, ParamCategory.Base, 0, 20f);
        Check(linked.GetValue(13) == 20f, "linked: 20");
        linked.Set(1, ParamCategory.Base, 0, 30f);
        Check(linked.GetValue(13) == 30f, "linked: follows");
        linked.Set(13, ParamCategory.Base, 5, 7f);
        Check(linked.GetValue(13) == 37f, "linked plus own");
        Param p1 = linked.Find(1)!;
        Check(p1.LinkKey == ParamKeeper.LinkKeyBase && linked.Find(13)!.GetBaseModifier(p1.LinkKey) == 30f, "the link key");
        // The original's quirk: the source drops to 0, the neutral value, so the target keeps 30.
        linked.Remove(1, 0);
        Check(linked.GetValue(1) == 0f && linked.GetValue(13) == 37f, "the removal passes the neutral 0: not set");
        linked.Update();
        Check(!linked.IsDirty, "updated");
        linked.Reset();
        Check(linked.Params.Count == 0 && linked.Find(1) == null, "reset");
    }

    // The modifiers of a category run in key order whatever the order they were set in (the products
    // of floats depend on it): random sets, changes and removals against a sorted list.
    public static void ParamModifierOrder()
    {
        Random random = new(12345);
        foreach (ParamCategory kind in new[] { ParamCategory.Base, ParamCategory.Rate, ParamCategory.Multiply, ParamCategory.Percent })
        {
            ParamModifiers modifiers = new(kind);
            SortedList<uint, float> expected = [];
            for (int n = 0; n < 2000; ++n)
            {
                uint dwKey = random.Next(4) == 0 ? 0xFFFF0000u + (uint)random.Next(6) : (uint)random.Next(12);
                if (random.Next(3) == 0)
                {
                    Check(modifiers.Remove(dwKey) == expected.Remove(dwKey), "removed");
                }
                else
                {
                    float fValue = random.Next(80, 125);
                    modifiers.Set(dwKey, fValue);
                    expected[dwKey] = fValue;
                }
                ParamModifiers fresh = new(kind);
                foreach ((uint dw, float f) in expected)
                    fresh.Set(dw, f);
                Check(modifiers.Count == expected.Count && modifiers.Calc() == fresh.Calc(), "the value of the sorted modifiers");
                Check(modifiers.Get(dwKey) == expected.GetValueOrDefault(dwKey), "the modifier of the key");
            }
        }
    }

    public static void PlayerParams()
    {
        RefObjChar refChar = new() { ID = 1907, CodeName128 = "CHAR_CH_MAN_ADVENTURER", TypeID = RefTypeID.Pack(0, 1, 1, 1, 0, 0), Speed1 = 16, Speed2 = 50 };
        var (game, _, _, _, _) = TradeGame(() => 0);

        PlayerCharacter Make(byte byLevel, short nStr, short nInt)
        {
            PlayerCharacter pc = new(700, new InstancePC { CharID = 70, CharName16 = "Stats", CurLevel = byLevel, Strength = nStr, Intellect = nInt });
            Check(pc.Initialize(game.Map, game.ObjectIds.Allocate(), refChar, 1, 1), "initialise");
            pc.InitParams();
            return pc;
        }

        // Level 1, 20 / 20: strength × 10 is the HP, intellect × 10 the MP.
        PlayerCharacter a = Make(1, 20, 20);
        Check(a.MaxHP == 200 && a.MaxMP == 200 && a.Level == 1, $"level 1: {a.MaxHP} / {a.MaxMP}");
        Check(a.Movement.WalkSpeed == 16f && a.Movement.RunSpeed == 50f && a.Movement.Speed == 50f, "the speeds of the reference");
        Check(a.Param140 == 100f && a.GetParam(34) == 30.599998f && a.GetParam(33) == 15f, "the fixed values");

        // Level 10: × 1.02 ^ 9.
        PlayerCharacter b = Make(10, 30, 25);
        Check(b.MaxHP == 358 && b.MaxMP == 298, $"level 10: {b.MaxHP} / {b.MaxMP}");
        Check(b.GetParam(9) == 10f + 10f && b.GetParam(11) == 20f, "the level adds to 9 and 11");
        Check(b.GetParam(38) == (float)(0.032f * 100.0), "a resistance");
    }
}

// Phase 4: the stats of the worn items (RemoveParamKeeperItemEntry, RemoveItemParamEntries, SendCharStats).
internal static partial class GameServerTests
{
    public static void EquipParams()
    {
        var (game, services, _, _, _) = TradeGame(() => 0);
        // Six garment pieces (TypeID3 1: the set bonus +20 % speed, 141 = 80) and a sword.
        const int ArmorRef = 7300, BladeRef = 7310;
        for (int i = 1; i <= 6; i++)
        {
            services.RefData.AddRefObj(NoReqLevels(new RefObjItem
            {
                ID = ArmorRef + i, CodeName128 = $"ITEM_CH_M_CLOTHES_{i}", TypeID = RefTypeID.Pack(0, 0, 3, 1, 1, (byte)i), MaxStack = 1, ReqGender = 2,
                Dur = new(50, 50, 0), PD = new(10, 10, 0),
            }));
        }
        services.RefData.AddRefObj(NoReqLevels(new RefObjItem
        {
            ID = BladeRef, CodeName128 = "ITEM_CH_BLADE_TEST", TypeID = RefTypeID.Pack(0, 0, 3, 1, 6, 3), MaxStack = 1, ReqGender = 2, Range = 60,
            Dur = new(50, 50, 0), PAttackMin = new(100, 100, 0), PAttackMax = new(150, 150, 0),
        }));

        TradePlayer bare = TradeEnter(game, services, 801, "Bare", 1000f, 0);
        bare.Pc.InitParams();
        bare.Pc.Params.Set(ParamID.RunSpeed, ParamCategory.Base, 0, 50f);
        TradePlayer worn = TradeEnter(game, services, 802, "Worn", 1000f, 0,
            (1, ArmorRef + 1, 50, 0), (2, ArmorRef + 2, 50, 1), (3, ArmorRef + 3, 50, 2), (4, ArmorRef + 4, 50, 3),
            (5, ArmorRef + 5, 50, 4), (6, ArmorRef + 6, 50, 5), (7, BladeRef, 50, 6));
        PlayerCharacter pc = worn.Pc;
        pc.InitParams();
        // The test character has no speeds: a multiply on a 0 base makes the value the factor itself.
        pc.Params.Set(ParamID.RunSpeed, ParamCategory.Multiply, 0, 20f);
        Check(Math.Abs(pc.GetParam(ParamID.RunSpeed) - 1.2f) < 0.0001f, "the multiply-on-0 quirk");
        pc.Params.Set(ParamID.RunSpeed, ParamCategory.Multiply, 0, 0f);
        pc.Params.Set(ParamID.RunSpeed, ParamCategory.Base, 0, 50f);
        Check(pc.GetEquipSetType(out byte bySet) && bySet == 1, "a full garment set");
        pc.RefreshEquipParamEntries(bAvatar: false, bRemoveFirst: false, DateTime.Now);

        Check(pc.GetParam(5) - bare.Pc.GetParam(5) == 60f, $"PD +60: {pc.GetParam(5)} / {bare.Pc.GetParam(5)}");
        Check(pc.GetParam(13) - bare.Pc.GetParam(13) == 100f && pc.GetParam(14) - bare.Pc.GetParam(14) == 150f, "the attacks of the blade");
        Check(pc.GetParam(33) == 60f && pc.GetParam(141) == 80f, "the range of the blade, the set value");
        Check(Math.Abs(pc.GetParam(ParamID.RunSpeed) - bare.Pc.GetParam(ParamID.RunSpeed) * 1.2f) < 0.001f
              && pc.Movement.RunSpeed == pc.GetParam(ParamID.RunSpeed), $"the set's +20 % speed reaches the mover: {pc.GetParam(ParamID.RunSpeed)} / {bare.Pc.GetParam(ParamID.RunSpeed)} / {pc.Movement.RunSpeed}");

        // The stats to the client: no weapon skill learned, the attacks as they are.
        TradeClient(worn);
        pc.SendCharStats();
        byte[] stats = Only(TradeClient(worn), PlayerCharacter.MsgCharStats, "0x303D");
        Check(stats.Length == 36 && BitConverter.ToUInt32(stats, 0) == (uint)pc.GetParam(13) && BitConverter.ToUInt32(stats, 4) == (uint)pc.GetParam(14)
              && BitConverter.ToUInt16(stats, 16) == (ushort)pc.GetParam(5) && BitConverter.ToUInt32(stats, 24) == (uint)pc.MaxHP, "0x303D");

        // Off: the blade's modifiers leave and the bare-hand values return; one armour piece breaks the set.
        pc.RemoveItemParamEntries(pc.Inventory[6]!, bQuiet: false);
        Check(pc.GetParam(13) == bare.Pc.GetParam(13) && pc.GetParam(33) == 15f && pc.GetParam(34) == 30.599998f, "the blade off");
        InventoryItem chest = pc.Inventory.PopItem(0)!;
        pc.RemoveItemParamEntries(chest, bQuiet: false);
        Check(pc.GetParam(5) - bare.Pc.GetParam(5) == 50f && pc.GetParam(141) == 100f
              && pc.GetParam(ParamID.RunSpeed) == bare.Pc.GetParam(ParamID.RunSpeed), "one piece off: no set bonus");
    }
}
