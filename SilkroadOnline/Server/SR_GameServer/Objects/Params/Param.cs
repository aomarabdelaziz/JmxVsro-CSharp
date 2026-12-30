using System.Globalization;

namespace JmxVsro.GameServer.Objects.Params;

/// <summary>
/// The modifiers of one category of a parameter (CParamElementCategory, 0x20 bytes): the value of
/// each key (the source that set it), in key order, and their sum by the category, cached until the
/// next change.
/// </summary>
/// <remarks>The original's pool (s_Pool, 500 per block) is not kept: categories are small objects.</remarks>
internal sealed class ParamModifiers(ParamCategory kind)
{
    // std::map<DWORD, PARAM_ELEMENT>: the order matters, the products below run in key order.
    // Deviation (memory): a sorted array instead of a map; most categories hold one modifier.
    private (uint Key, float Value)[] _values = [];
    private int _count;
    private bool _dirty;
    private float _value;

    public ParamCategory Kind { get; } = kind;
    public int Count => _count;

    /// <summary>sub_4B2D60: sets the modifier of the key.</summary>
    public void Set(uint dwKey, float fValue)
    {
        int n = IndexOf(dwKey);
        if (n >= 0)
        {
            _values[n].Value = fValue;
        }
        else
        {
            n = ~n;
            if (_count == _values.Length)
                Array.Resize(ref _values, _count == 0 ? 1 : _count * 2);
            Array.Copy(_values, n, _values, n + 1, _count - n);
            _values[n] = (dwKey, fValue);
            ++_count;
        }
        _dirty = true;
    }

    // The place of the key, or the complement of the place it belongs at.
    private int IndexOf(uint dwKey)
    {
        int nLow = 0, nHigh = _count - 1;
        while (nLow <= nHigh)
        {
            int n = (nLow + nHigh) >> 1;
            uint dw = _values[n].Key;
            if (dw == dwKey)
                return n;
            if (dw < dwKey)
                nLow = n + 1;
            else
                nHigh = n - 1;
        }
        return ~nLow;
    }

    /// <summary>sub_4B2E00: drops the modifier of the key; false when there is none.</summary>
    public bool Remove(uint dwKey)
    {
        int n = IndexOf(dwKey);
        if (n < 0)
            return false;
        --_count;
        Array.Copy(_values, n + 1, _values, n, _count - n);
        _dirty = true;
        return true;
    }

    /// <summary>sub_4B30D0: the modifier of the key, 0 when there is none.</summary>
    public float Get(uint dwKey) => IndexOf(dwKey) is >= 0 and var n ? _values[n].Value : 0f;

    /// <summary>
    /// sub_4B2E60: the sum by the category (percent: a product of value / 100 from 100; multiply: a
    /// product of 1 + value / 100, the first one taken as it is; else the plain sum), in the
    /// original's float / double steps.
    /// </summary>
    public float Calc()
    {
        if (!_dirty)
            return _value;
        float fValue = Kind == ParamCategory.Percent ? 100f : 0f;
        for (int i = 0; i < _count; i++)
        {
            float fModifier = _values[i].Value;
            if (Kind == ParamCategory.Percent)
            {
                fValue = (float)(fModifier * fValue / 100.0);
            }
            else if (Kind == ParamCategory.Multiply)
            {
                double dValue = fModifier / 100.0 + 1.0;
                if (fValue != 0f)
                    dValue *= fValue;
                fValue = (float)dValue;
            }
            else
            {
                fValue = fModifier + fValue;
            }
        }
        _value = fValue;
        _dirty = false;
        return fValue;
    }
}

/// <summary>
/// One parameter of a character (CParam, 0x3C bytes): its value from the base value and up to four
/// categories of modifiers, clamped to the definition. A parameter can be linked to others: its
/// value is then a modifier of each linked parameter, under this parameter as the key.
/// </summary>
/// <remarks>
/// The original keys a link's modifier by the address of the source CParam. The port uses
/// <see cref="LinkKey"/> instead: 0xFFFF0000 plus the order the keeper made the parameter in, so
/// the link modifiers sort after the small keys of the sources (skills, items, slots) as heap
/// addresses do, and among themselves in the order they were made. The pool is not kept.
/// </remarks>
public sealed class Param
{
    private const string ParamKeeperFile = "D:\\WORK2005\\Source\\SilkroadOnline\\Server\\SR_GameServer\\GParamKeeper.cpp";

    // The four categories, inside the parameter.
    [System.Runtime.CompilerServices.InlineArray(4)]
    private struct Categories
    {
        private ParamModifiers? _first;
    }

    private Categories _categories;
    // std::map<CParam*, PARAM_LINK>: each target once, with the category its modifier goes to.
    private List<(Param Target, ParamCategory Kind)>? _links;
    private bool _dirty;
    private float _value;

    /// <summary>sub_4B2F40: the definition, no categories.</summary>
    internal Param(ushort wID, uint dwLinkKey, float fMin, float fMax, float fBase, float fNeutral)
    {
        ID = wID;
        LinkKey = dwLinkKey;
        Min = fMin;
        Max = fMax;
        Base = fBase;
        Neutral = fNeutral;
        _value = fBase;
    }

    /// <summary>+18 m_wID.</summary>
    public ushort ID { get; }
    /// <summary>The key of this parameter's modifiers in the linked parameters (see remarks).</summary>
    public uint LinkKey { get; }
    /// <summary>+20 the minimum.</summary>
    public float Min { get; }
    /// <summary>+24 the maximum.</summary>
    public float Max { get; }
    /// <summary>+28 the value without modifiers.</summary>
    public float Base { get; }
    /// <summary>+2C a modifier of this value is not set.</summary>
    public float Neutral { get; }
    /// <summary>+1A the value must be computed again.</summary>
    public bool IsDirty => _dirty;

    /// <summary>sub_4B33A0: the value, computed again when dirty.</summary>
    public float Value
    {
        get
        {
            if (_dirty)
                Calc();
            return _value;
        }
    }

    /// <summary>
    /// sub_4B3000: sets the modifier of the key in the category (made when needed) and passes the
    /// new value to the links; nothing for the neutral value.
    /// </summary>
    public void SetModifier(ParamCategory kind, uint dwKey, float fValue)
    {
        if (Neutral == fValue)
            return;
        (_categories[(int)kind] ??= new ParamModifiers(kind)).Set(dwKey, fValue);
        _dirty = true;
        UpdateLinks();
    }

    /// <summary>sub_4B3060: links the target (its category <paramref name="kind"/>) once.</summary>
    public void AddLink(Param target, ParamCategory kind)
    {
        _links ??= [];
        foreach ((Param linked, _) in _links)
        {
            if (linked == target)
                return;
        }
        _links.Add((target, kind));
    }

    /// <summary>sub_4B3130: the value goes to every linked parameter.</summary>
    public void UpdateLinks()
    {
        if (_links == null)
            return;
        for (int i = 0; i < _links.Count; i++)
            _links[i].Target.SetModifier(_links[i].Kind, LinkKey, Value);
    }

    /// <summary>
    /// sub_4B31A0: drops the modifiers of the key from every category; true when one was dropped
    /// (then, with links, the value is computed and passed on).
    /// </summary>
    public bool Remove(uint dwKey)
    {
        bool bRemoved = false;
        foreach (ParamModifiers? category in _categories)
        {
            if (category != null)
                bRemoved |= category.Remove(dwKey);
        }
        if (bRemoved)
        {
            _dirty = true;
            if (_links is { Count: > 0 })
            {
                Calc();
                UpdateLinks();
            }
        }
        return bRemoved;
    }

    /// <summary>sub_4B33C0: the modifier of the key in the base category, 0 without one.</summary>
    public float GetBaseModifier(uint dwKey) => _categories[(int)ParamCategory.Base]?.Get(dwKey) ?? 0f;

    /// <summary>
    /// sub_4B3210: when dirty, the value from the categories: (base or the base sum) × (100 + rate) /
    /// 100, times the multiply product when it is not 0, times percent / 100; clamped to the minimum
    /// and maximum (a minimum above the maximum is logged and wins). No category: the base value.
    /// </summary>
    public void Calc()
    {
        if (!_dirty)
            return;
        float fBase = 0f, fRate = 0f, fMultiply = 0f, fPercent = 100f;
        bool bAny = false;
        if (_categories[0] is { } baseCategory) { fBase = baseCategory.Calc(); bAny = true; }
        if (_categories[1] is { } rate) { fRate = rate.Calc(); bAny = true; }
        if (_categories[2] is { } multiply) { fMultiply = multiply.Calc(); bAny = true; }
        if (_categories[3] is { } percent) { fPercent = percent.Calc(); bAny = true; }
        if (!bAny)
        {
            _dirty = false;
            _value = Base;
            return;
        }
        if (_categories[0] == null)
            fBase = Base;
        float fValue = (float)((fRate + 100.0) * fBase / 100.0);
        if (fMultiply != 0f)
            fValue = fValue == 0f ? fMultiply : fMultiply * fValue;
        fValue = (float)(fPercent / 100.0 * fValue);
        if (Max < Min)
        {
            NetEngineLog.Write(LogFlags.FatalToFile, string.Create(CultureInfo.InvariantCulture,
                $"CLAMP() ==> min({(double)Min:F3}) exceeded max({(double)Max:F3}) value), File: {ParamKeeperFile}, Line: 301"));
            fValue = Min;
        }
        if (Min > fValue)
            fValue = Min;
        else if (!(Max > fValue))
            fValue = Max;
        _value = fValue;
        _dirty = false;
    }
}
