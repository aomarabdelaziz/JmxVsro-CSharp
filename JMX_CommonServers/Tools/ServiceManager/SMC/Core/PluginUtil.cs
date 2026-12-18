using System.Buffers.Binary;
using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.SMC.Core;

// SQL_TIMESTAMP_STRUCT of the division DB rows (16 bytes).
public readonly record struct SqlTimestamp(short Year, ushort Month, ushort Day, ushort Hour, ushort Minute,
                                           ushort Second, uint Fraction)
{
    public const int Size = 16;

    public static SqlTimestamp Read(ReadOnlySpan<byte> s) => new(
        BinaryPrimitives.ReadInt16LittleEndian(s), BinaryPrimitives.ReadUInt16LittleEndian(s[2..]),
        BinaryPrimitives.ReadUInt16LittleEndian(s[4..]), BinaryPrimitives.ReadUInt16LittleEndian(s[6..]),
        BinaryPrimitives.ReadUInt16LittleEndian(s[8..]), BinaryPrimitives.ReadUInt16LittleEndian(s[10..]),
        BinaryPrimitives.ReadUInt32LittleEndian(s[12..]));

    public static SqlTimestamp Read(MassiveMsg msg) => Read(msg.ReadBytes(Size));

    public static SqlTimestamp Read(Msg msg)
    {
        byte[] data = new byte[Size];
        msg.ReadBytes(data);
        return Read(data);
    }

    public void Write(Span<byte> dst)
    {
        BinaryPrimitives.WriteInt16LittleEndian(dst, Year);
        BinaryPrimitives.WriteUInt16LittleEndian(dst[2..], Month);
        BinaryPrimitives.WriteUInt16LittleEndian(dst[4..], Day);
        BinaryPrimitives.WriteUInt16LittleEndian(dst[6..], Hour);
        BinaryPrimitives.WriteUInt16LittleEndian(dst[8..], Minute);
        BinaryPrimitives.WriteUInt16LittleEndian(dst[10..], Second);
        BinaryPrimitives.WriteUInt32LittleEndian(dst[12..], Fraction);
    }

    public byte[] ToBytes()
    {
        byte[] data = new byte[Size];
        Write(data);
        return data;
    }

    public static SqlTimestamp FromDateTime(DateTime t) =>
        new((short)t.Year, (ushort)t.Month, (ushort)t.Day, (ushort)t.Hour, (ushort)t.Minute, (ushort)t.Second, 0);

    public DateTime ToDateTime()
    {
        try
        {
            return new DateTime(Year, Month, Day, Hour, Minute, Second);
        }
        catch (ArgumentOutOfRangeException)
        {
            return DateTime.MinValue;
        }
    }

    // Timestamp_Format: "%d-%02d-%02d %02d:%02d:%02d".
    public override string ToString() => $"{Year}-{Month:D2}-{Day:D2} {Hour:D2}:{Minute:D2}:{Second:D2}";
}

// Helpers several plugins carry.
public static class PluginUtil
{
    // DateTimePicker_FormatDateTimeString: the date of one picker and the time of the other,
    // "%d-%d-%d %02d:%02d:%02d".
    public static string FormatDateTime(DateTimePicker date, DateTimePicker time) =>
        FormatDateTime(date.Value.Date + time.Value.TimeOfDay);

    public static string FormatDateTime(DateTime t) =>
        $"{t.Year}-{t.Month}-{t.Day} {t.Hour:D2}:{t.Minute:D2}:{t.Second:D2}";

    // ReadMassiveString: WORD length and the characters.
    public static string ReadString(MassiveMsg msg)
    {
        int nLen = msg.ReadUInt16();
        return nLen == 0 ? string.Empty : Ansi.Encoding.GetString(msg.ReadBytes(nLen));
    }

    // A fixed-size text field of a record (up to the first NUL).
    public static string FixedString(ReadOnlySpan<byte> field) => Ansi.GetFixedString(field);

    // The text into a fixed-size field (cut, NUL-terminated).
    public static void SetFixedString(Span<byte> field, string text) => Ansi.SetFixedString(field, text);

    // The control anchored on the sides (AddAnchor 0xF: all four).
    public static T Anchor<T>(T control, AnchorStyles anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right)
        where T : Control
    {
        control.Anchor = anchor;
        return control;
    }
}
