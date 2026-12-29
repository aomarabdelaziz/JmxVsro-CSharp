using JmxVsro.BSLib.Util;
using JmxVsro.GameServer.World.FlagEvent;

namespace JmxVsro.GameServer.Schedules;

/// <summary>
/// CGameSJ_FlagWorldParticipation (SCHEDULE_DEF_FLAG_WORLD_PARTICIPATION): the capture the flag
/// registration. The begin message {BYTE, DWORD} carries the value of BeginParticipation; neither
/// message is checked for null in the original.
/// </summary>
public sealed class FlagWorldParticipationJob(Game game) : GameScheduleJob(game, "SCHEDULE_DEF_FLAG_WORLD_PARTICIPATION")
{
    /// <summary>+70 the kind byte.</summary>
    public byte By70 { get; private set; }
    /// <summary>+74 the value of BeginParticipation.</summary>
    public uint Dw74 { get; private set; }

    /// <inheritdoc/>
    protected override GameScheduleJob CreateCopy() => new FlagWorldParticipationJob(Game);

    /// <summary>vf05: FlagWorldManager.BeginParticipation(dw74); true.</summary>
    public override bool OnBegin()
    {
        Game.Worlds.FlagWorlds.BeginParticipation(Game, Dw74);
        LogState("Scheduleing : CGameSJ_FlagWorldParticipation is Start !");
        return true;
    }

    /// <summary>vf07: FlagWorldManager.EndParticipation.</summary>
    public override void OnEnd(DateTime32 now)
    {
        Game.Worlds.FlagWorlds.EndParticipation(Game);
        LogState("Scheduleing : CGameSJ_FlagWorldParticipation is End !");
    }

    /// <summary>vf08: {BYTE, DWORD}.</summary>
    public override void OnBeginMsg(Msg? msg)
    {
        ArgumentNullException.ThrowIfNull(msg);
        By70 = msg.ReadByte();
        Dw74 = msg.ReadUInt32();
    }

    /// <summary>vf10: {BYTE}.</summary>
    public override void OnEndMsg(Msg? msg)
    {
        ArgumentNullException.ThrowIfNull(msg);
        By70 = msg.ReadByte();
    }
}

/// <summary>CGameSJ_FlagWorld (SCHEDULE_DEF_FLAG_WORLD): the capture the flag match.</summary>
public sealed class FlagWorldJob(Game game) : GameScheduleJob(game, "SCHEDULE_DEF_FLAG_WORLD")
{
    /// <summary>+70 the kind byte.</summary>
    public byte By70 { get; private set; }

    /// <inheritdoc/>
    protected override GameScheduleJob CreateCopy() => new FlagWorldJob(Game);

    /// <summary>vf05: 0x34B1 {13} to every game world; true.</summary>
    public override bool OnBegin()
    {
        FlagWorldManager.SendKindToWorlds(Game, 13);
        LogState("Scheduleing : CGameSJ_FlagWorld is Start !");
        return true;
    }

    /// <summary>vf07: FlagWorldManager.FinishFlagWorld.</summary>
    public override void OnEnd(DateTime32 now)
    {
        Game.Worlds.FlagWorlds.FinishFlagWorld(Game);
        LogState("Scheduleing : CGameSJ_FlagWorld is End !");
    }

    /// <summary>vf08 (and slot 10): {BYTE}; without a message the "Msg is NULL - Update" log (0x1000000).</summary>
    public override void OnBeginMsg(Msg? msg)
    {
        if (msg == null)
        {
            LogNoMsg(0x1000000, "Update");
            return;
        }
        By70 = msg.ReadByte();
    }

    /// <summary>0x678FC0: the same code as slot 8.</summary>
    public override void OnEndMsg(Msg? msg) => OnBeginMsg(msg);

    /// <summary>vf09: {BYTE}; 14 sends 0x34B1 {14} to every game world. Without a message the "Msg is NULL - Update" log (0x1000000).</summary>
    public override void OnUpdateMsg(Msg? msg)
    {
        if (msg == null)
        {
            LogNoMsg(0x1000000, "Update");
            return;
        }
        By70 = msg.ReadByte();
        if (By70 == 14)
            FlagWorldManager.SendKindToWorlds(Game, 14);
    }
}
