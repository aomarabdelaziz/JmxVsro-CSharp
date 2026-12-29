using JmxVsro.GameServer.Objects.Params;

namespace JmxVsro.GameServer.Objects;

// The parameters of a player (CGObjPC::vf346 and the tables of GObjPC.cpp).
public sealed partial class PlayerCharacter
{
    /// <summary>
    /// g_afPCResistRate (0xC640D0): the resistance rates of the six elements, the pairs of the
    /// parameters 38 + i / 44 + i.
    /// </summary>
    private static readonly float[,] s_resistRates =
    {
        { 0.032f, 0.052f },
        { 0.027f, 0.043f },
        { 0.042f, 0.067f },
        { 0.034f, 0.055f },
        { 0.025f, 0.039f },
        { 0.03f, 0.049f },
    };

    // g_fPCSpeedRatio of the load context.
    private float _speedRatio = 1f;

    /// <summary>
    /// CGObjPC::vf346 (0x4E3200): the parameters of the player: the speeds of the reference scaled
    /// by PCSpeedRatio, the links that make the stats from strength / intellect and the level, the
    /// element resistances, the fixed rates, the level, strength and intellect of the record, the
    /// level factor 1.02 ^ (level - 1); with <paramref name="dwArg1"/> 1 the keeper is updated and
    /// the speeds sent before the last fixed values.
    /// </summary>
    protected override void LoadRefParams(uint dwArg1)
    {
        ParamKeeper p = Params;
        p.Set(0x17, ParamCategory.Base, 0, _speedRatio * (Ref?.Speed1 ?? 0));
        p.Set(0x18, ParamCategory.Base, 0, _speedRatio * (Ref?.Speed2 ?? 0));

        p.Link(0x36, 3, ParamCategory.Base);
        p.Link(0x37, 4, ParamCategory.Base);
        p.Link(0x34, 0x36, ParamCategory.Base);
        p.Link(0x35, 0x37, ParamCategory.Base);
        p.Set(52, ParamCategory.Percent, 0, 1000f);
        p.Set(53, ParamCategory.Percent, 0, 1000f);
        p.Link(1, 0x34, ParamCategory.Base);
        p.Link(2, 0x35, ParamCategory.Base);
        p.Link(0x15, 5, ParamCategory.Base);
        p.Link(0x16, 6, ParamCategory.Base);
        p.Link(1, 0x15, ParamCategory.Base);
        p.Link(2, 0x16, ParamCategory.Base);
        p.Link(0x11, 0x0D, ParamCategory.Base);
        p.Link(0x12, 0x0E, ParamCategory.Base);
        p.Link(0x13, 0x0F, ParamCategory.Base);
        p.Link(0x14, 0x10, ParamCategory.Base);
        p.Link(1, 0x11, ParamCategory.Base);
        p.Link(1, 0x12, ParamCategory.Base);
        p.Link(2, 0x13, ParamCategory.Base);
        p.Link(2, 0x14, ParamCategory.Base);
        p.Link(0x22, 0x11, ParamCategory.Percent);
        p.Link(0x24, 0x12, ParamCategory.Percent);
        p.Link(0x23, 0x13, ParamCategory.Percent);
        p.Link(0x25, 0x14, ParamCategory.Percent);
        p.Link(0x32, 0x15, ParamCategory.Percent);
        p.Link(0x33, 0x16, ParamCategory.Percent);
        p.Link(0x3A, 0x32, ParamCategory.Base);
        p.Link(0x3B, 0x33, ParamCategory.Base);
        p.Set(58, ParamCategory.Base, 0, 0f);
        p.Set(59, ParamCategory.Base, 0, 0f);
        for (int i = 0; i < 6; i++)
        {
            p.Link((ushort)(i + 38), 0x32, ParamCategory.Base);
            p.Link((ushort)(i + 44), 0x33, ParamCategory.Base);
            p.Set((ushort)(i + 38), ParamCategory.Base, 0, (float)(s_resistRates[i, 0] * 100.0));
            p.Set((ushort)(i + 44), ParamCategory.Base, 0, (float)(s_resistRates[i, 1] * 100.0));
        }
        p.Set(34, ParamCategory.Base, 0, 30.599998f);   // flt_B462A8 0x41F4CCCC (not 30.6f)
        p.Set(36, ParamCategory.Base, 0, 34.2f);
        p.Set(35, ParamCategory.Base, 0, 49.0f);
        p.Set(37, ParamCategory.Base, 0, 54.8f);
        p.Set(33, ParamCategory.Base, 0, 15.0f);
        p.Set(11, ParamCategory.Base, 0, 10.0f);
        p.Set(9, ParamCategory.Base, 0, 10.0f);
        p.Link(0, 0x0B, ParamCategory.Base);
        p.Link(0, 9, ParamCategory.Base);

        p.Set(ParamID.Level, ParamCategory.Base, 0, Record.CurLevel);
        p.Set(ParamID.Strength, ParamCategory.Base, 0, (ushort)Record.Strength);
        p.Set(ParamID.Intellect, ParamCategory.Base, 0, (ushort)Record.Intellect);

        float fFactor = (float)Math.Pow(1.02, Level - 1);
        float fRate = (float)(fFactor * 100.0);
        p.Set(54, ParamCategory.Percent, 0, fRate);
        p.Set(55, ParamCategory.Percent, 0, fRate);
        if (dwArg1 == 1)
        {
            p.Update();
            UpdateSpeed();
        }
        p.Set(ParamID.Param140, ParamCategory.Base, 0, 100f);
        p.Set(141, ParamCategory.Base, 0, 100f);
        p.Set(60, ParamCategory.Base, 0, 60f);
        p.Set(194, ParamCategory.Base, 0, 0f);
        p.Set(196, ParamCategory.Base, 0, 0f);
        p.Set(197, ParamCategory.Base, 0, 0f);
        p.Set(195, ParamCategory.Base, 0, 0f);
        p.Set(198, ParamCategory.Base, 0, 0f);
        p.Set(199, ParamCategory.Base, 0, 0f);
        p.Set(200, ParamCategory.Base, 0, 0f);
    }
}
