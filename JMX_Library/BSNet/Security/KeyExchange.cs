using System.Buffers.Binary;

namespace OpenVSRO.BSNet.Security;

// Handshake key agreement: 32-bit Diffie-Hellman over a random prime, followed by a Blowfish
// based proof that both sides hold the same secret. The accepting side (server) uses
// KeySender, the connecting side (client) KeyRecipient.
//
//   server -> client  ServerParam (20 bytes: initial key, generator, prime, server public)
//   client -> server  Challenge   (12 bytes: client public, proof)
//   server -> client  8-byte proof
//
// Both sides then key the session cipher with GetFinalKey.
public static class KeyExchangeMath
{
    // KeyExchange_ModPow: modular exponentiation with 64-bit intermediates; exponent 0 gives 1.
    public static uint ModPow(uint dwBase, uint dwExp, uint dwMod)
    {
        ulong qwExp = dwExp;
        if (qwExp == 0)
            return 1;
        ulong qwBase = dwBase;
        ulong qwResult = 1;
        for (;;)
        {
            if ((qwExp & 1) != 0)
                qwResult = qwBase * qwResult % dwMod;
            qwExp >>= 1;
            qwBase = qwBase * qwBase % dwMod;
            if (qwExp == 0)
                break;
        }
        return (uint)qwResult;
    }

    // Five Fermat rounds with random witnesses.
    public static bool IsPrime(uint dwN)
    {
        if (dwN < 5)
            return dwN == 2 || dwN == 3;
        uint dwRange = dwN - 3;
        for (int i = 0; i < 5; ++i)
        {
            uint dwWitness = (uint)Random.Shared.NextInt64(dwRange) + 2;
            if (ModPow(dwWitness, dwN - 1, dwN) != 1)
                return false;
        }
        return true;
    }

    // Data1 of a new GUID, the random source of the originals (CoCreateGuid).
    internal static uint GuidData1()
    {
        Span<byte> guid = stackalloc byte[16];
        Guid.NewGuid().TryWriteBytes(guid);
        return BinaryPrimitives.ReadUInt32LittleEndian(guid);
    }

    // Odd 31-bit start value, then the next number that passes IsPrime.
    public static uint RandomPrime()
    {
        uint dwN = GuidData1() & 0x7FFFFFFF;
        if (dwN < 5)
            dwN = 5;
        if ((dwN & 1) == 0)
            ++dwN;
        while (!IsPrime(dwN))
            dwN += 2;
        return dwN;
    }
}

public abstract class KeyExchangeBase
{
    protected readonly BlowFish ExchangeCipher = new();
    public uint Prime;
    public uint Generator;
    public uint ServerPublic;
    public uint ClientPublic;
    public uint Secret;
    public uint ServerPrivate;
    public uint ClientPrivate;
    public readonly byte[] InitialKey = new byte[8];

    // pKey[i] ^= bSalt + byte (i % 4) of dwValue + pKey[i], for the 8 key bytes.
    public static void TransformKey(Span<byte> key, byte bSalt, uint dwValue)
    {
        Span<byte> value = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(value, dwValue);
        for (int i = 0; i < 8; ++i)
            key[i] ^= (byte)(key[i] + value[i % 4] + bSalt);
    }

    // Session Blowfish key: initial key transformed with the shared secret.
    public void GetFinalKey(Span<byte> key)
    {
        InitialKey.CopyTo(key);
        TransformKey(key, 3, Secret);
    }

    // Keys the exchange's own cipher from {dwFirst, dwSecond} transformed with dwSecret.
    protected void DeriveKey(uint dwSecret, uint dwFirst, uint dwSecond)
    {
        Span<byte> key = stackalloc byte[8];
        BinaryPrimitives.WriteUInt32LittleEndian(key, dwFirst);
        BinaryPrimitives.WriteUInt32LittleEndian(key[4..], dwSecond);
        TransformKey(key, (byte)(dwSecret & 3), dwSecret);
        ExchangeCipher.Initialize(key);
    }

    // {dwFirst, dwSecond} transformed with dwSecret and encrypted with the exchange cipher.
    protected void ComputeValue(Span<byte> output, uint dwSecret, uint dwFirst, uint dwSecond)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(output, dwFirst);
        BinaryPrimitives.WriteUInt32LittleEndian(output[4..], dwSecond);
        TransformKey(output, (byte)(dwFirst & 7), dwSecret);
        ExchangeCipher.Encrypt(output[..8], output);
    }

    protected bool CheckValue(uint dwFirst, ReadOnlySpan<byte> value, uint dwSecret, uint dwSecond)
    {
        Span<byte> expected = stackalloc byte[8];
        ComputeValue(expected, dwSecret, dwFirst, dwSecond);
        return value[..8].SequenceEqual(expected);
    }
}

// Accepting side (CKeySender).
public sealed class KeySender : KeyExchangeBase
{
    public const int ServerParamSize = 20;

    // New initial key, prime pair and server key pair; fills the 20-byte block sent to the
    // client (initial key, generator, prime, server public).
    public void GenerateServerParams(Span<byte> output)
    {
        Span<byte> guid = stackalloc byte[16];
        Guid.NewGuid().TryWriteBytes(guid);
        guid.Slice(8, 8).CopyTo(InitialKey);
        uint g = KeyExchangeMath.RandomPrime();
        uint p = KeyExchangeMath.RandomPrime();
        if (g > p)
            (g, p) = (p, g);
        Generator = g;
        Prime = p;
        ServerPrivate = KeyExchangeMath.GuidData1() & 0x7FFFFFFF;
        ServerPublic = KeyExchangeMath.ModPow(Generator, ServerPrivate, Prime);

        InitialKey.CopyTo(output);
        BinaryPrimitives.WriteUInt32LittleEndian(output[8..], Generator);
        BinaryPrimitives.WriteUInt32LittleEndian(output[12..], Prime);
        BinaryPrimitives.WriteUInt32LittleEndian(output[16..], ServerPublic);
    }

    // Takes the client's public value, derives the secret and checks the client's proof
    // (12 bytes: client public, proof).
    public bool VerifyChallenge(ReadOnlySpan<byte> challenge)
    {
        ClientPublic = BinaryPrimitives.ReadUInt32LittleEndian(challenge);
        Secret = KeyExchangeMath.ModPow(ClientPublic, ServerPrivate, Prime);
        DeriveKey(Secret, ServerPublic, ClientPublic);
        return CheckValue(ClientPublic, challenge.Slice(4, 8), Secret, ServerPublic);
    }

    // Proof sent back to the client (8 bytes).
    public void MakeChallenge(Span<byte> output)
    {
        ComputeValue(output, Secret, ServerPublic, ClientPublic);
    }
}

// Connecting side (CKeyRepicient).
public sealed class KeyRecipient : KeyExchangeBase
{
    public const int ChallengeSize = 12;

    // Stores the server block, creates the client key pair and derives the secret.
    public void AcceptServerParams(ReadOnlySpan<byte> param)
    {
        param[..8].CopyTo(InitialKey);
        Generator = BinaryPrimitives.ReadUInt32LittleEndian(param[8..]);
        Prime = BinaryPrimitives.ReadUInt32LittleEndian(param[12..]);
        ServerPublic = BinaryPrimitives.ReadUInt32LittleEndian(param[16..]);
        ClientPrivate = KeyExchangeMath.GuidData1() & 0x7FFFFFFF;
        ClientPublic = KeyExchangeMath.ModPow(Generator, ClientPrivate, Prime);
        Secret = KeyExchangeMath.ModPow(ServerPublic, ClientPrivate, Prime);
        DeriveKey(Secret, ServerPublic, ClientPublic);
    }

    // Answer for the server: client public value and proof (12 bytes).
    public void MakeResponse(Span<byte> output)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(output, ClientPublic);
        ComputeValue(output.Slice(4, 8), Secret, ClientPublic, ServerPublic);
    }

    // Checks the server's proof.
    public bool CheckPeerValue(ReadOnlySpan<byte> value)
    {
        return CheckValue(ServerPublic, value, Secret, ClientPublic);
    }
}
