using System.Globalization;
using JmxVsro.GameServer.Objects.Params;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Objects;

// HP / MP of a player (GObjPC.cpp: CGObjPC::RegenerateHPMP, CalcRegen, ClampToMax,
// CGObjPC::WriteVitalInfo, CGObjPC::SendVitalChange).
public sealed partial class PlayerCharacter
{
    // The source file of the CLAMP lines of GObjPC.cpp (s_szGObjPCFile).
    private const string GObjPCFile = "D:\\WORK2005\\Source\\SilkroadOnline\\Server\\SR_GameServer\\GObjPC.cpp";

    /// <inheritdoc/>
    protected override void StoreHP(int nHP) => Record.HP = nHP;
    /// <inheritdoc/>
    protected override void StoreMP(int nMP) => Record.MP = nMP;

    /// <summary>
    /// ClampToMax (CLAMP(nValue, 0, nMax) of GObjPC.cpp): a negative maximum is logged and taken.
    /// </summary>
    internal static int ClampToMax(int nValue, int nMax, int nLine)
    {
        if (nMax < 0)
        {
            NetEngineLog.Write(LogFlags.FatalToFile, string.Create(CultureInfo.InvariantCulture,
                $"CLAMP() ==> min({0.0:F3}) exceeded max({(double)nMax:F3}) value), File: {GObjPCFile}, Line: {nLine}"));
            nValue = 0;
        }
        else if (nValue < 0)
        {
            return 0;
        }
        if (nValue >= nMax)
            nValue = nMax;
        return nValue;
    }

    /// <summary>
    /// CalcRegen: the parameter's percent of the maximum (float, then the division in double), at
    /// least 1, at most half the maximum (CLAMP line <paramref name="nLine"/>).
    /// </summary>
    internal static int CalcRegen(ParamKeeper keeper, ushort wParam, int nMax, int nLine)
    {
        float fMax = unchecked((uint)nMax);
        int nValue = (int)(keeper.GetValue(wParam) * fMax / 100.0);
        if (nValue < 1)
            nValue = 1;
        return ClampToMax(nValue, (int)(fMax * 0.5), nLine);
    }

    /// <summary>
    /// CGObjPC::RegenerateHPMP (vf362, 0x4E2990): a living player outside a battle field with
    /// penalty points is hurt by the town guard instead; without the abnormal state 0x20, with
    /// something to fill and standing (motion 0) or sitting (4), the parameters 25 / 26 recover
    /// HP / MP (<see cref="CharacterObject.Recover"/>, <see cref="VitalFlags.Regen"/>).
    /// </summary>
    /// <remarks>
    /// The town guard's damage is 2 % of the maximum HP (TakeDamage, hit kind 0x400, no threat);
    /// nothing without the guard. The game is reached through the player's map.
    /// </remarks>
    protected override void RegenerateHPMP()
    {
        if (LifeState != 1)
            return;
        if (Record.PKPenaltyPoint > 0 && (Region?.Ref?.IsBattleField ?? 0) == 0)
        {
            int nDamage = (int)(MaxHP * 0.019999999552965164);
            if (Map?.Worlds.Game is { TownGuard: { } guard } game)
                TakeDamage(game, guard, nDamage, 0, 0x400);
            return;
        }
        if ((AbnormalMask & 0x20) != 0)
            return;
        int nMaxHP = MaxHP;
        int nMaxMP = MaxMP;
        if (nMaxHP == CurHP && nMaxMP == CurMP)
            return;
        if (MotionState != 0 && MotionState != 4)
            return;
        int nHP = 0;
        int nMP = 0;
        if (RegenHP)
            nHP = CalcRegen(Params, ParamID.RegenHP, nMaxHP, 3577);
        if (RegenMP)
            nMP = CalcRegen(Params, ParamID.RegenMP, nMaxMP, 3586);
        Recover(nHP, nMP, VitalFlags.Regen);
    }

    /// <summary>
    /// CGObjPC::WriteVitalInfo (vf310, 0x4E6330): HP above the maximum is lowered first; then the
    /// mode, HP (bit 0), MP (bit 1) and the abnormal states (bit 2).
    /// </summary>
    protected override void WriteVitalInfo(byte byMode, Msg msg)
    {
        if (CurHP > MaxHP)
            SetCurHP(MaxHP);
        msg.WriteByte(byMode);
        if ((byMode & 1) != 0)
            msg.WriteUInt32(unchecked((uint)CurHP));
        if ((byMode & 2) != 0)
            msg.WriteUInt32(unchecked((uint)CurMP));
        if ((byMode & 4) != 0)
            WriteAbnormalVitalInfo(msg);
    }

    /// <summary>
    /// CGObjPC::SendVitalChange (vf313, 0x4E3F30): the change of the character's slot, and every
    /// changed bit also to the client (0x3057: game ID, the dirty WORD, the values).
    /// </summary>
    public override byte SendVitalChange()
    {
        byte byMode = base.SendVitalChange();
        if (byMode != 0 && AllocClientMsg(MsgVitalChange) is { } msg)
        {
            msg.WriteUInt32(GameID).WriteUInt16(VitalDirty);
            WriteVitalInfo(byMode, msg);
            SendClientMsg(msg);
        }
        return byMode;
    }
}
