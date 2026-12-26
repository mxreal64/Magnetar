using System.Runtime.CompilerServices;
using Magnetar.Foundation;

namespace Magnetar.ECS;

/// <summary>
/// A 16 KB cache-line-aligned unmanaged SoA storage chunk holding entities of a single <see cref="Archetype"/>.
/// Invisible to the garbage collector and directly SIMD-friendly.
/// </summary>
public sealed unsafe class ArchetypeChunk : IDisposable
{
    public const int ChunkSizeBytes = 16 * 1024;
    private const nuint Alignment = 64;

    private byte* _buffer;
    private readonly int[] _columnOffsets;
    private readonly uint[] _columnVersions;
    private readonly int[] _componentSizes;
    private bool _disposed;

    public int Capacity { get; }
    public int Count { get; internal set; }

    internal ArchetypeChunk(ReadOnlySpan<ComponentTypeInfo> types, int capacity)
    {
        Capacity = capacity;
        _columnOffsets = new int[types.Length];
        _columnVersions = new uint[types.Length];
        _componentSizes = new int[types.Length];

        _buffer = (byte*)NativeMemoryTracker.AlignedAlloc(ChunkSizeBytes, Alignment, "ECS.ArchetypeChunk");

        int offset = AlignUp(capacity * sizeof(Entity), 16);
        for (int i = 0; i < types.Length; i++)
        {
            _componentSizes[i] = types[i].Size;
            if (types[i].Size == 0)
            {
                _columnOffsets[i] = -1;
                continue;
            }

            offset = AlignUp(offset, Math.Max(16, types[i].Alignment));
            _columnOffsets[i] = offset;
            offset += capacity * types[i].Size;
        }
    }

    public Span<Entity> Entities => new((Entity*)_buffer, Count);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Span<T> GetColumn<T>(int columnIndex) where T : unmanaged =>
        new((T*)(_buffer + _columnOffsets[columnIndex]), Count);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void* GetRawElement(int columnIndex, int row) =>
        _columnOffsets[columnIndex] < 0
            ? null
            : _buffer + _columnOffsets[columnIndex] + row * _componentSizes[columnIndex];

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public uint GetColumnVersion(int columnIndex) => _columnVersions[columnIndex];

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void MarkColumnDirty(int columnIndex, uint tick) => _columnVersions[columnIndex] = tick;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void SetEntity(int row, Entity entity) => ((Entity*)_buffer)[row] = entity;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal Entity GetEntity(int row) => ((Entity*)_buffer)[row];

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void CopyRowFrom(int dstRow, ArchetypeChunk src, int srcRow, int dstCol, int srcCol)
    {
        int size = _componentSizes[dstCol];
        if (size > 0)
        {
            Buffer.MemoryCopy(
                src._buffer + src._columnOffsets[srcCol] + srcRow * size,
                _buffer + _columnOffsets[dstCol] + dstRow * size,
                size,
                size);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void MoveLastRowTo(int dstRow, int lastRow)
    {
        SetEntity(dstRow, GetEntity(lastRow));
        for (int col = 0; col < _columnOffsets.Length; col++)
        {
            int size = _componentSizes[col];
            if (size <= 0)
            {
                continue;
            }

            int colBase = _columnOffsets[col];
            Buffer.MemoryCopy(
                _buffer + colBase + lastRow * size,
                _buffer + colBase + dstRow * size,
                size,
                size);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int AlignUp(int value, int alignment)
    {
        int mask = alignment - 1;
        return (value + mask) & ~mask;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_buffer != null)
        {
            NativeMemoryTracker.AlignedFree(_buffer, ChunkSizeBytes);
            _buffer = null;
        }
    }
}

/// <summary>Owns all 16 KB chunks for a unique <see cref="ComponentSignature"/>.</summary>
public sealed class Archetype : IDisposable
{
    private readonly ComponentTypeInfo[] _types;
    private readonly Dictionary<int, int> _idToColumn = [];
    private readonly List<ArchetypeChunk> _chunks = [];
    private bool _disposed;

    public ComponentSignature Signature { get; }
    public int ChunkCapacity { get; }
    public int EntityCount { get; private set; }
    public IReadOnlyList<ArchetypeChunk> Chunks => _chunks;
    public ReadOnlySpan<ComponentTypeInfo> Types => _types;

    public Archetype(ComponentSignature signature)
    {
        Signature = signature;
        _types = new ComponentTypeInfo[signature.Length];
        int bytesPerEntity = 8; // Entity struct
        for (int i = 0; i < signature.Length; i++)
        {
            ComponentTypeInfo info = ComponentRegistry.GetById(signature.Ids[i]);
            _types[i] = info;
            _idToColumn[info.Id] = i;
            bytesPerEntity += info.Size;
        }

        // Conservative capacity accounting for worst-case 16-byte inter-column padding.
        int paddingBudget = (_types.Length + 1) * 16;
        int usable = ArchetypeChunk.ChunkSizeBytes - paddingBudget;
        if (bytesPerEntity > usable)
        {
            throw new InvalidOperationException($"Components need {bytesPerEntity} bytes per entity; a chunk holds {usable}.");
        }

        ChunkCapacity = usable / bytesPerEntity;
    }

    public int GetColumnIndex(int componentId) =>
        _idToColumn.TryGetValue(componentId, out int col) ? col : -1;

    internal (int ChunkIndex, int Row) AddEntity(Entity entity)
    {
        int chunkIdx = -1;
        for (int i = 0; i < _chunks.Count; i++)
        {
            if (_chunks[i].Count < _chunks[i].Capacity)
            {
                chunkIdx = i;
                break;
            }
        }

        if (chunkIdx < 0)
        {
            chunkIdx = _chunks.Count;
            _chunks.Add(new ArchetypeChunk(_types, ChunkCapacity));
        }

        ArchetypeChunk chunk = _chunks[chunkIdx];
        int row = chunk.Count++;
        chunk.SetEntity(row, entity);
        EntityCount++;
        return (chunkIdx, row);
    }

    /// <summary>Swap-back removes a row and returns the moved entity (or <see cref="Entity.Null"/> if last).</summary>
    internal Entity RemoveRowSwapBack(int chunkIndex, int row)
    {
        ArchetypeChunk chunk = _chunks[chunkIndex];
        int lastRow = chunk.Count - 1;
        Entity moved = Entity.Null;

        if (row != lastRow)
        {
            chunk.MoveLastRowTo(row, lastRow);
            moved = chunk.GetEntity(row);
        }

        chunk.Count = lastRow;
        EntityCount--;
        return moved;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        foreach (ArchetypeChunk chunk in _chunks)
        {
            chunk.Dispose();
        }
        _chunks.Clear();
    }
}
