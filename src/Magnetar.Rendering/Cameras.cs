using System.Numerics;
using System.Runtime.CompilerServices;
using Magnetar.Foundation;

namespace Magnetar.Rendering;

/// <summary>
/// 3D perspective camera configured for Vulkan clip space (Y-down optional, reversed-Z supported).
/// </summary>
public struct Camera3D
{
    public Vector3 Position;
    public Quaternion Rotation;
    public float VerticalFovRadians;
    public float NearPlane;
    public float FarPlane;
    public float AspectRatio;
    public bool ReversedZ;

    public static Camera3D CreateDefault(float aspectRatio) => new()
    {
        Position = new Vector3(0f, 1.5f, 5f),
        Rotation = Quaternion.Identity,
        VerticalFovRadians = 60f * (MathF.PI / 180f),
        NearPlane = 0.05f,
        FarPlane = 1000f,
        AspectRatio = MathF.Max(0.01f, aspectRatio),
        ReversedZ = true
    };

    public readonly Matrix4x4 ViewMatrix
    {
        get
        {
            Vector3 forward = Vector3.Transform(-Vector3.UnitZ, Rotation);
            Vector3 up = Vector3.Transform(Vector3.UnitY, Rotation);
            return Matrix4x4.CreateLookAt(Position, Position + forward, up);
        }
    }

    /// <summary>Computes the Vulkan [0, 1] depth projection matrix (with optional reversed-Z).</summary>
    public readonly Matrix4x4 ProjectionMatrix
    {
        get
        {
            float f = 1f / MathF.Tan(VerticalFovRadians * 0.5f);
            float aspect = MathF.Max(0.01f, AspectRatio);
            float n = NearPlane;
            float far = FarPlane;

            if (ReversedZ)
            {
                // Infinite reversed-Z projection maps near -> 1.0, far -> 0.0 for superior depth precision.
                return new Matrix4x4(
                    f / aspect, 0f, 0f, 0f,
                    0f, -f, 0f, 0f,
                    0f, 0f, 0f, -1f,
                    0f, 0f, n, 0f);
            }

            return new Matrix4x4(
                f / aspect, 0f, 0f, 0f,
                0f, -f, 0f, 0f,
                0f, 0f, far / (n - far), -1f,
                0f, 0f, (n * far) / (n - far), 0f);
        }
    }

    public readonly Matrix4x4 ViewProjectionMatrix => ViewMatrix * ProjectionMatrix;
}

/// <summary>
/// First-class 2D orthographic camera supporting zoom, rotation, pixel-perfect snapping,
/// and exact screen-to-world / world-to-screen transforms.
/// </summary>
public struct Camera2D
{
    public Vector2 Position;
    public float Zoom;
    public float RotationRadians;
    public float ViewportWidth;
    public float ViewportHeight;
    public float PixelsPerUnit;
    public bool PixelPerfect;

    public static Camera2D CreateDefault(float viewportWidth, float viewportHeight, float pixelsPerUnit = 1f) => new()
    {
        Position = Vector2.Zero,
        Zoom = 1f,
        RotationRadians = 0f,
        ViewportWidth = MathF.Max(1f, viewportWidth),
        ViewportHeight = MathF.Max(1f, viewportHeight),
        PixelsPerUnit = MathF.Max(1f, pixelsPerUnit),
        PixelPerfect = false
    };

    public readonly Vector2 EffectivePosition =>
        PixelPerfect
            ? new Vector2(
                MathF.Round(Position.X * PixelsPerUnit) / PixelsPerUnit,
                MathF.Round(Position.Y * PixelsPerUnit) / PixelsPerUnit)
            : Position;

    public readonly Matrix4x4 ViewProjectionMatrix
    {
        get
        {
            float halfW = (ViewportWidth * 0.5f) / (MathF.Max(0.01f, Zoom) * PixelsPerUnit);
            float halfH = (ViewportHeight * 0.5f) / (MathF.Max(0.01f, Zoom) * PixelsPerUnit);
            Vector2 pos = EffectivePosition;

            Matrix4x4 view = Matrix4x4.CreateTranslation(-pos.X, -pos.Y, 0f) *
                             Matrix4x4.CreateRotationZ(-RotationRadians);
            Matrix4x4 ortho = Matrix4x4.CreateOrthographicOffCenter(-halfW, halfW, halfH, -halfH, -1000f, 1000f);
            return view * ortho;
        }
    }

    /// <summary>Converts a pixel coordinate in [0..ViewportWidth, 0..ViewportHeight] to 2D world space.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly Vector2 ScreenToWorld(Vector2 screenPx)
    {
        Vector2 centered = screenPx - new Vector2(ViewportWidth * 0.5f, ViewportHeight * 0.5f);
        Vector2 scaled = centered / (MathF.Max(0.01f, Zoom) * PixelsPerUnit);
        (float s, float c) = MathF.SinCos(RotationRadians);
        var rotated = new Vector2(scaled.X * c - scaled.Y * s, scaled.X * s + scaled.Y * c);
        return EffectivePosition + rotated;
    }

    /// <summary>Converts a 2D world position to a viewport pixel coordinate.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly Vector2 WorldToScreen(Vector2 worldPos)
    {
        Vector2 local = worldPos - EffectivePosition;
        (float s, float c) = MathF.SinCos(-RotationRadians);
        var rotated = new Vector2(local.X * c - local.Y * s, local.X * s + local.Y * c);
        Vector2 scaled = rotated * (MathF.Max(0.01f, Zoom) * PixelsPerUnit);
        return scaled + new Vector2(ViewportWidth * 0.5f, ViewportHeight * 0.5f);
    }
}
