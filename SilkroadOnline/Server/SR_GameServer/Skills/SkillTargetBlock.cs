using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;

namespace JmxVsro.GameServer.Skills;

/// <summary>The flags of a target block (sSkillPreEngageData +0C byFlag).</summary>
public static class SkillTargetFlags
{
    /// <summary>The block has targets (one in a request).</summary>
    public const byte Target = 0x01;
    /// <summary>The block has a position.</summary>
    public const byte Position = 0x02;
    /// <summary>The caster was in body mode 6 when the command was queued (the auto command actor).</summary>
    public const byte BodyMode6 = 0x10;
    /// <summary>The value the abnormal-state test lets through (CheckSkillPreEngageCondition_2).</summary>
    public const byte NoStateCheck = 0x20;
    /// <summary>'fitp': the target became a place (PreEngage) and the cast start sends the angle.</summary>
    public const byte Placed = 0x40;
}

/// <summary>One target of a block (SKILLOBJ_TARGET, 8 bytes).</summary>
public struct SkillTarget
{
    /// <summary>+00 the game ID.</summary>
    public uint GameID;
    /// <summary>+04 (0 when read).</summary>
    public byte By04;
    /// <summary>+05 (100 when read).</summary>
    public byte By05;

    /// <summary>A target as Read / Init make it: by04 0, by05 100.</summary>
    public static SkillTarget Of(uint dwGameID) => new() { GameID = dwGameID, By04 = 0, By05 = 100 };
}

/// <summary>One target position of a block (SKILL_TARGET_POS): the region and the integer position.</summary>
public struct SkillTargetPos
{
    /// <summary>The region.</summary>
    public ushort RegionID;
    /// <summary>The position (the 12 bytes of the message).</summary>
    public int X, Y, Z;
}

/// <summary>
/// The targets of a cast (Skill::sSkillPreEngageData, sTargetHitResult.cpp; 0x5C bytes): the skill,
/// the flags, the target IDs, the targets and the positions. A request (0x7070 / 0x7074) fills it,
/// the auto command actor and the skill block keep it with their command / action.
/// </summary>
/// <remarks>
/// The original's unions are kept apart: the position floats (+18 .. +20), the buff duration and
/// 'msch' value of the same bytes, and the 'fitp' place of +24.
/// </remarks>
public sealed class SkillTargetBlock
{
    /// <summary>+08 the skill.</summary>
    public uint SkillID;
    /// <summary>+0C <see cref="SkillTargetFlags"/>.</summary>
    public byte Flag;
    /// <summary>+10 the target the command walks to (the first one read).</summary>
    public uint TargetID;
    /// <summary>+14 the first target that is a character (Read: the one read).</summary>
    public uint MainTargetID;
    /// <summary>+18 the time of a buff (ms; the skill keeper's).</summary>
    public uint Duration;
    /// <summary>+20 'msch' 1: the reference object to turn into; 2: the game ID of the target.</summary>
    public uint MschValue;
    /// <summary>+24 the place of the first target when the skill has 'fitp' (PreEngage).</summary>
    public NavPlace Place;
    /// <summary>+3C the targets.</summary>
    public List<SkillTarget> Targets { get; } = [];
    /// <summary>+4C the positions.</summary>
    public List<SkillTargetPos> Positions { get; } = [];
    /// <summary>
    /// +1C pTrigger: the listener of the action (CTJ_SkillKeeper's trigger), told 0 when the buff
    /// starts (SkillActionHandler_Kind3, stage 2) and 1 when it ends; null for none.
    /// </summary>
    public Action<int, SkillAction>? Trigger;

    /// <summary>
    /// sub_5AA480 (Read): without <paramref name="bFromRequest"/> the skill ID, then the flags; the
    /// target IDs cleared; flag 1: the targets become the one read (by04 0, by05 100), which is also
    /// the target ID and the main target; flag 2: the positions become the one read (region, x, y, z).
    /// </summary>
    public void Read(Msg msg, bool bFromRequest)
    {
        if (!bFromRequest)
            SkillID = msg.ReadUInt32();
        Flag = msg.ReadByte();
        MainTargetID = 0;
        TargetID = 0;
        if ((Flag & SkillTargetFlags.Target) != 0)
        {
            Targets.Clear();
            uint dwGameID = msg.ReadUInt32();
            Targets.Add(SkillTarget.Of(dwGameID));
            TargetID = dwGameID;
            MainTargetID = dwGameID;
        }
        if ((Flag & SkillTargetFlags.Position) != 0)
        {
            Positions.Clear();
            SkillTargetPos pos = new() { RegionID = msg.ReadUInt16() };
            pos.X = msg.ReadInt32();
            pos.Y = msg.ReadInt32();
            pos.Z = msg.ReadInt32();
            Positions.Add(pos);
        }
    }

    /// <summary>
    /// sub_5AA630 (Write): the skill ID, the flags; with flag 1 the first target's game ID, with
    /// flag 2 the first position (region, x, y, z). An empty list writes nothing for its flag.
    /// </summary>
    public void Write(Msg msg)
    {
        msg.WriteUInt32(SkillID).WriteByte(Flag);
        if ((Flag & SkillTargetFlags.Target) != 0 && Targets.Count != 0)
            msg.WriteUInt32(Targets[0].GameID);
        if ((Flag & SkillTargetFlags.Position) != 0 && Positions.Count != 0)
        {
            SkillTargetPos pos = Positions[0];
            msg.WriteUInt16(pos.RegionID).WriteInt32(pos.X).WriteInt32(pos.Y).WriteInt32(pos.Z);
        }
    }

    /// <summary>
    /// sub_5AA600 (Init): with flag 1 and a target the target is appended; then the skill ID and the
    /// flag.
    /// </summary>
    public void Init(uint dwSkillID, uint dwTargetID, byte byFlag)
    {
        if (byFlag == SkillTargetFlags.Target && dwTargetID != 0)
            Targets.Add(SkillTarget.Of(dwTargetID));
        SkillID = dwSkillID;
        Flag = byFlag;
    }
}
