using JmxVsro.GameServer.Quests.Content.Shapes;

namespace JmxVsro.GameServer.Quests.Content.Events;

/// <summary>
/// CQEV_CHINS_CHALLENGE_BOX (QEV_CHINS_HERO_BOX.h / .cpp, C136; ID 10143, vftable 0xB3E7A4; object g_QEV_CHINS_CHALLENGE_BOX 0xD66340, dynamic initializer sub_914550, template Q010): the treasure box NPC_TQ_TREASUREBOX3 of the
/// tomb of Qin-Shi, opened with ITEM_ETC_TREASUREBOX_KEY_CHALLENGE. Slots 21 (vf21 0x9145C0) / 25 (vf25 0x914B70) are the template
/// CQEVChinsBoxT (<see cref="QEVChinsBox"/>) with the constants below; 30 / 36 / 38 the folded
/// CQEVChinsBox ones. Its reward 1 is one guard (sub_9146E0).
/// </summary>
public sealed class QEV_CHINS_CHALLENGE_BOX() : QEVChinsBox("QEV_CHINS_CHALLENGE_BOX")
{
    private static readonly ChinsBoxConfig s_config = new(10143, "SN_QET_TQ_TREASUREBOX3", "NPC_TQ_TREASUREBOX3", "ITEM_ETC_TREASUREBOX_KEY_CHALLENGE", 0.16666667f, "SN_NPC_TQ_TREASUREBOX3_QS",
        [8.6398001f, 30.0f, 30.0f, 20.0f, 10.0f, 1.02f, 0.21250001f, 0.1275f, 0.00019999999f]);

    private static readonly ChinsBoxReward s_reward = new(30.0f, 110000, 10, "ITEM_ETC_MP_SPOTION_01", "ITEM_ETC_ARCHEMY_REINFORCE_RECIPE_ARMOR_B",
        [new(false, 6, 0), new(true, 3, 0), new(false, 0, 2), new(true, 0, 2)]);

    /// <inheritdoc/>
    protected override ChinsBoxConfig Config => s_config;

    /// <inheritdoc/>
    protected override ChinsBoxReward RewardTable => s_reward;

    /// <summary>Reward 1: sub_9146E0 (CQEV_CHINS_CHALLENGE_BOX::SpawnRewardGuards): one MOB_TQ_TREASURE_GUARD.</summary>
    protected override int SpawnRewardGuards(Game game, Objects.PlayerCharacter pc) =>
        SpawnGuards(game, pc, "MOB_TQ_TREASURE_GUARD", 1);
}
