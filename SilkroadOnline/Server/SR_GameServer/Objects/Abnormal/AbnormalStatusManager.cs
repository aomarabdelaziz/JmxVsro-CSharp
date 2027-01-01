using JmxVsro.GameServer.Objects.Params;
using JmxVsro.GameServer.Skills;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Objects.Abnormal;

/// <summary>
/// The abnormal states of a character (CGCharAbnormalStatusMgr, GCharAbnormalStatusMgr.cpp, 0xE90
/// bytes, CGObjChar +m_AbnormalStatus): 32 status slots, a handler per slot for the start, the
/// tick and the end of the state, the mask of the active states and the client data (0x30D2, the
/// vital info).
/// </summary>
/// <remarks>
/// <para>The original's member-function table is a switch on the index (slots 5, 12, 23 and 25 ..
/// 31 have the empty handler). The manager keeps its owner, as the original; the methods that run
/// handlers take the game (the handlers stop actions, deal damage and find the casters).</para>
/// <para>Deviations: CGObjChar::UpdateStates' exception handler around Update (it logs and
/// disconnects the owner) is not needed: nothing here throws. Status 7's start stops a moving
/// owner facing its move angle: the original passes the result of a CGObjPC slot the
/// reconstruction names PrepareWorldEntry (on every owner kind), most likely the move angle
/// getter; the port uses the move angle.</para>
/// </remarks>
public sealed class AbnormalStatusManager
{
    /// <summary>The status slots.</summary>
    public const int StatusCount = 32;

    /// <summary>The handler events (EVENT_START / EVENT_TICK / EVENT_END).</summary>
    private const int EventStart = 0, EventTick = 1, EventEnd = 2;

    /// <summary>The key of the parameter modifiers of the states.</summary>
    private const uint ParamKey = 5;

    /// <summary>The states to the owner's client: the mask, then per active state the duration, elapsed time and level.</summary>
    public const ushort MsgStates = 0x30D2;

    // Deviation (memory): the original keeps the 32 slots in every character. Here a slot is made when
    // its status first starts; until then it reads as the shared idle one, which is never written
    // (the manager changes active slots only, and an idle one is never active).
    private static readonly AbnormalStatus[] s_idle = CreateIdle();
    private AbnormalStatus?[]? _own;
    private CharacterObject? _owner;

    /// <summary>sub_4A40C0 and Init (sub_4A41F0): the slots with their indexes and the owner.</summary>
    public AbnormalStatusManager(CharacterObject owner)
    {
        _owner = owner;
    }

    private static AbnormalStatus[] CreateIdle()
    {
        AbnormalStatus[] a = new AbnormalStatus[StatusCount];
        for (int i = 0; i < a.Length; ++i)
        {
            a[i] = new AbnormalStatus();
            a[i].SetIndex((byte)i);
        }
        return a;
    }

    // The slot to read: the character's own, or the shared idle one.
    private AbnormalStatus Slot(int nIndex) => _own?[nIndex] ?? s_idle[nIndex];

    // The slot to start a status in, made when needed.
    private AbnormalStatus OwnSlot(int nIndex)
    {
        AbnormalStatus?[] own = _own ??= new AbnormalStatus?[StatusCount];
        if (own[nIndex] is { } status)
            return status;
        status = new AbnormalStatus();
        status.SetIndex((byte)nIndex);
        own[nIndex] = status;
        return status;
    }

    /// <summary>+004 m_dwMask: the active states.</summary>
    public uint Mask { get; private set; }

    /// <summary>+008 m_bySpeedState: 32 at the start, 1 / 8 by statuses 1 / 8.</summary>
    public byte SpeedState { get; private set; } = 32;

    /// <summary>+E8C m_byClearPending: the next <see cref="Update"/> ends every state (CGObjPC::SetField_0xE8C).</summary>
    public bool ClearPending { get; set; }

    /// <summary>The slot of a status (read only for the callers; the manager changes it).</summary>
    public AbnormalStatus this[int nIndex] => Slot(nIndex);

    /// <summary>
    /// The state is active with its mask bit set (CGObjChar::IsFrozenState / IsStatus14State /
    /// IsStatus6State and the other mask-and-active tests).
    /// </summary>
    public bool IsActive(int nIndex) => (Mask & AbnormalStatus.Masks[nIndex]) != 0 && Slot(nIndex).Active;

    /// <summary>
    /// The caster of an active status when its mask bit is set (the copies of status 9 / 16 the
    /// callers make), 0 otherwise.
    /// </summary>
    public uint CasterOf(int nIndex) => IsActive(nIndex) ? Slot(nIndex).CasterID : 0;

    /// <summary>CGCharAbnormalStatusMgr::Reset (sub_4A4230): every slot off, the mask 0, the owner gone.</summary>
    public void Reset()
    {
        foreach (AbnormalStatus? status in _own ?? [])
        {
            if (status == null)
                continue;
            status.Refreshed = false;
            status.Active = false;
            status.Cured = false;
            status.CasterLost = false;
        }
        Mask = 0;
        SpeedState = 32;
        _owner = null;
        ClearPending = false;
    }

    /// <summary>
    /// CGCharAbnormalStatusMgr::AddStatus (sub_4A4270): a new state from the description; false for
    /// an owner that is not alive, a state of level 0, one not stronger than the active one (by the
    /// amount when it has one, else by the level; a stronger one marks the slot refreshed) or a
    /// caster that is gone. The PvP value of a player caster on a player is kept; the start handler
    /// runs and the mask bit is set.
    /// </summary>
    public bool AddStatus(Game game, AbnormalStatus status)
    {
        if (_owner == null || _owner.LifeState != 1)
            return false;
        if (status.Index > 0x1F)
            Diagnostics.AssertFail("CGCharAbnormalStatusMgr::AddStatus: index");

        AbnormalStatus entry = OwnSlot(status.Index);
        if (status.Level2 != 0)
        {
            if (entry.Active)
            {
                if (status.Level2 <= entry.Level2)
                    return false;
                entry.Refreshed = true;
            }
        }
        else
        {
            if (status.Level == 0)
                return false;
            if (entry.Active)
            {
                if (status.Level <= entry.Level)
                    return false;
                entry.Refreshed = true;
            }
        }

        if (game.FindObject(status.CasterID) is not CharacterObject caster)
            return false;
        uint dwPvP = 0;
        if (_owner is PlayerCharacter owner && caster is PlayerCharacter)
            dwPvP = PlayerCharacter.GetAbnormalPvPValue(game, caster, owner);

        entry.CopyFrom(status);
        entry.Active = true;
        entry.Cured = false;
        entry.PvPValue = dwPvP;
        entry.StartTick = game.TickCount;
        entry.LastTick = 0;
        Handle(game, EventStart, entry);
        Mask |= AbnormalStatus.Masks[entry.Index];
        return true;
    }

    /// <summary>
    /// CGCharAbnormalStatusMgr::Update (sub_4A4390, from CGObjChar::UpdateStates): every active state
    /// whose mask bit is set and whose duration has not passed ticks (a refreshed one asks for the
    /// vital notice); the others end. The end of status 24 also ends status 14 (by a 25 % roll), 7
    /// and 6. A pending clear ends everything; otherwise a refresh or a changed mask is sent
    /// (0x30D2) and the vital change is flagged.
    /// </summary>
    public void Update(Game game)
    {
        uint dwNewMask = 0;
        bool bRefresh = false;
        if (Mask != 0)
        {
            for (int i = 0; i < StatusCount; ++i)
            {
                AbnormalStatus status = Slot(i);
                if (!status.Active)
                    continue;
                if (_owner == null)
                {
                    Diagnostics.Log(0x2000001, $"[ABNORMAL] update owner clear[{i}:{unchecked((int)Mask)}]");
                    continue;
                }
                if ((Mask & status.Mask) != 0 && unchecked(game.TickCount - status.StartTick) <= status.Duration)
                {
                    dwNewMask |= AbnormalStatus.Masks[i];
                    if (status.Refreshed)
                    {
                        bRefresh = true;
                        status.Refreshed = false;
                    }
                    Handle(game, EventTick, status);
                    continue;
                }

                EndStatus(game, status, false);
                if (i != 24)
                    continue;

                if (Slot(14).Active && _owner.SkillBlock.Roll(25, 0x10000000))
                {
                    EndStatus(game, Slot(14), false);
                    if ((dwNewMask & 0x4000) != 0)
                        dwNewMask ^= 0x4000;
                }
                if (Slot(7).Active)
                {
                    EndStatus(game, Slot(7), false);
                    if ((dwNewMask & 0x80) != 0)
                        dwNewMask ^= 0x80;
                }
                if (Slot(6).Active)
                {
                    EndStatus(game, Slot(6), false);
                    if ((dwNewMask & 0x40) != 0)
                        dwNewMask ^= 0x40;
                }
            }
        }

        if (ClearPending)
        {
            ClearAll(game);
            ClearPending = false;
        }
        else if (bRefresh || Mask != dwNewMask)
        {
            _owner?.SetSendAbnormal(bRefresh);
            Mask = dwNewMask;
            SendUpdate(game.TickCount);
        }
    }

    // The deactivation the ends share: the flags, then the end handler.
    private void EndStatus(Game? game, AbnormalStatus status, bool bCured)
    {
        status.Refreshed = false;
        status.Active = false;
        status.Cured = bCured;
        status.CasterLost = false;
        Handle(game, EventEnd, status);
    }

    // The mask of the active states.
    private uint CalcActiveMask()
    {
        uint dwMask = 0;
        for (int i = 0; i < StatusCount; ++i)
        {
            if (Slot(i).Active)
                dwMask |= AbnormalStatus.Masks[i];
        }
        return dwMask;
    }

    /// <summary>
    /// CGCharAbnormalStatusMgr::RemoveStatus (sub_4A5660): an active state ends as cured; the mask is
    /// computed again and sent (0x30D2).
    /// </summary>
    public void RemoveStatus(Game game, byte byIndex)
    {
        AbnormalStatus status = Slot(byIndex);
        if (!status.Active)
            return;
        EndStatus(game, status, true);
        Mask = CalcActiveMask();
        SendUpdate(game.TickCount);
    }

    /// <summary>
    /// CGCharAbnormalStatusMgr::CureStatus (sub_4A56C0): the active states the arguments select (the
    /// chance mask, the cost mask, or statuses 0 .. 5 with the costs by index); with
    /// <paramref name="pdwMaxCount"/> at most that many, in random order. A chance state ends on the
    /// owner's roll (the chance divided by the level the state is above the cure's); a cost
    /// (CFormulae::GetCountCost) moves the start back and ends the state once its time is over.
    /// A change sends the states (0x30D2).
    /// </summary>
    /// <param name="adwCostByIndex">The costs of statuses 0 .. 5 (the item's six values), or null.</param>
    /// <param name="cost">ABNORMAL_CURE_COST ('curt': the mask, the count), or null.</param>
    /// <param name="chance">ABNORMAL_CURE_CHANCE ('curl': the mask, the chance, the level), or null.</param>
    /// <param name="pdwMaxCount">'rcur' / the item flag: the most states cured, or null.</param>
    public void CureStatus(Game game, uint[]? adwCostByIndex, (uint Mask, ushort Count)? cost,
                           (uint Mask, int Prob, uint Level)? chance, uint? pdwMaxCount)
    {
        if (Mask == 0 || _owner == null)
            return;

        bool bChanged = false;
        List<AbnormalStatus> selected = [];
        for (int i = 0; i <= 0x1F; ++i)
        {
            AbnormalStatus status = Slot(i);
            if (!status.Active)
                continue;
            uint dwBit = AbnormalStatus.Masks[i];
            if ((chance is { } c && (dwBit & c.Mask) != 0)
                || (cost is { } k && (dwBit & k.Mask) != 0)
                || (adwCostByIndex != null && i <= 5))
            {
                selected.Add(status);
            }
        }
        if (selected.Count == 0)
            return;

        uint dwCount = (uint)selected.Count;
        if (pdwMaxCount is { } dwMax)
        {
            // std::random_shuffle (the CRT rand): a Fisher-Yates shuffle with the shared random.
            for (int i = selected.Count - 1; i > 0; --i)
            {
                int j = Random.Shared.Next(i + 1);
                (selected[i], selected[j]) = (selected[j], selected[i]);
            }
            if (dwCount > dwMax)
                dwCount = dwMax;
        }

        for (int n = 0; n < (int)dwCount; ++n)
        {
            AbnormalStatus status = selected[n];
            uint dwStatusMask = AbnormalStatus.Masks[status.Index];
            if (chance is { } c && (dwStatusMask & c.Mask) != 0)
            {
                int nDiff = status.Level - unchecked((int)c.Level);
                int nProb = c.Prob;
                if (nDiff > 0)
                    nProb /= nDiff;
                if (_owner.SkillBlock.Roll(nProb, 0x1A000000))
                {
                    bChanged = true;
                    EndStatus(game, status, true);
                }
                continue;
            }

            int nCost;
            if (cost is { } k && (dwStatusMask & k.Mask) != 0)
            {
                nCost = Formulae.GetCountCost(status.Index, k.Count);
            }
            else
            {
                if (adwCostByIndex == null || status.Index > 5)
                    continue;
                uint dwValue = adwCostByIndex[status.Index];
                if (dwValue == 0)
                    continue;
                nCost = Formulae.GetCountCost(status.Index, unchecked((ushort)dwValue));
            }
            if (nCost == 0)
                continue;
            // A cost shortens the state: its start moves back.
            status.StartTick = unchecked(status.StartTick - (uint)nCost);
            bChanged = true;
            if (unchecked(game.TickCount - status.StartTick) > status.Duration)
                EndStatus(game, status, true);
        }

        uint dwMask = CalcActiveMask();
        if (bChanged)
        {
            Mask = dwMask;
            SendUpdate(game.TickCount);
        }
    }

    /// <summary>
    /// CGCharAbnormalStatusMgr::ClearAll (sub_4A59F0): every active state ends as cured, the mask is
    /// 0 and is sent (0x30D2).
    /// </summary>
    public void ClearAll(Game game)
    {
        for (int i = 0; i < StatusCount; ++i)
        {
            if (Slot(i).Active)
                EndStatus(game, Slot(i), true);
        }
        Mask = 0;
        SendUpdate(game.TickCount);
    }

    /// <summary>
    /// CGCharAbnormalStatusMgr::WriteVitalInfo (sub_4A5A50, slot 310): the mask, then the level of
    /// each active state of kind 2. A mask bit without its active state is dropped and an active
    /// state outside the mask ends (cured), both logged.
    /// </summary>
    public void WriteVitalInfo(Msg msg)
    {
        if (Mask == 0)
        {
            msg.WriteUInt32(Mask);
            return;
        }

        Span<byte> levels = stackalloc byte[StatusCount];
        int nLevels = 0;
        uint dwRemain = Mask;
        for (int i = 0; i < StatusCount; ++i)
        {
            AbnormalStatus status = Slot(i);
            if ((status.Mask & dwRemain) != 0)
            {
                if (status.Active)
                {
                    if (status.Kind == 2)
                        levels[nLevels++] = status.Level;
                }
                else
                {
                    Diagnostics.Log(0x2000001, $"[ABNORMAL] push vital info mask[{status.Index}:{status.Kind}:{unchecked((int)status.Mask)}]");
                    Mask ^= status.Mask;
                }
                dwRemain ^= status.Mask;
                if (dwRemain == 0)
                    break;
            }
            else if (status.Active)
            {
                Diagnostics.Log(0x2000001, $"[ABNORMAL] push vital info active[{status.Index}:{status.Kind}:{unchecked((int)status.Mask)}]");
                EndStatus(null, status, true);
            }
        }

        msg.WriteUInt32(Mask);
        for (int i = 0; i < nLevels; ++i)
            msg.WriteByte(levels[i]);
    }

    /// <summary>
    /// CGCharAbnormalStatusMgr::SendUpdate (sub_4A5C60; <paramref name="dwNow"/> is GetTickCount): the owner's vital change is flagged
    /// (<see cref="VitalFlags.Abnormal"/>); a player owner gets 0x30D2 {mask, per active state:
    /// the duration / 100 (DWORD), the elapsed time / 100 (WORD), the level (WORD: a kind 2 state's
    /// level, else the amount)}; an active state outside the mask ends (cured) instead of its level.
    /// </summary>
    public void SendUpdate(uint dwNow)
    {
        CharacterObject? owner = _owner;
        if (owner == null)
            return;
        owner.MarkVitalDirty(VitalFlags.Abnormal);
        if (owner is not PlayerCharacter player)
            return;
        Msg? msg = player.AllocClientMsg(MsgStates);
        msg?.WriteUInt32(Mask);
        if (Mask != 0)
        {
            for (int i = 0; i < StatusCount; ++i)
            {
                AbnormalStatus status = Slot(i);
                if (!status.Active)
                    continue;
                uint dwDuration = unchecked((uint)(long)(status.Duration / 100.0));
                ushort wElapsed = unchecked((ushort)(int)(unchecked(dwNow - status.StartTick) / 100.0));
                msg?.WriteUInt32(dwDuration).WriteUInt16(wElapsed);
                if ((status.Mask & Mask) != 0)
                {
                    msg?.WriteUInt16(status.Kind == 2 ? status.Level : status.Level2);
                }
                else
                {
                    status.Refreshed = false;
                    status.Active = false;
                    status.Cured = true;
                    status.CasterLost = false;
                    Handle(null, EventEnd, status);
                }
            }
        }
        if (msg != null)
            player.SendClientMsg(msg);
    }

    // ------------------------------------------------------------------------------------------
    // The handlers (m_apfnHandler)

    // The handler of the slot's index (5, 12, 23 and 25 .. 31: nullsub_2).
    private void Handle(Game? game, int nEvent, AbnormalStatus status)
    {
        CharacterObject? owner = _owner;
        if (owner == null)
            return;
        switch (status.Index)
        {
            case 0: OnStatus00(game, nEvent, owner); break;
            case 1: OnStatus01(nEvent, owner); break;
            case 2: OnStatus02(game, nEvent, status, owner); break;
            case 3: OnStatus03(nEvent, status, owner); break;
            case 4: OnStatus04(game, nEvent, status, owner); break;
            case 6: OnStatus06(game, nEvent, owner); break;
            case 7: OnStatus07(nEvent, owner); break;
            case 8: OnStatus08(nEvent, owner); break;
            case 9: OnMonsterEvent(nEvent, status, owner, 9); break;
            case 10: OnStatus10(nEvent, status, owner); break;
            case 11: OnStatus11(game, nEvent, status, owner); break;
            case 13: OnStatus13(nEvent, status, owner); break;
            case 14: OnStatus14(game, nEvent, owner); break;
            case 15: OnStatus15(nEvent, status, owner); break;
            case 16: OnMonsterEvent(nEvent, status, owner, 16); break;
            case 17: OnReduceParam(nEvent, status, owner, 5); break;
            case 18: OnReduceParam(nEvent, status, owner, 6); break;
            case 19: OnStatus19(nEvent, status, owner); break;
            case 20: OnStatus20(nEvent, status, owner); break;
            case 21: OnDrain(game, nEvent, status, owner, 3, 143, false); break;
            case 22: OnDrain(game, nEvent, status, owner, 4, 144, true); break;
            case 24: OnStatus24(game, nEvent, status, owner); break;
        }
    }

    private static Game Need(Game? game)
    {
        if (game == null)
            throw new InvalidOperationException("an abnormal state handler needs the game");
        return game;
    }

    private static void Set(CharacterObject owner, ushort wID, int nKind, uint dwKey, float fValue) =>
        owner.Params.Set(wID, (ParamCategory)nKind, dwKey, fValue);

    // CGObjChar::RefreshIfPC (slot 334 of a player).
    private static void RefreshIfPC(CharacterObject owner)
    {
        if (owner is PlayerCharacter)
            owner.SendCharStats();
    }

    // The caster of a tick's damage (CGame::FindObjectByID).
    private static CharacterObject? FindTickCaster(Game game, AbnormalStatus status) =>
        game.FindObject(status.CasterID) as CharacterObject;

    // CGObjChar::IsDeadOrGone: life state 2 / 3.
    private static bool IsDeadOrGone(CharacterObject chr) => chr.LifeState is 2 or 3;

    /// <summary>sub_4A4570 (frozen): the start stops the actions and sets motion 10; the end motion 10 then 0 after 1.5 s.</summary>
    private static void OnStatus00(Game? game, int nEvent, CharacterObject owner)
    {
        if (nEvent == EventStart)
        {
            Need(game).SkillEngine.StopActions(owner, 0);
            owner.SetMotionState(10, 0xFF, 0f);
        }
        else if (nEvent == EventEnd)
        {
            owner.SetMotionState(10, 0, 1.5f);
        }
    }

    /// <summary>sub_4A45D0: the speeds at 50 %, parameter 140 at 200 (speed state 1); the end back to 100.</summary>
    private void OnStatus01(int nEvent, CharacterObject owner)
    {
        if (nEvent == EventStart)
        {
            Set(owner, 23, 3, ParamKey, 50f);
            Set(owner, 24, 3, ParamKey, 50f);
            Set(owner, 140, 0, 0, 200f);
            owner.UpdateSpeed();
            owner.SendParam140();
            SpeedState = 1;
        }
        else if (nEvent == EventEnd)
        {
            Set(owner, 23, 3, ParamKey, 100f);
            Set(owner, 24, 3, ParamKey, 100f);
            Set(owner, 140, 0, 0, 100f);
            owner.UpdateSpeed();
            owner.SendParam140();
        }
    }

    /// <summary>
    /// sub_4A46F0 (burn): every 2 s the burn value less the owner's parameter 8 percent, times the
    /// factor. The caster keeps the kill only while it lives (once lost: only for a lethal tick); a
    /// player caster without PK partners who may not hurt the player owner gives none. The damage
    /// is of hit kind 2 with the state.
    /// </summary>
    private static void OnStatus02(Game? game, int nEvent, AbnormalStatus status, CharacterObject owner)
    {
        if (nEvent != EventTick)
            return;
        Game g = Need(game);
        if (unchecked(g.TickCount - status.LastTick) <= 2000)
            return;

        float fDamage = (float)(status.W24 / (owner.GetParam(8) / 100.0 + 1.0));
        fDamage = status.F20 * fDamage;
        status.LastTick = g.TickCount;
        if (fDamage <= 0f)
            return;

        CharacterObject? caster = FindTickCaster(g, status);
        bool bCompare = true;
        if (!status.CasterLost)
        {
            if (caster != null && IsDeadOrGone(caster))
                status.CasterLost = true;
            else
                bCompare = false;
        }
        // Only a lethal tick keeps the attacker (once the caster is lost).
        if (bCompare && fDamage < (double)owner.CurHP)
            caster = null;

        if (owner is PlayerCharacter ownerPC && caster is PlayerCharacter casterPC
            && casterPC.PKPartners.Count == 0 && !ownerPC.CanDamageByAbnormal(casterPC, true))
        {
            caster = null;
        }
        int nDamage = (int)fDamage;
        owner.TakeDamage(g, caster, nDamage, nDamage, CharacterObject.HitKindState, status);
    }

    /// <summary>sub_4A4850: parameter 9 at 100 - the value percent (0 .. 100); the end back to 100.</summary>
    private static void OnStatus03(int nEvent, AbnormalStatus status, CharacterObject owner)
    {
        if (nEvent == EventStart)
        {
            float fRate = unchecked((uint)(100 - (int)status.Dw28));
            if (fRate < 0f)
                fRate = 0f;
            else if (!(fRate < 100.0))
                fRate = 100f;
            Set(owner, 9, 3, ParamKey, fRate);
            RefreshIfPC(owner);
        }
        else if (nEvent == EventEnd)
        {
            Set(owner, 9, 3, ParamKey, 100f);
            RefreshIfPC(owner);
        }
    }

    /// <summary>
    /// sub_4A4940 (poison): every 2 s the value (never below 1 HP); a caster that died or left keeps
    /// no credit. Hit kind 2 with the state.
    /// </summary>
    private static void OnStatus04(Game? game, int nEvent, AbnormalStatus status, CharacterObject owner)
    {
        if (nEvent != EventTick)
            return;
        Game g = Need(game);
        if (unchecked(g.TickCount - status.LastTick) <= 2000)
            return;
        status.LastTick = g.TickCount;

        int nHP = owner.CurHP;
        int nLeft = nHP - unchecked((int)status.Dw38);
        if (nLeft <= 0)
            nLeft = 1;
        int nDamage = nHP - nLeft;
        if (nDamage <= 0)
            return;

        CharacterObject? caster = FindTickCaster(g, status);
        if (status.CasterLost)
        {
            caster = null;
        }
        else if (caster != null && IsDeadOrGone(caster))
        {
            status.CasterLost = true;
            caster = null;
        }
        owner.TakeDamage(g, caster, nDamage, nDamage, CharacterObject.HitKindState, status);
    }

    /// <summary>sub_4A49F0: the start stops the actions and sets motion 19; the end motion 0.</summary>
    private static void OnStatus06(Game? game, int nEvent, CharacterObject owner)
    {
        if (nEvent == EventStart)
        {
            Need(game).SkillEngine.StopActions(owner, 0);
            owner.SetMotionState(19, 0xFF, 0f);
        }
        else if (nEvent == EventEnd)
        {
            owner.SetMotionState(0, 0xFF, 0f);
        }
    }

    /// <summary>sub_4A4A50: the start stops a moving owner (with the notice).</summary>
    private static void OnStatus07(int nEvent, CharacterObject owner)
    {
        if (nEvent == EventStart && owner.Movement.IsMoving)
            owner.StopMove(owner.Movement.MoveAngle, true);
    }

    /// <summary>
    /// sub_4A4A90: the start (and a tick in speed state 1) slows the owner to 75 % with parameter
    /// 140 at 125 unless status 1 is active (speed state 8); the end in speed state 8 restores 100.
    /// </summary>
    private void OnStatus08(int nEvent, CharacterObject owner)
    {
        if (nEvent == EventEnd)
        {
            if (SpeedState != 8)
                return;
            Set(owner, 23, 3, ParamKey, 100f);
            Set(owner, 24, 3, ParamKey, 100f);
            Set(owner, 140, 3, ParamKey, 100f);
            owner.UpdateSpeed();
            owner.SendParam140();
            return;
        }
        if (nEvent == EventTick)
        {
            if (SpeedState != 1)
                return;
        }
        else if (nEvent != EventStart)
        {
            return;
        }
        // Not while status 01 is active.
        if ((Mask & 2) != 0)
            return;
        Set(owner, 23, 3, ParamKey, 75f);
        Set(owner, 24, 3, ParamKey, 75f);
        Set(owner, 140, 3, ParamKey, 125f);
        owner.UpdateSpeed();
        owner.SendParam140();
        SpeedState = 8;
    }

    /// <summary>
    /// The shared body of statuses 9 / 16: a living monster's command source gets event 20 at the
    /// start (status 9 with the caster) and event 21 at an end that was not a cure.
    /// </summary>
    private static void OnMonsterEvent(int nEvent, AbnormalStatus status, CharacterObject owner, int nKind)
    {
        if (nEvent == EventStart)
        {
            if (owner.IsMonster && owner.LifeState == 1)
                owner.OnCommandEvent(20, (uint)nKind, nKind == 9 ? status.CasterID : 0);
        }
        else if (nEvent == EventEnd)
        {
            if (!status.Cured && owner.IsMonster && owner.LifeState == 1)
                owner.OnCommandEvent(21, (uint)nKind, 0);
        }
    }

    /// <summary>sub_4A4C60: parameter 183 gets the value; the end removes it.</summary>
    private static void OnStatus10(int nEvent, AbnormalStatus status, CharacterObject owner)
    {
        if (nEvent == EventStart)
            Set(owner, 183, 0, ParamKey, status.Dw3C);
        else if (nEvent == EventEnd)
            owner.Params.Remove(183, ParamKey);
    }

    /// <summary>
    /// sub_4A4CC0 (bleed): the defences 5 / 6 lose the percent; every interval the damage of the
    /// state (once the caster is lost, it keeps the kill only for a lethal tick). Hit kind 2.
    /// </summary>
    private static void OnStatus11(Game? game, int nEvent, AbnormalStatus status, CharacterObject owner)
    {
        if (nEvent == EventStart)
        {
            Set(owner, 5, 1, ParamKey, -(float)status.Dw40);
            Set(owner, 6, 1, ParamKey, -(float)status.Dw40);
            RefreshIfPC(owner);
        }
        else if (nEvent == EventTick)
        {
            Game g = Need(game);
            if (unchecked(g.TickCount - status.LastTick) <= status.Interval)
                return;
            status.LastTick = g.TickCount;
            if (status.Dw38 == 0)
                return;

            CharacterObject? caster = FindTickCaster(g, status);
            bool bCompare = true;
            if (!status.CasterLost)
            {
                if (caster != null && IsDeadOrGone(caster))
                    status.CasterLost = true;
                else
                    bCompare = false;
            }
            if (bCompare && unchecked((uint)owner.CurHP) > status.Dw38)
                caster = null;
            int nDamage = unchecked((int)status.Dw38);
            owner.TakeDamage(g, caster, nDamage, nDamage, CharacterObject.HitKindState, status);
        }
        else if (nEvent == EventEnd)
        {
            owner.Params.Remove(5, ParamKey);
            owner.Params.Remove(6, ParamKey);
            RefreshIfPC(owner);
        }
    }

    /// <summary>sub_4A4E20: parameter 11 loses the percent; the end removes it.</summary>
    private static void OnStatus13(int nEvent, AbnormalStatus status, CharacterObject owner)
    {
        if (nEvent == EventStart)
        {
            Set(owner, 11, 1, ParamKey, -(float)status.Dw48);
            RefreshIfPC(owner);
        }
        else if (nEvent == EventEnd)
        {
            owner.Params.Remove(11, ParamKey);
            RefreshIfPC(owner);
        }
    }

    /// <summary>sub_4A4EC0 (stun): the start stops every action but the buffs and sets motion 9; the end motion 0.</summary>
    private static void OnStatus14(Game? game, int nEvent, CharacterObject owner)
    {
        if (nEvent == EventStart)
        {
            Need(game).SkillEngine.StopActions(owner, 1);
            owner.SetMotionState(9, 0xFF, 0f);
        }
        else if (nEvent == EventEnd)
        {
            owner.SetMotionState(0, 0xFF, 0f);
        }
    }

    /// <summary>sub_4A4F20: parameter 169 gets the value; the end sets 0.</summary>
    private static void OnStatus15(int nEvent, AbnormalStatus status, CharacterObject owner)
    {
        float fValue;
        if (nEvent == EventStart)
            fValue = status.Dw44;
        else if (nEvent == EventEnd)
            fValue = 0f;
        else
            return;
        Set(owner, 169, 0, ParamKey, fValue);
    }

    /// <summary>
    /// The shared body of statuses 17 / 18: the parameter loses the value, at most 30 % of what it
    /// has without the state; the end removes it.
    /// </summary>
    private static void OnReduceParam(int nEvent, AbnormalStatus status, CharacterObject owner, ushort wParam)
    {
        if (nEvent == EventStart)
        {
            owner.Params.Remove(wParam, ParamKey);
            int nBase = (int)owner.Params.GetValue(wParam);
            int nLimit = (int)(nBase - 0.3 * nBase);
            int nValue = unchecked((int)status.Dw34);
            if (nValue > nLimit)
                nValue = nLimit;
            Set(owner, wParam, 0, ParamKey, -nValue);
            RefreshIfPC(owner);
        }
        else if (nEvent == EventEnd)
        {
            owner.Params.Remove(wParam, ParamKey);
            RefreshIfPC(owner);
        }
    }

    /// <summary>sub_4A5000: parameters 178 / 179 lose the value (multiply); the end removes them.</summary>
    private static void OnStatus19(int nEvent, AbnormalStatus status, CharacterObject owner)
    {
        if (nEvent == EventStart)
        {
            Set(owner, 178, 2, ParamKey, -(float)status.Dw38);
            Set(owner, 179, 2, ParamKey, -(float)status.Dw38);
        }
        else if (nEvent == EventEnd)
        {
            owner.Params.Remove(178, ParamKey);
            owner.Params.Remove(179, ParamKey);
        }
    }

    /// <summary>sub_4A50B0: parameters 180 / 181 get the value (multiply); the end removes them.</summary>
    private static void OnStatus20(int nEvent, AbnormalStatus status, CharacterObject owner)
    {
        if (nEvent == EventStart)
        {
            Set(owner, 180, 2, ParamKey, status.Dw38);
            Set(owner, 181, 2, ParamKey, status.Dw38);
        }
        else if (nEvent == EventEnd)
        {
            owner.Params.Remove(180, ParamKey);
            owner.Params.Remove(181, ParamKey);
        }
    }

    /// <summary>
    /// The shared body of statuses 21 / 22: the rate parameter at 100 - value (at least 1), the
    /// recovery parameter gets the value, the consumption of a tick is the percent of the maximum;
    /// every 2 s it is consumed (as MP, flags 2); the end restores the rate.
    /// </summary>
    /// <remarks>The original consumes the amount as MP for both statuses (ConsumeHpMp(0, w30, 2)).</remarks>
    private static void OnDrain(Game? game, int nEvent, AbnormalStatus status, CharacterObject owner,
                                ushort wRateParam, ushort wValueParam, bool bMP)
    {
        if (nEvent == EventStart)
        {
            int nRate = 100 - unchecked((int)status.Dw2C);
            if (nRate <= 0)
                nRate = 1;
            Set(owner, wRateParam, 3, ParamKey, nRate);
            Set(owner, wValueParam, 0, ParamKey, status.Dw34);
            int nMax = bMP ? owner.MaxMP : owner.MaxHP;
            status.W30 = unchecked((ushort)(int)(nMax * (status.Dw38 / 100.0)));
            RefreshIfPC(owner);
        }
        else if (nEvent == EventTick)
        {
            Game g = Need(game);
            if (unchecked(g.TickCount - status.LastTick) <= 2000)
                return;
            status.LastTick = g.TickCount;
            owner.ConsumeHpMp(0, status.W30, 2);
        }
        else if (nEvent == EventEnd)
        {
            Set(owner, wRateParam, 3, ParamKey, 100f);
            owner.Params.Remove(wValueParam, ParamKey);
            RefreshIfPC(owner);
        }
    }

    /// <summary>sub_4A5620 ('tb'): an end that was not a cure, of a living owner, deals the damage (CGCharSkillBlock::OnStatus24End).</summary>
    private static void OnStatus24(Game? game, int nEvent, AbnormalStatus status, CharacterObject owner)
    {
        if (nEvent == EventEnd && !status.Cured && owner.LifeState == 1)
            Need(game).SkillEngine.OnStatus24End(owner, status);
    }
}
