using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace LibreKO.Common.Infrastructure.Network;

public sealed class PacketCipher
{
    public const int MaxLength = ushort.MaxValue + 1;

    private const ulong PrivateKey = 0x1207500120128966;
    private const int KeyLength = sizeof(ulong);
    private const int LengthKeyFactor = 157;
    private const int RollingSeed = 2157;
    private const int RollingFactor = 2171;
    private const int RollingShift = 8;
    private const ulong ByteLanes = 0x0101010101010101UL;

    private static readonly byte[] Rolling = BuildRolling();

    private readonly ulong _key;

    public PacketCipher(BigInteger publicKey)
    {
        var publicKeyUlong = (ulong)(publicKey & ulong.MaxValue);
        _key = publicKeyUlong ^ PrivateKey;
    }

    public static (byte[], BigInteger) GeneratePublicKey()
    {
        byte[] keyData;
        BigInteger publicKeyBigInt;

        do
        {
            keyData = new byte[KeyLength];
            RandomNumberGenerator.Fill(keyData);
            publicKeyBigInt = new BigInteger(keyData, isUnsigned: true);
        } while (publicKeyBigInt == 0);

        return (keyData, publicKeyBigInt);
    }

    public byte[] Encrypt(byte[] data)
    {
        var result = data.ToArray();
        EncryptInPlace(result);
        return result;
    }

    public void EncryptInPlace(Span<byte> data)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(data.Length, MaxLength);

        var lengthKey = (byte)(data.Length * LengthKeyFactor);
        var mask = _key ^ (lengthKey * ByteLanes);
        var rolling = Rolling.AsSpan(0, data.Length);
        var index = 0;

        if (Vector.IsHardwareAccelerated && data.Length >= Vector<byte>.Count)
        {
            var maskVector = Vector.AsVectorByte(new Vector<ulong>(mask));
            for (; index <= data.Length - Vector<byte>.Count; index += Vector<byte>.Count)
            {
                var block = new Vector<byte>(data[index..]) ^ new Vector<byte>(rolling[index..]) ^ maskVector;
                block.CopyTo(data[index..]);
            }
        }

        var words = MemoryMarshal.Cast<byte, ulong>(data[index..]);
        var rollingWords = MemoryMarshal.Cast<byte, ulong>(rolling[index..]);
        for (var word = 0; word < words.Length; word++)
            words[word] ^= rollingWords[word] ^ mask;

        index += words.Length * KeyLength;
        Span<byte> maskBytes = stackalloc byte[KeyLength];
        MemoryMarshal.Write(maskBytes, in mask);
        for (; index < data.Length; index++)
            data[index] ^= (byte)(rolling[index] ^ maskBytes[index % KeyLength]);
    }

    private static byte[] BuildRolling()
    {
        var rolling = new byte[MaxLength];
        var key = RollingSeed;
        for (var index = 0; index < rolling.Length; index++)
        {
            rolling[index] = (byte)(key >> RollingShift);
            unchecked { key *= RollingFactor; }
        }

        return rolling;
    }
}
