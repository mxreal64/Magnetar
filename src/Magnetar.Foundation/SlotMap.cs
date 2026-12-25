using System.Runtime.CompilerServices;

namespace Magnetar.Foundation;

/// <summary>
/// Dense, generation-checked slot container keyed by <see cref="Handle{T}"/>.
/// Allocation-free on steady-state insert, lookup, and removal once capacity is warmed.
/// </summary>
public sealed class SlotMap<T>
{
    private struct Slot
    {
        public T? Value;
        public uint Generation;
        public int NextFree;
        public bool Occupied;
    }

    private Slot[] _slots;
    private int _freeHead = -1;
    private int _highWaterMark;
    private int _count;

    public SlotMap(int initialCapacity = 64)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(initialCapacity);
        _slots = new Slot[initialCapacity];
    }

    /// <summary>Number of currently live entries.</summary>
    public int Count => _count;

    /// <summary>Current allocated slot capacity.</summary>
    public int Capacity => _slots.Length;

    /// <summary>Inserts a value and returns a unique generational handle.</summary>
    public Handle<T> Add(T value)
    {
        int index;
        if (_freeHead >= 0)
        {
            index = _freeHead;
            _freeHead = _slots[index].NextFree;
        }
        else
        {
            if (_highWaterMark >= _slots.Length)
            {
                Grow();
            }

            index = _highWaterMark++;
            if (_slots[index].Generation == 0)
            {
                _slots[index].Generation = 1;
            }
        }

        ref Slot slot = ref _slots[index];
        slot.Value = value;
        slot.Occupied = true;
        slot.NextFree = -1;
        _count++;

        return new Handle<T>((uint)index, slot.Generation);
    }

    /// <summary>Checks whether <paramref name="handle"/> currently refers to a live slot.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsAlive(Handle<T> handle)
    {
        if (!handle.IsValid || handle.Index >= (uint)_highWaterMark)
        {
            return false;
        }

        ref readonly Slot slot = ref _slots[handle.Index];
        return slot.Occupied && slot.Generation == handle.Generation;
    }

    /// <summary>Attempts to retrieve the value for <paramref name="handle"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryGet(Handle<T> handle, out T? value)
    {
        if (IsAlive(handle))
        {
            value = _slots[handle.Index].Value;
            return true;
        }

        value = default;
        return false;
    }

    /// <summary>Returns a managed reference to a live slot's value. Throws if the handle is stale.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ref T GetRef(Handle<T> handle)
    {
        if (!IsAlive(handle))
        {
            throw new InvalidOperationException($"Handle {handle} is invalid or stale.");
        }

        return ref _slots[handle.Index].Value!;
    }

    /// <summary>Removes the entry at <paramref name="handle"/> and bumps its slot generation.</summary>
    public bool Remove(Handle<T> handle)
    {
        if (!IsAlive(handle))
        {
            return false;
        }

        ref Slot slot = ref _slots[handle.Index];
        slot.Value = default;
        slot.Occupied = false;
        slot.Generation = slot.Generation == uint.MaxValue ? 1u : slot.Generation + 1u;
        slot.NextFree = _freeHead;
        _freeHead = (int)handle.Index;
        _count--;
        return true;
    }

    /// <summary>Clears all live entries while bumping generations so old handles remain invalid.</summary>
    public void Clear()
    {
        _freeHead = -1;
        for (int i = _highWaterMark - 1; i >= 0; i--)
        {
            ref Slot slot = ref _slots[i];
            if (slot.Occupied)
            {
                slot.Value = default;
                slot.Occupied = false;
                slot.Generation = slot.Generation == uint.MaxValue ? 1u : slot.Generation + 1u;
            }

            slot.NextFree = _freeHead;
            _freeHead = i;
        }

        _count = 0;
    }

    private void Grow()
    {
        int newSize = Math.Max(64, _slots.Length * 2);
        Array.Resize(ref _slots, newSize);
    }
}
