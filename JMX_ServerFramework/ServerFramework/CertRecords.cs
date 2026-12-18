using System.Buffers.Binary;
using OpenVSRO.BSNet;

namespace OpenVSRO.ServerFramework;

// A record of the certification architecture: the packed wire bytes (kept whole, so a record is
// sent on exactly as it arrived) with typed accessors. The pointer fields of the C++ records are
// object references here; their wire bytes are left as they came.
public abstract class PackedRecord
{
    protected PackedRecord(int nSize)
    {
        Raw = new byte[nSize];
    }

    public byte[] Raw { get; }

    protected byte U8(int nOffset) => Raw[nOffset];
    protected void U8(int nOffset, byte b) => Raw[nOffset] = b;
    protected ushort U16(int nOffset) => BinaryPrimitives.ReadUInt16LittleEndian(Raw.AsSpan(nOffset));
    protected void U16(int nOffset, ushort w) => BinaryPrimitives.WriteUInt16LittleEndian(Raw.AsSpan(nOffset), w);
    protected uint U32(int nOffset) => BinaryPrimitives.ReadUInt32LittleEndian(Raw.AsSpan(nOffset));
    protected void U32(int nOffset, uint dw) => BinaryPrimitives.WriteUInt32LittleEndian(Raw.AsSpan(nOffset), dw);
    protected string Str(int nOffset, int nLen) => Ansi.GetFixedString(Raw.AsSpan(nOffset, nLen));
    protected void Str(int nOffset, int nLen, string text) => Ansi.SetFixedString(Raw.AsSpan(nOffset, nLen), text);
}

// Module (server program type), list 1 of 0xA003.
public sealed class CertModule() : PackedRecord(Size)
{
    public const int Size = 65;
    public byte Id => U8(0);
    public string Name => Str(1, 64);       // "GatewayServer", "AgentServer", ...
}

// List 2 of 0xA003, sent on unchanged.
public sealed class CertContent() : PackedRecord(Size)
{
    public const int Size = 65;
    public byte Id => U8(0);
    public string Name => Str(1, 64);
}

// List 3 of 0xA003.
public sealed class CertDivision() : PackedRecord(Size)
{
    public const int Size = 291;
    public byte Id => U8(0);
    public string Name => Str(1, 32);
    public string DBConnect => Str(33, 256);
    public ushort GlobalManagerId { get => U16(289); set => U16(289, value); }
}

// List 4 of 0xA003.
public sealed class CertFarm() : PackedRecord(Size)
{
    public const int Size = 290;
    public byte Id => U8(0);
    public byte DivisionId => U8(1);
    public string Name => Str(2, 32);
}

// List 5 of 0xA003: farm to content assignment.
public sealed class CertFarmContent() : PackedRecord(Size)
{
    public const int Size = 6;
    public byte FarmId => U8(0);
    public byte ContentId => U8(1);
    public CertFarm? Farm { get; set; }
}

// List 6 of 0xA003.
public sealed class CertShard() : PackedRecord(Size)
{
    public const int Size = 559;
    public ushort Id => U16(0);
    public byte FarmId => U8(2);
    public byte ContentId => U8(3);
    public string Name { get => Str(4, 32); set => Str(4, 32, value); }
    public ushort MaxUser { get => U16(548); set => U16(548, value); }     // w548
    public ushort ManagerId => U16(550);
    public CertFarm? Farm { get; set; }
    public byte B556 { get => U8(556); set => U8(556, value); }    // ready: every body in state 5 (GatewayServer)
    public ushort CurrentUsers { get => U16(557); set => U16(557, value); } // w557
}

// List 7 of 0xA003.
public sealed class CertMachine() : PackedRecord(Size)
{
    public const int Size = 71;
    public uint Id => U32(0);
    public byte DivisionId => U8(4);
    public string Name => Str(5, 32);
    public string PublicIP => Str(37, 16);
    public string PrivateIP => Str(53, 16);
    public ushort MachineManagerId { get => U16(69); set => U16(69, value); }
}

// List 8 of 0xA003: one server process.
public sealed class ServerBody() : PackedRecord(Size)
{
    public const int Size = 40;
    public ushort Id => U16(0);
    public byte DivisionId => U8(2);
    public byte FarmId => U8(3);
    public ushort ShardId => U16(4);
    public uint MachineId => U32(6);
    public byte ModuleId => U8(10);
    public byte B11 => U8(11);
    public ushort ParentId => U16(12);      // body that certifies this one
    public ushort Port => U16(14);
    public int State { get => unchecked((int)U32(16)); set => U32(16, unchecked((uint)value)); }

    public CertModule? Module { get; set; }
    public CertMachine? Machine { get; set; }
    public CertDivision? Division { get; set; }
    public CertFarm? Farm { get; set; }
    public CertShard? Shard { get; set; }
}

// List 9 of 0xA003: connection between two bodies; FromId connects to ToId.
public sealed class ServerCord() : PackedRecord(Size)
{
    public const int Size = 17;
    public uint Id => U32(0);
    public ushort FromId => U16(4);
    public ushort ToId => U16(6);
    public byte Private => U8(8);           // 1: connect through the private addresses
    public uint Status { get => U32(9); set => U32(9, value); }
    public uint SessionId { get => U32(13); set => U32(13, value); }  // 0 while not connected

    // The other end of a cord that touches the body.
    public ServerBody? FindPeerBody(ServerBody body)
    {
        ushort wPeerId = FromId;
        if (wPeerId == body.Id)
            wPeerId = ToId;
        return ServerArch.FindBody(wPeerId);
    }

    // The other end seen from this server.
    public ServerBody? FindPeerOfSelf() => FindPeerBody(ServerArch.SelfBody!);
}

// Certification data: address group.
public sealed class CertDataGroup() : PackedRecord(Size)
{
    public const int Size = 289;
    public byte Id => U8(0);
    public string Name => Str(1, 32);
    public string Desc => Str(33, 256);
}

// Certification data: named setting, e.g. "Ignore_Shard_MaxUser".
public sealed class CertDataSetting() : PackedRecord(Size)
{
    public const int Size = 324;
    public uint Value => U32(0);
    public string Name => Str(4, 64);
    public string Desc => Str(68, 256);
}

// Certification data: one address of a group.
public sealed class CertDataGroupIP() : PackedRecord(Size)
{
    public const int Size = 5;
    public byte GroupId => U8(0);
    public uint IP => U32(1);
}

// Row of _ModuleVersion.
public sealed class ModuleVersionRecord() : PackedRecord(Size)
{
    public const int Size = 332;
    public byte ModuleId => U8(6);
    public uint Version => U32(7);
    public string VersionText => Str(11, 64);
    public string Desc => Str(75, 257);
}

// Row of _ModuleVersionFile: a patch file.
public sealed class ModuleVersionFile() : PackedRecord(Size)
{
    public const int Size = 550;
    public uint Id => U32(0);
    public uint Version => U32(4);
    public byte B9 => U8(9);                // ab8[1]: second part of the directory name
    public byte ModuleId => U8(10);
    public string Name => Str(11, 256);
    public string FilePath { get => Str(267, 256); set => Str(267, 256, value); }  // "." stored as ""
    public uint FileSize => U32(523);
    public byte B532 => U8(532);
    public byte Valid => U8(549);           // must be 1 for files sent to clients
}

// The A003 writer frames each list as 0, (1, packed record)*, 2 (PendingCertList).
public static class CertList
{
    // Reads one list; false when it is malformed or a record does not fit the remaining data.
    public static bool Read<T>(MassiveMsg msg, ref int nRemaining, List<T> list) where T : PackedRecord, new()
    {
        if (nRemaining < 2)
            return false;
        byte bFlag = msg.ReadByte();
        --nRemaining;
        if (bFlag != 0)
            return false;
        while (nRemaining > 0)
        {
            bFlag = msg.ReadByte();
            --nRemaining;
            if (bFlag == 2)
                return true;
            T record = new();
            if (bFlag != 1 || nRemaining <= record.Raw.Length)
                return false;
            msg.Read(record.Raw);
            list.Add(record);
            nRemaining -= record.Raw.Length;
        }
        return false;
    }

    public static void Write<T>(MassiveMsg msg, IEnumerable<T> records) where T : PackedRecord
    {
        msg.WriteByte(0);
        foreach (T record in records)
        {
            msg.WriteByte(1);
            msg.Write(record.Raw);
        }
        msg.WriteByte(2);
    }
}
