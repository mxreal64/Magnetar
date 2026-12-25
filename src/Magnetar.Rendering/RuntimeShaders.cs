namespace Magnetar.Rendering;

/// <summary>
/// Production Slang shaders wired directly into Magnetar's Vulkan 1.3 vertex-input,
/// depth-tested, textured PBR, debug grid, and alpha-blended 2D sprite pipelines.
/// </summary>
public static class RuntimeShaders
{
    public const string MeshPbrSlang = """
        [[vk::binding(0, 0)]]
        Sampler2D albedoTex;

        struct MeshPush {
            float4x4 viewProj;
            float4x4 model;
            float4 baseColor;
            float3 cameraPos;
            float metallic;
            float3 lightDir;
            float roughness;
        };

        [[vk::push_constant]]
        MeshPush pc;

        struct VsIn {
            float3 position : POSITION;
            float3 normal : NORMAL;
            float2 uv : TEXCOORD0;
        };

        struct VsOut {
            float4 pos : SV_Position;
            float3 worldPos : TEXCOORD0;
            float3 worldNormal : TEXCOORD1;
            float2 uv : TEXCOORD2;
        };

        static const float PI = 3.14159265359;

        float distributionGGX(float NdotH, float rough) {
            float a = rough * rough;
            float a2 = a * a;
            float d = NdotH * NdotH * (a2 - 1.0) + 1.0;
            return a2 / max(PI * d * d, 0.0001);
        }

        float geometrySchlick(float NdotV, float rough) {
            float r = rough + 1.0;
            float k = (r * r) * 0.125;
            return NdotV / max(NdotV * (1.0 - k) + k, 0.0001);
        }

        float3 fresnelSchlick(float cosTheta, float3 F0) {
            return F0 + (1.0 - F0) * pow(clamp(1.0 - cosTheta, 0.0, 1.0), 5.0);
        }

        float3 toneMapAgX(float3 color) {
            const float3x3 m = float3x3(
                0.84247906, 0.04232824, 0.04237565,
                0.07843360, 0.87846864, 0.07843360,
                0.07922375, 0.07916613, 0.87914297);
            float3 x = max(mul(m, color), 0.0);
            return x / (x + 1.0);
        }

        [shader("vertex")]
        VsOut vsMain(VsIn input) {
            float4 world = mul(pc.model, float4(input.position, 1.0));
            VsOut o;
            o.worldPos = world.xyz;
            o.worldNormal = normalize(mul((float3x3)pc.model, input.normal));
            o.uv = input.uv;
            o.pos = mul(pc.viewProj, world);
            return o;
        }

        [shader("fragment")]
        float4 fsMain(VsOut input) : SV_Target {
            float3 N = normalize(input.worldNormal);
            float3 V = normalize(pc.cameraPos - input.worldPos);
            float3 L = normalize(-pc.lightDir);
            float3 H = normalize(V + L);

            float NdotL = max(dot(N, L), 0.0);
            float NdotV = max(dot(N, V), 0.0);
            float NdotH = max(dot(N, H), 0.0);

            float3 texCol = albedoTex.Sample(input.uv).rgb;
            float3 albedo = texCol * pc.baseColor.rgb;
            float rough = clamp(pc.roughness, 0.05, 1.0);
            float3 F0 = lerp(float3(0.04, 0.04, 0.04), albedo, pc.metallic);

            float D = distributionGGX(NdotH, rough);
            float G = geometrySchlick(NdotV, rough) * geometrySchlick(NdotL, rough);
            float3 F = fresnelSchlick(max(dot(H, V), 0.0), F0);

            float3 specular = (D * G * F) / max(4.0 * NdotV * NdotL, 0.0001);
            float3 kD = (1.0 - F) * (1.0 - pc.metallic);
            float3 diffuse = kD * albedo / PI;

            // Hemisphere sky/ground ambient + directional sun key + subtle rim light.
            float hemi = N.y * 0.5 + 0.5;
            float3 ambient = lerp(float3(0.04, 0.04, 0.07), float3(0.16, 0.21, 0.32), hemi) * albedo;
            float rim = pow(1.0 - NdotV, 3.0) * 0.12;
            float3 col = (diffuse + specular) * NdotL * 3.1 + ambient + float3(0.3, 0.5, 0.9) * rim;
            return float4(toneMapAgX(col), pc.baseColor.a);
        }
        """;

    public const string LineGridSlang = """
        struct LinePush {
            float4x4 viewProj;
            float3 cameraPos;
            float fadeDist;
        };

        [[vk::push_constant]]
        LinePush pc;

        struct VsIn {
            float3 pos : POSITION;
            float4 col : COLOR0;
        };

        struct VsOut {
            float4 pos : SV_Position;
            float4 col : COLOR0;
            float dist : TEXCOORD0;
        };

        [shader("vertex")]
        VsOut vsMain(VsIn input) {
            VsOut o;
            o.pos = mul(pc.viewProj, float4(input.pos, 1.0));
            o.col = input.col;
            o.dist = length(input.pos.xz - pc.cameraPos.xz);
            return o;
        }

        [shader("fragment")]
        float4 fsMain(VsOut input) : SV_Target {
            float fade = clamp(1.0 - input.dist / max(pc.fadeDist, 1.0), 0.0, 1.0);
            return float4(input.col.rgb, input.col.a * fade * fade);
        }
        """;

    public const string SpriteTextured2DSlang = """
        [[vk::binding(0, 0)]]
        Sampler2D spriteTex;

        struct SpritePush {
            float2 screenSize;
            float2 posPx;
            float2 sizePx;
            float rotation;
            float _pad;
            float4 color;
        };

        [[vk::push_constant]]
        SpritePush pc;

        struct VsOut {
            float4 pos : SV_Position;
            float2 uv : TEXCOORD0;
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

            float2 local = corners[vid] * pc.sizePx;
            float s = sin(pc.rotation);
            float c = cos(pc.rotation);
            float2 px = pc.posPx + float2(local.x * c - local.y * s, local.x * s + local.y * c);
            float2 ndc = (px / max(pc.screenSize, float2(1.0, 1.0))) * 2.0 - 1.0;

            VsOut o;
            o.pos = float4(ndc.x, ndc.y, 0.0, 1.0);
            o.uv = uvs[vid];
            return o;
        }

        [shader("fragment")]
        float4 fsMain(VsOut input) : SV_Target {
            float4 tex = spriteTex.Sample(input.uv);
            return tex * pc.color;
        }
        """;
}
