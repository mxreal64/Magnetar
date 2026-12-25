namespace Magnetar.ECS;

/// <summary>
/// A lightweight 64-bit generational entity handle (32-bit index + 32-bit generation).
/// Safe against dangling references when entity slots are recycled.
/// </summary>
public readonly record struct Entity(uint Index, uint Generation)
{
    public static readonly Entity Null = new(0, 0);

    public bool IsValid => Generation != 0;

    public ulong Packed => ((ulong)Generation << 32) | Index;

    public static Entity Unpack(ulong packed) =>
        new((uint)(packed & 0xFFFF_FFFFUL), (uint)(packed >> 32));

    public override string ToString() => IsValid ? $"Entity({Index}:v{Generation})" : "Entity(Null)";
}
