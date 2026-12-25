using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Magnetar.Foundation;

/// <summary>Linear RGBA floating-point color.</summary>
[StructLayout(LayoutKind.Sequential)]
public readonly struct ColorRgba : IEquatable<ColorRgba>
{
    public static readonly ColorRgba Transparent = new(0f, 0f, 0f, 0f);
    public static readonly ColorRgba Black = new(0f, 0f, 0f, 1f);
    public static readonly ColorRgba White = new(1f, 1f, 1f, 1f);
    public static readonly ColorRgba Red = new(1f, 0f, 0f, 1f);
    public static readonly ColorRgba Green = new(0f, 1f, 0f, 1f);
    public static readonly ColorRgba Blue = new(0f, 0f, 1f, 1f);

    public readonly float R;
    public readonly float G;
    public readonly float B;
    public readonly float A;

    public ColorRgba(float r, float g, float b, float a = 1f)
    {
        R = r;
        G = g;
        B = b;
        A = a;
    }

    public Vector4 ToVector4() => new(R, G, B, A);

    /// <summary>Packs into 8-bit-per-channel RGBA32.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public uint ToRgba8() =>
        ((uint)Math.Clamp((int)(R * 255f + 0.5f), 0, 255)) |
        ((uint)Math.Clamp((int)(G * 255f + 0.5f), 0, 255) << 8) |
        ((uint)Math.Clamp((int)(B * 255f + 0.5f), 0, 255) << 16) |
        ((uint)Math.Clamp((int)(A * 255f + 0.5f), 0, 255) << 24);

    public static ColorRgba Lerp(ColorRgba a, ColorRgba b, float t) => new(
        a.R + (b.R - a.R) * t,
        a.G + (b.G - a.G) * t,
        a.B + (b.B - a.B) * t,
        a.A + (b.A - a.A) * t);

    public bool Equals(ColorRgba other) =>
        R.Equals(other.R) && G.Equals(other.G) && B.Equals(other.B) && A.Equals(other.A);

    public override bool Equals(object? obj) => obj is ColorRgba other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(R, G, B, A);
    public static bool operator ==(ColorRgba left, ColorRgba right) => left.Equals(right);
    public static bool operator !=(ColorRgba left, ColorRgba right) => !left.Equals(right);
}

/// <summary>3D axis-aligned bounding box.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct Aabb3D : IEquatable<Aabb3D>
{
    public Vector3 Min;
    public Vector3 Max;

    public Aabb3D(Vector3 min, Vector3 max)
    {
        Min = min;
        Max = max;
    }

    public readonly Vector3 Center => (Min + Max) * 0.5f;
    public readonly Vector3 Extents => (Max - Min) * 0.5f;
    public readonly Vector3 Size => Max - Min;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly bool Contains(Vector3 point) =>
        point.X >= Min.X && point.X <= Max.X &&
        point.Y >= Min.Y && point.Y <= Max.Y &&
        point.Z >= Min.Z && point.Z <= Max.Z;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly bool Intersects(in Aabb3D other) =>
        Min.X <= other.Max.X && Max.X >= other.Min.X &&
        Min.Y <= other.Max.Y && Max.Y >= other.Min.Y &&
        Min.Z <= other.Max.Z && Max.Z >= other.Min.Z;

    public void Encapsulate(Vector3 point)
    {
        Min = Vector3.Min(Min, point);
        Max = Vector3.Max(Max, point);
    }

    public readonly bool Equals(Aabb3D other) => Min == other.Min && Max == other.Max;
    public override readonly bool Equals(object? obj) => obj is Aabb3D other && Equals(other);
    public override readonly int GetHashCode() => HashCode.Combine(Min, Max);
    public static bool operator ==(Aabb3D left, Aabb3D right) => left.Equals(right);
    public static bool operator !=(Aabb3D left, Aabb3D right) => !left.Equals(right);
}

/// <summary>2D axis-aligned bounding box.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct Aabb2D : IEquatable<Aabb2D>
{
    public Vector2 Min;
    public Vector2 Max;

    public Aabb2D(Vector2 min, Vector2 max)
    {
        Min = min;
        Max = max;
    }

    public readonly Vector2 Center => (Min + Max) * 0.5f;
    public readonly Vector2 Extents => (Max - Min) * 0.5f;
    public readonly Vector2 Size => Max - Min;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly bool Contains(Vector2 point) =>
        point.X >= Min.X && point.X <= Max.X &&
        point.Y >= Min.Y && point.Y <= Max.Y;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly bool Intersects(in Aabb2D other) =>
        Min.X <= other.Max.X && Max.X >= other.Min.X &&
        Min.Y <= other.Max.Y && Max.Y >= other.Min.Y;

    public readonly bool Equals(Aabb2D other) => Min == other.Min && Max == other.Max;
    public override readonly bool Equals(object? obj) => obj is Aabb2D other && Equals(other);
    public override readonly int GetHashCode() => HashCode.Combine(Min, Max);
    public static bool operator ==(Aabb2D left, Aabb2D right) => left.Equals(right);
    public static bool operator !=(Aabb2D left, Aabb2D right) => !left.Equals(right);
}
