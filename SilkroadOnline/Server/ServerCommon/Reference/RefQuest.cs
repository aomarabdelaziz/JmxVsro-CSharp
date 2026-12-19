using OpenVSRO.BSLib.DB;
using OpenVSRO.ServerCommon.Util;

namespace OpenVSRO.ServerCommon.Reference;

/// <summary>A _RefQuest row (RefQuest, 236 bytes, the CRefQuest record columns; slot 0x3C).</summary>
public sealed class RefQuest
{
    /// <summary>Service (+0).</summary>
    public byte Service { get; internal set; }
    /// <summary>ID (+4): the key.</summary>
    public int ID { get; internal set; }
    /// <summary>CodeName (+8).</summary>
    public string CodeName { get; internal set; } = string.Empty;
    /// <summary>Level (+24).</summary>
    public byte Level { get; internal set; }
    /// <summary>DescName (+28).</summary>
    public string DescName { get; internal set; } = string.Empty;
    /// <summary>NameString (+44).</summary>
    public string NameString { get; internal set; } = string.Empty;
    /// <summary>PayString (+60).</summary>
    public string PayString { get; internal set; } = string.Empty;
    /// <summary>ContentsString (+7C).</summary>
    public string ContentsString { get; internal set; } = string.Empty;
    /// <summary>PayContents (+98).</summary>
    public string PayContents { get; internal set; } = string.Empty;
    /// <summary>NoticeNPC (+B4).</summary>
    public string NoticeNPC { get; internal set; } = string.Empty;
    /// <summary>NoticeCondition (+D0).</summary>
    public string NoticeCondition { get; internal set; } = string.Empty;

    /// <summary>RefQuest_LoadRow (0x497550): the ID, 0 out of service.</summary>
    internal int Read(ref RefRowReader row)
    {
        Service = row.ReadByte();
        if (Service == 0)
            return 0;
        ID = row.ReadInt32();
        CodeName = row.ReadString();
        Level = row.ReadByte();
        DescName = row.ReadString();
        NameString = row.ReadString();
        PayString = row.ReadString();
        ContentsString = row.ReadString();
        PayContents = row.ReadString();
        NoticeNPC = row.ReadString();
        NoticeCondition = row.ReadString();
        return ID;
    }

    /// <inheritdoc/>
    public override string ToString() => $"{ID} {CodeName}";
}

/// <summary>A _RefEvent row (RefEventRow, 60 bytes, RecCtor 0x4d3040; slot 0x54). Column names are not known.</summary>
public sealed class RefEvent
{
    /// <summary>ID (+0): the key.</summary>
    public uint ID { get; internal set; }
    /// <summary>Name (+4), in lower case.</summary>
    public string Name { get; internal set; } = string.Empty;
    /// <summary>str20 (+20).</summary>
    public string Str20 { get; internal set; } = string.Empty;

    /// <summary>
    /// RefData_ReadIdNameRow (0x493610): Service (BYTE), ID (0 asserts), Name, a string. A Name of
    /// 256 characters or more asserts and drops the row; else Name is stored in lower case.
    /// </summary>
    internal uint Read(ref RefRowReader row)
    {
        byte btService = row.ReadByte();
        if (btService == 0)
            return 0;
        ID = row.ReadUInt32();
        if (ID == 0)
            ServerCommonDiagnostics.AssertFail("ReferenceData.cpp(2209): dwID != 0");
        Name = row.ReadString();
        Str20 = row.ReadString();
        if (Name.Length >= 256)
        {
            ServerCommonDiagnostics.AssertFail("RefData_ReadIdNameRow: name too long");
            return 0;
        }
        Name = DBTable.LowerMbcs(Name);
        return ID;
    }
}
