using System.Buffers;
using System.Buffers.Binary;
using System.Security.Cryptography;

namespace LibreKO.Common.Infrastructure.Network;

public static class PacketProvider
{
    public const int FrameHeaderLength = 4;

    private const short CRYPTO_OPCODE = 0x1EFC;
    private const int FrameLengthSize = sizeof(short);
    private const int ServerCryptoHeaderLength = 5;
    private const int ClientSequenceLength = sizeof(uint);
    private const int ClientChecksumLength = sizeof(uint);
    private const int ClientCryptoOverhead = ClientSequenceLength + ClientChecksumLength;
    private const int MinimumPayload = 1;
    private static readonly int FramePayloadOffset = Packet.Header.Length + FrameLengthSize;
    private static readonly int FrameOverhead = FramePayloadOffset + Packet.Tail.Length;

    public static int FrameSizeOf(int payloadLength) => FrameOverhead + payloadLength;

    public static async Task<Packet> ReadFromStream(Stream stream, CancellationToken ct)
    {
        var (payload, length) = await ReadPayload(stream, new byte[FrameHeaderLength], null, ct);
        return Packet.Over(payload, 0, length);
    }

    public static async Task<(byte[] Payload, int Length)> ReadPayload(
        Stream stream, byte[] header, Action? onFrameStarted, CancellationToken ct)
    {
        try
        {
            await stream.ReadExactlyAsync(header.AsMemory(0, 1), ct);
            onFrameStarted?.Invoke();

            await stream.ReadExactlyAsync(header.AsMemory(1, FrameHeaderLength - 1), ct);
            if (!header.AsSpan(0, Packet.Header.Length).SequenceEqual(Packet.Header))
                throw new InvalidDataException($"Invalid packet header: {Convert.ToHexString(header, 0, Packet.Header.Length)}");

            var length = BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(Packet.Header.Length));
            if (length > short.MaxValue)
                throw new InvalidDataException($"Packet maximum size exceeded: {length}");

            var payload = new byte[length + Packet.Tail.Length];
            await stream.ReadExactlyAsync(payload, ct);
            if (!payload.AsSpan(length).SequenceEqual(Packet.Tail))
                throw new InvalidDataException($"Invalid packet tail: {Convert.ToHexString(payload, length, Packet.Tail.Length)}");

            if (length < MinimumPayload)
                throw new InvalidDataException("Packet payload is empty.");

            return (payload, length);
        }
        catch (Exception ex) when (ex is EndOfStreamException or IOException or ObjectDisposedException)
        {
            throw new ClientDisconnectedException(ex);
        }
    }

    public static (Packet Packet, uint SequenceId) DecryptClientPayload(byte[] payload, int length, PacketCipher packetCipher)
    {
        var decrypted = payload.AsSpan(0, length);
        packetCipher.EncryptInPlace(decrypted);
        if (length < ClientCryptoOverhead + MinimumPayload)
            throw new InvalidDataException("Encrypted packet payload is too short.");

        var sequenceId = BinaryPrimitives.ReadUInt32LittleEndian(decrypted);
        var checksumAt = length - ClientChecksumLength;
        var expectedCrc = BinaryPrimitives.ReadUInt32LittleEndian(decrypted[checksumAt..]);
        var actualCrc = Crc32.Compute(decrypted[..checksumAt], uint.MaxValue);
        if (actualCrc != expectedCrc)
            throw new InvalidDataException(
                $"Encrypted client packet CRC check failed. " +
                $"Len={length} Seq={sequenceId} Expected=0x{expectedCrc:X8} Actual=0x{actualCrc:X8}");

        return (Packet.Over(payload, ClientSequenceLength, length - ClientCryptoOverhead), sequenceId);
    }

    public static byte[] WrapPacket(Packet packet, PacketCipher? packetCipher = null, uint sequenceId = 0, bool asClient = false)
    {
        if (packetCipher == null)
            return packet.GetFrame();

        var data = packet.GetBytes();
        data = asClient ? BuildClientPacket(data, sequenceId) : BuildServerPacket(data, sequenceId);
        return Frame(packetCipher.Encrypt(data), []);
    }

    public static void WriteFrame(IBufferWriter<byte> writer, Packet packet, PacketCipher? packetCipher, uint sequenceId)
    {
        var header = packetCipher == null ? 0 : ServerCryptoHeaderLength;
        var length = header + 1 + packet.GetLength();
        var frame = writer.GetSpan(FrameOverhead + length)[..(FrameOverhead + length)];
        Packet.Header.CopyTo(frame);
        BinaryPrimitives.WriteInt16LittleEndian(frame[Packet.Header.Length..], (short)length);
        var payload = frame.Slice(FramePayloadOffset, length);
        packet.CopyBytesTo(payload[header..]);
        if (packetCipher != null)
        {
            WriteServerCryptoHeader(payload, sequenceId);
            packetCipher.EncryptInPlace(payload);
        }

        Packet.Tail.CopyTo(frame[(FramePayloadOffset + length)..]);
        writer.Advance(frame.Length);
    }

    internal static byte[] Frame(ReadOnlySpan<byte> head, ReadOnlySpan<byte> body)
    {
        var length = head.Length + body.Length;
        var frame = new byte[FrameOverhead + length];
        Packet.Header.CopyTo(frame, 0);
        BinaryPrimitives.WriteInt16LittleEndian(frame.AsSpan(Packet.Header.Length), (short)length);
        head.CopyTo(frame.AsSpan(FramePayloadOffset));
        body.CopyTo(frame.AsSpan(FramePayloadOffset + head.Length));
        Packet.Tail.CopyTo(frame, FramePayloadOffset + length);
        return frame;
    }

    public static (Packet, uint sequenceId) UnwrapPacket(Packet packet, bool encrypted, PacketCipher? packetCipher, bool asClient = false)
    {
        if (!encrypted || packetCipher == null)
            return (packet, 0);

        var payload = packet.GetBytes();
        if (!asClient)
            return DecryptClientPayload(payload, payload.Length, packetCipher);

        packetCipher.EncryptInPlace(payload);
        if (payload.Length < ServerCryptoHeaderLength + MinimumPayload)
            throw new InvalidDataException("Encrypted packet payload is too short.");

        var cryptoOpcode = BinaryPrimitives.ReadInt16LittleEndian(payload);
        if (cryptoOpcode != CRYPTO_OPCODE)
            throw new InvalidDataException($"Invalid crypto opcode: 0x{cryptoOpcode:X4}");

        var sequenceId = BinaryPrimitives.ReadUInt16LittleEndian(payload.AsSpan(sizeof(short)));
        return (Packet.Over(payload, ServerCryptoHeaderLength, payload.Length - ServerCryptoHeaderLength), sequenceId);
    }

    public static Packet UnwrapLoginSeedPacket(Packet packet, byte[] seedBytes)
    {
        try
        {
            var plain = LoginSeedCipher.Unprotect(packet.GetBytes(), seedBytes);
            return Packet.Over(plain, 0, plain.Length);
        }
        catch (CryptographicException ex)
        {
            throw new InvalidDataException("Seed-protected login packet does not decrypt.", ex);
        }
    }

    private static byte[] BuildServerPacket(byte[] data, uint sequenceId)
    {
        var result = new byte[ServerCryptoHeaderLength + data.Length];
        WriteServerCryptoHeader(result, sequenceId);
        data.CopyTo(result.AsSpan(ServerCryptoHeaderLength));
        return result;
    }

    private static void WriteServerCryptoHeader(Span<byte> destination, uint sequenceId)
    {
        BinaryPrimitives.WriteInt16LittleEndian(destination, CRYPTO_OPCODE);
        BinaryPrimitives.WriteUInt16LittleEndian(destination[sizeof(short)..], (ushort)sequenceId);
        destination[ServerCryptoHeaderLength - 1] = 0;
    }

    private static byte[] BuildClientPacket(byte[] data, uint sequenceId)
    {
        var result = new byte[ClientCryptoOverhead + data.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(result, sequenceId);
        data.CopyTo(result.AsSpan(ClientSequenceLength));
        var checksumAt = ClientSequenceLength + data.Length;
        var checksum = Crc32.Compute(result.AsSpan(0, checksumAt), uint.MaxValue);
        BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(checksumAt), checksum);
        return result;
    }
}
