using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;

namespace OpenVSRO.Certification.Net;

// What the portal shows of a module connection.
public sealed class SessionInfo
{
    public uint Id { get; init; }
    public IPEndPoint Remote { get; init; } = new(IPAddress.None, 0);
    public DateTime Connected { get; init; }
    public bool Handshaked { get; internal set; }
    // Module name of the 0x2001 identification.
    public string? Module { get; internal set; }
    // Body the session was certified as (0x6003).
    public ushort? BodyId { get; internal set; }
    public long PacketsIn => Interlocked.Read(ref _in);
    public long PacketsOut => Interlocked.Read(ref _out);
    public DateTime LastPacket { get; internal set; }

    internal long _in;
    internal long _out;
}

// The server side of one BSNet session with a module (handshake, framing, massive messages) and
// the certification messages of CServerProcessMain / Replace.Certification ServerInterface:
//  * 0x2001 {string module, BYTE not certified}: module identification, answered with
//    0x2001 {this module's name, the same byte};
//  * 0x6003 {string module, string address}: certification request, answered with the massive 0xA003;
//  * 0x2005 (massive): body / cord states of the peer, stored and logged;
//  * 0x6005 (massive): state query, answered with 0x2005;
//  * 0x6008 {DWORD relay ID, WORD target body, WORD opcode, data}: relayed request; 0x6310 (shard
//    name / max user change) is handled when the target is this body, everything else is answered
//    0xA008 {BYTE 2, DWORD relay ID, WORD opcode}.
internal sealed class CertSession
{
    private const string LogName = "ServerInterface";

    private readonly CertificationHost _host;
    private readonly TcpClient _client;
    private readonly NetworkStream _stream;
    private readonly SessionSecurity _security;
    private readonly MassiveAssembler _assembler = new();
    // The host sends status queries from its own task.
    private readonly SemaphoreSlim _sendLock = new(1, 1);
    private bool _handshaked;

    public SessionInfo Info { get; }

    public CertSession(CertificationHost host, uint id, TcpClient client)
    {
        _host = host;
        _client = client;
        _stream = client.GetStream();
        _security = SessionSecurity.Create(host.Config.SecurityMode);
        Info = new SessionInfo
        {
            Id = id, Remote = (IPEndPoint)client.Client.RemoteEndPoint!, Connected = DateTime.Now, LastPacket = DateTime.Now,
        };
    }

    public void Close()
    {
        try
        {
            _client.Close();
        }
        catch (Exception e) when (e is SocketException or ObjectDisposedException)
        {
        }
    }

    // Runs the session to its end; returns the reason it ended.
    public async Task<string> RunAsync(CancellationToken ct)
    {
        try
        {
            _client.NoDelay = true;
            await SendAsync(new Packet(Opcode.Handshake) { Payload = _security.HandshakePayload() }, ct).ConfigureAwait(false);
            while (true)
            {
                Packet? pkt = await ReadPacketAsync(ct).ConfigureAwait(false);
                if (pkt == null)
                    return "CLOSED_BY_PEER";
                Interlocked.Increment(ref Info._in);
                Info.LastPacket = DateTime.Now;
                if (!_handshaked)
                {
                    if (pkt.Opcode != Opcode.HandshakeAccept)
                        return $"handshake: unexpected message 0x{pkt.Opcode:X4}";
                    _handshaked = true;
                    Info.Handshaked = true;
                    Log.Debug(LogName, $"session handshaked [{Info.Id}]");
                    _host.RaiseSessionsChanged();
                    continue;
                }
                if (pkt.Opcode == Opcode.Massive)
                {
                    pkt = _assembler.Push(pkt);
                    if (pkt == null)
                        continue;
                }
                foreach (Packet reply in await HandleAsync(pkt).ConfigureAwait(false))
                    await SendAsync(reply, ct).ConfigureAwait(false);
            }
        }
        catch (SessionEndException e)
        {
            return e.Message;
        }
        catch (PacketReadException e)
        {
            return "bad message: " + e.Message;
        }
        catch (SecurityException e)
        {
            return "NETENGINE_ERROR-" + e.Message;
        }
        catch (OperationCanceledException)
        {
            return "SERVER_STOPPED";
        }
        catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException)
        {
            return ct.IsCancellationRequested ? "SERVER_STOPPED" : "NETENGINE_ERROR-" + e.Message;
        }
    }

    internal async Task SendAsync(Packet pkt, CancellationToken ct)
    {
        await _sendLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            bool secure = _handshaked;
            IEnumerable<Packet> parts = pkt.Massive ? Massive.Split(pkt) : [pkt];
            foreach (Packet part in parts)
            {
                await _stream.WriteAsync(_security.Encode(part, secure), ct).ConfigureAwait(false);
                Interlocked.Increment(ref Info._out);
            }
        }
        finally
        {
            _sendLock.Release();
        }
    }

    private async Task<Packet?> ReadPacketAsync(CancellationToken ct)
    {
        byte[] size = new byte[2];
        int got = 0;
        while (got < 2)
        {
            int n = await _stream.ReadAsync(size.AsMemory(got), ct).ConfigureAwait(false);
            if (n == 0)
            {
                if (got == 0)
                    return null;
                throw new IOException("connection closed inside a packet");
            }
            got += n;
        }
        ushort sizeField = BinaryPrimitives.ReadUInt16LittleEndian(size);
        byte[] wire = new byte[2 + _security.RemainingWireLength(sizeField)];
        size.CopyTo(wire, 0);
        await _stream.ReadExactlyAsync(wire.AsMemory(2), ct).ConfigureAwait(false);
        return _security.Decode(wire);
    }

    private async Task<List<Packet>> HandleAsync(Packet pkt)
    {
        switch (pkt.Opcode)
        {
            case Opcode.ModuleIdentification:
            {
                PacketReader r = pkt.Reader();
                string name = r.String();
                byte flag = r.U8();
                string own;
                ushort? known;
                string address = Info.Remote.Address.IsIPv4MappedToIPv6 ? Info.Remote.Address.MapToIPv4().ToString() : Info.Remote.Address.ToString();
                lock (_host.TopologyLock)
                {
                    Topology t = _host.Topology!;
                    if (t.ModuleByName(name) == null)
                        throw new SessionEndException($"Unknown module identification: {name} [{flag}]");
                    own = t.CertModule?.Name ?? t.CertModuleName;
                    // A module certified earlier (the server was restarted) only introduces itself and
                    // does not ask again: its body is found the way a certification finds it.
                    known = t.FindCertifiableBody(name, address)?.Id;
                }
                Info.Module = name;
                if (known is { } kb && Info.BodyId == null)
                {
                    Info.BodyId = kb;
                    _host.SetOwnCordState(kb, BodyState.CordEstablished);
                }
                Log.Info(LogName, $"module identification [{Info.Id}]: {name} ({Info.Remote})");
                _host.RaiseSessionsChanged();
                return [new Packet(Opcode.ModuleIdentification) { Payload = new PacketWriter().String(own).U8(flag).ToArray() }];
            }
            case Opcode.CertificationReq:
            {
                PacketReader r = pkt.Reader();
                string module = r.String();
                string address = r.String();
                Log.Info(LogName, $"Certification request from : {module}({address})");
                ushort? body;
                byte[] answer;
                lock (_host.TopologyLock)
                {
                    body = _host.Topology!.FindCertifiableBody(module, address)?.Id;
                    answer = _host.Topology.CertificationAnswer(body);
                }
                Interlocked.Increment(ref _host._certificationRequests);
                if (body is { } id)
                {
                    Info.BodyId = id;
                    _host.SetOwnCordState(id, BodyState.CordEstablished);
                    Log.Info(LogName, $"certified {module} [{address}] as ServerBody#{id}");
                }
                else
                {
                    Log.Error(LogName, $"Can not certify {module} [{address}]");
                }
                _host.RaiseSessionsChanged();
                return [new Packet(Opcode.CertificationAck) { Payload = answer, Massive = true }];
            }
            case Opcode.ServerStatus:
            {
                List<string> lines;
                lock (_host.TopologyLock)
                    lines = _host.Topology!.ApplyStatus(pkt.Payload);
                foreach (string l in lines)
                    Log.Info(LogName, l);
                if (lines.Count > 0)
                    _host.RaiseTopologyChanged();
                return [];
            }
            case Opcode.ServerStatusReq:
            {
                lock (_host.TopologyLock)
                    return [_host.Topology!.StatusAnswer(pkt.Payload)];
            }
            case Opcode.RelayReq:
                return await HandleRelayAsync(pkt).ConfigureAwait(false);
            case Opcode.KeepAlive:
            case Opcode.Handshake:
            case Opcode.HandshakeAccept:
                Log.Trace(LogName, $"[{Info.Id}] 0x{pkt.Opcode:X4} ignored");
                return [];
            default:
                Log.Debug(LogName, $"[{Info.Id}][{pkt.Opcode:X4}][{pkt.Payload.Length} bytes]" +
                                   $"{(pkt.Encrypted ? "[Encrypted]" : "")}{(pkt.Massive ? "[Massive]" : "")}\n{Packet.HexDump(pkt.Payload)}");
                return [];
        }
    }

    private async Task<List<Packet>> HandleRelayAsync(Packet pkt)
    {
        PacketReader r = pkt.Reader();
        uint relayId = r.U32();
        ushort target = r.U16();
        ushort op = r.U16();
        byte[] data = r.Rest();
        ushort? certId;
        lock (_host.TopologyLock)
            certId = _host.Topology!.CertBody?.Id;
        PacketWriter w = new();
        if (target == certId)
        {
            switch (op)
            {
                case Opcode.ShardUpdateReq:
                    w.U8(1).U32(relayId).U16(Opcode.ShardUpdateAck).Bytes(await ShardUpdateAsync(data).ConfigureAwait(false));
                    return [new Packet(Opcode.RelayAck) { Payload = w.ToArray(), Massive = pkt.Massive, Encrypted = pkt.Encrypted }];
                case Opcode.RelayNoReply:
                    return [];
                default:
                    Log.Warn(LogName, $"Unknown forwardedOpcode [{op:X4}]: {data.Length} bytes");
                    break;
            }
        }
        w.U8(2).U32(relayId).U16(op);
        return [new Packet(Opcode.RelayAck) { Payload = w.ToArray(), Massive = pkt.Massive, Encrypted = pkt.Encrypted }];
    }

    // 0x6310 {short shard, BYTE type, string name (type 0) | short max user (type 1)};
    // answer 0xA310 {BYTE 1 ok / 2 failed, short shard, BYTE type, the value}.
    private async Task<byte[]> ShardUpdateAsync(byte[] data)
    {
        PacketReader r = new(data);
        ushort shard = r.U16();
        byte kind = r.U8();
        string name = "";
        short maxUser = 0;
        bool ok = false;
        bool exists;
        lock (_host.TopologyLock)
            exists = _host.Topology!.Shards.Any(s => s.Id == shard);
        if (kind == 0)
        {
            name = r.String();
            if (exists && name.Trim().Length > 0 && name.Length <= 32)
                ok = await _host.StoreShardAsync(shard, name, null).ConfigureAwait(false);
        }
        else if (kind == 1)
        {
            maxUser = unchecked((short)r.U16());
            if (exists && maxUser > 0)
                ok = await _host.StoreShardAsync(shard, null, maxUser).ConfigureAwait(false);
        }
        PacketWriter w = new();
        w.U8((byte)(ok ? 1 : 2)).U16(shard).U8(kind);
        if (kind == 0)
            w.String(name);
        else if (kind == 1)
            w.U16(unchecked((ushort)maxUser));
        return w.ToArray();
    }
}

internal sealed class SessionEndException(string message) : Exception(message);
