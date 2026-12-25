using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Magnetar.Foundation;

/// <summary>Blittable 3D spatial transform (translation, rotation quaternion, non-uniform scale).</summary>
[StructLayout(LayoutKind.Sequential)]
public struct Transform3D : IEquatable<Transform3D>
{
    public static readonly Transform3D Identity = new(Vector3.Zero, Quaternion.Identity, Vector3.One);

    public Vector3 Position;
    public Quaternion Rotation;
    public Vector3 Scale;

    public Transform3D(Vector3 position, Quaternion rotation, Vector3 scale)
    {
        Position = position;
        Rotation = rotation;
        Scale = scale;
    }

    public Transform3D(Vector3 position) : this(position, Quaternion.Identity, Vector3.One) { }

    /// <summary>Computes the local-to-world 4x4 TRS matrix.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly Matrix4x4 ToMatrix() =>
        Matrix4x4.CreateScale(Scale) *
        Matrix4x4.CreateFromQuaternion(Rotation) *
        Matrix4x4.CreateTranslation(Position);

    /// <summary>Transforms a local point into parent/world space.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly Vector3 TransformPoint(Vector3 point) =>
        Vector3.Transform(point * Scale, Rotation) + Position;

    public readonly Vector3 Forward => Vector3.Transform(-Vector3.UnitZ, Rotation);
    public readonly Vector3 Right => Vector3.Transform(Vector3.UnitX, Rotation);
    public readonly Vector3 Up => Vector3.Transform(Vector3.UnitY, Rotation);

    public static Transform3D Lerp(in Transform3D a, in Transform3D b, float t) => new(
        Vector3.Lerp(a.Position, b.Position, t),
        Quaternion.Slerp(a.Rotation, b.Rotation, t),
        Vector3.Lerp(a.Scale, b.Scale, t));

    public readonly bool Equals(Transform3D other) =>
        Position == other.Position && Rotation == other.Rotation && Scale == other.Scale;

    public override readonly bool Equals(object? obj) => obj is Transform3D other && Equals(other);
    public override readonly int GetHashCode() => HashCode.Combine(Position, Rotation, Scale);
    public static bool operator ==(Transform3D left, Transform3D right) => left.Equals(right);
    public static bool operator !=(Transform3D left, Transform3D right) => !left.Equals(right);
}

/// <summary>Blittable 2D spatial transform with explicit Z sorting depth.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct Transform2D : IEquatable<Transform2D>
{
    public static readonly Transform2D Identity = new(Vector2.Zero, 0f, Vector2.One, 0f);

    public Vector2 Position;
    public float RotationRadians;
    public Vector2 Scale;
    public float Depth;

    public Transform2D(Vector2 position, float rotationRadians, Vector2 scale, float depth = 0f)
    {
        Position = position;
        RotationRadians = rotationRadians;
        Scale = scale;
        Depth = depth;
    }

    public Transform2D(Vector2 position, float depth = 0f) : this(position, 0f, Vector2.One, depth) { }

    /// <summary>Computes a 4x4 matrix suitable for uploading directly to 2D Vulkan shaders.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly Matrix4x4 ToMatrix4x4()
    {
        (float s, float c) = MathF.SinCos(RotationRadians);
        return new Matrix4x4(
            c * Scale.X, s * Scale.X, 0f, 0f,
            -s * Scale.Y, c * Scale.Y, 0f, 0f,
            0f, 0f, 1f, 0f,
            Position.X, Position.Y, Depth, 1f);
    }

    /// <summary>Returns the position snapped to whole pixels for pixel-perfect 2D rendering.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly Vector2 SnappedPosition(float pixelsPerUnit = 1f) =>
        new(
            MathF.Round(Position.X * pixelsPerUnit) / pixelsPerUnit,
            MathF.Round(Position.Y * pixelsPerUnit) / pixelsPerUnit);

    public readonly bool Equals(Transform2D other) =>
        Position == other.Position &&
        RotationRadians.Equals(other.RotationRadians) &&
        Scale == other.Scale &&
        Depth.Equals(other.Depth);

    public override readonly bool Equals(object? obj) => obj is Transform2D other && Equals(other);
    public override readonly int GetHashCode() => HashCode.Combine(Position, RotationRadians, Scale, Depth);
    public static bool operator ==(Transform2D left, Transform2D right) => left.Equals(right);
    public static bool operator !=(Transform2D left, Transform2D right) => !left.Equals(right);
}
