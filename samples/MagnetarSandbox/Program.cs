using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using Magnetar.Audio;
using Magnetar.ECS;
using Magnetar.Foundation;
using Magnetar.Graphics.RHI;
using Magnetar.Graphics.RHI.Vulkan;
using Magnetar.Physics;
using Magnetar.Platform;
using Magnetar.RenderGraph;
using Magnetar.Rendering;
using Magnetar.Scripting;
using Magnetar.Serialization;
using Magnetar.UI;
using System.Text.Json;

namespace Magnetar.Sandbox;

[StructLayout(LayoutKind.Sequential)]
internal struct MeshPushConstants
{
    public Matrix4x4 ViewProj;
    public Matrix4x4 Model;
    public Vector4 BaseColor;
    public Vector3 CameraPos;
    public float Metallic;
    public Vector3 LightDir;
    public float Roughness;
}

[StructLayout(LayoutKind.Sequential)]
internal struct LinePushConstants
{
    public Matrix4x4 ViewProj;
    public Vector3 CameraPos;
    public float FadeDist;
}

[StructLayout(LayoutKind.Sequential)]
internal struct SpritePushConstants
{
    public Vector2 ScreenSize;
    public Vector2 PosPx;
    public Vector2 SizePx;
    public float Rotation;
    public float Pad;
    public Vector4 Color;
}

[StructLayout(LayoutKind.Sequential)]
internal struct UiPushConstants
{
    public Vector2 ScreenSize;
    public Vector2 RectPos;
    public Vector2 RectSize;
    public float CornerRadius;
    public float Kind;
    public Vector4 UvRect;
    public Vector4 Color;
}

internal sealed class SceneItem
{
    public required string Name { get; init; }
    public required Entity Entity { get; init; }
    public required bool IsSphere { get; init; }
    public required bool IsPhysics { get; init; }
    public required bool UseChecker { get; init; }
    public required ColorRgba BaseColor { get; init; }
    public float Metallic { get; set; }
    public float Roughness { get; set; }
    public bool Spin { get; init; }
}

internal sealed class SandboxScriptContext(World world, CVarRegistry cvars) : IScriptContext
{
    public World World => world;
    public CVarRegistry CVars => cvars;
}

public static class Program
{
    private const uint BufferVertex = 0x00000080u;
    private const uint BufferIndex = 0x00000040u;

    public static int Main(string[] args)
    {
        int maxFrames = ParseMaxFrames(args);

        // Compile all Slang shaders (validated by spirv-val when installed).
        var meshVert = ShaderCompiler.Compile(RuntimeShaders.MeshPbrSlang, ShaderStage.Vertex, ShaderSourceLanguage.Slang, "vsMain");
        var meshFrag = ShaderCompiler.Compile(RuntimeShaders.MeshPbrSlang, ShaderStage.Fragment, ShaderSourceLanguage.Slang, "fsMain");
        var lineVert = ShaderCompiler.Compile(RuntimeShaders.LineGridSlang, ShaderStage.Vertex, ShaderSourceLanguage.Slang, "vsMain");
        var lineFrag = ShaderCompiler.Compile(RuntimeShaders.LineGridSlang, ShaderStage.Fragment, ShaderSourceLanguage.Slang, "fsMain");
        var sprVert = ShaderCompiler.Compile(RuntimeShaders.SpriteTextured2DSlang, ShaderStage.Vertex, ShaderSourceLanguage.Slang, "vsMain");
        var sprFrag = ShaderCompiler.Compile(RuntimeShaders.SpriteTextured2DSlang, ShaderStage.Fragment, ShaderSourceLanguage.Slang, "fsMain");
        var uiVert = ShaderCompiler.Compile(UiShaders.UiSdfSlang, ShaderStage.Vertex, ShaderSourceLanguage.Slang, "vsMain");
        var uiFrag = ShaderCompiler.Compile(UiShaders.UiSdfSlang, ShaderStage.Fragment, ShaderSourceLanguage.Slang, "fsMain");

        if (!meshVert.Success || !meshFrag.Success || !lineVert.Success || !lineFrag.Success ||
            !sprVert.Success || !sprFrag.Success || !uiVert.Success || !uiFrag.Success)
        {
            Logger.Error("Sandbox",
                $"Shader compilation failed:\nMesh: {meshVert.Diagnostics} {meshFrag.Diagnostics}\n" +
                $"Line: {lineVert.Diagnostics} {lineFrag.Diagnostics}\n" +
                $"Sprite: {sprVert.Diagnostics} {sprFrag.Diagnostics}\n" +
                $"UI: {uiVert.Diagnostics} {uiFrag.Diagnostics}");
            return 1;
        }

        using var window = new PlatformWindow("Magnetar Engine — Sandbox (Vulkan 1.3 + Slang + BepuPhysics)", 1280, 720);
        using var device = new VulkanDevice("Magnetar.Sandbox", window, enableValidation: true);
        using var swapchain = new VulkanSwapchain(device, window.PixelWidth, window.PixelHeight);
        using var gfx = new VulkanGraphicsContext(device, swapchain);
        using var descriptors = new VulkanTextureDescriptors(device, maxTextures: 16);
        using var ui = new UiContext();

        // Upload procedural meshes to GPU buffers.
        MeshData cubeData = MeshPrimitives.CreateCube(1f);
        MeshData sphereData = MeshPrimitives.CreateSphere(0.55f, 28, 18);
        MeshData planeData = MeshPrimitives.CreatePlane(24f, 24f, 12f);
        LineVertex[] gridLines = MeshPrimitives.CreateDebugGrid(12, 1f);

        using var cubeVb = VulkanBuffer.CreateDeviceLocal<Vertex3D>(device, cubeData.Vertices, BufferVertex);
        using var cubeIb = VulkanBuffer.CreateDeviceLocal<uint>(device, cubeData.Indices, BufferIndex);
        using var sphereVb = VulkanBuffer.CreateDeviceLocal<Vertex3D>(device, sphereData.Vertices, BufferVertex);
        using var sphereIb = VulkanBuffer.CreateDeviceLocal<uint>(device, sphereData.Indices, BufferIndex);
        using var planeVb = VulkanBuffer.CreateDeviceLocal<Vertex3D>(device, planeData.Vertices, BufferVertex);
        using var planeIb = VulkanBuffer.CreateDeviceLocal<uint>(device, planeData.Indices, BufferIndex);
        using var gridVb = VulkanBuffer.CreateDeviceLocal<LineVertex>(device, gridLines, BufferVertex);
        using var audioOut = new AudioOutput();

        // Upload procedural textures & crisp embedded bitmap font atlas.
        using var whiteTex = VulkanTexture.CreateRgba8(device, 1, 1, TextureFactory.CreateSolidWhite(1));
        using var checkerTex = VulkanTexture.CreateRgba8(device, 128, 128, TextureFactory.CreateCheckerboard(128, 16));
        using var spriteTex = VulkanTexture.CreateRgba8(device, 64, 64, TextureFactory.CreateGlowSprite(64));
        using var fontTex = VulkanTexture.CreateRgba8(device, BitmapFont.AtlasWidth, BitmapFont.AtlasHeight, BitmapFont.CreateAtlasRgba8(), srgb: false);

        ulong whiteSet = descriptors.AllocateTextureSet(whiteTex, nearest: false);
        ulong checkerSet = descriptors.AllocateTextureSet(checkerTex, nearest: false);
        ulong spriteSet = descriptors.AllocateTextureSet(spriteTex, nearest: false);
        ulong fontSet = descriptors.AllocateTextureSet(fontTex, nearest: true);

        VertexAttributeDesc[] meshAttrs =
        [
            new(0, 0, VertexAttributeFormat.Float3),
            new(1, 12, VertexAttributeFormat.Float3),
            new(2, 24, VertexAttributeFormat.Float2)
        ];
        VertexAttributeDesc[] lineAttrs =
        [
            new(0, 0, VertexAttributeFormat.Float3),
            new(1, 12, VertexAttributeFormat.Float4)
        ];

        using VulkanPipeline meshPipeline = gfx.CreateGraphicsPipeline(new GraphicsPipelineDesc(
            VertexSpirv: meshVert.Spirv,
            FragmentSpirv: meshFrag.Spirv,
            ColorFormat: swapchain.Format,
            PushConstantBytes: (uint)Marshal.SizeOf<MeshPushConstants>(),
            CullBackFace: true,
            EnableDepthTest: true,
            EnableDepthWrite: true,
            ReversedZ: true,
            DepthFormat: gfx.DepthFormat,
            VertexStride: Vertex3D.StrideBytes,
            VertexAttributes: meshAttrs,
            DescriptorSetLayout: descriptors.SetLayout));

        using VulkanPipeline linePipeline = gfx.CreateGraphicsPipeline(new GraphicsPipelineDesc(
            VertexSpirv: lineVert.Spirv,
            FragmentSpirv: lineFrag.Spirv,
            ColorFormat: swapchain.Format,
            PushConstantBytes: (uint)Marshal.SizeOf<LinePushConstants>(),
            EnableDepthTest: true,
            EnableDepthWrite: false,
            ReversedZ: true,
            DepthFormat: gfx.DepthFormat,
            EnableAlphaBlend: true,
            Topology: PrimitiveTopology.LineList,
            VertexStride: LineVertex.StrideBytes,
            VertexAttributes: lineAttrs));

        using VulkanPipeline spritePipeline = gfx.CreateGraphicsPipeline(new GraphicsPipelineDesc(
            VertexSpirv: sprVert.Spirv,
            FragmentSpirv: sprFrag.Spirv,
            ColorFormat: swapchain.Format,
            PushConstantBytes: (uint)Marshal.SizeOf<SpritePushConstants>(),
            EnableAlphaBlend: true,
            DepthFormat: gfx.DepthFormat,
            DescriptorSetLayout: descriptors.SetLayout));

        using VulkanPipeline uiPipeline = gfx.CreateGraphicsPipeline(new GraphicsPipelineDesc(
            VertexSpirv: uiVert.Spirv,
            FragmentSpirv: uiFrag.Spirv,
            ColorFormat: swapchain.Format,
            PushConstantBytes: (uint)Marshal.SizeOf<UiPushConstants>(),
            EnableAlphaBlend: true,
            DepthFormat: gfx.DepthFormat,
            DescriptorSetLayout: descriptors.SetLayout));

        // Simulation state.
        var rng = new Rng(2026);
        World world = new();
        PhysicsWorld3D physics = new(new Vector3(0f, -9.81f, 0f), fixedTimestep: 1f / 60f);
        List<SceneItem> items = [];
        int selectedIndex = 1;
        bool isPlaying = true;
        bool show2D = true;
        bool showGrid = true;
        bool showUi = true;
        int dynamicCounter = 0;

        void SpawnPhysicsBox(Vector3 pos, ColorRgba color)
        {
            dynamicCounter++;
            var body = physics.AddDynamicBox(pos, Vector3.One, mass: 1f);
            Entity e = world.CreateEntity();
            world.Set(e, new Transform3D(pos));
            world.Set(e, new RigidBody3D { BodyHandle = body, Mass = 1f, IsDynamic = true });
            items.Add(new SceneItem
            {
                Name = $"Crate_{dynamicCounter:00}",
                Entity = e,
                IsSphere = false,
                IsPhysics = true,
                UseChecker = false,
                BaseColor = color,
                Metallic = 0.2f,
                Roughness = 0.45f
            });
        }

        void ResetScene()
        {
            physics.Dispose();
            world.Dispose();
            world = new World();
            physics = new PhysicsWorld3D(new Vector3(0f, -9.81f, 0f), fixedTimestep: 1f / 60f);
            items.Clear();
            dynamicCounter = 0;

            _ = physics.AddStaticBox(new Vector3(0f, -0.5f, 0f), new Vector3(24f, 1f, 24f));

            // Static checkerboard floor.
            Entity floor = world.CreateEntity();
            world.Set(floor, new Transform3D(Vector3.Zero));
            items.Add(new SceneItem
            {
                Name = "Floor_Plane",
                Entity = floor,
                IsSphere = false,
                IsPhysics = false,
                UseChecker = true,
                BaseColor = new ColorRgba(0.95f, 0.97f, 1f, 1f),
                Metallic = 0.05f,
                Roughness = 0.72f
            });

            // Hero rotating metallic sphere.
            Entity heroSphere = world.CreateEntity();
            world.Set(heroSphere, new Transform3D(new Vector3(-2.1f, 1.3f, 0f)));
            items.Add(new SceneItem
            {
                Name = "Sphere_Chrome",
                Entity = heroSphere,
                IsSphere = true,
                IsPhysics = false,
                UseChecker = false,
                BaseColor = new ColorRgba(0.32f, 0.78f, 1f, 1f),
                Metallic = 0.92f,
                Roughness = 0.16f,
                Spin = true
            });

            // Second warm gold/bronze sphere.
            Entity goldSphere = world.CreateEntity();
            world.Set(goldSphere, new Transform3D(new Vector3(2.2f, 1.3f, -0.6f)));
            items.Add(new SceneItem
            {
                Name = "Sphere_Gold",
                Entity = goldSphere,
                IsSphere = true,
                IsPhysics = false,
                UseChecker = false,
                BaseColor = new ColorRgba(1f, 0.74f, 0.28f, 1f),
                Metallic = 0.88f,
                Roughness = 0.28f,
                Spin = true
            });

            // Initial stack of falling BepuPhysics v2 boxes.
            SpawnPhysicsBox(new Vector3(0.0f, 3.2f, 0.0f), new ColorRgba(0.95f, 0.34f, 0.42f, 1f));
            SpawnPhysicsBox(new Vector3(0.25f, 5.1f, 0.15f), new ColorRgba(0.35f, 0.90f, 0.58f, 1f));
            SpawnPhysicsBox(new Vector3(-0.2f, 7.0f, -0.1f), new ColorRgba(0.62f, 0.46f, 0.98f, 1f));
            selectedIndex = Math.Clamp(selectedIndex, 0, Math.Max(0, items.Count - 1));
        }

        ResetScene();

        Camera3D camera = Camera3D.CreateDefault(swapchain.Width / (float)Math.Max(1u, swapchain.Height));
        camera.Position = new Vector3(3.4f, 3.8f, 8.8f);
        FlyCameraController flyCam = FlyCameraController.Create(yaw: 0.34f, pitch: -0.27f);
        Vector3 sunDir = Vector3.Normalize(new Vector3(-0.55f, -0.82f, -0.45f));

        var clock = Stopwatch.StartNew();
        double lastTime = clock.Elapsed.TotalSeconds;
        float smoothDt = 1f / 60f;
        int frameCount = 0;
        var cvars = new CVarRegistry();
        var scriptCtx = new SandboxScriptContext(world, cvars);
        var hotReload = new HotReloadHost(scriptCtx);
        string statusMsg = "Ready";
        string sceneFilePath = Path.Combine(AppContext.BaseDirectory, "scene.magnetar.json");

        void SaveScene()
        {
            var doc = new SceneDocument { Name = "MagnetarSandbox" };
            foreach (SceneItem item in items)
            {
                Transform3D t = world.GetRef<Transform3D>(item.Entity);
                var rec = new SceneEntityRecord { Name = item.Name };
                rec.Components["transform"] = JsonSerializer.SerializeToElement(new
                {
                    x = t.Position.X, y = t.Position.Y, z = t.Position.Z,
                    metallic = item.Metallic, roughness = item.Roughness,
                    isSphere = item.IsSphere, isPhysics = item.IsPhysics, useChecker = item.UseChecker,
                    r = item.BaseColor.R, g = item.BaseColor.G, b = item.BaseColor.B
                });
                doc.Entities.Add(rec);
            }
            File.WriteAllText(sceneFilePath, doc.ToJson());
            statusMsg = $"Saved {items.Count} entities";
            audioOut.PlayChime(660f, 0.06f, 0.12f);
        }

        void LoadScene()
        {
            if (!File.Exists(sceneFilePath))
            {
                statusMsg = "No saved scene yet";
                return;
            }
            SceneDocument doc = SceneDocument.FromJson(File.ReadAllText(sceneFilePath));
            physics.Dispose();
            world.Dispose();
            world = new World();
            physics = new PhysicsWorld3D(new Vector3(0f, -9.81f, 0f), fixedTimestep: 1f / 60f);
            items.Clear();
            dynamicCounter = 0;
            _ = physics.AddStaticBox(new Vector3(0f, -0.5f, 0f), new Vector3(24f, 1f, 24f));

            foreach (SceneEntityRecord rec in doc.Entities)
            {
                if (!rec.Components.TryGetValue("transform", out JsonElement el)) continue;
                var pos = new Vector3(el.GetProperty("x").GetSingle(), el.GetProperty("y").GetSingle(), el.GetProperty("z").GetSingle());
                bool isPhys = el.GetProperty("isPhysics").GetBoolean();
                Entity e = world.CreateEntity();
                world.Set(e, new Transform3D(pos));
                if (isPhys)
                {
                    dynamicCounter++;
                    var body = physics.AddDynamicBox(pos, Vector3.One, 1f);
                    world.Set(e, new RigidBody3D { BodyHandle = body, Mass = 1f, IsDynamic = true });
                }
                items.Add(new SceneItem
                {
                    Name = rec.Name,
                    Entity = e,
                    IsSphere = el.GetProperty("isSphere").GetBoolean(),
                    IsPhysics = isPhys,
                    UseChecker = el.GetProperty("useChecker").GetBoolean(),
                    BaseColor = new ColorRgba(el.GetProperty("r").GetSingle(), el.GetProperty("g").GetSingle(), el.GetProperty("b").GetSingle(), 1f),
                    Metallic = el.GetProperty("metallic").GetSingle(),
                    Roughness = el.GetProperty("roughness").GetSingle()
                });
            }
            selectedIndex = Math.Clamp(selectedIndex, 0, Math.Max(0, items.Count - 1));
            statusMsg = $"Loaded {items.Count} entities";
            audioOut.PlayChime(520f, 0.08f, 0.12f);
        }

        void TryReloadGameModule()
        {
            string dll = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "SandboxGame", "bin", "Release", "net11.0", "SandboxGame.dll"));
            if (!File.Exists(dll))
            {
                statusMsg = "Build SandboxGame first";
                return;
            }
            hotReload.LoadOrReloadFromFile(dll, "Magnetar.SandboxGame.SandboxGameModule");
            statusMsg = $"ALC Reload #{hotReload.ReloadCount}";
            audioOut.PlayChime(880f, 0.07f, 0.12f);
        }

        RGCompiledPlan renderPlan = FramePipeline.BuildGraph(new FramePipelineConfig(
            swapchain.Width, swapchain.Height, Enable3D: true, EnableShadows: true, Enable2D: true, EnableBloom: true));

        try
        {
            while (!window.ShouldClose && (maxFrames <= 0 || frameCount < maxFrames))
            {
                double now = clock.Elapsed.TotalSeconds;
                float dt = Math.Clamp((float)(now - lastTime), 0.0001f, 0.05f);
                lastTime = now;
                smoothDt = smoothDt * 0.92f + dt * 0.08f;

                window.PumpEvents();
                if (window.Input.IsKeyPressed(KeyCode.Escape)) break;
                if (window.Input.IsKeyPressed(KeyCode.F1)) showUi = !showUi;
                if (window.Input.IsKeyPressed(KeyCode.R)) ResetScene();
                if (window.Input.IsKeyPressed(KeyCode.Space))
                {
                    SpawnPhysicsBox(
                        new Vector3(rng.Range(-1.8f, 1.8f), 6.2f, rng.Range(-1.8f, 1.8f)),
                        new ColorRgba(rng.Range(0.35f, 1f), rng.Range(0.35f, 1f), rng.Range(0.45f, 1f), 1f));
                    audioOut.PlayChime(420f + rng.Range(0f, 220f), 0.06f, 0.10f);
                }

                if (window.WasResized && window.PixelWidth > 0 && window.PixelHeight > 0)
                {
                    swapchain.Recreate(window.PixelWidth, window.PixelHeight);
                }

                if (window.PixelWidth == 0 || window.PixelHeight == 0)
                {
                    continue;
                }

                camera.AspectRatio = swapchain.Width / (float)Math.Max(1u, swapchain.Height);
                flyCam.Update(ref camera, window.Input, dt);

                if (isPlaying)
                {
                    physics.Step(dt);
                    physics.SyncToWorld(world);
                }

                float time = (float)now;
                foreach (SceneItem item in items)
                {
                    if (item.Spin)
                    {
                        ref Transform3D t = ref world.GetRef<Transform3D>(item.Entity);
                        t.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, time * 0.9f);
                        t.Position.Y = 1.25f + MathF.Sin(time * 2f + item.Entity.Index) * 0.12f;
                    }
                }

                if (!gfx.BeginFrame(new ColorRgba(0.035f, 0.045f, 0.085f, 1f), withDepth: true, reversedZ: true))
                {
                    swapchain.Recreate(window.PixelWidth, window.PixelHeight);
                    continue;
                }

                Matrix4x4 viewProj = camera.ViewProjectionMatrix;

                // 1. 3D Debug Grid & World Axes
                if (showGrid)
                {
                    gfx.BindPipeline(linePipeline);
                    var linePc = new LinePushConstants
                    {
                        ViewProj = viewProj,
                        CameraPos = camera.Position,
                        FadeDist = 18f
                    };
                    gfx.PushConstants(linePipeline, in linePc);
                    gfx.BindVertexBuffer(gridVb);
                    gfx.Draw((uint)gridLines.Length);
                }

                // 2. Lit Depth-Tested 3D PBR Scene (BepuPhysics cubes + metallic spheres + floor)
                gfx.BindPipeline(meshPipeline);
                foreach (SceneItem item in items)
                {
                    Transform3D tr = world.GetRef<Transform3D>(item.Entity);
                    var push = new MeshPushConstants
                    {
                        ViewProj = viewProj,
                        Model = tr.ToMatrix(),
                        BaseColor = item.BaseColor.ToVector4(),
                        CameraPos = camera.Position,
                        Metallic = item.Metallic,
                        LightDir = sunDir,
                        Roughness = item.Roughness
                    };
                    gfx.PushConstants(meshPipeline, in push);
                    gfx.BindDescriptorSet(meshPipeline, item.UseChecker ? checkerSet : whiteSet);

                    if (item.Name == "Floor_Plane")
                    {
                        gfx.BindVertexBuffer(planeVb);
                        gfx.BindIndexBuffer(planeIb);
                        gfx.DrawIndexed((uint)planeData.Indices.Length);
                    }
                    else if (item.IsSphere)
                    {
                        gfx.BindVertexBuffer(sphereVb);
                        gfx.BindIndexBuffer(sphereIb);
                        gfx.DrawIndexed((uint)sphereData.Indices.Length);
                    }
                    else
                    {
                        gfx.BindVertexBuffer(cubeVb);
                        gfx.BindIndexBuffer(cubeIb);
                        gfx.DrawIndexed((uint)cubeData.Indices.Length);
                    }
                }

                // 3. Alpha-Blended Textured 2D Sprites
                Vector2 screenSize = new(swapchain.Width, swapchain.Height);
                if (show2D)
                {
                    gfx.BindPipeline(spritePipeline);
                    gfx.BindDescriptorSet(spritePipeline, spriteSet);
                    for (int i = 0; i < 4; i++)
                    {
                        float angle = time * 1.1f + i * (MathF.Tau / 4f);
                        var sp = new SpritePushConstants
                        {
                            ScreenSize = screenSize,
                            PosPx = new Vector2(
                                screenSize.X * 0.5f + MathF.Cos(angle) * 180f,
                                screenSize.Y * 0.22f + MathF.Sin(angle * 2f) * 28f),
                            SizePx = new Vector2(46f, 46f),
                            Rotation = angle,
                            Color = new Vector4(0.35f + i * 0.18f, 0.85f, 1f, 0.78f)
                        };
                        gfx.PushConstants(spritePipeline, in sp);
                        gfx.Draw(6);
                    }
                }

                // 4. Dogfooded Magnetar.UI Editor Overlay (crisp bitmap text + interactive buttons!)
                if (showUi)
                {
                    ui.BeginFrame(window.Input);
                    var panelBg = new ColorRgba(0.05f, 0.06f, 0.10f, 0.88f);
                    var border = new ColorRgba(0.22f, 0.30f, 0.44f, 0.90f);

                    // Top Toolbar
                    ui.BeginPanel(new UiRect(0f, 0f, screenSize.X, 42f), new ColorRgba(0.04f, 0.05f, 0.08f, 0.95f), 0f, border);
                    ui.Text("MAGNETAR ENGINE", 14f, 12f, 2f, new ColorRgba(0.45f, 0.82f, 1f, 1f));

                    if (ui.ButtonAt(new UiRect(220f, 7f, 88f, 28f), isPlaying ? "PAUSE" : "PLAY", active: isPlaying))
                        isPlaying = !isPlaying;
                    if (ui.ButtonAt(new UiRect(316f, 7f, 108f, 28f), "SPAWN BOX"))
                    {
                        SpawnPhysicsBox(
                            new Vector3(rng.Range(-1.8f, 1.8f), 6.2f, rng.Range(-1.8f, 1.8f)),
                            new ColorRgba(rng.Range(0.35f, 1f), rng.Range(0.35f, 1f), rng.Range(0.45f, 1f), 1f));
                    }
                    if (ui.ButtonAt(new UiRect(432f, 7f, 82f, 28f), "RESET"))
                        ResetScene();
                    if (ui.ButtonAt(new UiRect(522f, 7f, 66f, 28f), "2D", active: show2D))
                        show2D = !show2D;
                    if (ui.ButtonAt(new UiRect(596f, 7f, 78f, 28f), "GRID", active: showGrid))
                        showGrid = !showGrid;
                    if (ui.ButtonAt(new UiRect(682f, 7f, 68f, 28f), "SAVE"))
                        SaveScene();
                    if (ui.ButtonAt(new UiRect(758f, 7f, 68f, 28f), "LOAD"))
                        LoadScene();
                    if (ui.ButtonAt(new UiRect(834f, 7f, 92f, 28f), "RELOAD"))
                        TryReloadGameModule();

                    float fps = 1f / MathF.Max(0.0001f, smoothDt);
                    string stats = $"{fps:F0} FPS | {smoothDt * 1000f:F1} ms";
                    ui.Text(stats, screenSize.X - BitmapFont.MeasureWidth(stats, 1.7f) - 16f, 14f, 1.7f, new ColorRgba(0.45f, 0.95f, 0.65f, 1f));

                    // Left Panel: Scene Hierarchy (scissor clipped!)
                    var hierarchyRect = new UiRect(10f, 52f, 215f, MathF.Min(380f, screenSize.Y - 96f));
                    ui.BeginPanel(hierarchyRect, panelBg, 6f, border);
                    ui.PanelHeader("HIERARCHY");
                    ui.BeginClip(new UiRect(hierarchyRect.X + 2f, hierarchyRect.Y + 30f, hierarchyRect.Width - 4f, hierarchyRect.Height - 36f));
                    for (int i = 0; i < items.Count; i++)
                    {
                        if (ui.SelectableRow(items[i].Name, i == selectedIndex))
                            selectedIndex = i;
                    }
                    ui.EndClip();

                    // Right Panel: Inspector with LIVE PBR drag sliders & GPU stats
                    ui.BeginPanel(new UiRect(screenSize.X - 275f, 52f, 265f, 336f), panelBg, 6f, border);
                    ui.PanelHeader("INSPECTOR");
                    if (selectedIndex >= 0 && selectedIndex < items.Count)
                    {
                        SceneItem sel = items[selectedIndex];
                        Transform3D tr = world.GetRef<Transform3D>(sel.Entity);
                        ui.LabelText($"Name: {sel.Name}", 1.5f);
                        ui.LabelText($"Pos: {tr.Position.X:F1}, {tr.Position.Y:F1}, {tr.Position.Z:F1}", 1.35f);
                        float m = sel.Metallic;
                        if (ui.SliderFloat("Metal", ref m, 0f, 1f)) sel.Metallic = m;
                        float r = sel.Roughness;
                        if (ui.SliderFloat("Rough", ref r, 0.05f, 1f)) sel.Roughness = r;
                    }
                    ui.Separator();
                    ui.LabelText($"Entities: {world.EntityCount}", 1.4f, new ColorRgba(0.75f, 0.88f, 1f, 1f));
                    ui.LabelText($"Vulkan {device.Capabilities.ApiVersionString}", 1.4f, new ColorRgba(0.60f, 0.95f, 0.72f, 1f));
                    ui.LabelText($"RG Passes: {renderPlan.ExecutedPasses.Count}", 1.4f, new ColorRgba(0.95f, 0.82f, 0.45f, 1f));
                    ui.LabelText($"Validation: {(device.Capabilities.ValidationEnabled ? "ON" : "OFF")}", 1.35f);
                    ui.LabelText($"Audio: {(audioOut.IsAvailable ? "SDL3 ON" : "MUTED")}", 1.35f);
                    ui.LabelText($"Status: {statusMsg}", 1.3f, new ColorRgba(0.70f, 0.86f, 1f, 1f));

                    // Bottom hint bar
                    ui.Text("WASD+RMB Fly | Space Spawn | R Reset | F1 UI | Esc Quit", 14f, screenSize.Y - 22f, 1.45f, new ColorRgba(0.72f, 0.78f, 0.88f, 0.85f));

                    // Flush UI commands to GPU (honoring scissor clip regions!)
                    gfx.BindPipeline(uiPipeline);
                    gfx.BindDescriptorSet(uiPipeline, fontSet);
                    ReadOnlySpan<UiDrawCommand> cmds = ui.DrawCommands;
                    for (int i = 0; i < cmds.Length; i++)
                    {
                        ref readonly UiDrawCommand c = ref cmds[i];
                        if (c.Kind == UiDrawKind.SetScissor)
                        {
                            gfx.SetScissor((int)c.Rect.X, (int)c.Rect.Y, (uint)MathF.Max(1f, c.Rect.Width), (uint)MathF.Max(1f, c.Rect.Height));
                            continue;
                        }
                        if (c.Kind == UiDrawKind.ResetScissor)
                        {
                            gfx.ResetScissor();
                            continue;
                        }
                        var up = new UiPushConstants
                        {
                            ScreenSize = screenSize,
                            RectPos = new Vector2(c.Rect.X, c.Rect.Y),
                            RectSize = new Vector2(c.Rect.Width, c.Rect.Height),
                            CornerRadius = c.CornerRadius,
                            Kind = (float)c.Kind,
                            UvRect = c.UvRect,
                            Color = c.Color.ToVector4()
                        };
                        gfx.PushConstants(uiPipeline, in up);
                        gfx.Draw(6);
                    }
                    gfx.ResetScissor();
                }

                if (!gfx.EndFrameAndPresent())
                {
                    swapchain.Recreate(window.PixelWidth, window.PixelHeight);
                }

                frameCount++;
            }
        }
        finally
        {
            physics.Dispose();
            world.Dispose();
        }

        Logger.Info("Sandbox", $"Exited cleanly after {frameCount} frames ({clock.Elapsed.TotalSeconds:F2}s).");
        return 0;
    }

    private static int ParseMaxFrames(string[] args)
    {
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i] == "--frames" && int.TryParse(args[i + 1], out int n))
            {
                return n;
            }
        }

        return 0;
    }
}
