using JmxVsro.GameServer.Quests.Content.Shapes;

namespace JmxVsro.GameServer.Quests.Content.Events;

/// <summary>
/// CQEV_CHINS_COURAGE_BOX (QEV_CHINS_COURAGE_BOX.h / .cpp; ID 10141, vftable 0xB3E624; object g_QEV_CHINS_COURAGE_BOX 0xD65170, dynamic initializer sub_913610, template Q010): the treasure box NPC_TQ_TREASUREBOX1 of the
/// tomb of Qin-Shi, opened with ITEM_ETC_TREASUREBOX_KEY_COURAGE. Slots 21 (vf21 0x913680) / 25 (vf25 0x9139A0) are the template
/// CQEVChinsBoxT (<see cref="QEVChinsBox"/>) with the constants below; 30 / 36 / 38 the folded
/// CQEVChinsBox ones.
/// </summary>
public sealed class QEV_CHINS_COURAGE_BOX() : QEVChinsBox("QEV_CHINS_COURAGE_BOX")
{
    private static readonly ChinsBoxConfig s_config = new(10141, "SN_QET_TQ_TREASUREBOX1", "NPC_TQ_TREASUREBOX1", "ITEM_ETC_TREASUREBOX_KEY_COURAGE", 0.5f, "SN_NPC_TQ_TREASUREBOX1_QS",
        [9.2818f, 30.0f, 30.0f, 20.0f, 10.0f, 0.5666f, 0.0944f, 0.0566f, 0.0006f]);

    private static readonly ChinsBoxReward s_reward = new(10.0f, 38000, 50, "ITEM_ETC_ALL_POTION_05", "ITEM_ETC_ARCHEMY_REINFORCE_RECIPE_SHIELD_B",
        [new(false, 4, 0), new(true, 1, 0), new(false, 0, 1), new(true, 0, 1)]);

    /// <inheritdoc/>
    protected override ChinsBoxConfig Config => s_config;

    /// <inheritdoc/>
    protected override ChinsBoxReward RewardTable => s_reward;
}
