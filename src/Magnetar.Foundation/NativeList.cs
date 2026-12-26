using System.Runtime.CompilerServices;

namespace Magnetar.Foundation;

/// <summary>
/// Growable unmanaged list for <see langword="unmanaged"/> value types.
/// Completely invisible to the garbage collector.
/// </summary>
public sealed unsafe class NativeList<T> : IDisposable where T : unmanaged
{
    private const nuint Alignment = 64;

    private T* _data;
    private int _capacity;
    private int _count;
    private bool _disposed;

    public NativeList(int initialCapacity = 16, string debugTag = "NativeList")
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(initialCapacity);
        _capacity = initialCapacity;
        _data = (T*)NativeMemoryTracker.AlignedAlloc((nuint)_capacity * (nuint)sizeof(T), Alignment, debugTag);
    }

    public int Count => _count;
    public int Capacity => _capacity;
    public bool IsEmpty => _count == 0;

    public ref T this[int index]
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get
        {
            if ((uint)index >= (uint)_count)
            {
                throw new ArgumentOutOfRangeException(nameof(index));
            }

            return ref _data[index];
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Span<T> AsSpan() => new(_data, _count);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ReadOnlySpan<T> AsReadOnlySpan() => new(_data, _count);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Add(in T item)
    {
        // Copy first: `item` may refer into this list, which Grow frees.
        T copy = item;
        if (_count >= _capacity)
        {
            Grow(_capacity * 2);
        }

        _data[_count++] = copy;
    }

    public void AddRange(ReadOnlySpan<T> items)
    {
        if (items.Overlaps(AsReadOnlySpan()))
        {
            items = items.ToArray();
        }

        int required = _count + items.Length;
        if (required > _capacity)
        {
            int newCap = Math.Max(required, _capacity * 2);
            Grow(newCap);
        }

        items.CopyTo(new Span<T>(_data + _count, items.Length));
        _count = required;
    }

    public void RemoveAtSwapBack(int index)
    {
        if ((uint)index >= (uint)_count)
        {
            throw new ArgumentOutOfRangeException(nameof(index));
        }

        _count--;
        if (index < _count)
        {
            _data[index] = _data[_count];
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Clear() => _count = 0;

    private void Grow(int newCapacity)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        nuint newBytes = (nuint)newCapacity * (nuint)sizeof(T);
        nuint oldBytes = (nuint)_capacity * (nuint)sizeof(T);
        T* newPtr = (T*)NativeMemoryTracker.AlignedAlloc(newBytes, Alignment, typeof(NativeList<T>).Name);
        if (_count > 0)
        {
            Buffer.MemoryCopy(_data, newPtr, newBytes, (nuint)_count * (nuint)sizeof(T));
        }

        NativeMemoryTracker.AlignedFree(_data, oldBytes);
        _data = newPtr;
        _capacity = newCapacity;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_data != null)
        {
            NativeMemoryTracker.AlignedFree(_data, (nuint)_capacity * (nuint)sizeof(T));
            _data = null;
            _capacity = 0;
            _count = 0;
        }
    }
}
