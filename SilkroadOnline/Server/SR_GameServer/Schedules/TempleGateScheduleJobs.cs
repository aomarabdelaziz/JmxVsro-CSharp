using JmxVsro.BSLib.Util;
using JmxVsro.GameServer.World;

namespace JmxVsro.GameServer.Schedules;

/// <summary>
/// The base of the Egyptian temple jobs (GameSJ_TempleOfSelkisAndNeithGate.cpp,
/// GameSJ_TempleOfAnubisAndIsisGate.cpp, GameSJ_TempleOfHaroerisGate.cpp). Update kind 1 passes the
/// temple countdown to the players of INS_TEMPLE_DEFAULT (layer 1); kind 2 opens the gates; the end
/// closes the public instances.
/// </summary>
public abstract class TempleGateScheduleJob(Game game, string define, string className) : GameScheduleJob(game, define)
{
    /// <summary>TEMPLE_WORLD_NOTIFY_KIND: the countdown notice to the template world.</summary>
    public const ushort NoticeCountdown = 0x0C17;
    /// <summary>The temple closed notice (Anubis and Haroeris).</summary>
    public const ushort NoticeClosed = 0x0C19;
    /// <summary>The template world of the temples.</summary>
    public const string TemplateWorld = "INS_TEMPLE_DEFAULT";

    /// <summary>+70 the update kind.</summary>
    protected byte By70;
    /// <summary>+71 the first notice byte (update kind 1 / the end message).</summary>
    protected byte By71;
    /// <summary>+72 the second notice byte of update kind 1.</summary>
    protected byte By72;
    /// <summary>+73 the gate kind (1 trader / thief, 2 hunter, 3 everybody).</summary>
    protected byte By73;

    /// <summary>vf01: the info and the update bytes 0.</summary>
    public override bool SetScheduleInfo(BSLib.NewSchedule.ScheduleInfo info)
    {
        base.SetScheduleInfo(info);
        By70 = 0;
        By71 = 0;
        By72 = 0;
        return true;
    }

    /// <summary>vf05: the start line and the schedule log; true.</summary>
    public override bool OnBegin()
    {
        LogState($"Scheduleing : {className} is Start !");
        return true;
    }

    /// <summary>vf07: the gates close, then the end line and the schedule log.</summary>
    public override void OnEnd(DateTime32 now)
    {
        CloseGates();
        LogState($"Scheduleing : {className} is End !");
    }

    /// <summary>
    /// vf09: the update kind; 1 {BYTE, BYTE} the countdown notice, 2 the gates (<see cref="ReadAndOpenGates"/>).
    /// Without a message the "Msg is NULL - Update" log.
    /// </summary>
    public override void OnUpdateMsg(Msg? msg)
    {
        if (msg == null)
        {
            LogNoMsg(0x2000001, "Update");
            return;
        }
        By70 = msg.ReadByte();
        if (By70 == 1)
        {
            By71 = msg.ReadByte();
            By72 = msg.ReadByte();
            NotifyTempleWorld();
        }
        else if (By70 == 2)
        {
            ReadAndOpenGates(msg);
        }
    }

    /// <summary>Update kind 2: the gate fields of the message and the opening.</summary>
    protected abstract void ReadAndOpenGates(Msg msg);

    /// <summary>The closing of the public instances (with its log line and notice).</summary>
    protected abstract void CloseGates();

    /// <summary>The ID of INS_TEMPLE_DEFAULT; null without the world.</summary>
    protected ushort? FindTemplateWorld() => Game.Worlds.FindByCodeName(TemplateWorld)?.ID;

    /// <summary>NotifyTempleWorld (sub_67A700 / sub_67C6E0): 0x300C {0x0C17, by71, by72} to layer 1 of INS_TEMPLE_DEFAULT.</summary>
    private void NotifyTempleWorld()
    {
        if (Game.Worlds.FindByCodeName(TemplateWorld) is not { } world)
            return;
        Msg msg = new Msg(MsgWorldNotify).WriteUInt16(NoticeCountdown).WriteByte(By71).WriteByte(By72);
        world.SendToInstance(Game.Map.Multicast, 1, msg);
    }

    /// <summary>"[%s] Temple gate is now closed!!" at the schedule level.</summary>
    protected void LogClosed(string name) => Util.Diagnostics.Log(LogLevel, $"[{name}] Temple gate is now closed!!");
}

/// <summary>The two instances of a temple pair (TEMPLE_GATE_WORLDS and the end message's worlds).</summary>
public abstract class TemplePairScheduleJob(Game game, string define, string className) : TempleGateScheduleJob(game, define, className)
{
    /// <summary>TEMPLE_GATE_WORLDS::dwWorldA (update kind 2).</summary>
    public uint WorldA;
    /// <summary>TEMPLE_GATE_WORLDS::wLayerA.</summary>
    public ushort LayerA;
    /// <summary>TEMPLE_GATE_WORLDS::dwWorldB.</summary>
    public uint WorldB;
    /// <summary>TEMPLE_GATE_WORLDS::wLayerB.</summary>
    public ushort LayerB;
    /// <summary>m_awWorld (the end message).</summary>
    protected readonly ushort[] EndWorlds = new ushort[2];
    /// <summary>m_awLayer (the end message).</summary>
    protected readonly ushort[] EndLayers = new ushort[2];

    /// <summary>
    /// vf10 (0x67B5B0): {BYTE unused, WORD world, WORD layer, WORD world, WORD layer, BYTE by71, BYTE by73};
    /// without a message the "Msg is NULL - End" log.
    /// </summary>
    public override void OnEndMsg(Msg? msg)
    {
        if (msg == null)
        {
            LogNoMsg(0x2000001, "End");
            return;
        }
        msg.ReadByte();
        EndWorlds[0] = msg.ReadUInt16();
        EndLayers[0] = msg.ReadUInt16();
        EndWorlds[1] = msg.ReadUInt16();
        EndLayers[1] = msg.ReadUInt16();
        By71 = msg.ReadByte();
        By73 = msg.ReadByte();
    }

    /// <summary>{DWORD world A, WORD layer A, DWORD world B, WORD layer B, BYTE gate kind}.</summary>
    protected void ReadPair(Msg msg)
    {
        WorldA = msg.ReadUInt32();
        LayerA = msg.ReadUInt16();
        WorldB = msg.ReadUInt32();
        LayerB = msg.ReadUInt16();
        By73 = msg.ReadByte();
    }

    /// <summary>Both public instances of the end message are unbound.</summary>
    protected void UnbindEndWorlds()
    {
        for (int i = 0; i < 2; ++i)
            Game.Worlds.PublicInstances.UnbindWorldLayer(EndWorlds[i], EndLayers[i]);
    }
}

/// <summary>CGameSJ_TempleOfSelkisAndNeithGate (SCHEDULE_DEF_EGYPT_TEMPLE_OF_SELKIS_AND_NEITH).</summary>
public sealed class TempleOfSelkisAndNeithGateJob(Game game)
    : TemplePairScheduleJob(game, "SCHEDULE_DEF_EGYPT_TEMPLE_OF_SELKIS_AND_NEITH", "CGameSJ_TempleOfSelkisAndNeithGate")
{
    /// <inheritdoc/>
    protected override GameScheduleJob CreateCopy() => new TempleOfSelkisAndNeithGateJob(Game);

    /// <summary>OpenGates: TEMPLE_GATE_WORLDS::OpenGates with the notify kind 2, no states, log level 0.</summary>
    protected override void ReadAndOpenGates(Msg msg)
    {
        ReadPair(msg);
        if (FindTemplateWorld() is not { } wTemplate)
            return;
        Game.Worlds.OpenTempleGatePair(Game, wTemplate, WorldA, LayerA, WorldB, LayerB, By73, 2, [], 0);
    }

    /// <summary>sub_67AFB0: both instances unbound, "[Selkis And Neith] Temple gate is now closed!!".</summary>
    protected override void CloseGates()
    {
        UnbindEndWorlds();
        LogClosed("Selkis And Neith");
    }
}

/// <summary>CGameSJ_TempleOfAnubisAndIsisGate (SCHEDULE_DEF_EGYPT_TEMPLE_OF_ANUBIS_AND_ISIS).</summary>
public sealed class TempleOfAnubisAndIsisGateJob(Game game)
    : TemplePairScheduleJob(game, "SCHEDULE_DEF_EGYPT_TEMPLE_OF_ANUBIS_AND_ISIS", "CGameSJ_TempleOfAnubisAndIsisGate")
{
    /// <summary>m_abGate: the gate states (two rows of four).</summary>
    public readonly byte[] GateStates = new byte[GameWorldManager.TempleGateStates];

    /// <inheritdoc/>
    protected override GameScheduleJob CreateCopy() => new TempleOfAnubisAndIsisGateJob(Game);

    /// <summary>The pair, the 8 gate states, then OpenGates with the notify kind 0 and the states at the schedule level.</summary>
    protected override void ReadAndOpenGates(Msg msg)
    {
        ReadPair(msg);
        for (int i = 0; i < GateStates.Length; ++i)
            GateStates[i] = msg.ReadByte();
        if (FindTemplateWorld() is not { } wTemplate)
            return;
        Game.Worlds.OpenTempleGatePair(Game, wTemplate, WorldA, LayerA, WorldB, LayerB, By73, 0, GateStates, LogLevel);
    }

    /// <summary>CloseGates: both instances unbound, "[Anubis And Isis] Temple gate is now closed!!", 0x300C {0x0C19, by71, by73} to every player.</summary>
    protected override void CloseGates()
    {
        UnbindEndWorlds();
        LogClosed("Anubis And Isis");
        Game.Worlds.Broadcast(Game.Map.Multicast, new Msg(MsgWorldNotify).WriteUInt16(NoticeClosed).WriteByte(By71).WriteByte(By73));
    }
}

/// <summary>CGameSJ_TempleOfHaroerisGate (SCHEDULE_DEF_EGYPT_TEMPLE_HAROERIS_AND_SETH): one instance.</summary>
public sealed class TempleOfHaroerisGateJob(Game game)
    : TempleGateScheduleJob(game, "SCHEDULE_DEF_EGYPT_TEMPLE_HAROERIS_AND_SETH", "CGameSJ_TempleOfHaroerisGate")
{
    /// <summary>m_dwGateWorld (update kind 2).</summary>
    public uint GateWorld;
    /// <summary>m_wGateLayer.</summary>
    public ushort GateLayer;
    /// <summary>m_abGate: the gate states (two rows of four).</summary>
    public readonly byte[] GateStates = new byte[GameWorldManager.TempleGateStates];
    /// <summary>m_wWorld (the end message).</summary>
    public ushort EndWorld;
    /// <summary>m_wLayer (the end message).</summary>
    public ushort EndLayer;

    /// <inheritdoc/>
    protected override GameScheduleJob CreateCopy() => new TempleOfHaroerisGateJob(Game);

    /// <summary>{DWORD world, WORD layer, BYTE gate kind, 8 states}, then OpenGates (sub_67C800) at the schedule level.</summary>
    protected override void ReadAndOpenGates(Msg msg)
    {
        GateWorld = msg.ReadUInt32();
        GateLayer = msg.ReadUInt16();
        By73 = msg.ReadByte();
        for (int i = 0; i < GateStates.Length; ++i)
            GateStates[i] = msg.ReadByte();
        if (FindTemplateWorld() is not { } wTemplate)
            return;
        Game.Worlds.OpenHaroerisGate(Game, wTemplate, GateWorld, GateLayer, By73, GateStates, LogLevel, "[{0}]  Temple gate is now Opened!!");
    }

    /// <summary>vf10: {BYTE unused, WORD world, WORD layer, BYTE by71, BYTE by73}; without a message the "Msg is NULL - End" log.</summary>
    public override void OnEndMsg(Msg? msg)
    {
        if (msg == null)
        {
            LogNoMsg(0x2000001, "End");
            return;
        }
        msg.ReadByte();
        EndWorld = msg.ReadUInt16();
        EndLayer = msg.ReadUInt16();
        By71 = msg.ReadByte();
        By73 = msg.ReadByte();
    }

    /// <summary>sub_67CF10: the instance unbound, "[Haroeris] Temple gate is now closed!!", 0x300C {0x0C19, by71, by73} to every player.</summary>
    protected override void CloseGates()
    {
        Game.Worlds.PublicInstances.UnbindWorldLayer(EndWorld, EndLayer);
        LogClosed("Haroeris");
        Game.Worlds.Broadcast(Game.Map.Multicast, new Msg(MsgWorldNotify).WriteUInt16(NoticeClosed).WriteByte(By71).WriteByte(By73));
    }
}
