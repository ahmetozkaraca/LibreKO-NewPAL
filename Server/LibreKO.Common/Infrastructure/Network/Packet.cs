using System.Buffers;
using System.Buffers.Binary;
using System.Text;

namespace LibreKO.Common.Infrastructure.Network;

public class Packet
{
    public static readonly byte[] Header = [0xAA, 0x55];
    public static readonly byte[] Tail = [0x55, 0xAA];

    private const int FirstGrowth = 64;
    private const int CompressionThreshold = 500;
    private const int CompressedHeaderSize = 2 * sizeof(int) + sizeof(uint);
    private const int MaxPooledLength = ushort.MaxValue + 1;
    private const int PooledPerSize = 4096;

    private static readonly ArrayPool<byte> Pool = ArrayPool<byte>.Create(MaxPooledLength, PooledPerSize);

    private readonly byte _opcode;
    private byte[] _buffer;
    private readonly int _start;
    private int _length;
    private int _readOffset;
    private byte[]? _frame;
    private bool _rented;

    public Packet(byte opcode) : this(opcode, capacity: 0) { }

    public Packet(byte opcode, int capacity)
    {
        _opcode = opcode;
        _buffer = capacity > 0 ? new byte[capacity] : [];
    }

    public Packet(LoginOpcodes opcode) : this((byte)opcode) { }
    public Packet(GameOpcodes opcode) : this((byte)opcode) { }
    public Packet(GameOpcodes opcode, int capacity) : this((byte)opcode, capacity) { }

    private Packet(byte[] payload, int start, int length)
    {
        _opcode = payload[start];
        _buffer = payload;
        _start = start + 1;
        _length = length - 1;
    }

    public static Packet Rented(GameOpcodes opcode, int capacity) =>
        new((byte)opcode) { _buffer = Pool.Rent(capacity), _rented = true };

    public void Recycle()
    {
        if (!_rented)
            return;

        _rented = false;
        var buffer = _buffer;
        _buffer = [];
        _length = 0;
        _readOffset = 0;
        Pool.Return(buffer);
    }

    public static Packet Over(byte[] payload, int start, int length)
    {
        if (length <= 0)
            throw new InvalidDataException("Packet payload is empty.");

        return new Packet(payload, start, length);
    }

    private ReadOnlySpan<byte> Take(int bytes)
    {
        if (_readOffset + bytes > _length)
            throw new InvalidDataException($"Packet underflow: need {bytes} bytes at offset {_readOffset}, but only {_length - _readOffset} remain");

        var span = _buffer.AsSpan(_start + _readOffset, bytes);
        _readOffset += bytes;
        return span;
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

    public string ReadSByteString() => Encoding.ASCII.GetString(Take(ReadByte()));

    public byte[] ReadBytes(int count)
    {
        if (count < 0)
            throw new ArgumentOutOfRangeException(nameof(count), "Count cannot be negative");
        return Take(count).ToArray();
    }

    public void WriteByte(byte value) => Reserve(sizeof(byte))[0] = value;

    public void WriteShort(short value) => BinaryPrimitives.WriteInt16LittleEndian(Reserve(sizeof(short)), value);

    public void WriteUShort(ushort value) => BinaryPrimitives.WriteUInt16LittleEndian(Reserve(sizeof(ushort)), value);

    public void WriteInt(int value) => BinaryPrimitives.WriteInt32LittleEndian(Reserve(sizeof(int)), value);

    public void WriteUInt(uint value) => BinaryPrimitives.WriteUInt32LittleEndian(Reserve(sizeof(uint)), value);

    public void WriteLong(long value) => BinaryPrimitives.WriteInt64LittleEndian(Reserve(sizeof(long)), value);

    public void WriteULong(ulong value) => BinaryPrimitives.WriteUInt64LittleEndian(Reserve(sizeof(ulong)), value);

    public void WriteFloat(float value) => BinaryPrimitives.WriteSingleLittleEndian(Reserve(sizeof(float)), value);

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

    public void WriteUtf8String(string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        if (bytes.Length > ushort.MaxValue)
            throw new ArgumentException(
                $"String too long for WriteUtf8String: {bytes.Length} bytes (max {ushort.MaxValue})");
        WriteUShort((ushort)bytes.Length);
        WriteBytes(bytes);
    }

    public void WriteBytes(ReadOnlySpan<byte> data) => data.CopyTo(Reserve(data.Length));

    private Span<byte> Reserve(int bytes)
    {
        _frame = null;
        var end = _start + _length;
        if (end + bytes > _buffer.Length)
        {
            var size = Math.Max(end + bytes, Math.Max(FirstGrowth, _buffer.Length * 2));
            var grown = _rented ? Pool.Rent(size) : new byte[size];
            _buffer.AsSpan(0, end).CopyTo(grown);
            if (_rented)
                Pool.Return(_buffer);
            _buffer = grown;
        }

        _length += bytes;
        return _buffer.AsSpan(end, bytes);
    }

    public byte[] GetFrame() => Volatile.Read(ref _frame) ?? CacheFrame();

    private byte[] CacheFrame()
    {
        var frame = PacketProvider.Frame([_opcode], Payload);
        return Interlocked.CompareExchange(ref _frame, frame, null) ?? frame;
    }

    public ReadOnlySpan<byte> Payload => _buffer.AsSpan(_start, _length);

    public byte[] GetData() => Payload.ToArray();
    public byte GetOpcode() => _opcode;
    public int GetLength() => _length;

    public byte[] GetBytes()
    {
        var result = new byte[1 + _length];
        CopyBytesTo(result);
        return result;
    }

    public void CopyBytesTo(Span<byte> destination)
    {
        destination[0] = _opcode;
        Payload.CopyTo(destination[1..]);
    }

    public void ResetOffset() => _readOffset = 0;
    public int RemainingBytes => _length - _readOffset;

    public Packet CompressIfNeeded()
    {
        var raw = GetBytes();
        if (raw.Length < CompressionThreshold)
            return this;

        int inLength = raw.Length;
        int outBufferLength = inLength + Lzf.Margin;
        var outBuffer = new byte[outBufferLength];

        int compressedLength = Lzf.Compress(raw, inLength, outBuffer, outBufferLength);
        if (compressedLength == 0 || compressedLength >= inLength)
            return this;

        uint crc = Crc32.Compute(raw);

        var result = new Packet(GameOpcodes.GS_COMPRESS_PACKET, CompressedHeaderSize + compressedLength);
        result.WriteInt(compressedLength);
        result.WriteInt(inLength);
        result.WriteUInt(crc);
        result.WriteBytes(outBuffer.AsSpan(0, compressedLength));
        return result;
    }
}
