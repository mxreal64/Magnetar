using System.Runtime.CompilerServices;

namespace Magnetar.ECS;

/// <summary>
/// Owns all entities, 16 KB unmanaged SoA <see cref="Archetype"/> chunks, and component query iteration.
/// Completely decoupled from rendering and windowing (headless-first).
/// </summary>
public sealed unsafe class World : IDisposable
{
    private struct EntityRecord
    {
        public uint Generation;
        public Archetype? Archetype;
        public int ChunkIndex;
        public int Row;
        public int NextFree;
        public bool Alive;
    }

    private EntityRecord[] _records;
    private int _freeHead = -1;
    private int _highWaterMark;
    private int _aliveCount;

    private readonly Dictionary<ComponentSignature, Archetype> _archetypes = [];
    private readonly List<Archetype> _archetypeList = [];
    private bool _disposed;

    public World(int initialEntityCapacity = 1024)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(initialEntityCapacity);
        _records = new EntityRecord[initialEntityCapacity];
    }

    /// <summary>Monotonically increasing tick used for reactive chunk change detection.</summary>
    public uint Tick { get; private set; } = 1;

    /// <summary>Number of currently alive entities.</summary>
    public int EntityCount => _aliveCount;

    /// <summary>Number of distinct component archetypes currently allocated.</summary>
    public int ArchetypeCount => _archetypeList.Count;

    /// <summary>Advances the world's change-detection tick.</summary>
    public void AdvanceTick() => Tick++;

    public Entity CreateEntity()
    {
        int index;
        if (_freeHead >= 0)
        {
            index = _freeHead;
            _freeHead = _records[index].NextFree;
        }
        else
        {
            if (_highWaterMark >= _records.Length)
            {
                Array.Resize(ref _records, Math.Max(1024, _records.Length * 2));
            }

            index = _highWaterMark++;
            if (_records[index].Generation == 0)
            {
                _records[index].Generation = 1;
            }
        }

        ref EntityRecord rec = ref _records[index];
        rec.Alive = true;
        rec.Archetype = null;
        rec.ChunkIndex = -1;
        rec.Row = -1;
        rec.NextFree = -1;
        _aliveCount++;
        return new Entity((uint)index, rec.Generation);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsAlive(Entity entity)
    {
        if (!entity.IsValid || entity.Index >= (uint)_highWaterMark)
        {
            return false;
        }

        ref readonly EntityRecord rec = ref _records[entity.Index];
        return rec.Alive && rec.Generation == entity.Generation;
    }

    public bool DestroyEntity(Entity entity)
    {
        if (!IsAlive(entity))
        {
            return false;
        }

        ref EntityRecord rec = ref _records[entity.Index];
        if (rec.Archetype is not null)
        {
            Entity moved = rec.Archetype.RemoveRowSwapBack(rec.ChunkIndex, rec.Row);
            if (moved.IsValid)
            {
                _records[moved.Index].ChunkIndex = rec.ChunkIndex;
                _records[moved.Index].Row = rec.Row;
            }
        }

        rec.Archetype = null;
        rec.ChunkIndex = -1;
        rec.Row = -1;
        rec.Alive = false;
        rec.Generation = rec.Generation == uint.MaxValue ? 1u : rec.Generation + 1u;
        rec.NextFree = _freeHead;
        _freeHead = (int)entity.Index;
        _aliveCount--;
        return true;
    }

    public bool Has<T>(Entity entity) where T : unmanaged
    {
        if (!IsAlive(entity))
        {
            return false;
        }

        Archetype? arch = _records[entity.Index].Archetype;
        return arch is not null && arch.GetColumnIndex(ComponentRegistry.IdOf<T>()) >= 0;
    }

    public void Set<T>(Entity entity, in T value) where T : unmanaged
    {
        if (!IsAlive(entity))
        {
            throw new InvalidOperationException($"Entity {entity} is not alive.");
        }

        // Copy first: `value` may point into chunk memory that a structural move overwrites.
        T copy = value;
        int compId = ComponentRegistry.IdOf<T>();
        ref EntityRecord rec = ref _records[entity.Index];

        if (rec.Archetype is null)
        {
            Archetype target = GetOrCreateArchetype(new ComponentSignature([compId]));
            var (chunkIdx, row) = target.AddEntity(entity);
            rec.Archetype = target;
            rec.ChunkIndex = chunkIdx;
            rec.Row = row;
            int col = target.GetColumnIndex(compId);
            WriteComponent(target.Chunks[chunkIdx], col, row, in copy);
            return;
        }

        int existingCol = rec.Archetype.GetColumnIndex(compId);
        if (existingCol >= 0)
        {
            WriteComponent(rec.Archetype.Chunks[rec.ChunkIndex], existingCol, rec.Row, in copy);
            return;
        }

        // Move entity to expanded archetype.
        Archetype newArch = GetOrCreateArchetype(rec.Archetype.Signature.With(compId));
        MoveEntity(entity, ref rec, newArch);
        int newCol = newArch.GetColumnIndex(compId);
        WriteComponent(newArch.Chunks[rec.ChunkIndex], newCol, rec.Row, in copy);
    }

    public ref T GetRef<T>(Entity entity) where T : unmanaged
    {
        if (!IsAlive(entity))
        {
            throw new InvalidOperationException($"Entity {entity} is not alive.");
        }

        ref readonly EntityRecord rec = ref _records[entity.Index];
        if (rec.Archetype is null)
        {
            throw new InvalidOperationException($"Entity {entity} has no component {typeof(T).Name}.");
        }

        int col = rec.Archetype.GetColumnIndex(ComponentRegistry.IdOf<T>());
        if (col < 0)
        {
            throw new InvalidOperationException($"Entity {entity} does not have component {typeof(T).Name}.");
        }

        ArchetypeChunk chunk = rec.Archetype.Chunks[rec.ChunkIndex];
        chunk.MarkColumnDirty(col, Tick);
        return ref Unsafe.AsRef<T>(chunk.GetRawElement(col, rec.Row));
    }

    public bool Remove<T>(Entity entity) where T : unmanaged
    {
        if (!IsAlive(entity))
        {
            return false;
        }

        int compId = ComponentRegistry.IdOf<T>();
        ref EntityRecord rec = ref _records[entity.Index];
        if (rec.Archetype is null || rec.Archetype.GetColumnIndex(compId) < 0)
        {
            return false;
        }

        ComponentSignature nextSig = rec.Archetype.Signature.Without(compId);
        if (nextSig.Length == 0)
        {
            Entity moved = rec.Archetype.RemoveRowSwapBack(rec.ChunkIndex, rec.Row);
            if (moved.IsValid)
            {
                _records[moved.Index].ChunkIndex = rec.ChunkIndex;
                _records[moved.Index].Row = rec.Row;
            }
            rec.Archetype = null;
            rec.ChunkIndex = -1;
            rec.Row = -1;
            return true;
        }

        Archetype newArch = GetOrCreateArchetype(nextSig);
        MoveEntity(entity, ref rec, newArch);
        return true;
    }

    /// <summary>Zero-allocation chunk iteration for a single component type.</summary>
    public void ForEach<T1>(nint context, delegate*<Span<T1>, nint, void> body)
        where T1 : unmanaged
    {
        int id1 = ComponentRegistry.IdOf<T1>();
        for (int a = 0; a < _archetypeList.Count; a++)
        {
            Archetype arch = _archetypeList[a];
            int c1 = arch.GetColumnIndex(id1);
            if (c1 < 0)
            {
                continue;
            }

            IReadOnlyList<ArchetypeChunk> chunks = arch.Chunks;
            for (int i = 0; i < chunks.Count; i++)
            {
                ArchetypeChunk chunk = chunks[i];
                if (chunk.Count == 0)
                {
                    continue;
                }

                body(chunk.GetColumn<T1>(c1), context);
            }
        }
    }

    /// <summary>Zero-allocation chunk iteration for two component types (SoA spans).</summary>
    public void ForEach<T1, T2>(nint context, delegate*<Span<T1>, Span<T2>, nint, void> body)
        where T1 : unmanaged
        where T2 : unmanaged
    {
        int id1 = ComponentRegistry.IdOf<T1>();
        int id2 = ComponentRegistry.IdOf<T2>();
        for (int a = 0; a < _archetypeList.Count; a++)
        {
            Archetype arch = _archetypeList[a];
            int c1 = arch.GetColumnIndex(id1);
            int c2 = arch.GetColumnIndex(id2);
            if (c1 < 0 || c2 < 0)
            {
                continue;
            }

            IReadOnlyList<ArchetypeChunk> chunks = arch.Chunks;
            for (int i = 0; i < chunks.Count; i++)
            {
                ArchetypeChunk chunk = chunks[i];
                if (chunk.Count == 0)
                {
                    continue;
                }

                body(chunk.GetColumn<T1>(c1), chunk.GetColumn<T2>(c2), context);
            }
        }
    }

    /// <summary>Zero-allocation chunk iteration for three component types (SoA spans).</summary>
    public void ForEach<T1, T2, T3>(nint context, delegate*<Span<T1>, Span<T2>, Span<T3>, nint, void> body)
        where T1 : unmanaged
        where T2 : unmanaged
        where T3 : unmanaged
    {
        int id1 = ComponentRegistry.IdOf<T1>();
        int id2 = ComponentRegistry.IdOf<T2>();
        int id3 = ComponentRegistry.IdOf<T3>();
        for (int a = 0; a < _archetypeList.Count; a++)
        {
            Archetype arch = _archetypeList[a];
            int c1 = arch.GetColumnIndex(id1);
            int c2 = arch.GetColumnIndex(id2);
            int c3 = arch.GetColumnIndex(id3);
            if (c1 < 0 || c2 < 0 || c3 < 0)
            {
                continue;
            }

            IReadOnlyList<ArchetypeChunk> chunks = arch.Chunks;
            for (int i = 0; i < chunks.Count; i++)
            {
                ArchetypeChunk chunk = chunks[i];
                if (chunk.Count == 0)
                {
                    continue;
                }

                body(chunk.GetColumn<T1>(c1), chunk.GetColumn<T2>(c2), chunk.GetColumn<T3>(c3), context);
            }
        }
    }

    /// <summary>Returns the list of archetypes containing all specified component IDs (caller-supplied buffer).</summary>
    public int QueryArchetypes(ReadOnlySpan<int> requiredComponentIds, Span<Archetype> destination)
    {
        int written = 0;
        for (int i = 0; i < _archetypeList.Count && written < destination.Length; i++)
        {
            if (_archetypeList[i].Signature.ContainsAll(requiredComponentIds))
            {
                destination[written++] = _archetypeList[i];
            }
        }
        return written;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void WriteComponent<T>(ArchetypeChunk chunk, int col, int row, in T value) where T : unmanaged
    {
        if (Unsafe.SizeOf<T>() > 0)
        {
            Unsafe.AsRef<T>(chunk.GetRawElement(col, row)) = value;
        }
        chunk.MarkColumnDirty(col, Tick);
    }

    private void MoveEntity(Entity entity, ref EntityRecord rec, Archetype dstArch)
    {
        Archetype srcArch = rec.Archetype!;
        int srcChunkIdx = rec.ChunkIndex;
        int srcRow = rec.Row;
        ArchetypeChunk srcChunk = srcArch.Chunks[srcChunkIdx];

        var (dstChunkIdx, dstRow) = dstArch.AddEntity(entity);
        ArchetypeChunk dstChunk = dstArch.Chunks[dstChunkIdx];

        ReadOnlySpan<int> srcIds = srcArch.Signature.Ids;
        for (int srcCol = 0; srcCol < srcIds.Length; srcCol++)
        {
            int dstCol = dstArch.GetColumnIndex(srcIds[srcCol]);
            if (dstCol >= 0)
            {
                dstChunk.CopyRowFrom(dstRow, srcChunk, srcRow, dstCol, srcCol);
                dstChunk.MarkColumnDirty(dstCol, Tick);
            }
        }

        Entity moved = srcArch.RemoveRowSwapBack(srcChunkIdx, srcRow);
        if (moved.IsValid)
        {
            _records[moved.Index].ChunkIndex = srcChunkIdx;
            _records[moved.Index].Row = srcRow;
        }

        rec.Archetype = dstArch;
        rec.ChunkIndex = dstChunkIdx;
        rec.Row = dstRow;
    }

    private Archetype GetOrCreateArchetype(ComponentSignature sig)
    {
        if (!_archetypes.TryGetValue(sig, out Archetype? arch))
        {
            arch = new Archetype(sig);
            _archetypes[sig] = arch;
            _archetypeList.Add(arch);
        }

        return arch;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        foreach (Archetype arch in _archetypeList)
        {
            arch.Dispose();
        }
        _archetypeList.Clear();
        _archetypes.Clear();
    }
}
