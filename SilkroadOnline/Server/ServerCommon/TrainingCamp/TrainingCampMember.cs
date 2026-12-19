using OpenVSRO.BSNet;
using OpenVSRO.ServerCommon.Db;
using OpenVSRO.ServerCommon.Guilds;
using OpenVSRO.ServerCommon.Records;
using OpenVSRO.ServerCommon.Util;

namespace OpenVSRO.ServerCommon.TrainingCamp;

/// <summary>The member classes of a training camp (MemberClass of _TRAININGCAMPMEMBER).</summary>
public static class TrainingCampClass
{
    /// <summary>TRAINING_CAMP_CLASS_LEADER.</summary>
    public const byte Leader = 0;
    /// <summary>TRAINING_CAMP_CLASS_MENTOR.</summary>
    public const byte Mentor = 1;
    /// <summary>TRAINING_CAMP_CLASS_TRAINEE.</summary>
    public const byte Trainee = 2;
}

/// <summary>
/// One buff slot of a camp member (TrainingCampMemberBuffData, 12 bytes, pooled; ctor 0x45d6a0):
/// its _TRAININGCAMPBUFFSTATUS record.
/// </summary>
public sealed class TrainingCampMemberBuffData : PooledObject
{
    private readonly ShardDb? _db;

    /// <summary>A buff slot without record; <paramref name="db"/> takes the record back (null: the record is only dropped).</summary>
    public TrainingCampMemberBuffData(ShardDb? db)
    {
        _db = db;
    }

    /// <summary>+08 m_pRecord.</summary>
    public InstanceTrainingCampBuffStatus? Record { get; set; }

    /// <inheritdoc/>
    protected override string PoolName => "TrainingCampMemberBuffData";

    /// <inheritdoc/>
    protected override void ResetForPool() => DetachDBObject();

    /// <summary>0x45d930: the record back to _TRAININGCAMPBUFFSTATUS (when there is a shard DB) and cleared.</summary>
    public void DetachDBObject()
    {
        if (Record != null)
        {
            _db?.GetTable(ShardTableSlot.TrainingCampBuffStatus)?.FreeRecord(Record);
            Record = null;
        }
    }
}

/// <summary>
/// One member of a training camp (TrainingCampMember, 0x4C bytes, pooled; ctor 0x45d6c0): the
/// _TRAININGCAMPMEMBER record, the status, the user while online and the buff slots.
/// </summary>
public sealed class TrainingCampMember : PooledObject
{
    private readonly ShardDb? _db;

    /// <summary>TrainingCampMember::ctor (0x45d6c0): status -1, the rest 0. <paramref name="db"/>: the shard DB the records go back to.</summary>
    public TrainingCampMember(ShardDb? db)
    {
        _db = db;
    }

    /// <summary>+04 m_dwStatus: -1 when free (the low byte goes into the messages).</summary>
    public uint Status { get; set; } = uint.MaxValue;
    /// <summary>+08 m_dw08.</summary>
    public uint Dw08 { get; set; }
    /// <summary>+0C m_aw0C: four WORDs.</summary>
    public ushort[] Aw0C { get; } = new ushort[4];
    /// <summary>+14 m_nBuffType4: the buffs of type 4.</summary>
    public uint BuffType4Count { get; set; }
    /// <summary>+18 m_dwBuffType12: 1 with a buff of type 1 or 2.</summary>
    public uint BuffType12 { get; set; }
    /// <summary>+34 m_pRecord.</summary>
    public InstanceTrainingCampMember? Record { get; set; }
    /// <summary>+38 m_pUser: the shard manager's user (CUser) while online.</summary>
    public object? User { get; set; }
    /// <summary>+3C m_vecBuff: the buff slots (<see cref="GetBuffSlotCount"/> of them).</summary>
    public List<TrainingCampMemberBuffData> Buffs { get; } = [];

    /// <inheritdoc/>
    protected override string PoolName => "TrainingCampMember";

    /// <inheritdoc/>
    protected override void ResetForPool() => Cleanup();

    /// <summary>
    /// 0x45da00: status, record and user; the buff slots by class (<see cref="GetBuffSlotCount"/>),
    /// the buff counters cleared, then the buff records (<see cref="LoadBuffs"/>).
    /// </summary>
    public void Init(uint dwStatus, object? user, InstanceTrainingCampMember record,
                     IReadOnlyList<InstanceTrainingCampBuffStatus> buffs)
    {
        Status = dwStatus;
        Record = record;
        User = user;
        Buffs.Clear();
        int nSlots = GetBuffSlotCount();
        for (int i = 0; i < nSlots; ++i)
            Buffs.Add(new TrainingCampMemberBuffData(_db));
        BuffType4Count = 0;
        BuffType12 = 0;
        LoadBuffs(buffs);
    }

    /// <summary>
    /// 0x45da80: no user, status -1; with a shard DB the record goes back to _TRAININGCAMPMEMBER
    /// and the buff slots are freed (<see cref="ClearBuffs"/>), without one the record is only
    /// dropped.
    /// </summary>
    public void Cleanup()
    {
        User = null;
        Status = uint.MaxValue;
        if (Record != null)
        {
            if (_db != null)
            {
                _db.GetTable(ShardTableSlot.TrainingCampMember)?.FreeRecord(Record);
                Record = null;
                ClearBuffs();
            }
            else
            {
                Record = null;
            }
        }
    }

    /// <summary>0x45dad0: the record (<see cref="TrainingCampRecords.WriteMember"/>), the status byte, the DWORD and the four WORDs.</summary>
    public void WriteToMsg(Msg msg)
    {
        TrainingCampRecords.WriteMember(msg, Record!);
        msg.WriteByte((byte)Status);
        msg.WriteUInt32(Dw08);
        for (int i = 0; i < 4; ++i)
            msg.WriteUInt16(Aw0C[i]);
    }

    /// <summary>TrainingCampMember_IsRank0 (0x45db50): the record's class is leader (false without one).</summary>
    public bool IsLeader => Record != null && Record.MemberClass == TrainingCampClass.Leader;

    /// <summary>TrainingCampMember_IsMentor (0x45db70).</summary>
    public bool IsMentor => Record != null && Record.MemberClass == TrainingCampClass.Mentor;

    /// <summary>TrainingCampMember_IsTrainee (0x45db90).</summary>
    public bool IsTrainee => Record != null && Record.MemberClass == TrainingCampClass.Trainee;

    /// <summary>TrainingCampMember_GetCharID (0x45dbb0): 0 without a record.</summary>
    public uint CharID => Record != null ? (uint)Record.CharID : 0;

    /// <summary>TrainingCampMember_GetNameCStr (0x45dbc0): null without a record.</summary>
    public string? Name => Record?.CharName;

    /// <summary>
    /// TrainingCampMember::IsTraineeBelowLv31 (0x45dbe0): 40 - joined level for a trainee that
    /// joined at level 30 or below, otherwise 0.
    /// </summary>
    public int GetGraduateHonor()
    {
        if (IsTrainee && Record!.CharJoinedLevel <= 30)
            return 40 - Record.CharJoinedLevel;
        return 0;
    }

    /// <summary>0x45dc10: frees every buff slot (the buff table must exist: asserted) and empties the list.</summary>
    public void ClearBuffs()
    {
        if (_db?.GetTable(ShardTableSlot.TrainingCampBuffStatus) == null)
            ServerCommonDiagnostics.AssertFail("TrainingCampMember::ClearBuffs: no buff table");
        for (int i = 0; i < Buffs.Count; ++i)
        {
            TrainingCampMemberBuffData? buff = Buffs[i];
            PooledObject.FreePtr(ref buff);
        }
        Buffs.Clear();
    }

    /// <summary>0x45dcd0: 6 buff slots for the leader, 2 for a trainee, 0 otherwise (the record must exist).</summary>
    public int GetBuffSlotCount() => Record!.MemberClass switch
    {
        TrainingCampClass.Leader => 6,
        TrainingCampClass.Trainee => 2,
        _ => 0,
    };

    /// <summary>
    /// 0x45dd00: the buff records into the slots in their order (more records than slots throw,
    /// like the original's vector::at) and the buff counters: type 0 clears and types 1 / 2 set
    /// <see cref="BuffType12"/>, type 4 counts in <see cref="BuffType4Count"/>, type 3 nothing,
    /// another type asserts. A slot that already had a record takes over the new values.
    /// </summary>
    public void LoadBuffs(IReadOnlyList<InstanceTrainingCampBuffStatus> buffs)
    {
        for (int i = 0; i < buffs.Count; ++i)
        {
            InstanceTrainingCampBuffStatus newRecord = buffs[i];
            TrainingCampMemberBuffData slot = Buffs[i];
            InstanceTrainingCampBuffStatus? oldRecord = slot.Record;
            slot.Record = newRecord;
            switch (newRecord.BuffType)
            {
                case 0:
                    BuffType12 = 0;
                    break;
                case 1:
                case 2:
                    BuffType12 = 1;
                    break;
                case 3:
                    break;
                case 4:
                    ++BuffType4Count;
                    break;
                default:
                    ServerCommonDiagnostics.AssertFail("TrainingCampMember::LoadBuffs: buff type " + newRecord.BuffType);
                    break;
            }
            // The slots are new here, so this does not happen (TrainingCampMemberBuffData::SetTime 0x45d830 among them).
            if (oldRecord != null)
            {
                oldRecord.DonorCharID = newRecord.DonorCharID;
                oldRecord.StartingTime = newRecord.StartingTime;
                oldRecord.RemainBuffPoint = newRecord.RemainBuffPoint;
                oldRecord.BuffType = newRecord.BuffType;
            }
        }
    }

    /// <summary>SR_GameServer 0x5e3a00: the exp save-up buff, slot 0 (an empty list throws, like vector::at).</summary>
    public TrainingCampMemberBuffData GetSaveUpBuff() => Buffs[0];
}
