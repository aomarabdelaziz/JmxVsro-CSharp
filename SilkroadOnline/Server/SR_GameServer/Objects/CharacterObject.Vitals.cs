using System.Globalization;
using JmxVsro.GameServer.Objects.Params;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Objects;

/// <summary>The flags of a vital change (CGObjChar +0xA0E m_wDirty, sent as the WORD of 0x3057).</summary>
public static class VitalFlags
{
    /// <summary>0x10: the regeneration (CGObjPC::RegenerateHPMP).</summary>
    public const ushort Regen = 0x10;
    /// <summary>0x100: the abnormal states changed.</summary>
    public const ushort Abnormal = 0x100;
}

// HP / MP of a character (GObjChar.cpp: CGObjChar::SetCurHP / SetCurMP, OffsetHPMP, Recover,
// ConsumeHpMp, SendVitalChange; the m_nLastHP .. m_wDirty fields at +0xA00 .. +0xA0E).
public abstract partial class CharacterObject
{
    /// <summary>The vital change message to the region and the client: game ID, the dirty WORD, slot 310.</summary>
    public const ushort MsgVitalChange = 0x3057;

    // The source file the CLAMP lines of the HP / MP setters name (s_szGObjCharHeader).
    private const string GObjCharHeader = "d:\\work2005\\source\\silkroadonline\\server\\sr_gameserver\\GObjChar.h";

    // +A00 / +A04 m_nLastHP / m_nLastMP: the values the last vital change saw.
    private int _lastHP;
    private int _lastMP;
    // +A08 m_dwLastAbnormal, +A0C m_bySendAbnormal.
    private uint _lastAbnormal;
    private bool _sendAbnormal;

    /// <summary>+A0E m_wDirty: the <see cref="VitalFlags"/> of the changes not yet sent (CGObjChar::Update sends them).</summary>
    public ushort VitalDirty { get; protected set; }

    /// <summary>+A08 m_dwLastAbnormal: the abnormal mask the last vital change saw.</summary>
    public uint LastAbnormal => _lastAbnormal;

    /// <summary>
    /// m_AbnormalStatus.m_dwMask: the active abnormal states. The abnormal state manager comes with
    /// its Phase 4 slice; until then nothing sets a bit.
    /// </summary>
    public uint AbnormalMask { get; protected set; }

    /// <summary>The record's HP (CInstanceObj::SetHP).</summary>
    protected abstract void StoreHP(int nHP);
    /// <summary>The record's MP (CInstanceObj::SetMP).</summary>
    protected abstract void StoreMP(int nMP);

    /// <summary>CGObjChar::PostInitialize: the last HP / MP are the current ones.</summary>
    protected void SyncLastVitals()
    {
        _lastHP = CurHP;
        _lastMP = CurMP;
    }

    /// <summary>
    /// CGObjChar::SetCurHP (slot 70): at most the maximum, a negative value 0. A negative maximum
    /// is logged (CLAMP, GObjChar.h line 364) and taken.
    /// </summary>
    public void SetCurHP(int nHP)
    {
        if (MaxHP < 0)
        {
            LogClamp(MaxHP, 364);
            nHP = 0;
        }
        else if (nHP < 0)
        {
            StoreHP(0);
            return;
        }
        if (nHP >= MaxHP)
            nHP = MaxHP;
        StoreHP(nHP);
    }

    /// <summary>CGObjChar::SetCurMP (slot 71): <see cref="SetCurHP"/> for MP (line 369).</summary>
    public void SetCurMP(int nMP)
    {
        if (MaxMP < 0)
        {
            LogClamp(MaxMP, 369);
            nMP = 0;
        }
        else if (nMP < 0)
        {
            StoreMP(0);
            return;
        }
        if (nMP >= MaxMP)
            nMP = MaxMP;
        StoreMP(nMP);
    }

    private static void LogClamp(int nMax, int nLine) =>
        NetEngineLog.Write(LogFlags.FatalToFile, string.Create(CultureInfo.InvariantCulture,
            $"CLAMP() ==> min({0.0:F3}) exceeded max({(double)nMax:F3}) value), File: {GObjCharHeader}, Line: {nLine}"));

    /// <summary>
    /// CGObjChar::OffsetHPMP: a living character's HP / MP move by the offsets. The last value is
    /// kept only when the current one is below the maximum; when a value changed the flags are
    /// added to <see cref="VitalDirty"/> and returned, else 0.
    /// </summary>
    public ushort OffsetHPMP(int nHP, int nMP, ushort wFlags)
    {
        if (LifeState != 1 || (nHP == 0 && nMP == 0))
            return 0;

        bool bChanged = false;
        if (nHP != 0)
        {
            int nNew = CurHP + nHP;
            if (CurHP != MaxHP)
                _lastHP = CurHP;
            SetCurHP(nNew);
            if (_lastHP != CurHP)
                bChanged = true;
        }
        if (nMP != 0)
        {
            int nNew = CurMP + nMP;
            if (CurMP != MaxMP)
                _lastMP = CurMP;
            SetCurMP(nNew);
            if (_lastMP != CurMP)
                bChanged = true;
        }
        if (!bChanged)
            return 0;
        VitalDirty |= wFlags;
        return wFlags;
    }

    /// <summary>
    /// CGObjChar::Recover: the amounts less the percents of the parameters 143 (HP) and 144 (MP),
    /// at least 0, through <see cref="OffsetHPMP"/>.
    /// </summary>
    /// <remarks>
    /// The original also passes the reduced amounts to OutputChatMsg (slot 87), a nullsub for every
    /// character kind of the server, so the port leaves the call out.
    /// </remarks>
    public ushort Recover(int nHP, int nMP, ushort wFlags)
    {
        int nNewHP = nHP;
        if (nHP != 0)
            nNewHP = (int)((1.0 - GetParam(143) / 100.0) * nHP);
        int nNewMP = nMP;
        if (nMP != 0)
            nNewMP = (int)((1.0 - GetParam(144) / 100.0) * nMP);
        if (nNewHP < 0)
            nNewHP = 0;
        if (nNewMP < 0)
            nNewMP = 0;
        return OffsetHPMP(nNewHP, nNewMP, wFlags);
    }

    /// <summary>
    /// CGObjChar::ConsumeHpMp: the costs taken (a negative cost is 0); HP never falls below 1 by a
    /// consumption.
    /// </summary>
    public ushort ConsumeHpMp(int nHP, int nMP, ushort wFlags)
    {
        if (nHP >= 0)
        {
            if (nHP >= CurHP && nHP != 0)
                nHP = CurHP - 1;
        }
        else
        {
            nHP = 0;
        }
        if (nMP < 0)
            nMP = 0;
        return OffsetHPMP(-nHP, -nMP, wFlags);
    }

    /// <summary>
    /// CGObjChar::SendVitalChange (slot 313): the changed bits (1 HP, 2 MP, 4 the abnormal states)
    /// since the last call, 0 when nothing changed. The region hears of the change (0x3057) only
    /// with the abnormal states (mode 4), or mode 5 for a character at 0 HP with abnormal states
    /// (a monster of type 5 has its own mode, <see cref="MonsterVitalMode"/>); the relations of
    /// other characters are notified (2).
    /// </summary>
    public virtual byte SendVitalChange()
    {
        byte byChanged = 0;
        if (_lastHP != CurHP)
        {
            byChanged = 1;
            _lastHP = CurHP;
        }
        if (_lastMP != CurMP)
        {
            byChanged |= 2;
            _lastMP = CurMP;
        }
        if (_sendAbnormal || _lastAbnormal != AbnormalMask)
        {
            _sendAbnormal = false;
            byChanged |= 4;
            _lastAbnormal = AbnormalMask;
        }
        if (byChanged == 0)
            return byChanged;

        byte byMode = 0;
        if (MonsterVitalMode is byte byMonsterMode)
            byMode = byMonsterMode;
        else
            NotifyRelations(2);
        if (CurHP == 0 && AbnormalMask != 0)
        {
            byMode = 5;
        }
        else
        {
            if ((byChanged & 4) != 0)
                byMode |= 4;
            if (byMode == 0)
                return byChanged;
        }
        Msg msg = new(MsgVitalChange);
        msg.WriteUInt32(GameID).WriteUInt16(VitalDirty);
        WriteVitalInfo(byMode, msg);
        SendToBlock(msg);
        return byChanged;
    }

    /// <summary>
    /// The mode a monster of type 5 starts the region notice with (CGObjChar::SendVitalChange:
    /// 1 with +0x1CAC bit 2 and +0x1CCC 1, else 0); null for the other kinds, which notify their
    /// relations instead.
    /// </summary>
    protected virtual byte? MonsterVitalMode => null;

    /// <summary>
    /// slot 323 (CGObjChar::NotifyRelations): the observers of the character hear of the change.
    /// The relation manager comes with its Phase 4 slice (the party's member info with Phase 5).
    /// </summary>
    protected virtual void NotifyRelations(uint dwFlags)
    {
    }

    /// <summary>slot 310: the mode byte and the values it names.</summary>
    protected abstract void WriteVitalInfo(byte byMode, Msg msg);

    /// <summary>
    /// CGCharAbnormalStatusMgr::WriteVitalInfo: the mask (then the levels of the active states of
    /// kind 2, with the abnormal state manager's slice; the mask is always 0 until then).
    /// </summary>
    protected void WriteAbnormalVitalInfo(Msg msg) => msg.WriteUInt32(AbnormalMask);

    /// <summary>
    /// The end of CGObjChar::Update: changes that set <see cref="VitalDirty"/> are sent
    /// (<see cref="SendVitalChange"/>) and the flags cleared.
    /// </summary>
    protected void FlushVitalChange()
    {
        if (VitalDirty == 0)
            return;
        SendVitalChange();
        VitalDirty = 0;
    }

    /// <summary>The 4 s schedule (CGObjChar::OnSchedule4s, slot 362): the regeneration of the kind.</summary>
    protected virtual void RegenerateHPMP()
    {
    }
}
