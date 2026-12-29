using JmxVsro.GameServer.Quests.Events;

namespace JmxVsro.GameServer.Quests.Content.Events;

/// <summary>
/// CQEV_GUILD_SUPPORT (QEV_WINTER_EVENT_2009.h, C140 porter; vftable 0xB2AAD4, code in
/// QEV_WINTER_EVENT_2009.cpp; object g_QEV_GUILD_SUPPORT 0xD23720, dynamic initializer sub_872B30): the
/// summon event 11000, the guild support scroll ITEM_ETC_E060526_SUMMON_PARTY_SCROLL_A. A
/// CSummonScrollEvent with slot 21 of its own.
/// </summary>
public sealed class QEV_GUILD_SUPPORT() : SummonScrollEvent("QEV_GUILD_SUPPORT")
{
    /// <summary>
    /// vf21 (0x872BA0): the ID 11000, thirteen pay items with their ratios (the ratio of index 13,
    /// past the thirteen counted, is set too), the scroll as the drop item registered (slot 25). 1
    /// when it was registered. The stores in the binary's order.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        Ratios[0] = 42.0f;
        PayItemCount = 13;
        RatioCount = 13;
        Ratios[1] = 13.0f;
        Ratios[2] = 7.0f;
        ID = EventGuildSupport;
        Ratios[3] = 7.5f;
        PayItems[0] = "ITEM_ETC_GOLD_03";
        Ratios[4] = 7.5f;
        PayItems[1] = "ITEM_ETC_SCROLL_RETURN_01";
        Ratios[5] = 7.5f;
        PayItems[2] = "ITEM_ETC_SCROLL_RETURN_02";
        Ratios[6] = 7.5f;
        PayItems[3] = "ITEM_ETC_E051123_EVATION_SCROLL";
        PayItems[4] = "ITEM_ETC_E051123_HIT_SCROLL";
        Ratios[7] = 0.2f;
        PayItems[5] = "ITEM_ETC_E051123_SPEED_UP_SCROLL";
        PayItems[6] = "ITEM_ETC_E051123_AGILITY_SCROLL";
        Ratios[8] = 0.80000001f;
        PayItems[7] = "ITEM_ETC_ARCHEMY_REINFORCE_RECIPE_WEAPON_B";
        PayItems[8] = "ITEM_ETC_ARCHEMY_REINFORCE_RECIPE_ARMOR_B";
        Ratios[9] = 1.0f;
        PayItems[9] = "ITEM_ETC_ARCHEMY_REINFORCE_RECIPE_SHIELD_B";
        Ratios[10] = 1.0f;
        PayItems[10] = "ITEM_ETC_ARCHEMY_REINFORCE_RECIPE_ACCESSARY_B";
        PayItems[11] = "ITEM_ETC_E051123_HP500_SCROLL";
        Ratios[11] = 2.5f;
        PayItems[12] = "ITEM_ETC_E051123_MP500_SCROLL";
        Ratios[12] = 2.5f;
        DropItemCount = 1;
        DropItems[0] = "ITEM_ETC_E060526_SUMMON_PARTY_SCROLL_A";
        Ratios[13] = 1.0f;
        return RegisterAtItem(game, "ITEM_ETC_E060526_SUMMON_PARTY_SCROLL_A") != 0 ? 1 : 0;
    }
}
