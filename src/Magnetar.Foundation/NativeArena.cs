using System.Runtime.CompilerServices;

namespace Magnetar.Foundation;

/// <summary>
/// A cache-line aligned linear bump allocator backed by unmanaged memory.
/// Designed for per-frame transient allocations with O(1) reset and zero GC pressure.
/// </summary>
public sealed unsafe class NativeArena : IDisposable
{
    public const nuint DefaultAlignment = 64;

    private byte* _base;
    private nuint _capacity;
    private nuint _offset;
    private bool _disposed;

    public NativeArena(nuint capacityBytes, string debugTag = "NativeArena")
    {
        if (capacityBytes == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(capacityBytes), "Arena capacity must be positive.");
        }

        _capacity = AlignUp(capacityBytes, DefaultAlignment);
        _base = (byte*)NativeMemoryTracker.AlignedAlloc(_capacity, DefaultAlignment, debugTag);
        _offset = 0;
    }

    /// <summary>Total capacity in bytes.</summary>
    public nuint Capacity => _capacity;

    /// <summary>Raw base pointer to the start of the arena backing memory.</summary>
    public byte* BasePointer => _base;

    /// <summary>Bytes currently consumed.</summary>
    public nuint Used => _offset;

    /// <summary>Remaining free bytes.</summary>
    public nuint Remaining => _capacity - _offset;

    /// <summary>Opaque rewind marker returned by <see cref="Mark"/>.</summary>
    public readonly record struct Marker(nuint Offset);

    /// <summary>Captures the current bump offset for scoped rewind.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Marker Mark() => new(_offset);

    /// <summary>Rewinds the arena to a previously captured <see cref="Marker"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Rewind(Marker marker)
    {
        if (marker.Offset > _offset)
        {
            throw new ArgumentOutOfRangeException(nameof(marker), "Cannot rewind forward past current arena offset.");
        }

        _offset = marker.Offset;
    }

    /// <summary>Resets the arena in O(1) time without releasing backing memory.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Reset() => _offset = 0;

    /// <summary>Allocates raw aligned bytes from the arena.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void* AllocRaw(nuint byteCount, nuint alignment = DefaultAlignment)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        nuint alignedOffset = AlignUp(_offset, alignment);
        nuint newOffset = alignedOffset + byteCount;
        if (newOffset > _capacity || newOffset < alignedOffset)
        {
            throw new InvalidOperationException(
                $"NativeArena exhausted: requested {byteCount} bytes (align {alignment}), remaining {Remaining} bytes.");
        }

        _offset = newOffset;
        return _base + alignedOffset;
    }

    /// <summary>Allocates a typed unmanaged span from the arena.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Span<T> Alloc<T>(int count, bool zeroInit = false) where T : unmanaged
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        if (count == 0)
        {
            return Span<T>.Empty;
        }

        nuint byteCount = (nuint)count * (nuint)sizeof(T);
        nuint alignment = (nuint)Math.Max(Unsafe.SizeOf<T>() >= 16 ? 16 : 8, 1);
        void* ptr = AllocRaw(byteCount, alignment);
        var span = new Span<T>(ptr, count);
        if (zeroInit)
        {
            span.Clear();
        }

        return span;
    }

    /// <summary>Copies an existing span into arena-owned memory.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Span<T> CopyFrom<T>(ReadOnlySpan<T> source) where T : unmanaged
    {
        Span<T> dst = Alloc<T>(source.Length);
        source.CopyTo(dst);
        return dst;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static nuint AlignUp(nuint value, nuint alignment)
    {
        nuint mask = alignment - 1;
        return (value + mask) & ~mask;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_base != null)
        {
            NativeMemoryTracker.AlignedFree(_base, _capacity);
            _base = null;
            _capacity = 0;
            _offset = 0;
        }
    }
}
