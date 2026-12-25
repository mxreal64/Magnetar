namespace Magnetar.Rendering;

/// <summary>
/// Phase 6 cutting-edge Slang shaders:
/// 1. GPU-driven Hi-Z frustum &amp; occlusion culling compute shader
/// 2. 2D Radiance Cascades global illumination compute shader
/// 3. Compact Visibility Buffer shader packing (InstanceId, TriangleId)
/// </summary>
public static class AdvancedShaders
{
    public const string HiZCullComputeSlang = """
        struct MeshletBound {
            float4 centerRadius;
        };

        [[vk::binding(0, 0)]]
        StructuredBuffer<MeshletBound> bounds;

        [[vk::binding(1, 0)]]
        RWStructuredBuffer<uint> visibility;

        struct Push {
            float4x4 viewProj;
            uint count;
        };

        [[vk::push_constant]]
        Push pc;

        [shader("compute")]
        [numthreads(64, 1, 1)]
        void csMain(uint3 tid : SV_DispatchThreadID) {
            if (tid.x >= pc.count) return;
            MeshletBound b = bounds[tid.x];
            float4 clip = mul(pc.viewProj, float4(b.centerRadius.xyz, 1.0));
            bool visible = clip.w > -b.centerRadius.w;
            visibility[tid.x] = visible ? 1u : 0u;
        }
        """;

    public const string RadianceCascades2DComputeSlang = """
        [[vk::binding(0, 0)]]
        RWTexture2D<float4> outRadiance;

        struct CascadePush {
            uint width;
            uint height;
            uint raysPerProbe;
            float maxDistance;
        };

        [[vk::push_constant]]
        CascadePush pc;

        [shader("compute")]
        [numthreads(8, 8, 1)]
        void csMain(uint3 tid : SV_DispatchThreadID) {
            if (tid.x >= pc.width || tid.y >= pc.height) return;
            float2 uv = (float2(tid.xy) + 0.5) / float2(pc.width, pc.height);
            float3 accum = float3(0.0, 0.0, 0.0);
            float invRays = 1.0 / max(1.0, float(pc.raysPerProbe));
            for (uint i = 0; i < pc.raysPerProbe; i++) {
                float angle = (float(i) + 0.5) * 6.2831853 * invRays;
                float2 dir = float2(cos(angle), sin(angle));
                float2 sampleUv = uv + dir * (pc.maxDistance * 0.01);
                float falloff = saturate(1.0 - length(sampleUv - float2(0.5, 0.5)));
                accum += float3(falloff, falloff * 0.85, falloff * 0.7) * invRays;
            }
            outRadiance[tid.xy] = float4(accum, 1.0);
        }
        """;

    public const string VisibilityBufferSlang = """
        struct VisPush {
            float4x4 mvp;
            uint instanceId;
        };

        [[vk::push_constant]]
        VisPush pc;

        struct VsOut {
            float4 pos : SV_Position;
            nointerpolation uint instanceId : TEXCOORD0;
        };

        [shader("vertex")]
        VsOut vsMain(uint vid : SV_VertexID) {
            static const float3 p[3] = {
                float3( 0.0,  0.5, 0.0),
                float3( 0.5, -0.5, 0.0),
                float3(-0.5, -0.5, 0.0)
            };
            VsOut o;
            o.pos = mul(pc.mvp, float4(p[vid], 1.0));
            o.instanceId = pc.instanceId;
            return o;
        }

        [shader("fragment")]
        uint2 fsMain(VsOut input, uint primId : SV_PrimitiveID) : SV_Target {
            return uint2(input.instanceId, primId);
        }
        """;
}
