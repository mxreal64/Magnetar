namespace Magnetar.Rendering;

/// <summary>
/// Built-in Slang shader sources for Magnetar's unified 3D PBR and 2D sprite pipelines.
/// Compiled via <c>slangc</c> and validated with <c>spirv-val</c>.
/// </summary>
public static class DefaultShaders
{
    /// <summary>Core metallic-roughness GGX PBR + AgX tone-mapping Slang shader.</summary>
    public const string Pbr3DSlang = """
        struct PushData {
            float4x4 viewProj;
            float3 cameraPos;
            float time;
            float3 lightDir;
            float lightIntensity;
            float4 baseColor;
            float metallic;
            float roughness;
            float2 _pad;
        };

        [[vk::push_constant]]
        PushData pc;

        struct VsOut {
            float4 pos : SV_Position;
            float3 worldPos : TEXCOORD0;
            float3 normal : TEXCOORD1;
        };

        static const float PI = 3.14159265359;

        float distributionGGX(float NdotH, float roughness) {
            float a = roughness * roughness;
            float a2 = a * a;
            float denom = (NdotH * NdotH * (a2 - 1.0) + 1.0);
            return a2 / max(PI * denom * denom, 0.0001);
        }

        float geometrySchlickGGX(float NdotV, float roughness) {
            float r = roughness + 1.0;
            float k = (r * r) * 0.125;
            return NdotV / max(NdotV * (1.0 - k) + k, 0.0001);
        }

        float3 fresnelSchlick(float cosTheta, float3 F0) {
            return F0 + (1.0 - F0) * pow(clamp(1.0 - cosTheta, 0.0, 1.0), 5.0);
        }

        // AgX minimal approximation for crisp HDR highlight roll-off.
        float3 toneMapAgX(float3 color) {
            const float3x3 agxMat = float3x3(
                0.84247906, 0.04232824, 0.04237565,
                0.07843360, 0.87846864, 0.07843360,
                0.07922375, 0.07916613, 0.87914297);
            float3 x = max(mul(agxMat, color), 0.0);
            return x / (x + 1.0);
        }

        [shader("vertex")]
        VsOut vsMain(uint vid : SV_VertexID) {
            static const float3 verts[3] = {
                float3( 0.0,  0.5, 0.0),
                float3( 0.5, -0.5, 0.0),
                float3(-0.5, -0.5, 0.0)
            };
            VsOut o;
            o.worldPos = verts[vid];
            o.normal = float3(0.0, 0.0, 1.0);
            o.pos = mul(pc.viewProj, float4(o.worldPos, 1.0));
            return o;
        }

        [shader("fragment")]
        float4 fsMain(VsOut input) : SV_Target {
            float3 N = normalize(input.normal);
            float3 V = normalize(pc.cameraPos - input.worldPos);
            float3 L = normalize(-pc.lightDir);
            float3 H = normalize(V + L);

            float NdotL = max(dot(N, L), 0.0);
            float NdotV = max(dot(N, V), 0.0);
            float NdotH = max(dot(N, H), 0.0);

            float rough = clamp(pc.roughness, 0.04, 1.0);
            float3 albedo = pc.baseColor.rgb;
            float3 F0 = lerp(float3(0.04, 0.04, 0.04), albedo, pc.metallic);

            float D = distributionGGX(NdotH, rough);
            float G = geometrySchlickGGX(NdotV, rough) * geometrySchlickGGX(NdotL, rough);
            float3 F = fresnelSchlick(max(dot(H, V), 0.0), F0);

            float3 specular = (D * G * F) / max(4.0 * NdotV * NdotL, 0.0001);
            float3 kD = (1.0 - F) * (1.0 - pc.metallic);
            float3 diffuse = kD * albedo / PI;

            float3 radiance = (diffuse + specular) * NdotL * pc.lightIntensity + albedo * 0.03;
            return float4(toneMapAgX(radiance), pc.baseColor.a);
        }
        """;

    /// <summary>First-class 2D sprite quad shader with rotation, UV rect flip, and tint color.</summary>
    public const string Sprite2DSlang = """
        struct SpritePush {
            float4x4 viewProj;
            float2 position;
            float2 size;
            float rotation;
            float depth;
            float2 _pad;
            float4 uvRect;
            float4 color;
        };

        [[vk::push_constant]]
        SpritePush pc;

        struct VsOut {
            float4 pos : SV_Position;
            float2 uv : TEXCOORD0;
            float4 color : COLOR0;
        };

        [shader("vertex")]
        VsOut vsMain(uint vid : SV_VertexID) {
            static const float2 corners[6] = {
                float2(-0.5, -0.5), float2( 0.5, -0.5), float2( 0.5,  0.5),
                float2(-0.5, -0.5), float2( 0.5,  0.5), float2(-0.5,  0.5)
            };
            static const float2 uvs[6] = {
                float2(0.0, 0.0), float2(1.0, 0.0), float2(1.0, 1.0),
                float2(0.0, 0.0), float2(1.0, 1.0), float2(0.0, 1.0)
            };

            float2 local = corners[vid] * pc.size;
            float s = sin(pc.rotation);
            float c = cos(pc.rotation);
            float2 world = pc.position + float2(local.x * c - local.y * s, local.x * s + local.y * c);

            VsOut o;
            o.pos = mul(pc.viewProj, float4(world, pc.depth, 1.0));
            o.uv = lerp(pc.uvRect.xy, pc.uvRect.zw, uvs[vid]);
            o.color = pc.color;
            return o;
        }

        [shader("fragment")]
        float4 fsMain(VsOut input) : SV_Target {
            return input.color;
        }
        """;
}
