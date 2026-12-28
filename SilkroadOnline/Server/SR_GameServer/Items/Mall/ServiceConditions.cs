using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Items.Mall;

/// <summary>
/// CServiceConditionMgr (ServiceCondition.cpp, the static object 0xD15618): the condition objects
/// by their code (SCNothing 0, SCUserLevelLimit 'USLV', SCGuildLevelLimit 'GDLV') and the checks of
/// the condition rows of the shop reference data (SC_CheckAll / SC_CheckRange /
/// SC_CheckItemConditions). A check passes with 1 and fails with 2.
/// </summary>
/// <remarks>
/// The original registers the three condition objects in a map; the port keeps the three codes in
/// a switch (the same lookup: an unknown code asserts and fails). One manager belongs to the shop
/// factory (no static singleton).
/// </remarks>
public sealed class ServiceConditions
{
    /// <summary>SC_CODE_USER_LEVEL ('USLV').</summary>
    public const uint UserLevel = 0x55534C56;
    /// <summary>SC_CODE_GUILD_LEVEL ('GDLV').</summary>
    public const uint GuildLevel = 0x47444C56;

    /// <summary>The check passes.</summary>
    public const ushort Pass = 1;
    /// <summary>The check fails.</summary>
    public const ushort Fail = 2;

    /// <summary>
    /// CServiceConditionMgr::Check (sub_61BE20): the condition object of the row's code checks the
    /// row (slot 1). An unknown code or a row its object refuses (slot 0, IsValid) asserts and fails.
    /// </summary>
    public ushort Check(uint dwCode, RefParams parameters, PlayerCharacter player)
    {
        int nParam0 = parameters.Items[0].Param;
        int nParam1 = parameters.Items[1].Param;
        switch (dwCode)
        {
            case 0:
                // SCNothing: IsValid is the shared "return 1" (0x677A00); Check (0x61BA30) returns 2.
                return Fail;
            case UserLevel:
                // SCUserLevelLimit::IsValid: Param0 <= Param1.
                if (nParam0 > nParam1)
                    return Invalid();
                return CheckUserLevel(nParam0, nParam1, player);
            case GuildLevel:
                // SCGuildLevelLimit::IsValid: Param0 <= Param1 <= 5.
                if (nParam0 > nParam1 || nParam1 > 5)
                    return Invalid();
                return CheckGuildLevel(nParam0, nParam1, player);
            default:
                Diagnostics.AssertFail("CServiceConditionMgr::Check: code " + dwCode);
                return Fail;
        }

        static ushort Invalid()
        {
            // The object's IsValid asserts, then the manager asserts too.
            Diagnostics.AssertFail("SC IsValid");
            Diagnostics.AssertFail("CServiceConditionMgr::Check: invalid row");
            return Fail;
        }
    }

    /// <summary>
    /// SCUserLevelLimit::Check: the player's level (CGObjPC::GetLevel, the record's CurLevel)
    /// within [Param0, Param1].
    /// </summary>
    private static ushort CheckUserLevel(int nMin, int nMax, PlayerCharacter player)
    {
        int nLevel = player.Record.CurLevel;
        return nLevel < nMin || nLevel > nMax ? Fail : Pass;
    }

    /// <summary>
    /// SCGuildLevelLimit::Check: the level of the player's guild within [Param0, Param1]; a player
    /// without a guild fails.
    /// </summary>
    private static ushort CheckGuildLevel(int nParam0, int nParam1, PlayerCharacter player)
    {
        if (player.Guild is not { } guild)
            return Fail;
        int nLevel = guild.LevelChecked;
        if (nLevel < nParam0 || nLevel > nParam1)
            return Fail;
        return 1;
    }

    /// <summary>
    /// SC_CheckAll (sub_61A860 / sub_61AB80): every row of the list passes (1), or 2 at the first
    /// that fails. The rows' code is their +04 (SC_CONDITION_HEAD::dwCode).
    /// </summary>
    public ushort CheckAll(IReadOnlyList<RefShopLinkedRule> rows, PlayerCharacter player)
    {
        foreach (RefShopLinkedRule row in rows)
        {
            if (Check(row.Dw04, row.Params, player) != Pass)
                return Fail;
        }
        return Pass;
    }

    /// <summary>
    /// SC_CheckItemConditions (sub_61A940 .. sub_61AAC0, the scrap item rule maps): the rows of the
    /// map under the key of the item's TypeID (the key type of the map, unsigned __int64) checked
    /// as SC_CheckRange does.
    /// </summary>
    public ushort CheckItemConditions(PlayerCharacter player, RefMultiMap<ulong, RefScrapItemRule> map, InventoryItem item)
    {
        foreach (RefScrapItemRule row in map[item.TypeID])
        {
            if (Check(row.Dw04, row.Params, player) != Pass)
                return Fail;
        }
        return Pass;
    }

    /// <summary>SC_CheckItemConditions of a shop's treat item map (m_mmapTreatItem, a DWORD key: the item's TypeID).</summary>
    public ushort CheckItemConditions(PlayerCharacter player, RefMultiMap<uint, RefTreatItemOfShop> map, InventoryItem item)
    {
        foreach (RefTreatItemOfShop row in map[item.TypeID])
        {
            if (Check(row.Dw04, row.Params, player) != Pass)
                return Fail;
        }
        return Pass;
    }
}
