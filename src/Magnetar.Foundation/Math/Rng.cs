using System.Runtime.CompilerServices;

namespace Magnetar.Foundation;

/// <summary>
/// Fast, deterministic PCG32 pseudo-random number generator (value type, zero heap allocation).
/// Suitable for reproducible simulation, procedural generation, and testing.
/// </summary>
public struct Rng
{
    private ulong _state;
    private readonly ulong _inc;

    public Rng(ulong seed, ulong sequence = 54UL)
    {
        _state = 0UL;
        _inc = (sequence << 1) | 1UL;
        NextUInt();
        _state += seed;
        NextUInt();
    }

    /// <summary>Generates the next uniformly distributed 32-bit unsigned integer.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public uint NextUInt()
    {
        ulong oldState = _state;
        _state = oldState * 6364136223846793005UL + _inc;
        uint xorShifted = (uint)(((oldState >> 18) ^ oldState) >> 27);
        int rot = (int)(oldState >> 59);
        return (xorShifted >> rot) | (xorShifted << ((-rot) & 31));
    }

    /// <summary>Generates a float in [0, 1).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float NextFloat() => (NextUInt() >> 8) * (1f / 16777216f);

    /// <summary>Generates a float in [min, max).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float Range(float min, float max) => min + (max - min) * NextFloat();

    /// <summary>Generates an integer in [minInclusive, maxExclusive).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int Range(int minInclusive, int maxExclusive)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(minInclusive, maxExclusive);
        uint span = (uint)(maxExclusive - minInclusive);
        return minInclusive + (int)(NextUInt() % span);
    }
}
