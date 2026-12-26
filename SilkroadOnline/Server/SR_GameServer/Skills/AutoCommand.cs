namespace JmxVsro.GameServer.Skills;

/// <summary>The kinds of an automatic command (sAutoCommand +5, a BYTE of the 0x7074 request).</summary>
public static class AutoCommandType
{
    /// <summary>AUTO_CMD_ATTACK: the basic attack of the weapon.</summary>
    public const byte Attack = 1;
    /// <summary>AUTO_CMD_PICKUP: an item on the ground.</summary>
    public const byte Pickup = 2;
    /// <summary>AUTO_CMD_TRACE: follow a player.</summary>
    public const byte Trace = 3;
    /// <summary>AUTO_CMD_SKILL: a skill of the character.</summary>
    public const byte Skill = 4;
    /// <summary>AUTO_CMD_CANCEL_BUFF: ends a buff of the character.</summary>
    public const byte CancelBuff = 5;
}

/// <summary>The states of an automatic command (sAutoCommand +0x1C).</summary>
public static class AutoCommandState
{
    /// <summary>AUTO_CMD_STATE_INIT: the handler resolves the ranges and the target.</summary>
    public const int Init = 0;
    /// <summary>AUTO_CMD_STATE_APPROACH: the navigator walks into range.</summary>
    public const int Approach = 1;
    /// <summary>AUTO_CMD_STATE_EXECUTE: the cast is pushed to the command source.</summary>
    public const int Execute = 2;
    /// <summary>AUTO_CMD_STATE_WAIT: waiting for the cast (and its chain) to end.</summary>
    public const int Wait = 3;
    /// <summary>AUTO_CMD_STATE_NEW: queued, not started.</summary>
    public const int New = 5;
}

/// <summary>
/// sAutoCommand (GCharAutoCommandActor.h, 0x34 bytes): one queued automatic command. The original's
/// pool (g_AutoCommandPool) is the garbage collector here.
/// </summary>
public sealed class AutoCommand
{
    /// <summary>+05 the kind (<see cref="AutoCommandType"/>).</summary>
    public byte Type;
    /// <summary>+08 the skill of a skill or buff-cancel command.</summary>
    public SkillData? Skill;
    /// <summary>+0C the action ID of a buff to cancel (read when the skill has 'lnks').</summary>
    public uint BuffArg;
    /// <summary>+10 the tick of the last state change.</summary>
    public uint StateTime;
    /// <summary>+14 the minimum range.</summary>
    public float MinRange;
    /// <summary>+18 the maximum range.</summary>
    public float MaxRange;
    /// <summary>+1C the state (<see cref="AutoCommandState"/>).</summary>
    public int State;
    /// <summary>+20 the skill whose chain is running.</summary>
    public SkillData? ChainSkill;
    /// <summary>+24 the time left of the chain step.</summary>
    public uint ChainWait;
    /// <summary>+28 500 after a reset.</summary>
    public uint ChainTime = 500;
    /// <summary>+2C the time the chain steps took past <see cref="ChainTime"/>.</summary>
    public uint ChainExtra;
    /// <summary>+30 the skill target block.</summary>
    public SkillTargetBlock? Target;

    /// <summary>sAutoCommand::SetState: the state and the tick of its change.</summary>
    public void SetState(int nState, uint dwNow)
    {
        State = nState;
        StateTime = dwNow;
    }
}
