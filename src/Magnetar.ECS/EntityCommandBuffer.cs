using System.Runtime.CompilerServices;
using Magnetar.Foundation;

namespace Magnetar.ECS;

/// <summary>
/// Deferred structural command buffer backed by an unmanaged <see cref="NativeArena"/>.
/// Allows systems to record entity creation, destruction, and component edits safely
/// during parallel iteration and flush them deterministically at a sync point.
/// </summary>
public sealed unsafe class EntityCommandBuffer : IDisposable
{
    private enum CommandKind : byte
    {
        DestroyEntity = 1,
        SetComponent = 2,
        RemoveComponent = 3
    }

    private struct CommandHeader
    {
        public CommandKind Kind;
        public Entity Entity;
        public int ComponentId;
        public int PayloadBytes;
    }

    private delegate void ApplyComponentFn(World world, Entity entity, void* payload);
    private delegate void RemoveComponentFn(World world, Entity entity);

    private readonly Lock _gate = new();
    private readonly NativeArena _arena;
    private readonly NativeList<int> _offsets;
    private readonly Dictionary<int, ApplyComponentFn> _applyHandlers = [];
    private readonly Dictionary<int, RemoveComponentFn> _removeHandlers = [];

    public EntityCommandBuffer(nuint capacityBytes = 256 * 1024)
    {
        _arena = new NativeArena(capacityBytes, "ECS.CommandBuffer");
        _offsets = new NativeList<int>(128, "ECS.CommandBufferOffsets");
    }

    public int CommandCount => _offsets.Count;

    public void DestroyEntity(Entity entity)
    {
        lock (_gate)
        {
            CommandHeader* hdr = (CommandHeader*)_arena.AllocRaw((nuint)sizeof(CommandHeader), 8);
            int offset = (int)((byte*)hdr - _arena.BasePointer);
            hdr->Kind = CommandKind.DestroyEntity;
            hdr->Entity = entity;
            hdr->ComponentId = -1;
            hdr->PayloadBytes = 0;
            _offsets.Add(offset);
        }
    }

    public void SetComponent<T>(Entity entity, in T value) where T : unmanaged
    {
        lock (_gate)
        {
            int compId = ComponentRegistry.IdOf<T>();
            if (!_applyHandlers.ContainsKey(compId))
            {
                _applyHandlers[compId] = static (w, e, p) => w.Set(e, in Unsafe.AsRef<T>(p));
            }

            int payloadSize = Unsafe.SizeOf<T>();
            CommandHeader* hdr = (CommandHeader*)_arena.AllocRaw((nuint)(sizeof(CommandHeader) + payloadSize), 8);
            int offset = (int)((byte*)hdr - _arena.BasePointer);
            hdr->Kind = CommandKind.SetComponent;
            hdr->Entity = entity;
            hdr->ComponentId = compId;
            hdr->PayloadBytes = payloadSize;
            if (payloadSize > 0)
            {
                Unsafe.AsRef<T>((byte*)hdr + sizeof(CommandHeader)) = value;
            }
            _offsets.Add(offset);
        }
    }

    public void RemoveComponent<T>(Entity entity) where T : unmanaged
    {
        lock (_gate)
        {
            int compId = ComponentRegistry.IdOf<T>();
            if (!_removeHandlers.ContainsKey(compId))
            {
                _removeHandlers[compId] = static (w, e) => w.Remove<T>(e);
            }

            CommandHeader* hdr = (CommandHeader*)_arena.AllocRaw((nuint)sizeof(CommandHeader), 8);
            int offset = (int)((byte*)hdr - _arena.BasePointer);
            hdr->Kind = CommandKind.RemoveComponent;
            hdr->Entity = entity;
            hdr->ComponentId = compId;
            hdr->PayloadBytes = 0;
            _offsets.Add(offset);
        }
    }

    /// <summary>Executes all recorded commands in strict FIFO order and resets the buffer.</summary>
    public void Playback(World world)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (_offsets.Count == 0)
        {
            return;
        }

        byte* arenaBase = _arena.BasePointer;
        ReadOnlySpan<int> offsets = _offsets.AsReadOnlySpan();

        try
        {
            for (int i = 0; i < offsets.Length; i++)
            {
                CommandHeader* hdr = (CommandHeader*)(arenaBase + offsets[i]);
                switch (hdr->Kind)
                {
                    case CommandKind.DestroyEntity:
                        world.DestroyEntity(hdr->Entity);
                        break;
                    case CommandKind.SetComponent:
                        _applyHandlers[hdr->ComponentId](world, hdr->Entity, (byte*)hdr + sizeof(CommandHeader));
                        break;
                    case CommandKind.RemoveComponent:
                        _removeHandlers[hdr->ComponentId](world, hdr->Entity);
                        break;
                }
            }
        }
        finally
        {
            // Never replay half-applied commands after a failure.
            Clear();
        }
    }

    public void Clear()
    {
        _offsets.Clear();
        _arena.Reset();
    }

    public void Dispose()
    {
        _offsets.Dispose();
        _arena.Dispose();
    }
}
