using System.Buffers.Binary;
using System.Net.Sockets;
using System.Security.Cryptography;

namespace LibreKO.Common.Infrastructure.Network;

public static class PacketProvider
{
    private const short CRYPTO_OPCODE = 0x1EFC;
    private const int FrameLengthSize = sizeof(short);
    private static readonly int FramePayloadOffset = Packet.Header.Length + FrameLengthSize;
    private static readonly int FrameOverhead = FramePayloadOffset + Packet.Tail.Length;

    public static Task<Packet> ReadFromStream(Stream stream, CancellationToken ct) =>
        ReadFromStream(stream, null, ct);

    public static async Task<Packet> ReadFromStream(Stream stream, Action? onFrameStarted, CancellationToken ct)
    {
        var twoBytes = new byte[2];

        try
        {
            await stream.ReadExactlyAsync(twoBytes.AsMemory(0, 1), ct);
            onFrameStarted?.Invoke();

            await stream.ReadExactlyAsync(twoBytes.AsMemory(1, 1), ct);
            if (!twoBytes.AsSpan().SequenceEqual(Packet.Header))
                throw new InvalidDataException($"Invalid packet header: {Convert.ToHexString(twoBytes)}");

            await stream.ReadExactlyAsync(twoBytes, ct);
            var length = BinaryPrimitives.ReadUInt16LittleEndian(twoBytes);
            if (length > short.MaxValue)
                throw new InvalidDataException($"Packet maximum size exceeded: {length}");

            var data = new byte[length];
            await stream.ReadExactlyAsync(data, ct);

            await stream.ReadExactlyAsync(twoBytes, ct);
            if (!twoBytes.AsSpan().SequenceEqual(Packet.Tail))
                throw new InvalidDataException($"Invalid packet tail: {Convert.ToHexString(twoBytes)}");

            return BuildPacket(data);
        }
        catch (Exception ex) when (ex is EndOfStreamException or IOException or ObjectDisposedException)
        {
            throw new ClientDisconnectedException(ex);
        }
    }

    public static async Task WriteToStream(Packet packet, NetworkStream stream, PacketCipher? packetCipher = null, uint clientPacketSequenceId = 0, CancellationToken ct = default)
    {
        var finalPacketBytes = WrapPacket(packet, packetCipher, clientPacketSequenceId);
        await stream.WriteAsync(finalPacketBytes, ct);
        await stream.FlushAsync(ct);
    }

    public static byte[] WrapPacket(Packet packet, PacketCipher? packetCipher = null, uint sequenceId = 0, bool asClient = false)
    {
        if (packetCipher == null)
            return packet.GetFrame();

        var data = packet.GetBytes();
        data = asClient ? BuildClientPacket(data, sequenceId) : BuildServerPacket(data, sequenceId);
        return Frame(packetCipher.Encrypt(data), []);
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
        if (encrypted && packetCipher != null)
        {
            var decrypted = packetCipher.Encrypt(packet.GetBytes());
            if (decrypted.Length < (asClient ? 6 : 9))
                throw new InvalidDataException("Encrypted packet payload is too short.");

            uint sequenceId;
            int dataStart;
            int dataEnd;

            if (asClient)
            {
                var cryptoOpcode = BinaryPrimitives.ReadInt16LittleEndian(decrypted.AsSpan(0, 2));
                if (cryptoOpcode != CRYPTO_OPCODE)
                    throw new InvalidDataException($"Invalid crypto opcode: 0x{cryptoOpcode:X4}");

                sequenceId = BinaryPrimitives.ReadUInt16LittleEndian(decrypted.AsSpan(2, 2));
                dataStart = 5;
                dataEnd = decrypted.Length;
            }
            else
            {
                sequenceId = BinaryPrimitives.ReadUInt32LittleEndian(decrypted.AsSpan(0, 4));
                var expectedCrc = BinaryPrimitives.ReadUInt32LittleEndian(decrypted.AsSpan(decrypted.Length - 4, 4));
                var actualCrc = Crc32.Compute(decrypted.AsSpan(0, decrypted.Length - 4), uint.MaxValue);
                if (actualCrc != expectedCrc)
                    throw new InvalidDataException(
                        $"Encrypted client packet CRC check failed. " +
                        $"Len={decrypted.Length} Seq={sequenceId} Expected=0x{expectedCrc:X8} Actual=0x{actualCrc:X8}");

                dataStart = 4;
                dataEnd = decrypted.Length - 4;
            }

            return (BuildPacket(decrypted.AsSpan(dataStart, dataEnd - dataStart)), sequenceId);
        }

        return (packet, 0);
    }

    public static Packet UnwrapLoginSeedPacket(Packet packet, byte[] seedBytes)
    {
        try
        {
            return BuildPacket(LoginSeedCipher.Unprotect(packet.GetBytes(), seedBytes));
        }
        catch (CryptographicException ex)
        {
            throw new InvalidDataException("Seed-protected login packet does not decrypt.", ex);
        }
    }

    private static byte[] BuildServerPacket(byte[] data, uint sequenceId)
    {
        var result = new byte[5 + data.Length];
        BinaryPrimitives.WriteInt16LittleEndian(result.AsSpan(0, 2), CRYPTO_OPCODE);
        BinaryPrimitives.WriteUInt16LittleEndian(result.AsSpan(2, 2), (ushort)sequenceId);
        result[4] = 0;
        data.CopyTo(result.AsSpan(5));
        return result;
    }

    private static byte[] BuildClientPacket(byte[] data, uint sequenceId)
    {
        var result = new byte[4 + data.Length + 4];
        BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(0, 4), sequenceId);
        data.CopyTo(result.AsSpan(4));
        var checksum = Crc32.Compute(result.AsSpan(0, 4 + data.Length), uint.MaxValue);
        BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(4 + data.Length, 4), checksum);
        return result;
    }

    private static Packet BuildPacket(ReadOnlySpan<byte> data)
    {
        if (data.IsEmpty)
            throw new InvalidDataException("Packet payload is empty.");

        var packet = new Packet(data[0]);
        if (data.Length > 1)
            packet.WriteBytes(data[1..].ToArray());
        packet.ResetOffset();
        return packet;
    }
}
