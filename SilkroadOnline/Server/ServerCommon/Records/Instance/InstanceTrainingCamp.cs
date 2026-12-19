using OpenVSRO.BSLib.DB;

namespace OpenVSRO.ServerCommon.Records;

/// <summary>
/// _TRAININGCAMP (CInstanceTrainingCamp: ctor 0x530600, dtor 0x530680, slots 2 / 3 0x523c20 /
/// 0x523c40, table description 0x63a190): an academy. Flags 0x5.
/// </summary>
public sealed class InstanceTrainingCamp : DBRecord
{
    /// <summary>The table description: ID (key), CreationDate (1), Rank (2), points and evaluation (3), comment (4).</summary>
    public static readonly DBRecordDescription Table = new("_TRAININGCAMP", DBTableFlags.Update | DBTableFlags.Flag04, () => new InstanceTrainingCamp(),
    [
        DBColumnDef.Int("ID", 0),
        DBColumnDef.Time("CreationDate", 1),
        DBColumnDef.Byte("Rank", 2),
        DBColumnDef.Int("GraduateCount", 3),
        DBColumnDef.Int("EvaluationPoint", 3),
        DBColumnDef.Time("LatestEvaluationDate", 3),
        DBColumnDef.String("CommentTitle", 4),
        DBColumnDef.String("Comment", 4),
    ]);

    /// <summary>An empty record.</summary>
    public InstanceTrainingCamp()
        : base(Table)
    {
    }

    /// <summary>ID (key).</summary>
    public int ID { get => GetInt32(0); set => SetInt32(0, value); }
    /// <summary>CreationDate (group 1).</summary>
    public DBTimestamp CreationDate { get => GetTimestamp(1); set => SetTimestamp(1, value); }
    /// <summary>Rank (group 2).</summary>
    public byte Rank { get => GetByte(2); set => SetByte(2, value); }
    /// <summary>GraduateCount (group 3).</summary>
    public int GraduateCount { get => GetInt32(3); set => SetInt32(3, value); }
    /// <summary>EvaluationPoint (group 3).</summary>
    public int EvaluationPoint { get => GetInt32(4); set => SetInt32(4, value); }
    /// <summary>LatestEvaluationDate (group 3).</summary>
    public DBTimestamp LatestEvaluationDate { get => GetTimestamp(5); set => SetTimestamp(5, value); }
    /// <summary>CommentTitle (group 4).</summary>
    public string CommentTitle { get => GetString(6); set => SetString(6, value); }
    /// <summary>Comment (group 4).</summary>
    public string Comment { get => GetString(7); set => SetString(7, value); }

    /// <summary>0x523c50: the values 0 through the setters, the dates zeroed and the texts cleared, then the dirty bits cleared.</summary>
    public override void InitData()
    {
        ID = 0;
        GraduateCount = 0;
        Rank = 0;
        EvaluationPoint = 0;
        StoreTime(1, default);
        StoreTime(5, default);
        StoreText(6, string.Empty);
        StoreText(7, string.Empty);
        ClearAllDirty();
    }
}

/// <summary>
/// _TRAININGCAMPMEMBER (CInstanceTrainingCampMember: ctor 0x530720, dtor 0x530790, slots 2 / 3
/// 0x523d10 / 0x523d30, table description 0x63abb0). Flags 0x5.
/// </summary>
public sealed class InstanceTrainingCampMember : DBRecord
{
    /// <summary>The table description: CampID, CharID (key), the levels (2), HonorPoint (3), the rest group 1.</summary>
    public static readonly DBRecordDescription Table = new("_TRAININGCAMPMEMBER", DBTableFlags.Update | DBTableFlags.Flag04,
        () => new InstanceTrainingCampMember(),
    [
        DBColumnDef.Int("CampID", 0),
        DBColumnDef.Int("CharID", 0),
        DBColumnDef.Int("RefObjID", 1),
        DBColumnDef.String("CharName", 1),
        DBColumnDef.Time("JoinDate", 1),
        DBColumnDef.Byte("MemberClass", 1),
        DBColumnDef.Byte("CharJoinedLevel", 1),
        DBColumnDef.Byte("CharCurLevel", 2),
        DBColumnDef.Byte("CharMaxLevel", 2),
        DBColumnDef.Int("HonorPoint", 3),
    ]);

    /// <summary>An empty record.</summary>
    public InstanceTrainingCampMember()
        : base(Table)
    {
    }

    /// <summary>CampID (key).</summary>
    public int CampID { get => GetInt32(0); set => SetInt32(0, value); }
    /// <summary>CharID (key).</summary>
    public int CharID { get => GetInt32(1); set => SetInt32(1, value); }
    /// <summary>RefObjID (group 1).</summary>
    public int RefObjID { get => GetInt32(2); set => SetInt32(2, value); }
    /// <summary>CharName (group 1).</summary>
    public string CharName { get => GetString(3); set => SetString(3, value); }
    /// <summary>JoinDate (group 1).</summary>
    public DBTimestamp JoinDate { get => GetTimestamp(4); set => SetTimestamp(4, value); }
    /// <summary>MemberClass (group 1).</summary>
    public byte MemberClass { get => GetByte(5); set => SetByte(5, value); }
    /// <summary>CharJoinedLevel (group 1).</summary>
    public byte CharJoinedLevel { get => GetByte(6); set => SetByte(6, value); }
    /// <summary>CharCurLevel (group 2).</summary>
    public byte CharCurLevel { get => GetByte(7); set => SetByte(7, value); }
    /// <summary>CharMaxLevel (group 2).</summary>
    public byte CharMaxLevel { get => GetByte(8); set => SetByte(8, value); }
    /// <summary>HonorPoint (group 3).</summary>
    public int HonorPoint { get => GetInt32(9); set => SetInt32(9, value); }

    /// <summary>0x523d40: the values 0 through the setters, JoinDate zeroed, CharName cleared, then the dirty bits cleared.</summary>
    public override void InitData()
    {
        CampID = 0;
        CharID = 0;
        RefObjID = 0;
        MemberClass = 0;
        CharJoinedLevel = 0;
        CharCurLevel = 0;
        CharMaxLevel = 0;
        HonorPoint = 0;
        StoreTime(4, default);
        StoreText(3, string.Empty);
        ClearAllDirty();
    }
}

/// <summary>
/// _TRAININGCAMPBUFFSTATUS (CInstanceTrainingCampBuffStatus: ctor 0x530810, dtor 0x530870, slots
/// 2 / 3 0x523ef0 / 0x523f10, table description 0x63bd20). Flags 0x5.
/// </summary>
public sealed class InstanceTrainingCampBuffStatus : DBRecord
{
    /// <summary>The table description: CampID, RecipientCharID, BuffSlotIdx (key), DonorCharID (2), StartingTime and BuffType (3), RemainBuffPoint (4).</summary>
    public static readonly DBRecordDescription Table = new("_TRAININGCAMPBUFFSTATUS", DBTableFlags.Update | DBTableFlags.Flag04,
        () => new InstanceTrainingCampBuffStatus(),
    [
        DBColumnDef.Int("CampID", 0),
        DBColumnDef.Int("RecipientCharID", 0),
        DBColumnDef.Int("BuffSlotIdx", 0),
        DBColumnDef.Int("DonorCharID", 2),
        DBColumnDef.Time("StartingTime", 3),
        DBColumnDef.Int("RemainBuffPoint", 4),
        DBColumnDef.Byte("BuffType", 3),
    ]);

    /// <summary>An empty record.</summary>
    public InstanceTrainingCampBuffStatus()
        : base(Table)
    {
    }

    /// <summary>CampID (key).</summary>
    public int CampID { get => GetInt32(0); set => SetInt32(0, value); }
    /// <summary>RecipientCharID (key).</summary>
    public int RecipientCharID { get => GetInt32(1); set => SetInt32(1, value); }
    /// <summary>BuffSlotIdx (key).</summary>
    public int BuffSlotIdx { get => GetInt32(2); set => SetInt32(2, value); }
    /// <summary>DonorCharID (group 2).</summary>
    public int DonorCharID { get => GetInt32(3); set => SetInt32(3, value); }
    /// <summary>StartingTime (group 3).</summary>
    public DBTimestamp StartingTime { get => GetTimestamp(4); set => SetTimestamp(4, value); }
    /// <summary>RemainBuffPoint (group 4).</summary>
    public int RemainBuffPoint { get => GetInt32(5); set => SetInt32(5, value); }
    /// <summary>BuffType (group 3).</summary>
    public byte BuffType { get => GetByte(6); set => SetByte(6, value); }

    /// <summary>0x523f20: CampID, RecipientCharID, DonorCharID, RemainBuffPoint and BuffType 0 through the setters, then the dirty bits cleared.</summary>
    public override void InitData()
    {
        CampID = 0;
        RecipientCharID = 0;
        DonorCharID = 0;
        RemainBuffPoint = 0;
        BuffType = 0;
        ClearAllDirty();
    }
}
