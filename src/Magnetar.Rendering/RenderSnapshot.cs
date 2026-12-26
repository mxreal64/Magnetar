using System.Numerics;
using System.Runtime.InteropServices;
using Magnetar.ECS;
using Magnetar.Foundation;

namespace Magnetar.Rendering;

/// <summary>Flattened GPU-ready 3D draw instance extracted from ECS each frame.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct DrawInstance3D
{
    public Matrix4x4 WorldMatrix;
    public uint MeshIndex;
    public uint MaterialIndex;
    public uint Flags; // bit 0: cast shadows
    private uint _pad;
}

/// <summary>Flattened GPU-ready 2D sprite instance extracted and sorted from ECS each frame.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct SpriteInstance2D
{
    public Vector2 Position;
    public Vector2 Size;
    public float RotationRadians;
    public float Depth;
    public uint TextureIndex;
    public uint PackedColor;
    public Vector4 UvRect;
    public int SortingLayer;
    public int OrderInLayer;
}

/// <summary>
/// Immutable, unmanaged-backed snapshot extracted from <see cref="World"/> at the simulation/render boundary.
/// Enables lock-free parallel rendering with zero steady-state GC allocations.
/// </summary>
public sealed unsafe class RenderSnapshot : IDisposable
{
    private readonly NativeList<DrawInstance3D> _draws3D = new(256, "RenderSnapshot.Draws3D");
    private readonly NativeList<SpriteInstance2D> _sprites2D = new(1024, "RenderSnapshot.Sprites2D");
    private readonly NativeList<DirectionalLight> _dirLights = new(4, "RenderSnapshot.DirLights");

    public Camera3D Camera3D { get; set; }
    public Camera2D Camera2D { get; set; }
    public ReadOnlySpan<DrawInstance3D> Draws3D => _draws3D.AsReadOnlySpan();
    public ReadOnlySpan<SpriteInstance2D> Sprites2D => _sprites2D.AsReadOnlySpan();
    public ReadOnlySpan<DirectionalLight> DirectionalLights => _dirLights.AsReadOnlySpan();

    public void Clear()
    {
        _draws3D.Clear();
        _sprites2D.Clear();
        _dirLights.Clear();
    }

    [ThreadStatic]
    private static RenderSnapshot? _activeExtract;

    private static void ExtractMeshes3D(Span<Transform3D> transforms, Span<MeshRenderer3D> renderers, nint _)
    {
        NativeList<DrawInstance3D> list = _activeExtract!._draws3D;
        for (int i = 0; i < transforms.Length; i++)
        {
            if (!renderers[i].Visible)
            {
                continue;
            }

            list.Add(new DrawInstance3D
            {
                WorldMatrix = transforms[i].ToMatrix(),
                MeshIndex = renderers[i].Mesh.Index,
                MaterialIndex = renderers[i].Material.Index,
                Flags = renderers[i].CastShadows ? 1u : 0u
            });
        }
    }

    private static void ExtractSprites2D(Span<Transform2D> transforms, Span<SpriteRenderer2D> sprites, nint _)
    {
        NativeList<SpriteInstance2D> list = _activeExtract!._sprites2D;
        for (int i = 0; i < transforms.Length; i++)
        {
            ref readonly SpriteRenderer2D spr = ref sprites[i];
            if (!spr.Visible)
            {
                continue;
            }

            Vector4 uv = spr.UvRect;
            if (spr.FlipX) (uv.X, uv.Z) = (uv.Z, uv.X);
            if (spr.FlipY) (uv.Y, uv.W) = (uv.W, uv.Y);

            list.Add(new SpriteInstance2D
            {
                Position = transforms[i].Position,
                Size = spr.Size * transforms[i].Scale,
                RotationRadians = transforms[i].RotationRadians,
                Depth = transforms[i].Depth,
                TextureIndex = spr.TextureIndex,
                PackedColor = spr.Color.ToRgba8(),
                UvRect = uv,
                SortingLayer = spr.SortingLayer,
                OrderInLayer = spr.OrderInLayer
            });
        }
    }

    private static void ExtractDirLights(Span<DirectionalLight> lights, nint _)
    {
        NativeList<DirectionalLight> list = _activeExtract!._dirLights;
        for (int i = 0; i < lights.Length; i++)
        {
            list.Add(lights[i]);
        }
    }

    /// <summary>
    /// Extracts all visible 3D meshes, sorted 2D sprites, and lights from <paramref name="world"/>.
    /// Zero heap allocation once internal native lists are warmed.
    /// </summary>
    public void ExtractFromWorld(World world)
    {
        ArgumentNullException.ThrowIfNull(world);
        Clear();

        RenderSnapshot? previous = _activeExtract;
        _activeExtract = this;
        try
        {
            world.ForEach<Transform3D, MeshRenderer3D>(nint.Zero, &ExtractMeshes3D);
            world.ForEach<Transform2D, SpriteRenderer2D>(nint.Zero, &ExtractSprites2D);
            world.ForEach<DirectionalLight>(nint.Zero, &ExtractDirLights);
        }
        finally
        {
            _activeExtract = previous;
        }

        SortSprites2D(_sprites2D.AsSpan());
    }

    /// <summary>Zero-allocation in-place sort by SortingLayer -> OrderInLayer -> Depth.</summary>
    private static void SortSprites2D(Span<SpriteInstance2D> sprites)
    {
        if (sprites.Length <= 1)
        {
            return;
        }

        // Insertion/quicksort hybrid: zero allocation, stable-friendly for mostly-sorted 2D layers.
        QuickSort(sprites, 0, sprites.Length - 1);
    }

    private static int CompareSprite(in SpriteInstance2D a, in SpriteInstance2D b)
    {
        int cmp = a.SortingLayer.CompareTo(b.SortingLayer);
        if (cmp != 0) return cmp;
        cmp = a.OrderInLayer.CompareTo(b.OrderInLayer);
        if (cmp != 0) return cmp;
        return a.Depth.CompareTo(b.Depth);
    }

    // Three-way partitioning: many sprites share a key, which makes a two-way sort quadratic.
    private static void QuickSort(Span<SpriteInstance2D> span, int left, int right)
    {
        while (left < right)
        {
            SpriteInstance2D pivot = span[left + ((right - left) >> 1)];
            int lower = left;
            int upper = right;
            int i = left;
            while (i <= upper)
            {
                int cmp = CompareSprite(in span[i], in pivot);
                if (cmp < 0)
                {
                    (span[lower], span[i]) = (span[i], span[lower]);
                    lower++;
                    i++;
                }
                else if (cmp > 0)
                {
                    (span[i], span[upper]) = (span[upper], span[i]);
                    upper--;
                }
                else
                {
                    i++;
                }
            }

            if (lower - left < right - upper)
            {
                QuickSort(span, left, lower - 1);
                left = upper + 1;
            }
            else
            {
                QuickSort(span, upper + 1, right);
                right = lower - 1;
            }
        }
    }

    public void Dispose()
    {
        _draws3D.Dispose();
        _sprites2D.Dispose();
        _dirLights.Dispose();
    }
}
