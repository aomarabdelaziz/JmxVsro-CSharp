using OpenVSRO.BSLib.DB;
using OpenVSRO.BSNet;
using OpenVSRO.ServerCommon.Records;

namespace OpenVSRO.ServerCommon.TrainingCamp;

/// <summary>
/// The message writers of the training camp records (ServerCommon\TrainingCampCommon.cpp). The
/// record setters of the original (TrainingCampRecord::SetField48 .. TrainingCampMemberRecord::
/// SetField84, 0x455bd0 .. 0x455e10) are the column setters of the record properties
/// (GraduateCount, EvaluationPoint, CommentTitle, Comment, RefObjID, CharCurLevel, CharMaxLevel,
/// HonorPoint).
/// </summary>
public static class TrainingCampRecords
{
    /// <summary>
    /// TrainingCampMemberData::WriteToMsg (0x455e40): CampID, CharID, RefObjID, name, class,
    /// joined level, join date (TIMESTAMP_STRUCT, 16 bytes), current and maximum level, honor
    /// points.
    /// </summary>
    public static void WriteMember(Msg msg, InstanceTrainingCampMember record)
    {
        msg.WriteInt32(record.CampID);
        msg.WriteInt32(record.CharID);
        msg.WriteInt32(record.RefObjID);
        msg.WriteString(record.CharName);
        msg.WriteByte(record.MemberClass);
        msg.WriteByte(record.CharJoinedLevel);
        WriteTimestamp(msg, record.JoinDate);
        msg.WriteByte(record.CharCurLevel);
        msg.WriteByte(record.CharMaxLevel);
        msg.WriteInt32(record.HonorPoint);
    }

    /// <summary>
    /// CTrainingCampCommon::WriteCampDataToMsg (0x45d7a0): by <paramref name="byMask"/>: 1 ID,
    /// 2 creation date (16 bytes), 4 rank, 8 comment title and comment.
    /// </summary>
    public static void WriteCamp(byte byMask, InstanceTrainingCamp record, Msg msg)
    {
        if ((byMask & 1) != 0)
            msg.WriteInt32(record.ID);
        if ((byMask & 2) != 0)
            WriteTimestamp(msg, record.CreationDate);
        if ((byMask & 4) != 0)
            msg.WriteByte(record.Rank);
        if ((byMask & 8) != 0)
        {
            msg.WriteString(record.CommentTitle);
            msg.WriteString(record.Comment);
        }
    }

    /// <summary>A TIMESTAMP_STRUCT as its 16 bytes: year (short), month, day, hour, minute, second (WORDs), fraction (DWORD).</summary>
    public static void WriteTimestamp(Msg msg, in DBTimestamp time)
    {
        msg.WriteUInt16((ushort)time.Year);
        msg.WriteUInt16(time.Month);
        msg.WriteUInt16(time.Day);
        msg.WriteUInt16(time.Hour);
        msg.WriteUInt16(time.Minute);
        msg.WriteUInt16(time.Second);
        msg.WriteUInt32(time.Fraction);
    }
}
