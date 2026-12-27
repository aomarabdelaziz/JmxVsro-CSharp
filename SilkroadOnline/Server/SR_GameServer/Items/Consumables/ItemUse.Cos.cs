using JmxVsro.BSNet;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Items.Consumables;

// The use of a COS summoner (GItemCOSSummoner.cpp: DoJob vf306, UseSummonOrScroll vf307).
public static partial class ItemUse
{
    /// <summary>The code name of a summon item without a COS (s_szNoCodeName).</summary>
    public const string NoCosCodeName = "xxx";

    private static int s_nSummonQueryBlockNoted;

    /// <summary>
    /// CGItemCOSSummoner::DoJob (vf306, 0x493070): the count becomes 1; for a summoner of TypeID3 1
    /// the summon (<see cref="UseCosSummoner"/>), otherwise asserted (0x183E).
    /// </summary>
    public static ushort DoCosSummonerJob(Game game, PlayerCharacter player, CosSummonerItem item, Msg msg, ref int nCount)
    {
        nCount = 1;
        if (((item.TypeID >> 7) & 0xF) != 1)
        {
            Diagnostics.AssertFail("CGItemCOSSummoner::DoJob: TypeID3");
            return UseItemResult.CantUse;
        }
        return UseCosSummoner(game, player, item);
    }

    /// <summary>
    /// CGItemCOSSummoner::UseSummonOrScroll (vf307, 0x493100): the checks of the summon and the
    /// summon by the owner: a teleporting player (0x1869), motion 4 / 0x0F / 0x11 or casting or the
    /// protection wall (5), the state byte 0x0D (0x1878); a summoner of TypeID4 other than 1 / 2
    /// asserts (2); with the state byte 0x13 a vehicle answers 0x18AD (another keeps 0x183E); below
    /// level 5 0x186C. An item without a COS summons a new one of the code name of its first
    /// parameter (5 for none or "xxx", asserted when the reference is missing; 0x18A5 below its
    /// level; <see cref="PlayerCharacter.CanSummonCos"/>, <see cref="PlayerCharacter.SummonNewCos"/>);
    /// one with a COS needs it alive (0x18A4), its level (0x18A5) and, rented (TypeID4 2), rent time
    /// left (0x18A4); then <see cref="PlayerCharacter.SummonCos"/> (1).
    /// </summary>
    /// <remarks>
    /// Not ported yet: the query block 0x10000 (CGObj::QB_IsBlocked, 0x185F): noted once, it passes.
    /// The tactics pool check the rewrite added before the summon is not needed: the port makes a
    /// tactics per object.
    /// </remarks>
    public static ushort UseCosSummoner(Game game, PlayerCharacter player, CosSummonerItem item)
    {
        Objects.Cos.CosObject.NoteNotPortedOnce(ref s_nSummonQueryBlockNoted, "the query block of a COS summon (QB_IsBlocked 0x10000, 0x185F)");
        if (player.TeleportState == 1)
            return 0x1869;
        if (player.MotionState == 4)
            return 5;
        if (player.State0D != 0)
            return 0x1878;
        if (player.MotionState is 0x11 or 0x0F)
            return 5;
        if (player.IsCasting || player.SkillBlock.ShieldBuff != null)
            return 5;
        int nTypeID4 = item.TypeID >> 11;
        if ((uint)(nTypeID4 - 1) > 1)
        {
            Diagnostics.AssertFail("CGItemCOSSummoner::UseSummonOrScroll: TypeID4");
            return UseItemResult.Failed;
        }
        if (player.State13 != 0)
            return (nTypeID4 & 0x1F) == 1 ? (ushort)0x18AD : UseItemResult.CantUse;

        byte byLevel = player.Level;
        if (byLevel < 5)
            return 0x186C;

        if (item.Record.Data == 0)
        {
            string code = item.RefItem?.Params[0].Desc ?? string.Empty;
            if (code.Length == 0)
            {
                Diagnostics.AssertFail("CGItemCOSSummoner::UseSummonOrScroll: no code name");
                return 5;
            }
            if (string.Equals(code, NoCosCodeName, StringComparison.OrdinalIgnoreCase))
                return 5;
            if (game.Services.RefData.FindRefObjByCodeName(code) is not RefObjChar refCos)
            {
                Diagnostics.AssertFail("CGItemCOSSummoner::UseSummonOrScroll: no reference " + code);
                return 5;
            }
            if (byLevel < refCos.Lvl)
                return 0x18A5;
            ushort wResult = player.CanSummonCos(game, refCos);
            if (wResult != 1)
                return wResult;
            return player.SummonNewCos(game, refCos, item, out wResult) ? (ushort)1 : wResult;
        }

        if (item.Cos is not { } data)
            return 5;
        if ((data.Record.State & 1) == 0)
            return 0x18A4;
        if (byLevel < data.Record.Lvl)
            return 0x18A5;
        if ((item.TypeID & 0xF800) == 0x1000 && CosSummonerItem.RemainingRentSeconds(data.Record, game.LocalNow()) <= 0)
            return 0x18A4;
        if (data.Record.RefObj is not RefObjChar refChar)
            return 5;
        ushort wCan = player.CanSummonCos(game, refChar);
        if (wCan != 1)
            return wCan;
        player.SummonCos(game, data, item, out _);
        return 1;
    }
}
