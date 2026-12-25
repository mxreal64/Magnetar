using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace Magnetar.Serialization;

/// <summary>
/// Fast, zero-reflection binary writer supporting blittable structs and tagged fields
/// for forward/backward schema compatibility.
/// </summary>
public sealed class BinaryWriterBuffer
{
    private byte[] _buffer;
    private int _position;

    public BinaryWriterBuffer(int initialCapacity = 1024)
    {
        _buffer = new byte[Math.Max(64, initialCapacity)];
    }

    public int Length => _position;
    public ReadOnlySpan<byte> WrittenSpan => _buffer.AsSpan(0, _position);
    public byte[] ToArray() => _buffer.AsSpan(0, _position).ToArray();
    public void Reset() => _position = 0;

    public void WriteInt32(int value)
    {
        EnsureCapacity(4);
        BinaryPrimitives.WriteInt32LittleEndian(_buffer.AsSpan(_position), value);
        _position += 4;
    }

    public void WriteFloat(float value)
    {
        EnsureCapacity(4);
        BinaryPrimitives.WriteSingleLittleEndian(_buffer.AsSpan(_position), value);
        _position += 4;
    }

    public void WriteString(string value)
    {
        int byteCount = Encoding.UTF8.GetByteCount(value);
        WriteInt32(byteCount);
        EnsureCapacity(byteCount);
        Encoding.UTF8.GetBytes(value, _buffer.AsSpan(_position, byteCount));
        _position += byteCount;
    }

    public void WriteBlittable<T>(in T value) where T : unmanaged
    {
        int size = Unsafe.SizeOf<T>();
        EnsureCapacity(size);
        MemoryMarshal.Write(_buffer.AsSpan(_position, size), in value);
        _position += size;
    }

    /// <summary>Writes a length-prefixed tagged field so older/newer readers can skip unknown fields cleanly.</summary>
    public void WriteTaggedField(ushort fieldId, ReadOnlySpan<byte> payload)
    {
        EnsureCapacity(6 + payload.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(_buffer.AsSpan(_position), fieldId);
        _position += 2;
        BinaryPrimitives.WriteInt32LittleEndian(_buffer.AsSpan(_position), payload.Length);
        _position += 4;
        payload.CopyTo(_buffer.AsSpan(_position));
        _position += payload.Length;
    }

    private void EnsureCapacity(int additional)
    {
        int required = _position + additional;
        if (required <= _buffer.Length)
        {
            return;
        }

        int newSize = Math.Max(required, _buffer.Length * 2);
        Array.Resize(ref _buffer, newSize);
    }
}

/// <summary>Zero-allocation <see langword="ref struct"/> binary reader paired with <see cref="BinaryWriterBuffer"/>.</summary>
public ref struct BinaryReaderSpan
{
    private readonly ReadOnlySpan<byte> _data;
    private int _position;

    public BinaryReaderSpan(ReadOnlySpan<byte> data)
    {
        _data = data;
        _position = 0;
    }

    public readonly int Position => _position;
    public readonly int Remaining => _data.Length - _position;
    public readonly bool IsAtEnd => _position >= _data.Length;

    public int ReadInt32()
    {
        int value = BinaryPrimitives.ReadInt32LittleEndian(_data[_position..]);
        _position += 4;
        return value;
    }

    public float ReadFloat()
    {
        float value = BinaryPrimitives.ReadSingleLittleEndian(_data[_position..]);
        _position += 4;
        return value;
    }

    public string ReadString()
    {
        int byteCount = ReadInt32();
        string value = Encoding.UTF8.GetString(_data.Slice(_position, byteCount));
        _position += byteCount;
        return value;
    }

    public T ReadBlittable<T>() where T : unmanaged
    {
        int size = Unsafe.SizeOf<T>();
        T value = MemoryMarshal.Read<T>(_data.Slice(_position, size));
        _position += size;
        return value;
    }

    /// <summary>Reads the next tagged field header and returns its payload slice.</summary>
    public bool TryReadTaggedField(out ushort fieldId, out ReadOnlySpan<byte> payload)
    {
        if (Remaining < 6)
        {
            fieldId = 0;
            payload = ReadOnlySpan<byte>.Empty;
            return false;
        }

        fieldId = BinaryPrimitives.ReadUInt16LittleEndian(_data[_position..]);
        _position += 2;
        int len = BinaryPrimitives.ReadInt32LittleEndian(_data[_position..]);
        _position += 4;
        payload = _data.Slice(_position, len);
        _position += len;
        return true;
    }
}
