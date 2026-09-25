using System.Buffers;
using System.Buffers.Binary;
using System.Text;

namespace LibreKO.Network;

public class Packet(byte opcode)
{
    public static readonly byte[] Header = [0xAA, 0x55];
    public static readonly byte[] Tail = [0x55, 0xAA];

    private const int OpcodeLength = 1;
    private const int InitialCapacity = 64;

    private byte[] _buffer = [];
    private int _start;
    private int _length;
    private int _readOffset = 0;
    private bool _pooled;

    public IDecodedPacket? Decoded { get; set; }

    public Packet(LoginOpcodes opcode) : this((byte)opcode) { }
    public Packet(GameOpcodes opcode) : this((byte)opcode) { }

    public static Packet Wrap(byte[] frame, int length) =>
        new(frame[0]) { _buffer = frame, _start = OpcodeLength, _length = length - OpcodeLength };

    public static Packet WrapPooled(byte[] rented, int length)
    {
        var packet = Wrap(rented, length);
        packet._pooled = true;
        return packet;
    }

    public void Release()
    {
        Decoded?.Release();
        Decoded = null;
        if (!_pooled) return;
        var buffer = _buffer;
        _pooled = false;
        _buffer = [];
        _start = 0;
        _length = 0;
        _readOffset = 0;
        ArrayPool<byte>.Shared.Return(buffer);
    }

    private void EnsureReadable(int bytes)
    {
        if (_readOffset + bytes > _length)
            throw new InvalidDataException($"Packet underflow: need {bytes} bytes at offset {_readOffset}, but only {_length - _readOffset} remain");
    }

    private ReadOnlySpan<byte> Take(int bytes)
    {
        EnsureReadable(bytes);
        var span = _buffer.AsSpan(_start + _readOffset, bytes);
        _readOffset += bytes;
        return span;
    }

    public bool TryPeekByte(int offset, out byte value)
    {
        bool fits = offset >= 0 && offset < _length;
        value = fits ? _buffer[_start + offset] : default;
        return fits;
    }

    public bool TryPeekInt(int offset, out int value)
    {
        bool fits = offset >= 0 && offset + sizeof(int) <= _length;
        value = fits ? BinaryPrimitives.ReadInt32LittleEndian(_buffer.AsSpan(_start + offset, sizeof(int))) : default;
        return fits;
    }

    public byte ReadByte() => Take(sizeof(byte))[0];

    public short ReadShort() => BinaryPrimitives.ReadInt16LittleEndian(Take(sizeof(short)));

    public ushort ReadUShort() => BinaryPrimitives.ReadUInt16LittleEndian(Take(sizeof(ushort)));

    public int ReadInt() => BinaryPrimitives.ReadInt32LittleEndian(Take(sizeof(int)));

    public uint ReadUInt() => BinaryPrimitives.ReadUInt32LittleEndian(Take(sizeof(uint)));

    public long ReadLong() => BinaryPrimitives.ReadInt64LittleEndian(Take(sizeof(long)));

    public ulong ReadULong() => BinaryPrimitives.ReadUInt64LittleEndian(Take(sizeof(ulong)));

    public float ReadFloat() => BinaryPrimitives.ReadSingleLittleEndian(Take(sizeof(float)));

    public string ReadString()
    {
        var length = ReadShort();
        if (length < 0)
            throw new InvalidDataException($"Packet string has negative length: {length}");
        return Encoding.ASCII.GetString(Take(length));
    }

    public string ReadUtf8String() => Encoding.UTF8.GetString(Take(ReadUShort()));

    public void Skip(int count) => _readOffset += Math.Min(Math.Max(count, 0), RemainingBytes);

    public byte[] ReadBytes(int count)
    {
        if (count < 0)
            throw new ArgumentOutOfRangeException(nameof(count), "Count cannot be negative");
        return Take(count).ToArray();
    }

    private Span<byte> Append(int bytes)
    {
        if (_start + _length + bytes > _buffer.Length)
        {
            var grown = new byte[Math.Max(InitialCapacity, Math.Max(_length + bytes, _length * 2))];
            _buffer.AsSpan(_start, _length).CopyTo(grown);
            var old = _buffer;
            bool pooled = _pooled;
            _buffer = grown;
            _start = 0;
            _pooled = false;
            if (pooled) ArrayPool<byte>.Shared.Return(old);
        }
        var span = _buffer.AsSpan(_start + _length, bytes);
        _length += bytes;
        return span;
    }

    public void WriteByte(byte value) => Append(sizeof(byte))[0] = value;

    public void WriteShort(short value) => BinaryPrimitives.WriteInt16LittleEndian(Append(sizeof(short)), value);

    public void WriteUShort(ushort value) => BinaryPrimitives.WriteUInt16LittleEndian(Append(sizeof(ushort)), value);

    public void WriteInt(int value) => BinaryPrimitives.WriteInt32LittleEndian(Append(sizeof(int)), value);

    public void WriteUInt(uint value) => BinaryPrimitives.WriteUInt32LittleEndian(Append(sizeof(uint)), value);

    public void WriteLong(long value) => BinaryPrimitives.WriteInt64LittleEndian(Append(sizeof(long)), value);

    public void WriteULong(ulong value) => BinaryPrimitives.WriteUInt64LittleEndian(Append(sizeof(ulong)), value);

    public void WriteFloat(float value) => BinaryPrimitives.WriteSingleLittleEndian(Append(sizeof(float)), value);

    public void WriteString(string value)
    {
        var bytes = Encoding.ASCII.GetBytes(value);
        if (bytes.Length > short.MaxValue)
            throw new ArgumentException($"String too long for WriteString: {bytes.Length} bytes (max {short.MaxValue})");
        WriteShort((short)bytes.Length);
        WriteBytes(bytes);
    }

    public void WriteSByteString(string value)
    {
        var bytes = Encoding.ASCII.GetBytes(value);
        if (bytes.Length > byte.MaxValue)
            throw new ArgumentException($"String too long for WriteSByteString: {bytes.Length} bytes (max {byte.MaxValue})");
        WriteByte((byte)bytes.Length);
        WriteBytes(bytes);
    }

    public string ReadSByteString() => Encoding.ASCII.GetString(Take(ReadByte()));

    public void WriteUtf8String(string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        if (bytes.Length > ushort.MaxValue)
            throw new ArgumentException(
                $"String too long for WriteUtf8String: {bytes.Length} bytes (max {ushort.MaxValue})");
        WriteUShort((ushort)bytes.Length);
        WriteBytes(bytes);
    }

    public void WriteBytes(ReadOnlySpan<byte> data) => data.CopyTo(Append(data.Length));

    public byte[] GetData() => _buffer.AsSpan(_start, _length).ToArray();
    public byte GetOpcode() => opcode;
    public int GetLength() => _length;
    public byte[] GetBytes()
    {
        var result = new byte[OpcodeLength + _length];
        result[0] = opcode;
        _buffer.AsSpan(_start, _length).CopyTo(result.AsSpan(OpcodeLength));
        return result;
    }
    public void ResetOffset() => _readOffset = 0;
    public int RemainingBytes => _length - _readOffset;

    private const int CompressionThreshold = 500;

    public Packet CompressIfNeeded()
    {
        var raw = GetBytes(); // opcode + data
        if (raw.Length < CompressionThreshold)
            return this;

        int inLength = raw.Length;
        int outBufferLength = inLength + Lzf.Margin;
        var outBuffer = new byte[outBufferLength];

        int compressedLength = Lzf.Compress(raw, inLength, outBuffer, outBufferLength);
        if (compressedLength == 0 || compressedLength >= inLength)
            return this; // Compression failed or didn't help

        uint crc = Crc32.Compute(raw);

        var result = new Packet(GameOpcodes.GS_COMPRESS_PACKET);
        result.WriteInt(compressedLength);
        result.WriteInt(inLength);
        result.WriteUInt((uint)crc);
        result.WriteBytes(outBuffer.AsSpan(0, compressedLength));
        return result;
    }

    private const int MaxDecompressedSize = 1024 * 1024; // 1 MB cap to prevent DoS

    public static Packet? Decompress(Packet compressed)
    {
        int compressedLength = compressed.ReadInt();
        int originalLength = compressed.ReadInt();
        uint crc = compressed.ReadUInt();

        if (compressedLength <= 0 || originalLength <= 0)
            return null;

        if (originalLength > MaxDecompressedSize || compressedLength > MaxDecompressedSize)
            return null;

        var compressedData = compressed.Take(compressedLength);
        var decompressed = ArrayPool<byte>.Shared.Rent(originalLength);
        var output = decompressed.AsSpan(0, originalLength);

        if (Lzf.Decompress(compressedData, output) != originalLength || Crc32.Compute(output) != crc)
        {
            ArrayPool<byte>.Shared.Return(decompressed);
            return null;
        }

        return WrapPooled(decompressed, originalLength);
    }
}
