using System.Runtime.CompilerServices;

namespace Magnetar.ECS;

/// <summary>Metadata describing a single unmanaged ECS component type.</summary>
public readonly record struct ComponentTypeInfo(
    int Id,
    int Size,
    int Alignment,
    bool IsTag,
    Type ManagedType);

/// <summary>
/// Lock-free hot-path component type registry.
/// Each unmanaged type <typeparamref name="T"/> receives a stable dense integer ID cached in a static generic slot.
/// </summary>
public static class ComponentRegistry
{
    private const int MaxComponents = 1024;
    private static readonly ComponentTypeInfo[] _infos = new ComponentTypeInfo[MaxComponents];
    private static int _nextId;

    private static class Cache<T> where T : unmanaged
    {
        public static readonly ComponentTypeInfo Info = Register(typeof(T), Unsafe.SizeOf<T>());
    }

    /// <summary>Returns the cached metadata for unmanaged component <typeparamref name="T"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ComponentTypeInfo Get<T>() where T : unmanaged => Cache<T>.Info;

    /// <summary>Returns the dense integer ID for unmanaged component <typeparamref name="T"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int IdOf<T>() where T : unmanaged => Cache<T>.Info.Id;

    /// <summary>Looks up metadata by registered component ID.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ComponentTypeInfo GetById(int id) => _infos[id];

    private static ComponentTypeInfo Register(Type type, int size)
    {
        int id = Interlocked.Increment(ref _nextId) - 1;
        if ((uint)id >= MaxComponents)
        {
            throw new InvalidOperationException($"Exceeded maximum registered ECS component count ({MaxComponents}).");
        }

        bool isTag = size == 0;
        int align = size >= 16 ? 16 : (size >= 8 ? 8 : Math.Max(4, size));
        var info = new ComponentTypeInfo(id, size, align, isTag, type);
        _infos[id] = info;
        return info;
    }
}

/// <summary>Compact sorted signature of component IDs uniquely identifying an archetype.</summary>
public readonly struct ComponentSignature : IEquatable<ComponentSignature>
{
    private readonly int[] _ids;
    private readonly int _hash;

    public ComponentSignature(ReadOnlySpan<int> sortedUniqueIds)
    {
        _ids = sortedUniqueIds.ToArray();
        var hc = new HashCode();
        for (int i = 0; i < _ids.Length; i++)
        {
            hc.Add(_ids[i]);
        }
        _hash = hc.ToHashCode();
    }

    public ReadOnlySpan<int> Ids => _ids;
    public int Length => _ids.Length;

    public bool Contains(int id) => Array.BinarySearch(_ids, id) >= 0;

    public bool ContainsAll(ReadOnlySpan<int> subset)
    {
        for (int i = 0; i < subset.Length; i++)
        {
            if (Array.BinarySearch(_ids, subset[i]) < 0)
            {
                return false;
            }
        }
        return true;
    }

    public ComponentSignature With(int id)
    {
        if (Contains(id))
        {
            return this;
        }

        int[] next = new int[_ids.Length + 1];
        int insert = 0;
        while (insert < _ids.Length && _ids[insert] < id)
        {
            next[insert] = _ids[insert];
            insert++;
        }
        next[insert] = id;
        for (int i = insert; i < _ids.Length; i++)
        {
            next[i + 1] = _ids[i];
        }
        return new ComponentSignature(next);
    }

    public ComponentSignature Without(int id)
    {
        int idx = Array.BinarySearch(_ids, id);
        if (idx < 0)
        {
            return this;
        }

        int[] next = new int[_ids.Length - 1];
        if (idx > 0) Array.Copy(_ids, 0, next, 0, idx);
        if (idx < _ids.Length - 1) Array.Copy(_ids, idx + 1, next, idx, _ids.Length - idx - 1);
        return new ComponentSignature(next);
    }

    public bool Equals(ComponentSignature other) =>
        _hash == other._hash && _ids.AsSpan().SequenceEqual(other._ids);

    public override bool Equals(object? obj) => obj is ComponentSignature other && Equals(other);
    public override int GetHashCode() => _hash;
    public static bool operator ==(ComponentSignature left, ComponentSignature right) => left.Equals(right);
    public static bool operator !=(ComponentSignature left, ComponentSignature right) => !left.Equals(right);
}
