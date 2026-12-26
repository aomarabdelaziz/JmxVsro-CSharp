namespace JmxVsro.ServerCommon.Reference;

// The trigger, UI string and game world group rows (slots 0x6A..0x7B, CRefRow::Read in
// ReferenceData.cpp). Every reader returns the row's ID; 0 drops the row (Service 0 where the
// table has a Service column; an ID of 0 also asserts).

/// <summary>
/// A row of four strings under an ID (RefKeyValue4Str, 0x49a680): _RefUIString_Mt,
/// _RefTriggerConditionParam, _RefTriggerActionParam, _RefGameWorldGroup_Config.
/// </summary>
public sealed class RefKeyValueStrings
{
    public int ID { get; internal set; }
    public string GroupCodeName128 { get; internal set; } = string.Empty;
    public string ValueCodeName128 { get; internal set; } = string.Empty;
    public string Value { get; internal set; } = string.Empty;
    public string Type { get; internal set; } = string.Empty;

    /// <summary>RefKeyValue4Str::Read: Service, then the ID and the four strings.</summary>
    internal int ReadWithService(ref RefRowReader row) => row.Service() ? ReadColumns(ref row) : 0;

    /// <summary>CRefRow::Read(RefUIString): the ID and the four strings (no Service column).</summary>
    internal int ReadColumns(ref RefRowReader row)
    {
        ID = row.Id();
        GroupCodeName128 = row.ReadString();
        ValueCodeName128 = row.ReadString();
        Value = row.ReadString();
        Type = row.ReadString();
        return ID;
    }
}

/// <summary>
/// A binding row (RefTriggerBind, 12 bytes, 0x49a180): _RefGameWorldBindTriggerCategory,
/// _RefTriggerCategoryBindTrigger, _RefTriggerBindEvent / Condition / Action,
/// _RefGameWorldBindGameWorldGroup. ID1 is the owner, ID2 the bound row.
/// </summary>
public sealed class RefTriggerBind
{
    public int ID { get; internal set; }
    public int ID1 { get; internal set; }
    public int ID2 { get; internal set; }

    internal int Read(ref RefRowReader row)
    {
        if (!row.Service())
            return 0;
        ID = row.Id();
        ID1 = row.ReadInt32();
        ID2 = row.ReadInt32();
        return ID;
    }
}

/// <summary>_RefTriggerCategory (slot 0x6C).</summary>
public sealed class RefTriggerCategory
{
    public int ID { get; internal set; }
    public string CodeName128 { get; internal set; } = string.Empty;
    public string ObjName128 { get; internal set; } = string.Empty;
    public int IndexNumber { get; internal set; }

    internal int Read(ref RefRowReader row)
    {
        if (!row.Service())
            return 0;
        ID = row.Id();
        CodeName128 = row.ReadString();
        ObjName128 = row.ReadString();
        IndexNumber = row.ReadInt32();
        return ID;
    }
}

/// <summary>_RefTrigger (slot 0x6E).</summary>
public sealed class RefTrigger
{
    public int ID { get; internal set; }
    public string CodeName128 { get; internal set; } = string.Empty;
    public byte IsActive { get; internal set; }
    public byte IsRepeat { get; internal set; }
    public string Comment512 { get; internal set; } = string.Empty;
    public int IndexNumber { get; internal set; }

    internal int Read(ref RefRowReader row)
    {
        if (!row.Service())
            return 0;
        ID = row.Id();
        CodeName128 = row.ReadString();
        IsActive = row.ReadByte();
        IsRepeat = row.ReadByte();
        Comment512 = row.ReadString();
        IndexNumber = row.ReadInt32();
        return ID;
    }
}

/// <summary>_RefTriggerVariable (slot 0x6F).</summary>
public sealed class RefTriggerVariable
{
    public int ID { get; internal set; }
    public int BindTriggerID { get; internal set; }
    public string CodeName128 { get; internal set; } = string.Empty;
    public string Type { get; internal set; } = string.Empty;
    public int Value { get; internal set; }
    public string Comment129 { get; internal set; } = string.Empty;

    internal int Read(ref RefRowReader row)
    {
        if (!row.Service())
            return 0;
        ID = row.Id();
        BindTriggerID = row.ReadInt32();
        CodeName128 = row.ReadString();
        Type = row.ReadString();
        Value = row.ReadInt32();
        Comment129 = row.ReadString();
        return ID;
    }
}

/// <summary>_RefTriggerCommon (slot 0x73): an event, condition or action kind with its TypeID parts.</summary>
public sealed class RefTriggerCommon
{
    public int ID { get; internal set; }
    public string CodeName128 { get; internal set; } = string.Empty;
    public string ObjName128 { get; internal set; } = string.Empty;
    public short TID1 { get; internal set; }
    public short TID2 { get; internal set; }
    public short TID3 { get; internal set; }
    public short TID4 { get; internal set; }

    internal int Read(ref RefRowReader row)
    {
        if (!row.Service())
            return 0;
        ID = row.Id();
        CodeName128 = row.ReadString();
        ObjName128 = row.ReadString();
        TID1 = row.ReadInt16();
        TID2 = row.ReadInt16();
        TID3 = row.ReadInt16();
        TID4 = row.ReadInt16();
        return ID;
    }
}

/// <summary>_RefTriggerEvent (slot 0x74).</summary>
public sealed class RefTriggerEvent
{
    public int ID { get; internal set; }
    public int Value { get; internal set; }

    internal int Read(ref RefRowReader row)
    {
        if (!row.Service())
            return 0;
        ID = row.Id();
        Value = row.ReadInt32();
        return ID;
    }
}

/// <summary>_RefTriggerCondition (slot 0x75).</summary>
public sealed class RefTriggerCondition
{
    public int ID { get; internal set; }
    public int RefTriggerCommonID { get; internal set; }
    public string OnTrue { get; internal set; } = string.Empty;
    public string OnFalse { get; internal set; } = string.Empty;
    public short Sequence { get; internal set; }
    public string ParamGroupCodeName128 { get; internal set; } = string.Empty;

    internal int Read(ref RefRowReader row)
    {
        if (!row.Service())
            return 0;
        ID = row.Id();
        RefTriggerCommonID = row.ReadInt32();
        OnTrue = row.ReadString();
        OnFalse = row.ReadString();
        Sequence = row.ReadInt16();
        ParamGroupCodeName128 = row.ReadString();
        return ID;
    }
}

/// <summary>_RefTriggerAction (slot 0x76).</summary>
public sealed class RefTriggerAction
{
    public int ID { get; internal set; }
    public int RefTriggerCommonID { get; internal set; }
    public int Delay { get; internal set; }
    public string ParamGroupCodeName128 { get; internal set; } = string.Empty;

    internal int Read(ref RefRowReader row)
    {
        if (!row.Service())
            return 0;
        ID = row.Id();
        RefTriggerCommonID = row.ReadInt32();
        Delay = row.ReadInt32();
        ParamGroupCodeName128 = row.ReadString();
        return ID;
    }
}

/// <summary>_RefGameWorldGroup (slot 0x7A): no Service column.</summary>
public sealed class RefGameWorldGroup
{
    public int ID { get; internal set; }
    public string CodeName128 { get; internal set; } = string.Empty;
    public string ObjName128 { get; internal set; } = string.Empty;
    public string ConfigGroupCodeName128 { get; internal set; } = string.Empty;

    internal int Read(ref RefRowReader row)
    {
        ID = row.Id();
        CodeName128 = row.ReadString();
        ObjName128 = row.ReadString();
        ConfigGroupCodeName128 = row.ReadString();
        return ID;
    }
}
