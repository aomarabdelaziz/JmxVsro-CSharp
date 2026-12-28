namespace JmxVsro.GameServer.Objects;

// The Hwan (berserk) gauge of a player (GObjPC.cpp: CGObjPC::AddHwanCount).
public sealed partial class PlayerCharacter
{
    /// <summary>HWAN_COUNT_MAX: the full berserk gauge (RemainHwanCount).</summary>
    public const byte HwanCountMax = 5;

    /// <summary>
    /// CGObjPC::AddHwanCount (GObjPC.cpp:5098): nothing for 0, nor a gain in body mode 1 (the
    /// berserk mode); the count is clamped to 0 .. <see cref="HwanCountMax"/>, and a change goes
    /// to the record and the client (stat update 4 with <paramref name="nArg"/>).
    /// </summary>
    public void AddHwanCount(int nValue, int nArg)
    {
        if (nValue == 0)
            return;
        if (nValue > 0 && BodyMode == 1)
            return;
        int nOld = Record.RemainHwanCount;
        int nCount = nOld + nValue;
        if (nCount < 0)
            nCount = 0;
        else if (nCount >= HwanCountMax)
            nCount = HwanCountMax;
        if (nCount == nOld)
            return;
        Record.RemainHwanCount = (byte)nCount;
        SendStatUpdate(4, unchecked((uint)nArg));
    }
}
