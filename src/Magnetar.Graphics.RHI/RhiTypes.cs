namespace Magnetar.Graphics.RHI;

public readonly struct BufferTag;
public readonly struct TextureTag;
public readonly struct ShaderTag;
public readonly struct PipelineTag;

/// <summary>Strong GPU capability flags reported by the selected physical device.</summary>
public readonly record struct GpuCapabilities(
    string DeviceName,
    uint ApiVersionMajor,
    uint ApiVersionMinor,
    uint ApiVersionPatch,
    bool IsDiscreteGpu,
    bool DynamicRendering,
    bool Synchronization2,
    bool TimelineSemaphore,
    bool BufferDeviceAddress,
    bool DescriptorIndexing,
    bool ValidationEnabled)
{
    public string ApiVersionString => $"{ApiVersionMajor}.{ApiVersionMinor}.{ApiVersionPatch}";
}

public enum ShaderStage : uint
{
    Vertex = 0x00000001u,
    Fragment = 0x00000010u,
    Compute = 0x00000020u,
    Task = 0x00000040u,
    Mesh = 0x00000080u
}

public enum ShaderSourceLanguage
{
    Auto,
    Slang,
    Glsl
}

public enum TextureFormat : uint
{
    Undefined = 0,
    B8G8R8A8_UNorm = 44,
    B8G8R8A8_SRgb = 50,
    R8G8B8A8_UNorm = 37,
    R8G8B8A8_SRgb = 43,
    R16G16B16A16_SFloat = 97,
    D32_SFloat = 126
}

public enum PrimitiveTopology : uint
{
    TriangleList = 3,
    LineList = 1
}

public enum VertexAttributeFormat : uint
{
    Float2 = 103, // VK_FORMAT_R32G32_SFLOAT
    Float3 = 106, // VK_FORMAT_R32G32B32_SFLOAT
    Float4 = 109  // VK_FORMAT_R32G32B32A32_SFLOAT
}

public readonly record struct VertexAttributeDesc(uint Location, uint Offset, VertexAttributeFormat Format);

public readonly record struct GraphicsPipelineDesc(
    byte[] VertexSpirv,
    byte[] FragmentSpirv,
    TextureFormat ColorFormat,
    uint PushConstantBytes = 0,
    string VertexEntryPoint = "main",
    string FragmentEntryPoint = "main",
    bool CullBackFace = false,
    bool EnableDepthTest = false,
    bool EnableDepthWrite = false,
    bool ReversedZ = false,
    TextureFormat DepthFormat = TextureFormat.Undefined,
    bool EnableAlphaBlend = false,
    PrimitiveTopology Topology = PrimitiveTopology.TriangleList,
    uint VertexStride = 0,
    VertexAttributeDesc[]? VertexAttributes = null,
    ulong DescriptorSetLayout = 0);
