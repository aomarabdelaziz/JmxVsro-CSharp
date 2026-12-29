using JmxVsro.GameServer.Quests.Content.Shapes;

namespace JmxVsro.GameServer.Quests.Content.Events;

/// <summary>
/// CQEV_CHINS_HERO_BOX (QEV_CHINS_HERO_BOX.h / .cpp, C140 porter; ID 10144, vftable 0xB3E864; object g_QEV_CHINS_HERO_BOX 0xD66C28, dynamic initializer sub_914E20, template Q010): the treasure box NPC_TQ_TREASUREBOX4 of the
/// tomb of Qin-Shi, opened with ITEM_ETC_TREASUREBOX_KEY_HERO. Slots 21 (vf21 0x914E90) / 25 (vf25 0x9151C0) are the template
/// CQEVChinsBoxT (<see cref="QEVChinsBox"/>) with the constants below; 30 / 36 / 38 the folded
/// CQEVChinsBox ones. Its reward 1 is the CHALLENGE box's one guard (sub_9146E0); slot 21 (vf21 0x914E90) stores the same values in another order.
/// </summary>
public sealed class QEV_CHINS_HERO_BOX() : QEVChinsBox("QEV_CHINS_HERO_BOX")
{
    private static readonly ChinsBoxConfig s_config = new(10144, "SN_QET_TQ_TREASUREBOX4", "NPC_TQ_TREASUREBOX4", "ITEM_ETC_TREASUREBOX_KEY_HERO", 0.025f, "SN_NPC_TQ_TREASUREBOX4_QS",
        [2.2042f, 5.0f, 42.5f, 20.0f, 23.0f, 5.6666f, 1.0625f, 0.5666f, 0.0001f]);

    private static readonly ChinsBoxReward s_reward = new(40.0f, 400000, 50, "ITEM_ETC_ALL_SPOTION_01", "ITEM_ETC_ARCHEMY_REINFORCE_RECIPE_WEAPON_B",
        [new(false, 7, 0), new(true, 4, 0), new(false, 0, 3), new(true, 0, 3)]);

    /// <inheritdoc/>
    protected override ChinsBoxConfig Config => s_config;

    /// <inheritdoc/>
    protected override ChinsBoxReward RewardTable => s_reward;

    /// <summary>Reward 1: sub_9146E0 (CQEV_CHINS_CHALLENGE_BOX::SpawnRewardGuards): one MOB_TQ_TREASURE_GUARD.</summary>
    protected override int SpawnRewardGuards(Game game, Objects.PlayerCharacter pc) =>
        SpawnGuards(game, pc, "MOB_TQ_TREASURE_GUARD", 1);
}
