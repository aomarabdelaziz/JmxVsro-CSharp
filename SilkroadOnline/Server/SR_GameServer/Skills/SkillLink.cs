using JmxVsro.GameServer.Objects.Relations;

namespace JmxVsro.GameServer.Skills;

/// <summary>
/// A link between two characters (Skill::sLinkSkillData, sTargetHitResult.h, 0x50 bytes): the
/// caster keeps a link action ('lnks') whose block the partner's buff shares; 0xB0BE tells the
/// caster's player about it (<see cref="SkillEngine.SendLinkData"/>).
/// </summary>
/// <remarks>
/// The block belongs to the caster's link action (sSkillActorData::ReleaseBlocks gives it back only
/// with the holder 1); the partner's buff holds the same object. +40 .. +4C are never used.
/// </remarks>
public sealed class SkillLink
{
    /// <summary>+08 the last 'puls' tick of an attack link.</summary>
    public uint LastPulse;
    /// <summary>+0C the game ID of the caster (0 once the holder's side saw it gone).</summary>
    public uint CasterID;
    /// <summary>+10 the game ID of the partner (the third DWORD of 0xB0BE; 0 once it is gone).</summary>
    public uint PartnerID;
    /// <summary>+14 the action ID of the link (the second DWORD of 0xB0BE).</summary>
    public uint LinkActionID;
    /// <summary>+18 the action ID of the partner's buff (0 for a summoned NPC).</summary>
    public uint BuffActionID;
    /// <summary>+1C the string of 0xB0BE (the partner's name, the skill's name, or empty).</summary>
    public string Name = string.Empty;
    /// <summary>+38 the relation of a 'hntp' link (CGObjRelationMgr::NewRelation; released by Finish).</summary>
    public ObjectRelation? Relation;
    /// <summary>+3C the shares of 'lkdr' so far ('lkdr' [2] ends the link).</summary>
    public uint ShareCount;
}

/// <summary>
/// A parasite buff (Skill::sParasiteData, sTargetHitResult.h, 0x20 bytes): an 'efr2' buff of its
/// owner that spreads to the party members in range (a helping skill) or attacks the area around
/// the owner (a hurting one). The owner's buff and every holder's share the block.
/// </summary>
public sealed class SkillParasite
{
    /// <summary>+08 the range: 'efr2' [2] plus the 'GET_MUER' / 'GET_DSER' values of the owner.</summary>
    public uint Range;
    /// <summary>+0C the last 'puls' tick.</summary>
    public uint LastPulse;
    /// <summary>+10 the game ID of the owner.</summary>
    public uint OwnerID;
    /// <summary>+14 the game IDs of the holders (a std::set: in ID order).</summary>
    public SortedSet<uint> Holders { get; } = [];
}
