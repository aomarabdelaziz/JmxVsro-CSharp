using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;

namespace JmxVsro.GameServer.Skills;

// The Hwan points of a player's killing hit (ZoeZoeRnd.cpp:4026, ApplyHitResult).
public sealed partial class SkillEngine
{
    /// <summary>
    /// The Hwan points of a kill (ZoeZoeRnd.cpp:4026): with the chance of CFormulae::CalcLevelWeight
    /// (target, killer; rand() % 10000) the points of its kind go to the party of a party monster
    /// whose party shares the experience (<see cref="Social.Parties.Party.GiveHwanPoints"/>),
    /// otherwise to the killer (AddHwanCount with the target's ID).
    /// </summary>
    private void GiveKillHwanPoints(PlayerCharacter killer, CharacterObject target, uint dwTargetID)
    {
        ushort wChance = _game.Formulae.CalcLevelWeight(target, killer, out uint dwCount);
        if (Random.Shared.Next(0x8000) % 10000 >= wChance)
            return;
        if (target is MonsterObject { IsPartyMonster: true } && killer.Party is { } party
            && (party.Type & Social.Parties.Party.TypeShareExp) != 0)
            party.GiveHwanPoints(target, dwCount);
        else
            killer.AddHwanCount(unchecked((int)dwCount), unchecked((int)dwTargetID));
    }
}
