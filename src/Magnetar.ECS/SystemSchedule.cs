namespace Magnetar.ECS;

/// <summary>Component read/write access contract declared by an ECS system for conflict-free scheduling.</summary>
public sealed class SystemDescriptor
{
    public string Name { get; }
    public Action<World, float> Execute { get; }
    public HashSet<int> Reads { get; } = [];
    public HashSet<int> Writes { get; } = [];

    public SystemDescriptor(string name, Action<World, float> execute)
    {
        Name = name;
        Execute = execute;
    }

    public SystemDescriptor Read<T>() where T : unmanaged
    {
        Reads.Add(ComponentRegistry.IdOf<T>());
        return this;
    }

    public SystemDescriptor Write<T>() where T : unmanaged
    {
        int id = ComponentRegistry.IdOf<T>();
        Writes.Add(id);
        return this;
    }

    public bool ConflictsWith(SystemDescriptor other)
    {
        foreach (int w in Writes)
        {
            if (other.Writes.Contains(w) || other.Reads.Contains(w))
            {
                return true;
            }
        }

        foreach (int r in Reads)
        {
            if (other.Writes.Contains(r))
            {
                return true;
            }
        }

        return false;
    }
}

/// <summary>
/// Deterministic ECS schedule that groups non-conflicting systems into parallel execution waves.
/// </summary>
public sealed class SystemSchedule
{
    private readonly List<SystemDescriptor> _systems = [];
    private List<List<SystemDescriptor>>? _compiledWaves;

    public SystemDescriptor Add(string name, Action<World, float> execute)
    {
        var desc = new SystemDescriptor(name, execute);
        _systems.Add(desc);
        _compiledWaves = null;
        return desc;
    }

    /// <summary>Compiles systems into dependency-respecting waves that can execute in parallel.</summary>
    public IReadOnlyList<IReadOnlyList<SystemDescriptor>> CompileWaves()
    {
        if (_compiledWaves is not null)
        {
            return _compiledWaves;
        }

        var waves = new List<List<SystemDescriptor>>();
        foreach (SystemDescriptor sys in _systems)
        {
            bool placed = false;
            foreach (List<SystemDescriptor> wave in waves)
            {
                bool conflicts = false;
                foreach (SystemDescriptor existing in wave)
                {
                    if (sys.ConflictsWith(existing))
                    {
                        conflicts = true;
                        break;
                    }
                }

                if (!conflicts)
                {
                    wave.Add(sys);
                    placed = true;
                    break;
                }
            }

            if (!placed)
            {
                waves.Add([sys]);
            }
        }

        _compiledWaves = waves;
        return waves;
    }

    /// <summary>Executes all compiled waves against <paramref name="world"/>.</summary>
    public void Execute(World world, float deltaTime)
    {
        var waves = CompileWaves();
        for (int w = 0; w < waves.Count; w++)
        {
            var wave = waves[w];
            if (wave.Count == 1)
            {
                wave[0].Execute(world, deltaTime);
            }
            else
            {
                Parallel.For(0, wave.Count, i => wave[i].Execute(world, deltaTime));
            }
        }
    }
}
