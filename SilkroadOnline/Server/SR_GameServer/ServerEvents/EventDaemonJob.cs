using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.ServerEvents;

/// <summary>
/// ED_POS (Common/Framework; read by sub_5229A0, written by sub_5226B0): the place of an action of
/// an event daemon job: {WORD region, float x, y, z}.
/// </summary>
public struct EventDaemonPos
{
    /// <summary>wRegion.</summary>
    public ushort Region;
    /// <summary>x.</summary>
    public float X;
    /// <summary>y.</summary>
    public float Y;
    /// <summary>z.</summary>
    public float Z;

    /// <summary>sub_5229A0: the four fields in order.</summary>
    public static EventDaemonPos Read(Msg msg) => new()
    {
        Region = msg.ReadUInt16(),
        X = BitConverter.UInt32BitsToSingle(msg.ReadUInt32()),
        Y = BitConverter.UInt32BitsToSingle(msg.ReadUInt32()),
        Z = BitConverter.UInt32BitsToSingle(msg.ReadUInt32()),
    };

    /// <summary>sub_5226B0: the four fields in order.</summary>
    public readonly void Write(Msg msg)
    {
        msg.WriteUInt16(Region);
        msg.WriteSingle(X);
        msg.WriteSingle(Y);
        msg.WriteSingle(Z);
    }
}

/// <summary>
/// ED_Action (Common/Framework): an action of an event daemon job; its type BYTE precedes it in the
/// job's stream (<see cref="SpawnGObj"/> 0, <see cref="ShowMsg"/> 1).
/// </summary>
public abstract class EventDaemonActionData
{
    /// <summary>ED_ACTION_SPAWN_GOBJ.</summary>
    public const int SpawnGObj = 0;
    /// <summary>ED_ACTION_SHOW_MSG.</summary>
    public const int ShowMsg = 1;

    /// <summary>m_nType.</summary>
    public abstract int Type { get; }

    /// <summary>vf00: the action's data; false when it cannot be written.</summary>
    public abstract bool Write(Msg msg);

    /// <summary>vf01: the action's data; false when it is not valid.</summary>
    public abstract bool Read(Msg msg);
}

/// <summary>
/// EDA_SpawnGObj (vftable 0xAF719C, 0x288 bytes; ED_Job.cpp): the objects an event daemon spawns.
/// Kind 0 spawns monsters (mode 0: by level, mode 1: from the list of reference IDs), kind 1 items.
/// </summary>
/// <remarks>
/// The original's array of 140 IDs is a list here. BUG(GS-872) is kept: <see cref="Write"/> writes
/// <see cref="Dw270"/> as one BYTE although <see cref="Read"/> takes a DWORD.
/// </remarks>
public sealed class EventDaemonSpawnData : EventDaemonActionData
{
    /// <summary>MAX_REF_OBJ: the size of the original's array of reference IDs.</summary>
    public const int MaxRefObj = 140;

    /// <inheritdoc/>
    public override int Type => SpawnGObj;
    /// <summary>+008 m_Pos.</summary>
    public EventDaemonPos Pos;
    /// <summary>+018 m_byKind: 0 monsters, 1 items.</summary>
    public byte Kind;
    /// <summary>+019 m_by19: the count of a spawn (clamped to 1 .. 100 by the spawner).</summary>
    public byte By19;
    /// <summary>+01C m_dwMode (kind 0): 0 by level, 1 from <see cref="RefObjIDs"/>.</summary>
    public uint Mode;
    /// <summary>+020 m_by20 (kind 0, mode 0).</summary>
    public byte By20;
    /// <summary>+024 m_byCount: mode 1 the number of <see cref="RefObjIDs"/>; mode 0 the lowest level.</summary>
    public byte Count;
    /// <summary>+025 m_by25 (mode 0): the highest level.</summary>
    public byte By25;
    /// <summary>+028 m_adwRefObj (mode 1).</summary>
    public List<uint> RefObjIDs { get; } = [];
    /// <summary>+258 m_byPosMode: 0 when <see cref="Pos2"/> follows.</summary>
    public byte PosMode;
    /// <summary>+25C m_Pos2.</summary>
    public EventDaemonPos Pos2;
    /// <summary>+26C m_by26C.</summary>
    public byte By26C;
    /// <summary>+26E m_w26E.</summary>
    public ushort W26E;
    /// <summary>+270 m_dw270 (1: a pandora box; read as a DWORD, written as a BYTE).</summary>
    public uint Dw270;
    /// <summary>+274 m_by274: the monsters of a pandora box's wave that still live (no wave while any does).</summary>
    public byte By274;
    /// <summary>+278 m_dw278: the DWORD of the stream (the pandora box pointer of the original at run time; see <see cref="PandoraBox"/>).</summary>
    public uint Dw278;
    /// <summary>
    /// m_dw278 at run time: the pandora box (MOB_EVENT_PANDORA) a job of Dw270 1 works on, set by
    /// CQEV_PANDORA_BOX_100LV::OnUseBox and cleared by FinishPandora / a box that left.
    /// </summary>
    /// <remarks>
    /// Deviation: the original keeps the object's address in <see cref="Dw278"/>; a job read from a
    /// packet (the GM command 21) would take its DWORD as a pointer. Here the stream value stays a
    /// number and only the quest event sets the box.
    /// </remarks>
    public Objects.Npc.MonsterObject? PandoraBox;
    /// <summary>+27C m_dw27C (kind 1).</summary>
    public uint Dw27C;
    /// <summary>+280 m_by280 (kind 1).</summary>
    public byte By280;
    /// <summary>+282 m_w282 (kind 1).</summary>
    public ushort W282;
    /// <summary>+284 m_by284 (kind 1).</summary>
    public byte By284;

    /// <summary>EDA_SpawnGObj::vf00 (0x5224B0): the fields of the kind and mode; another kind or mode asserts (false).</summary>
    public override bool Write(Msg msg)
    {
        Pos.Write(msg);
        msg.WriteByte(Kind);
        msg.WriteByte(By19);
        switch (Kind)
        {
            case 0:
                break;
            case 1:
                msg.WriteUInt32(Dw27C);
                msg.WriteByte(By280);
                msg.WriteUInt16(W282);
                msg.WriteByte(By284);
                return true;
            default:
                Diagnostics.AssertFail("EDA_SpawnGObj::Write: kind " + Kind);
                return false;
        }
        msg.WriteUInt32(Mode);
        switch (Mode)
        {
            case 0:
                msg.WriteByte(Count);
                msg.WriteByte(By25);
                msg.WriteByte(By20);
                break;
            case 1:
                msg.WriteByte(Count);
                for (int i = 0; i < Count; ++i)
                {
                    uint dwID = i < RefObjIDs.Count ? RefObjIDs[i] : 0;
                    if (dwID == 0)
                        Diagnostics.AssertFail("EDA_SpawnGObj::Write: reference 0");
                    msg.WriteUInt32(dwID);
                }
                break;
            default:
                Diagnostics.AssertFail("EDA_SpawnGObj::Write: mode " + Mode);
                return false;
        }
        msg.WriteByte(PosMode);
        if (PosMode == 0)
            Pos2.Write(msg);
        msg.WriteByte(By26C);
        msg.WriteUInt16(W26E);
        msg.WriteByte((byte)Dw270);         // BUG(GS-872): one BYTE
        msg.WriteByte(By274);
        msg.WriteUInt32(Dw278);
        return true;
    }

    /// <summary>
    /// EDA_SpawnGObj::vf01 (0x522700): the place, kind and count; kind 1 its four fields (true);
    /// kind 0 the mode (0: lowest level, highest level, By20; 1: the count, at most 140, and the
    /// IDs), the second place when the place mode is 0, then the last five fields. Another kind or
    /// mode, or more than 140 IDs, asserts (false).
    /// </summary>
    public override bool Read(Msg msg)
    {
        Pos = EventDaemonPos.Read(msg);
        Kind = msg.ReadByte();
        By19 = msg.ReadByte();
        switch (Kind)
        {
            case 0:
                break;
            case 1:
                Dw27C = msg.ReadUInt32();
                By280 = msg.ReadByte();
                W282 = msg.ReadUInt16();
                By284 = msg.ReadByte();
                return true;
            default:
                Diagnostics.AssertFail("EDA_SpawnGObj::Read: kind " + Kind);
                return false;
        }
        Mode = msg.ReadUInt32();
        switch (Mode)
        {
            case 0:
                Count = msg.ReadByte();
                By25 = msg.ReadByte();
                By20 = msg.ReadByte();
                break;
            case 1:
                Count = msg.ReadByte();
                if (Count > MaxRefObj)
                {
                    Diagnostics.AssertFail("EDA_SpawnGObj::Read: more than 140 references");
                    return false;
                }
                RefObjIDs.Clear();
                for (int i = 0; i < Count; ++i)
                    RefObjIDs.Add(msg.ReadUInt32());
                break;
            default:
                Diagnostics.AssertFail("EDA_SpawnGObj::Read: mode " + Mode);
                return false;
        }
        PosMode = msg.ReadByte();
        if (PosMode == 0)
            Pos2 = EventDaemonPos.Read(msg);
        By26C = msg.ReadByte();
        W26E = msg.ReadUInt16();
        Dw270 = msg.ReadUInt32();
        By274 = msg.ReadByte();
        Dw278 = msg.ReadUInt32();
        return true;
    }
}

/// <summary>EDA_ShowMsg (vftable 0xAF7190, 0x1C bytes; ED_Job.cpp): the texts an event daemon shows in turn.</summary>
public sealed class EventDaemonShowMsgData : EventDaemonActionData
{
    /// <summary>MAX_TEXT.</summary>
    public const int MaxText = 10;

    /// <inheritdoc/>
    public override int Type => ShowMsg;
    /// <summary>+08 m_by08.</summary>
    public byte By08;
    /// <summary>+0C m_vecText.</summary>
    public List<string> Texts { get; } = [];

    /// <summary>EDA_ShowMsg::vf00 (0x522A60): By08, the BYTE count (more than 10 asserts and is written), the texts.</summary>
    public override bool Write(Msg msg)
    {
        msg.WriteByte(By08);
        byte byCount = (byte)Texts.Count;
        msg.WriteByte(byCount);
        if (byCount > MaxText)
            Diagnostics.AssertFail("EDA_ShowMsg::Write: more than 10 texts");
        for (int i = 0; i < byCount; ++i)
            msg.WriteString(Texts[i]);
        return true;
    }

    /// <summary>EDA_ShowMsg::vf01 (0x522BF0): By08, the BYTE count, the texts (no limit). True.</summary>
    public override bool Read(Msg msg)
    {
        By08 = msg.ReadByte();
        int nCount = msg.ReadByte();
        Texts.Clear();
        for (int i = 0; i < nCount; ++i)
            Texts.Add(msg.ReadString());
        return true;
    }
}

/// <summary>
/// ED_Job (ED_Job.cpp; Read / Write in GObjPC_MsgHandler_SpecialCommand.cpp): a named job of the
/// event daemon. The stream: {DWORD version 100, string name, BYTE By20, DWORD Dw24 (the packed
/// start time), DWORD Dw28 (the period in seconds), DWORD Dw2C (the packed end time, or the tick
/// count with By20), BYTE count, count x {BYTE type, the action}}.
/// </summary>
/// <remarks>
/// Deviation: a stream that ends early throws in the port's message reader; <see cref="Read"/>
/// turns that into false (the original reads zeros past the end).
/// </remarks>
public sealed class EventDaemonJob
{
    /// <summary>ED_JOB_VERSION.</summary>
    public const uint Version = 100;

    /// <summary>m_strName.</summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>m_by20: the tick count is <see cref="Dw2C"/> (else the span of the packed times).</summary>
    public byte By20 { get; set; }
    /// <summary>m_dw24: the packed start time.</summary>
    public uint Dw24 { get; set; }
    /// <summary>m_dw28: the period of a tick in seconds.</summary>
    public uint Dw28 { get; set; }
    /// <summary>m_dw2C: the tick count (with <see cref="By20"/>) or the packed end time.</summary>
    public uint Dw2C { get; set; }
    /// <summary>m_vecAction.</summary>
    public List<EventDaemonActionData> Actions { get; } = [];

    /// <summary>ED_Job::Clear: the name and the actions.</summary>
    public void Clear()
    {
        Name = string.Empty;
        Actions.Clear();
    }

    /// <summary>ED_Job::Write: the stream of the job with <paramref name="dwVersion"/>; 255 actions or more assert; false when an action fails.</summary>
    public bool Write(Msg msg, uint dwVersion = Version)
    {
        msg.WriteUInt32(dwVersion);
        msg.WriteString(Name);
        msg.WriteByte(By20);
        msg.WriteUInt32(Dw24);
        msg.WriteUInt32(Dw28);
        msg.WriteUInt32(Dw2C);
        if (Actions.Count >= 0xFF)
            Diagnostics.AssertFail("ED_Job::Write: too many actions");
        byte byCount = (byte)Actions.Count;
        msg.WriteByte(byCount);
        for (int i = 0; i < byCount; ++i)
        {
            msg.WriteByte((byte)Actions[i].Type);
            if (!Actions[i].Write(msg))
                return false;
        }
        return true;
    }

    /// <summary>
    /// ED_Job::Read: another version skips the packet (false); an unknown action type asserts
    /// (false); a failed action skips the packet and clears the job (false).
    /// </summary>
    public bool Read(Msg msg)
    {
        try
        {
            uint dwVersion = msg.ReadUInt32();
            if (dwVersion != Version)
            {
                msg.SkipRemaining();
                return false;
            }
            Name = msg.ReadString();
            By20 = msg.ReadByte();
            Dw24 = msg.ReadUInt32();
            Dw28 = msg.ReadUInt32();
            Dw2C = msg.ReadUInt32();
            if (Actions.Count != 0)
                Diagnostics.AssertFail("ED_Job::Read: actions present");
            int nCount = msg.ReadByte();
            for (int i = 0; i < nCount; ++i)
            {
                byte byType = msg.ReadByte();
                EventDaemonActionData action;
                if (byType == EventDaemonActionData.SpawnGObj)
                    action = new EventDaemonSpawnData();
                else if (byType == EventDaemonActionData.ShowMsg)
                    action = new EventDaemonShowMsgData();
                else
                {
                    Diagnostics.AssertFail("ED_Job::Read: action type " + byType);
                    return false;
                }
                if (!action.Read(msg))
                {
                    msg.SkipRemaining();
                    Clear();
                    return false;
                }
                Actions.Add(action);
            }
            return true;
        }
        catch (MsgReadException)
        {
            msg.SkipRemaining();
            Clear();
            return false;
        }
    }

    /// <summary>
    /// EventDaemon_PackedToDateTime (GEventDaemon.cpp): a packed local time: year (v &amp; 0x3F) +
    /// 2000, month (v &gt;&gt; 6) &amp; 0xF, day (v &gt;&gt; 10) &amp; 0x1F, hour (v &gt;&gt; 15) &amp; 0x1F,
    /// minute (v &gt;&gt; 20) &amp; 0x3F, second v &gt;&gt; 26. Null for fields that make no date.
    /// </summary>
    public static DateTime? UnpackTime(uint dwPacked)
    {
        try
        {
            return new DateTime((int)(dwPacked & 0x3F) + 2000, (int)((dwPacked >> 6) & 0xF), (int)((dwPacked >> 10) & 0x1F),
                                (int)((dwPacked >> 15) & 0x1F), (int)((dwPacked >> 20) & 0x3F), (int)(dwPacked >> 26));
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }
    }
}
