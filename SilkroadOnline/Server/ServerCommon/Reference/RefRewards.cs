namespace JmxVsro.ServerCommon.Reference;

// The ranking rows (slots 0x40..0x45) and the quest / event reward rows (slots 0x64..0x67),
// RefDataQuest.cpp and ReferenceData.cpp. Column names the original does not give are named by
// the member's offset.

/// <summary>TAB_REFRANKING_*ACTIVITY (slots 0x40 / 0x42 / 0x44, RefRankingActivity).</summary>
public sealed class RefRankingActivity
{
    public byte Rank { get; internal set; }
    public string CharName { get; internal set; } = string.Empty;
    public byte B20 { get; internal set; }
    public uint Dw24 { get; internal set; }
    public byte B28 { get; internal set; }

    internal int Read(ref RefRowReader row)
    {
        Rank = row.ReadByte();
        CharName = row.ReadString();
        B20 = row.ReadByte();
        Dw24 = row.ReadUInt32();
        B28 = row.ReadByte();
        return Rank;
    }
}

/// <summary>TAB_REFRANKING_*CONTRIBUTION (slots 0x41 / 0x43 / 0x45, RefRankingContribution).</summary>
public sealed class RefRankingContribution
{
    public byte Rank { get; internal set; }
    public string CharName { get; internal set; } = string.Empty;
    public byte B20 { get; internal set; }
    public uint Dw24 { get; internal set; }

    internal int Read(ref RefRowReader row)
    {
        Rank = row.ReadByte();
        CharName = row.ReadString();
        B20 = row.ReadByte();
        Dw24 = row.ReadUInt32();
        return Rank;
    }
}

/// <summary>_RefQuestReward (slot 0x64, RefQuestReward): the reward of a quest.</summary>
public sealed class RefQuestReward
{
    public uint QuestID { get; internal set; }
    public byte B04 { get; internal set; }
    public byte B05 { get; internal set; }
    public uint Dw08 { get; internal set; }
    public uint Dw0C { get; internal set; }
    public uint Dw10 { get; internal set; }
    public uint Dw14 { get; internal set; }
    /// <summary>Above 0 only for the two temple quests.</summary>
    public int N18 { get; internal set; }
    public string QuestCodeName { get; internal set; } = string.Empty;
    public byte B38 { get; internal set; }
    public byte B39 { get; internal set; }
    public uint Dw3C { get; internal set; }
    public string Str40 { get; internal set; } = string.Empty;
    public uint Dw5C { get; internal set; }
    public string Str60 { get; internal set; } = string.Empty;
    public uint Dw7C { get; internal set; }
    public string Str80 { get; internal set; } = string.Empty;

    /// <summary>
    /// CRefRow::Read(RefQuestReward): rows in service of a known quest (slot 0x3C); eight columns
    /// are skipped. A positive N18 is allowed for TEMPLE_ANUBIS and TEMPLE_HAROERIS only.
    /// </summary>
    internal bool Read(ref RefRowReader row, ReferenceData data)
    {
        if (row.ReadByte() == 0)
            return false;
        QuestID = row.ReadUInt32();
        if (data.FindQuest(QuestID) == null)
            return false;
        row.Skip(8);
        Dw08 = row.ReadUInt32();
        Dw0C = row.ReadUInt32();
        Dw10 = row.ReadUInt32();
        Dw14 = row.ReadUInt32();
        N18 = row.ReadInt32();
        QuestCodeName = row.ReadString();
        B38 = row.ReadByte();
        B39 = row.ReadByte();
        B04 = row.ReadByte();
        B05 = row.ReadByte();
        Dw3C = row.ReadUInt32();
        Str40 = row.ReadString();
        Dw5C = row.ReadUInt32();
        Str60 = row.ReadString();
        Dw7C = row.ReadUInt32();
        Str80 = row.ReadString();
        // CompareStringA with no flags: a case-sensitive comparison.
        return N18 <= 0 || QuestCodeName is "TEMPLE_ANUBIS" or "TEMPLE_HAROERIS";
    }
}

/// <summary>_RefQuestRewardItems (slot 0x65, RefQuestRewardItemsRow): an item of a quest reward group.</summary>
public sealed class RefQuestRewardItem
{
    public uint QuestID { get; internal set; }
    /// <summary>The group of the item (the key of the group map).</summary>
    public byte B04 { get; internal set; }
    /// <summary>The object of the item code name column; 0 when unknown.</summary>
    public int ItemObjID { get; internal set; }
    public string Str0C { get; internal set; } = string.Empty;
    public uint Dw28 { get; internal set; }
    public uint Dw2C { get; internal set; }
    /// <summary>"xxx" or the code name of a rent item.</summary>
    public string Str30 { get; internal set; } = string.Empty;
    public uint Dw4C { get; internal set; }
    public string Str50 { get; internal set; } = string.Empty;
    public uint Dw6C { get; internal set; }
    public string Str70 { get; internal set; } = string.Empty;

    /// <summary>CRefRow::Read(RefQuestRewardItemsRow): rows in service of a known quest reward whose rent code is known.</summary>
    internal bool Read(ref RefRowReader row, ReferenceData data)
    {
        if (row.ReadByte() == 0)
            return false;
        QuestID = row.ReadUInt32();
        if (data.FindQuestReward(QuestID) == null)
            return false;
        row.Skip();
        B04 = row.ReadByte();
        string strItemCodeName = row.ReadString();
        Str0C = row.ReadString();
        Dw28 = row.ReadUInt32();
        Dw2C = row.ReadUInt32();
        Str30 = row.ReadString();
        Dw4C = row.ReadUInt32();
        Str50 = row.ReadString();
        Dw6C = row.ReadUInt32();
        Str70 = row.ReadString();
        ItemObjID = data.FindRefObjByCodeName(strItemCodeName)?.ID ?? 0;
        return data.IsKnownRentCode(Str30);
    }
}

/// <summary>_RefEventReward (slot 0x66, RefEventRewardRow): an event reward (IDs from 10000).</summary>
public sealed class RefEventReward
{
    public uint ID { get; internal set; }
    public byte B04 { get; internal set; }
    public byte B05 { get; internal set; }
    public uint Dw08 { get; internal set; }
    public uint Dw0C { get; internal set; }
    public uint Dw10 { get; internal set; }
    public uint Dw14 { get; internal set; }
    public byte B18 { get; internal set; }
    public byte B19 { get; internal set; }
    public uint Dw1C { get; internal set; }
    public string Str20 { get; internal set; } = string.Empty;
    public uint Dw3C { get; internal set; }
    public string Str40 { get; internal set; } = string.Empty;
    public uint Dw5C { get; internal set; }
    public string Str60 { get; internal set; } = string.Empty;

    /// <summary>CRefRow::Read(RefEventRewardRow): rows in service with an ID of 10000 and up; eight columns are skipped.</summary>
    internal bool Read(ref RefRowReader row)
    {
        if (row.ReadByte() == 0)
            return false;
        ID = row.ReadUInt32();
        if (ID < 10000)
            return false;
        row.Skip(8);
        Dw08 = row.ReadUInt32();
        Dw0C = row.ReadUInt32();
        Dw10 = row.ReadUInt32();
        Dw14 = row.ReadUInt32();
        B18 = row.ReadByte();
        B19 = row.ReadByte();
        B04 = row.ReadByte();
        B05 = row.ReadByte();
        Dw1C = row.ReadUInt32();
        Str20 = row.ReadString();
        Dw3C = row.ReadUInt32();
        Str40 = row.ReadString();
        Dw5C = row.ReadUInt32();
        Str60 = row.ReadString();
        return true;
    }
}

/// <summary>_RefEventRewardItems (slot 0x67, RefEventRewardItemsRow): an item of an event reward.</summary>
public sealed class RefEventRewardItem
{
    public uint EventRewardID { get; internal set; }
    public int ItemObjID { get; internal set; }
    public uint Dw08 { get; internal set; }
    public float F0C { get; internal set; }
    /// <summary>"xxx" or the code name of a rent item.</summary>
    public string Str10 { get; internal set; } = string.Empty;
    public uint Dw2C { get; internal set; }
    public string Str30 { get; internal set; } = string.Empty;
    public uint Dw4C { get; internal set; }
    public string Str50 { get; internal set; } = string.Empty;

    /// <summary>CRefRow::Read(RefEventRewardItemsRow): rows in service of a known reward and item whose rent code is known.</summary>
    internal bool Read(ref RefRowReader row, ReferenceData data)
    {
        if (row.ReadByte() == 0)
            return false;
        EventRewardID = row.ReadUInt32();
        if (data.FindEventReward(EventRewardID) == null)
            return false;
        row.Skip();
        string strItemCodeName = row.ReadString();
        Dw08 = row.ReadUInt32();
        F0C = row.ReadSingle();
        Str10 = row.ReadString();
        Dw2C = row.ReadUInt32();
        Str30 = row.ReadString();
        Dw4C = row.ReadUInt32();
        Str50 = row.ReadString();
        RefObjCommon? obj = data.FindRefObjByCodeName(strItemCodeName);
        if (obj == null)
            return false;
        ItemObjID = obj.ID;
        return data.IsKnownRentCode(Str10);
    }
}
