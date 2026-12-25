namespace Magnetar.Foundation;

/// <summary>
/// A strongly-typed, generationally versioned handle referencing a slot inside a <see cref="SlotMap{T}"/>
/// or external resource table.
/// </summary>
/// <typeparam name="TTag">Marker type distinguishing handle domains at compile time.</typeparam>
public readonly record struct Handle<TTag>(uint Index, uint Generation)
{
    /// <summary>Represents a null / unassigned handle.</summary>
    public static readonly Handle<TTag> Invalid = new(0, 0);

    /// <summary>Returns <see langword="true"/> when this handle has a non-zero generation.</summary>
    public bool IsValid => Generation != 0;

    /// <summary>Packs this handle into a 64-bit integer for GPU/binary transport.</summary>
    public ulong Packed => ((ulong)Generation << 32) | Index;

    /// <summary>Unpacks a 64-bit integer back into a typed handle.</summary>
    public static Handle<TTag> Unpack(ulong packed) =>
        new((uint)(packed & 0xFFFF_FFFFUL), (uint)(packed >> 32));

    public override string ToString() => IsValid ? $"{typeof(TTag).Name}({Index}:v{Generation})" : $"{typeof(TTag).Name}(Invalid)";
}
