namespace JmxVsro.GameServer.Ai.Tactics;

/// <summary>
/// The custom states of some reference tactics (CAIStateManager, AIStateManager.cpp; g_AIStateManager):
/// the tactics of g_aAICustomStateRow (0xC66BD8) replace their SPAWN state with
/// CAISTATE_CUSTOM_SPAWN_SUMMON_SHYTAN (it waits for the AI's activation) while they run.
/// </summary>
/// <remarks>
/// The allocators of the original (CAIStateAllocator, one per custom state, "Customize
/// AIStateAllocator is not exist!!! STATEID[%d]" / "Oops!!! Allocator is not exist!! FreeItem
/// Failed!! STATEID[%d]" when missing) are not needed: the one custom state is made directly, so
/// neither log can happen.
/// </remarks>
public sealed class AiStateManager
{
    // g_aAICustomStateRow: the tactics whose SPAWN is the custom state (17).
    private static readonly HashSet<uint> s_shytanTactics =
    [
        241, 2550, 2710, 2660, 2740, 2750, 2760, 2770, 2780, 2790, 2800, 2810, 2820, 2830, 2840,
        2850, 2860, 2872, 2880, 2890, 2910, 2912, 2914, 2916, 2918, 2920, 2922, 2924, 2927, 2928,
    ];

    /// <summary>CAIStateManager::FindCustomStates: the tactics has custom states.</summary>
    public static bool HasCustomStates(uint dwTacticsID) => s_shytanTactics.Contains(dwTacticsID);

    /// <summary>
    /// CAIStateManager::InstallCustomStates: the SPAWN state of a tactics of the table is saved and
    /// replaced by the custom state.
    /// </summary>
    public void InstallCustomStates(AiTactics tactics, AiState[] states, AiState?[] saved)
    {
        if (tactics.Ref == null || !HasCustomStates(tactics.Ref.TacticsID))
            return;
        saved[AiStateID.Spawn] = states[AiStateID.Spawn];
        states[AiStateID.Spawn] = new AiStateCustomSpawnSummonShytan(tactics);
    }

    /// <summary>CAIStateManager::RestoreStates: the saved states come back.</summary>
    public void RestoreStates(AiTactics tactics, AiState[] states, AiState?[] saved)
    {
        if (tactics.Ref == null || !HasCustomStates(tactics.Ref.TacticsID))
            return;
        for (int i = 0; i < AiStateID.Count; ++i)
        {
            if (saved[i] is not { } state)
                continue;
            states[i] = state;
            saved[i] = null;
        }
    }
}
