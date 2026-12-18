namespace OpenVSRO.Certification.Net;

// Massive messages (Common/Framework/MassiveMsg.cpp): a payload larger than one CMsg is sent as a
// 0x600D header packet {BYTE 1, WORD part count, WORD inner opcode} followed by the parts
// {BYTE 0, data}. CMassiveMsg::Write fills each CMsg to its capacity, so the data is a byte stream
// cut into pieces of at most 4089 bytes (4090 payload bytes minus the part byte).
public static class Massive
{
    public const int PartData = Packet.MaxPayload - 1;

    // The 0x600D packets that carry a massive packet; none for an empty one (CMassiveMsg::SendTo
    // sends nothing then).
    public static List<Packet> Split(Packet pkt)
    {
        List<Packet> parts = [];
        if (pkt.Payload.Length == 0)
            return parts;
        int count = (pkt.Payload.Length + PartData - 1) / PartData;
        parts.Add(new Packet(Opcode.Massive)
        {
            Encrypted = pkt.Encrypted,
            Payload = new PacketWriter().U8(1).U16((ushort)count).U16(pkt.Opcode).ToArray(),
        });
        for (int off = 0; off < pkt.Payload.Length; off += PartData)
        {
            int n = Math.Min(PartData, pkt.Payload.Length - off);
            parts.Add(new Packet(Opcode.Massive)
            {
                Encrypted = pkt.Encrypted,
                Payload = new PacketWriter().U8(0).Bytes(pkt.Payload.AsSpan(off, n)).ToArray(),
            });
        }
        return parts;
    }
}

// Receive side of one session (CServerProcessMain::OnMsg_600D).
public sealed class MassiveAssembler
{
    private ushort _opcode;
    private int _left;
    private List<byte>? _data;
    private bool _encrypted;

    // Feeds one 0x600D packet; returns the complete inner message after its last part.
    public Packet? Push(Packet pkt)
    {
        PacketReader r = pkt.Reader();
        byte kind = r.U8();
        if (kind != 0)
        {
            ushort count = r.U16();
            ushort inner = r.U16();
            if (count == 0)
            {
                _data = null;
                return new Packet(inner) { Encrypted = pkt.Encrypted, Massive = true };
            }
            _opcode = inner;
            _left = count;
            _data = [];
            _encrypted = pkt.Encrypted;
            return null;
        }
        // A part without header is dropped like the original does.
        if (_data == null)
            return null;
        _data.AddRange(r.Rest());
        if (--_left > 0)
            return null;
        Packet done = new(_opcode) { Payload = [.. _data], Encrypted = _encrypted, Massive = true };
        _data = null;
        return done;
    }
}
