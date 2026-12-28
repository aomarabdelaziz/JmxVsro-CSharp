namespace JmxVsro.GameServer.Objects;

// The relations notice of a player's changed skills (GObjPC_MsgHandler.cpp: OnMasteryReq).
public sealed partial class PlayerCharacter
{
    /// <summary>NOTIFY_SKILLS: the relations flag of changed skills or masteries.</summary>
    public const uint NotifySkills = 0x20;

    /// <summary>CGObjPC::NotifyRelations (slot 323) with <see cref="NotifySkills"/>: a mastery went up.</summary>
    internal void NotifySkillsChanged() => NotifyRelations(NotifySkills);
}
