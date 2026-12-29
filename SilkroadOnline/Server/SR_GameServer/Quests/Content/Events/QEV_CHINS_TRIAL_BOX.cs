using JmxVsro.GameServer.Quests.Content.Shapes;

namespace JmxVsro.GameServer.Quests.Content.Events;

/// <summary>
/// CQEV_CHINS_TRIAL_BOX (QEV_CHINS_TRIAL_BOX.h / .cpp; ID 10142; object g_QEV_CHINS_TRIAL_BOX, dynamic initializer sub_913C50, template Q010): the treasure box NPC_TQ_TREASUREBOX2 of the
/// tomb of Qin-Shi, opened with ITEM_ETC_TREASUREBOX_KEY_TRIAL. Slots 21 (vf21 0x913CC0) / 25 (vf25 0x9141E0) are the template
/// CQEVChinsBoxT (<see cref="QEVChinsBox"/>) with the constants below; 30 / 36 / 38 the folded
/// CQEVChinsBox ones.
/// </summary>
public sealed class QEV_CHINS_TRIAL_BOX() : QEVChinsBox("QEV_CHINS_TRIAL_BOX")
{
    private static readonly ChinsBoxConfig s_config = new(10142, "SN_QET_TQ_TREASUREBOX2", "NPC_TQ_TREASUREBOX2", "ITEM_ETC_TREASUREBOX_KEY_TRIAL", 0.25f, "SN_NPC_TQ_TREASUREBOX2_QS",
        [8.8849f, 30.0f, 30.0f, 20.0f, 10.0f, 0.85f, 0.17f, 0.0944f, 0.0007f]);

    private static readonly ChinsBoxReward s_reward = new(20.0f, 76000, 10, "ITEM_ETC_HP_SPOTION_01", "ITEM_ETC_ARCHEMY_REINFORCE_RECIPE_ACCESSARY_B",
        [new(false, 5, 0), new(true, 2, 0), new(false, 3, 1), new(true, 3, 1)]);

    /// <inheritdoc/>
    protected override ChinsBoxConfig Config => s_config;

    /// <inheritdoc/>
    protected override ChinsBoxReward RewardTable => s_reward;
}
