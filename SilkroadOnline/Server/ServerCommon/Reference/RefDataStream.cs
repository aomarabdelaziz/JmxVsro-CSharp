using OpenVSRO.ServerCommon.Util;

namespace OpenVSRO.ServerCommon.Reference;

/// <summary>
/// sDataStream (RefDataMisc.h, 0x28 bytes): one "[TAG:NAME,...]" parameter of a 3/3/13/14 or
/// 3/3/13/15 item (RefObjItem_ParseDataStreams 0x655fa0). <see cref="Parse"/> reads the parameter
/// after its tag and moves the position past it; false (after an assert) when a part is missing.
/// </summary>
public abstract class RefDataStream
{
    /// <summary>TARGET_A.</summary>
    public const int TargetA = 0;
    /// <summary>TARGET_P.</summary>
    public const int TargetP = 1;

    /// <summary>The stream tag (m_dw04: 'UIU1' .. 'BCS1').</summary>
    public uint Tag { get; }

    /// <summary>m_strName.</summary>
    public string Name { get; internal set; } = string.Empty;

    /// <summary>m_nTarget: <see cref="TargetA"/> / <see cref="TargetP"/>; -1 before it is parsed (not initialised in the original).</summary>
    public int Target { get; internal set; } = -1;

    private protected RefDataStream(uint dwTag) => Tag = dwTag;

    internal abstract bool Parse(string strData, ref int nPos);

    /// <summary>sDataStream_ParseTargetAP (0x655650): "A" or "P"; anything else asserts.</summary>
    internal void ParseTarget(string strToken)
    {
        if (strToken == "A")
            Target = TargetA;
        else if (strToken == "P")
            Target = TargetP;
        else
            ServerCommonDiagnostics.AssertFail("sDataStream::ParseTarget " + strToken);
    }

    /// <summary>
    /// sDataStream_ExtractToken (0x655520): skips the blanks at <paramref name="nPos"/>, then the
    /// prefix length, and copies the text up to <paramref name="delim"/>; the position after the
    /// delimiter, -1 when the position is past the end or there is no delimiter. The prefix is
    /// only counted, not checked.
    /// </summary>
    internal static int ExtractToken(string strData, int nPos, string? prefix, string delim, ref string strOut)
    {
        if (nPos < 0)
            return -1;
        int nStart = nPos;
        while (nStart < strData.Length && strData[nStart] == ' ')
            ++nStart;
        if (strData.Length < nStart)
            return -1;
        int nPrefix = prefix?.Length ?? 0;
        int nFrom = nStart + nPrefix;
        if (nFrom > strData.Length)
            return -1;
        int nDelim = strData.IndexOf(delim, nFrom, StringComparison.Ordinal);
        if (nDelim < 0)
            return -1;
        strOut = strData.Substring(nFrom, nDelim - nFrom);
        return nDelim + delim.Length;
    }

    private protected static bool Next(string strData, ref int nPos, string delim, ref string strToken)
    {
        nPos = ExtractToken(strData, nPos, null, delim, ref strToken);
        if (nPos == -1)
        {
            ServerCommonDiagnostics.AssertFail("sDataStream: missing '" + delim + "'");
            return false;
        }
        return true;
    }

    /// <summary>
    /// Util_PackFourCC (0x48ce00): up to 4 characters right aligned, the first in the high byte. An
    /// empty or longer text asserts (a longer one gives 0 here; the original writes past its buffer).
    /// </summary>
    public static uint PackFourCC(string str)
    {
        if (str.Length == 0 || str.Length > 4)
        {
            ServerCommonDiagnostics.AssertFail("Util_PackFourCC " + str);
            if (str.Length > 4)
                return 0;
        }
        uint dw = 0;
        foreach (char c in str)
            dw = (dw << 8) | (byte)c;
        return dw;
    }

    /// <summary>RefObjItem_CreateDataStream: the stream object of a tag, null for an unknown tag.</summary>
    internal static RefDataStream? Create(uint dwTag) => dwTag switch
    {
        TagUIU => new RefUsedObjectUnLimit(TagUIU),
        TagUSU => new RefUsedObjectUnLimit(TagUSU),
        TagPSU => new RefDataStreamPSU(),
        TagUIL => new RefUsedObjectLimit(TagUIL),
        TagUSL => new RefUsedObjectLimit(TagUSL),
        TagUQL => new RefUsedObjectLimit(TagUQL),
        TagBFI => new RefDataStreamBuffItem(),
        TagBCS => new RefDataStreamCharacterStatus(),
        _ => null,
    };

    /// <summary>'UIU1'.</summary>
    public const uint TagUIU = 0x55495531;
    /// <summary>'USU1'.</summary>
    public const uint TagUSU = 0x55535531;
    /// <summary>'PSU1'.</summary>
    public const uint TagPSU = 0x50535531;
    /// <summary>'UIL1'.</summary>
    public const uint TagUIL = 0x55494C31;
    /// <summary>'USL1'.</summary>
    public const uint TagUSL = 0x55534C31;
    /// <summary>'UQL1'.</summary>
    public const uint TagUQL = 0x55514C31;
    /// <summary>'BFI1'.</summary>
    public const uint TagBFI = 0x42464931;
    /// <summary>'BCS1'.</summary>
    public const uint TagBCS = 0x42435331;
}

/// <summary>UsedObjectUnLimit (UIU / USU, Parse 0x655690): "[NAME]", target P.</summary>
public class RefUsedObjectUnLimit : RefDataStream
{
    internal RefUsedObjectUnLimit(uint dwTag)
        : base(dwTag)
    {
    }

    internal override bool Parse(string strData, ref int nPos)
    {
        string strToken = string.Empty;
        if (!Next(strData, ref nPos, "]", ref strToken))
            return false;
        Name = strToken;
        Target = TargetP;
        return true;
    }
}

/// <summary>PSU (Parse 0x655790): "[NAME,VALUE]", target P.</summary>
public sealed class RefDataStreamPSU : RefUsedObjectUnLimit
{
    internal RefDataStreamPSU()
        : base(TagPSU)
    {
    }

    /// <summary>m_nValue.</summary>
    public int Value { get; private set; }

    internal override bool Parse(string strData, ref int nPos)
    {
        string strToken = string.Empty;
        if (!Next(strData, ref nPos, ",", ref strToken))
            return false;
        Name = strToken;
        Target = TargetP;
        if (!Next(strData, ref nPos, "]", ref strToken))
            return false;
        Value = RefText.Atoi(strToken);
        return true;
    }
}

/// <summary>UsedObjectLimit (UIL / USL / UQL, Parse 0x655910): "[NAME,A|P,VALUE1,VALUE2]".</summary>
public sealed class RefUsedObjectLimit : RefDataStream
{
    internal RefUsedObjectLimit(uint dwTag)
        : base(dwTag)
    {
    }

    /// <summary>m_nValue1.</summary>
    public int Value1 { get; private set; }
    /// <summary>m_nValue2.</summary>
    public int Value2 { get; private set; }

    internal override bool Parse(string strData, ref int nPos)
    {
        string strToken = string.Empty;
        if (!Next(strData, ref nPos, ",", ref strToken))
            return false;
        Name = strToken;
        if (!Next(strData, ref nPos, ",", ref strToken))
            return false;
        ParseTarget(strToken);
        if (!Next(strData, ref nPos, ",", ref strToken))
            return false;
        Value1 = RefText.Atoi(strToken);
        if (!Next(strData, ref nPos, "]", ref strToken))
            return false;
        Value2 = RefText.Atoi(strToken);
        return true;
    }
}

/// <summary>BUFF_ITEM ('BFI1', Parse 0x655ac0): "[NAME,A|P,VALUE]".</summary>
public sealed class RefDataStreamBuffItem : RefDataStream
{
    internal RefDataStreamBuffItem()
        : base(TagBFI)
    {
    }

    /// <summary>m_nValue.</summary>
    public int Value { get; private set; }

    internal override bool Parse(string strData, ref int nPos)
    {
        string strToken = string.Empty;
        if (!Next(strData, ref nPos, ",", ref strToken))
            return false;
        Name = strToken;
        if (!Next(strData, ref nPos, ",", ref strToken))
            return false;
        ParseTarget(strToken);
        if (!Next(strData, ref nPos, "]", ref strToken))
            return false;
        Value = RefText.Atoi(strToken);
        return true;
    }
}

/// <summary>BUF_CHARACTER_STATUS ('BCS1', Parse 0x655c40): "[NAME,A|P,VALUE,V1,V2,V3,V4,V5]".</summary>
public sealed class RefDataStreamCharacterStatus : RefDataStream
{
    private readonly List<int> _status = [];

    internal RefDataStreamCharacterStatus()
        : base(TagBCS)
    {
    }

    /// <summary>m_nValue.</summary>
    public int Value { get; private set; }

    /// <summary>m_vecStatus: the five values.</summary>
    public IReadOnlyList<int> Status => _status;

    internal override bool Parse(string strData, ref int nPos)
    {
        string strToken = string.Empty;
        if (!Next(strData, ref nPos, ",", ref strToken))
            return false;
        Name = strToken;
        if (!Next(strData, ref nPos, ",", ref strToken))
            return false;
        ParseTarget(strToken);
        if (!Next(strData, ref nPos, ",", ref strToken))
            return false;
        Value = RefText.Atoi(strToken);
        for (int i = 0; i < 4; ++i)
        {
            if (!Next(strData, ref nPos, ",", ref strToken))
                return false;
            _status.Add(RefText.Atoi(strToken));
        }
        if (!Next(strData, ref nPos, "]", ref strToken))
            return false;
        _status.Add(RefText.Atoi(strToken));
        return true;
    }
}

/// <summary>
/// RefObjItemLinkTables (0x24 bytes, ctor 0x48ea10 / dtor 0x48ea80): the data streams of an
/// item by name: target A, target P, and all of them.
/// </summary>
public sealed class RefObjItemLinkTables
{
    private readonly SortedDictionary<string, RefDataStream> _a = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, RefDataStream> _p = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, RefDataStream> _all = new(StringComparer.Ordinal);

    /// <summary>mapA: the streams of target A.</summary>
    public IReadOnlyDictionary<string, RefDataStream> A => _a;
    /// <summary>mapP: the streams of target P.</summary>
    public IReadOnlyDictionary<string, RefDataStream> P => _p;
    /// <summary>mapAll: every stream.</summary>
    public IReadOnlyDictionary<string, RefDataStream> All => _all;

    private static void Insert(SortedDictionary<string, RefDataStream> map, RefDataStream stream)
    {
        // A name that is already there asserts and keeps the first.
        if (!map.TryAdd(stream.Name, stream))
            ServerCommonDiagnostics.AssertFail("RefObjItemLinkTables: duplicate " + stream.Name);
    }

    /// <summary>
    /// RefObjItem_ParseDataStreams (0x655fa0): the "[TAG:...],[TAG:...]" parameter into the
    /// tables (tags UIU1 USU1 PSU1 UIL1 USL1 UQL1 BFI1 BCS1). An unknown tag or a parse error
    /// asserts and ends the list.
    /// </summary>
    internal void ParseDataStreams(string strDesc)
    {
        if (strDesc.Length > 0x80)
            ServerCommonDiagnostics.AssertFail("RefObjItem_ParseDataStreams: parameter longer than 0x80");
        string strTag = string.Empty;
        int nPos = RefDataStream.ExtractToken(strDesc, 0, null, "[", ref strTag);
        for (;;)
        {
            nPos = RefDataStream.ExtractToken(strDesc, nPos, null, ":", ref strTag);
            RefDataStream? stream = RefDataStream.Create(RefDataStream.PackFourCC(strTag));
            if (stream == null)
            {
                // An unknown tag ends the list (the original calls Parse through NULL).
                ServerCommonDiagnostics.AssertFail("RefObjItem_ParseDataStreams: unknown tag " + strTag);
                ServerCommonDiagnostics.AssertFail("RefObjItem_ParseDataStreams: no stream");
                return;
            }
            if (!stream.Parse(strDesc, ref nPos))
            {
                ServerCommonDiagnostics.AssertFail("RefObjItem_ParseDataStreams: parse " + strTag);
                return;
            }
            Insert(_all, stream);
            if (stream.Target == RefDataStream.TargetA)
                Insert(_a, stream);
            else if (stream.Target == RefDataStream.TargetP)
                Insert(_p, stream);
            else
                ServerCommonDiagnostics.AssertFail("RefObjItem_ParseDataStreams: target");
            nPos = RefDataStream.ExtractToken(strDesc, nPos, ",", "[", ref strTag);
            if (nPos == -1)
                return;
        }
    }
}
