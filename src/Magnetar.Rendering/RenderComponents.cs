using System.Numerics;
using System.Runtime.InteropServices;
using Magnetar.Foundation;

namespace Magnetar.Rendering;

/// <summary>ECS marker/tag types for rendering resource handle domains.</summary>
public readonly struct MeshAssetTag;
public readonly struct MaterialAssetTag;
public readonly struct BindlessTextureTag;

/// <summary>Blittable 3D PBR metallic-roughness material parameters (uploadable to bindless GPU buffer).</summary>
[StructLayout(LayoutKind.Sequential)]
public struct PbrMaterialData
{
    public ColorRgba BaseColor;
    public float Metallic;
    public float Roughness;
    public float EmissiveIntensity;
    public uint AlbedoTextureIndex;
    public uint NormalTextureIndex;
    public uint MetallicRoughnessTextureIndex;
    public float Clearcoat;
    public float ClearcoatRoughness;

    public static PbrMaterialData Default => new()
    {
        BaseColor = ColorRgba.White,
        Metallic = 0f,
        Roughness = 0.5f,
        EmissiveIntensity = 0f,
        AlbedoTextureIndex = 0,
        NormalTextureIndex = 0,
        MetallicRoughnessTextureIndex = 0,
        Clearcoat = 0f,
        ClearcoatRoughness = 0.1f
    };
}

/// <summary>3D renderable mesh component attached alongside <see cref="Transform3D"/>.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct MeshRenderer3D
{
    public Handle<MeshAssetTag> Mesh;
    public Handle<MaterialAssetTag> Material;
    public bool CastShadows;
    public bool Visible;
}

/// <summary>3D directional sun/key light component.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct DirectionalLight
{
    public Vector3 Direction;
    public ColorRgba Color;
    public float Intensity;
    public bool CastShadows;
}

/// <summary>3D physically attenuated point light component.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct PointLight
{
    public ColorRgba Color;
    public float Intensity;
    public float Range;
}

/// <summary>First-class 2D sprite renderer component attached alongside <see cref="Transform2D"/>.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct SpriteRenderer2D
{
    public uint TextureIndex;
    public Vector4 UvRect; // (u0, v0, u1, v1)
    public Vector2 Size;
    public ColorRgba Color;
    public int SortingLayer;
    public int OrderInLayer;
    public bool FlipX;
    public bool FlipY;
    public bool Visible;

    public static SpriteRenderer2D Create(uint textureIndex, Vector2 size) => new()
    {
        TextureIndex = textureIndex,
        UvRect = new Vector4(0f, 0f, 1f, 1f),
        Size = size,
        Color = ColorRgba.White,
        SortingLayer = 0,
        OrderInLayer = 0,
        FlipX = false,
        FlipY = false,
        Visible = true
    };
}

/// <summary>2D chunked tilemap layer metadata component.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct TilemapChunk2D
{
    public uint AtlasTextureIndex;
    public int ChunkX;
    public int ChunkY;
    public int TilesWide;
    public int TilesHigh;
    public float TileWorldSize;
    public int SortingLayer;
    public int OrderInLayer;
}
