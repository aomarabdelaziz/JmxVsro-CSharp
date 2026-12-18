using OpenVSRO.BSNet.Security;

namespace OpenVSRO.BSNet;

// The security handshake (0x5000 / 0x9000) of both roles.
//
//   server                                   client
//   0x5000 {options, key, seeds[, params]} →
//                                          ← 0x5000 {challenge}      (key exchange only)
//   0x5000 {0x10, proof}                   →
//                                          ← 0x9000                   (handshaked)
public sealed partial class SockStream
{
    /// <summary>
    /// SendHandshakeRequest (server role): applies the options and sends the first 0x5000. A
    /// connected socket waits for the server's request instead.
    /// </summary>
    internal bool SendHandshakeRequest(HandshakeParam param)
    {
        lock (Sync)
        {
            if (Role == SockRole.Connected)
                return true;

            _security.ApplyHandshakeFlags(param);
            bool bKeyExchange = (_engine.Config.SecurityMode & SecurityMode.KeyExchange) != 0;
            SecurityOptions options = param.Options;
            if (bKeyExchange)
                options |= SecurityOptions.KeyExchange;

            Msg msg = new(OpHandshake);
            msg.WriteByte((byte)options);
            if ((options & SecurityOptions.BlowFish) != 0)
                msg.WriteBytes(param.BlowFishKey.AsSpan(0, BlowFish.KeySize));
            if ((options & SecurityOptions.CountCrc) != 0)
            {
                msg.WriteUInt32(param.CountSeed);
                msg.WriteUInt32(param.CrcSeed);
            }

            _handshakeState = HandshakeState.BlowFish | HandshakeState.CountCrc;
            if (bKeyExchange)
            {
                Span<byte> serverParam = stackalloc byte[KeySender.ServerParamSize];
                _keySender.GenerateServerParams(serverParam);
                msg.WriteBytes(serverParam);
                _handshakeState |= HandshakeState.KeyExchange;
            }
            return SendQueuedWithLimit(msg) == 0;
        }
    }

    private int OnMsgReceived(Msg msg)
    {
        if (_handshaked)
            return OnMsgReceivedAfterHandshake(msg);
        try
        {
            return Role == SockRole.Connected ? OnClientHandshakeMsg(msg) : OnServerHandshakeMsg(msg);
        }
        catch (MsgReadException)
        {
            // The original's readers threw out of the completion handler; the socket was closed
            // the same way as for a failed handshake.
            return FailHandshake();
        }
    }

    /// <summary>Client side: the server's options (first 0x5000) or its proof (second 0x5000).</summary>
    private int OnClientHandshakeMsg(Msg msg)
    {
        if (msg.Opcode != OpHandshake)
            return FailHandshake($"_OnMsgReceivedBeforeHandshake() - message before the handshake[MsgID: 0x{msg.Opcode:x}]");

        HandshakeParam param = new() { Options = (SecurityOptions)msg.ReadByte() };
        if ((param.Options & SecurityOptions.BlowFish) != 0)
            msg.ReadBytes(param.BlowFishKey);
        if ((param.Options & SecurityOptions.CountCrc) != 0)
        {
            param.CountSeed = msg.ReadUInt32();
            param.CrcSeed = msg.ReadUInt32();
        }

        if ((param.Options & SecurityOptions.Challenge) != 0)
        {
            // The server's proof of the key exchange: the session cipher gets the final key.
            Span<byte> proof = stackalloc byte[8];
            msg.ReadBytes(proof);
            if (!_keyRecipient.CheckPeerValue(proof))
                return FailHandshake($"ACTIVE_SESSION::_OnMsgReceivedBeforeHandshake() - Handshake ServerSignature Error[MsgID: 0x{msg.Opcode:x}]");

            Span<byte> key = stackalloc byte[BlowFish.KeySize];
            _keyRecipient.GetFinalKey(key);
            _security.BlowFish.Initialize(key);
            return Accept(signed: true);
        }

        _security.ApplyHandshakeFlags(param);
        if ((param.Options & SecurityOptions.KeyExchange) == 0)
            return Accept(signed: (param.Options & SecurityOptions.CountCrc) != 0);

        Span<byte> server = stackalloc byte[KeySender.ServerParamSize];
        msg.ReadBytes(server);
        _keyRecipient.AcceptServerParams(server);
        Span<byte> challenge = stackalloc byte[KeyRecipient.ChallengeSize];
        _keyRecipient.MakeResponse(challenge);

        Msg reply = new(OpHandshake);
        reply.WriteBytes(challenge);
        SignPacket(reply);
        return SendQueuedWithLimit(reply);

        // The final 0x9000; the session is handshaked once it is queued.
        int Accept(bool signed)
        {
            Msg accept = new(OpHandshakeAccept);
            if (signed)
                SignPacket(accept);
            int nResult = SendQueuedWithLimit(accept);
            if (nResult == 0)
                SetHandshaked();
            return nResult;
        }
    }

    /// <summary>Server side: the client's key exchange answer or its final 0x9000.</summary>
    private int OnServerHandshakeMsg(Msg msg)
    {
        HandshakeState state = _handshakeState;
        if (state == HandshakeState.None)
            return FailHandshake($"_OnMsgReceivedBeforeHandshake() - Initialize [MsgID: 0x{msg.Opcode:x}]");

        switch (msg.Opcode)
        {
            case OpHandshake:
                return OnClientChallenge(msg, state);

            case OpHandshakeAccept:
                if (!PacketSecurity.ModeCheck(_engine.Config.SecurityMode, _handshakeState))
                    return FailHandshake($"SecurityModeCheck - Mode:{(int)_engine.Config.SecurityMode}, Handshake:{(int)_handshakeState}");
                SetHandshaked();
                return 0;

            default:
                return FailHandshake($"_OnMsgReceivedBeforeHandshake() - message before the handshake[MsgID: 0x{msg.Opcode:x}]");
        }
    }

    /// <summary>The client's key exchange answer: checked, answered with the server's proof.</summary>
    private int OnClientChallenge(Msg msg, HandshakeState state)
    {
        const HandshakeState Required = HandshakeState.BlowFish | HandshakeState.CountCrc | HandshakeState.KeyExchange;
        if ((state & Required) != Required)
            return FailHandshake($"_OnMsgReceivedBeforeHandshake() - Handshake Failed:{(int)state} [MsgID: 0x{OpHandshake:x}]");
        int nSize = msg.PayloadSize;
        if (nSize != KeyRecipient.ChallengeSize)
            return FailHandshake($"_OnMsgReceivedBeforeHandshake() - Handshake Recipient Size:{nSize} [MsgID: 0x{OpHandshake:x}]");

        Span<byte> challenge = stackalloc byte[KeyRecipient.ChallengeSize];
        msg.ReadBytes(challenge);
        if (!_keySender.VerifyChallenge(challenge))
            return FailHandshake($"_OnMsgReceivedBeforeHandshake() - Handshake RecipientInfo Error [MsgID: 0x{msg.Opcode:x}]");

        Msg reply = new(OpHandshake);
        reply.WriteByte((byte)SecurityOptions.Challenge);
        Span<byte> proof = stackalloc byte[8];
        _keySender.MakeChallenge(proof);
        reply.WriteBytes(proof);
        int nResult = SendQueuedWithLimit(reply);

        Span<byte> key = stackalloc byte[BlowFish.KeySize];
        _keySender.GetFinalKey(key);
        _security.BlowFish.Initialize(key);
        _handshakeState |= HandshakeState.Challenge;
        return nResult;
    }

    /// <summary>Count and CRC bytes of a handshake packet the client sends.</summary>
    private void SignPacket(Msg msg)
    {
        msg.CountByte = _security.NextCountByte();
        msg.CrcByte = _security.ComputeCrcByte(msg.Data.AsSpan(0, msg.PayloadSize + Msg.HeaderSize));
    }

    private int FailHandshake(string reason)
    {
        NetEngineLog.Warning(reason);
        return FailHandshake();
    }

    private int FailHandshake()
    {
        _handshakeState = HandshakeState.None;
        return SockError.Handshake;
    }

    private void SetHandshaked()
    {
        _handshaked = true;
        Session?.PostHandshakeEvent();
    }
}
