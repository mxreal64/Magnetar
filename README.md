# Magnetar Engine

<p align="center">
  <strong>A modern 3D &amp; 2D game engine written in clean C# on .NET 11 CoreCLR JIT.</strong><br/>
  Vulkan 1.3 · Slang Shaders · Archetype SoA ECS · BepuPhysics v2 · Custom GPU UI · Live ALC Hot-Reload
</p>

<p align="center">
  <img alt=".NET 11" src="https://img.shields.io/badge/.NET-11.0_CoreCLR_JIT-512BD4?logo=dotnet" />
  <img alt="Vulkan 1.3" src="https://img.shields.io/badge/Vulkan-1.3%2B-AC162C?logo=vulkan" />
  <img alt="Shaders: Slang" src="https://img.shields.io/badge/Shaders-Slang%20%E2%86%92%20SPIR--V-0078D4" />
  <img alt="Physics: BepuPhysics v2" src="https://img.shields.io/badge/Physics-BepuPhysics_v2-2E8B57" />
  <img alt="Tests: 51 Passing" src="https://img.shields.io/badge/Tests-51%20passing-brightgreen" />
  <img alt="Warnings: 0" src="https://img.shields.io/badge/Warnings-0-brightgreen" />
  <img alt="License: MPL-2.0" src="https://img.shields.io/badge/License-MPL--2.0-orange" />
</p>

---

## Why Magnetar?

Most C# game engines treat the runtime as a constraint. **Magnetar** treats **CoreCLR JIT** (explicitly *not* NativeAOT) as a superpower:

- **Live Gameplay Hot-Reload** — Game modules load from memory bytes into collectible `AssemblyLoadContext` instances (no disk locking), snapshot/restore binary state across reloads, and are verified leak-free via `WeakReference` checks.
- **Dynamic PGO & SIMD** — RyuJIT optimizes hot loops and emits host-native SIMD instructions automatically, while simulation state lives in 16 KB cache-line-aligned unmanaged SoA chunks invisible to the GC.
- **First-Class 3D *and* 2D** — One ECS, RenderGraph, Asset VFS, Audio engine, and PostFX pipeline powers reversed-Z 3D PBR / meshlets / Hi-Z **and** sorted alpha-blended 2D sprites / tilemaps / 2D Radiance Cascades GI.
- **Vulkan 1.3 All The Way** — Dynamic rendering, `synchronization2`, timeline semaphores, Buffer Device Address, bindless descriptor indexing, device-local staged buffers, and automatic `VK_LAYER_KHRONOS_validation` activation.
- **Zero-Allocation Hot Paths** — Steady-state frame APIs (`NativeArena`, `JobScheduler`, `Profiler`, 100k-entity `World.ForEach`, `RenderSnapshot`, `UiContext`) are CI-tested for **`0` bytes allocated**.
- **Headless-First** — Every core subsystem runs without a window or GPU for fast CI testing and dedicated servers.

---

## Quick Start

### Prerequisites

- **.NET SDK 11.0** (`dotnet --info`)
- **SDL3** runtime (`libSDL3.so.0` on Linux, `SDL3.dll` on Windows, `libSDL3.dylib` on macOS)
- **Vulkan 1.3+ driver** (Intel, AMD, NVIDIA, or Lavapipe)
- **Recommended dev tools** (Arch / EndeavourOS):
  ```bash
  sudo pacman -S vulkan-validation-layers shader-slang
  ```
  > Install **`shader-slang`**, not the unrelated `slang` package. If `slangc` is absent, `ShaderCompiler` falls back automatically to `glslc`.

### Build, Test & Launch

```bash
# Build all 20 projects (Release, TreatWarningsAsErrors enabled)
dotnet build Magnetar.slnx -c Release

# Run the full test suite (51 tests, 0 failures)
dotnet test Magnetar.slnx -c Release

# Launch the interactive 3D + 2D + BepuPhysics + Editor Sandbox
dotnet run --project samples/MagnetarSandbox/MagnetarSandbox.csproj -c Release

# Pack an asset directory into a checksummed .pak bundle
dotnet run --project tools/Magnetar.Cooker/Magnetar.Cooker.csproj -- ./assets ./game.pak
```

### Sandbox Controls

| Input | Action |
| :--- | :--- |
| `WASD` / `Q` / `E` | Fly camera (`Shift` to sprint) |
| `Right Mouse Drag` | Look around |
| `Space` | Spawn falling **BepuPhysics v2** crate |
| `R` | Reset scene |
| `F1` | Toggle dogfooded `Magnetar.UI` editor overlay |
| Toolbar: `PLAY`/`PAUSE` | Pause/resume physics simulation |
| Toolbar: `SAVE` / `LOAD` | Save/load `scene.magnetar.json` |
| Toolbar: `RELOAD` | Live-reload `SandboxGame.dll` via collectible `AssemblyLoadContext` |
| Toolbar: `2D` / `GRID` | Toggle orbiting 2D sprite layer & 3D debug grid |
| Inspector sliders | Drag `Metal` & `Rough` to adjust selected entity PBR shading live |
| `Esc` | Quit |

---

## Architecture

```mermaid
flowchart TD
    F["Magnetar.Foundation"]
    ECS["Magnetar.ECS"]
    ASSET["Magnetar.Assets"]
    SER["Magnetar.Serialization"]
    SCRIPT["Magnetar.Scripting"]
    PHYS["Magnetar.Physics"]
    AUDIO["Magnetar.Audio"]
    ANIM["Magnetar.Animation"]
    PLAT["Magnetar.Platform"]
    RHI["Magnetar.Graphics.RHI (Vulkan 1.3)"]
    RG["Magnetar.RenderGraph"]
    REND["Magnetar.Rendering (3D + 2D + Slang)"]
    UI["Magnetar.UI (SDF + Bitmap Font)"]
    EDITOR["Magnetar.Editor"]

    ECS --> F
    ASSET --> F
    SER --> F
    SER --> ECS
    SCRIPT --> ECS
    SCRIPT --> SER
    SCRIPT --> ASSET
    PHYS --> ECS
    AUDIO --> F
    AUDIO --> ASSET
    ANIM --> ECS
    PLAT --> F
    RHI --> F
    RHI --> PLAT
    RG --> RHI
    REND --> RG
    REND --> ECS
    UI --> F
    UI --> PLAT
    UI --> REND
    EDITOR --> UI
    EDITOR --> SCRIPT
    EDITOR --> REND
    EDITOR --> PHYS
    EDITOR --> AUDIO
    EDITOR --> ANIM
```

### Solution Layout

| Project | Description |
| :--- | :--- |
| `src/Magnetar.Foundation` | `Transform2D`/`Transform3D`, `ColorRgba`, `Aabb2D`/`3D`, deterministic PCG32 `Rng`, generational `Handle<T>` & `SlotMap<T>`, `NativeArena`/`NativeList<T>` with debug leak tracking, lock-free `JobScheduler`, zero-alloc `Profiler`, `Logger` |
| `src/Magnetar.ECS` | 64-bit generational `Entity`, 16 KB unmanaged SoA `ArchetypeChunk`s, change ticks, zero-alloc `World.ForEach<T1..T3>`, deferred `EntityCommandBuffer`, parallel wave `SystemSchedule` |
| `src/Magnetar.Platform` | Source-generated SDL3 bindings (`PlatformWindow`), high-DPI Vulkan surface setup, edge-tracked `InputState`, debounced `FileWatcher` |
| `src/Magnetar.Graphics.RHI` | Zero-dependency Vulkan 1.3 bindings (`VulkanDevice`, `VulkanSwapchain`, `VulkanGraphicsContext`, `VulkanBuffer` with device-local staging, `VulkanTexture` + `D32_SFloat` depth, `VulkanTextureDescriptors`), compute dispatch bindings, `ShaderCompiler` (`slangc` / `glslc` + `spirv-val`) |
| `src/Magnetar.RenderGraph` | Declarative frame graph compiler: order-independent dependency sorting, dead-pass culling, automatic barriers, and greedy transient heap aliasing |
| `src/Magnetar.Rendering` | `Camera3D` (reversed-Z) & `Camera2D` (pixel-perfect), `FlyCameraController`, `MeshPrimitives`, `TextureFactory`, `RenderSnapshot` (2D layer sorting), `FramePipeline`, `MeshletBuilder`, `HiZPyramid`, and validated **Slang** shaders (PBR/AgX, Grid, 2D Sprites, Hi-Z Cull, Visibility Buffer, **2D Radiance Cascades**) |
| `src/Magnetar.Assets` | 128-bit `AssetGuid` & `.meta` sidecars, deterministic `PakArchive` (`MAGPAK01` + FNV-1a64 checksums), priority-layered `VirtualFileSystem`, zero-dep `ObjMeshLoader` & `WavAudioLoader` |
| `src/Magnetar.Serialization` | Zero-reflection `BinaryWriterBuffer`/`BinaryReaderSpan` with tagged forward-compatible fields, JSON `SceneDocument` with prefab overrides |
| `src/Magnetar.Scripting` | Collectible `AssemblyLoadContext` `HotReloadHost` (state snapshots + `WeakReference` unload verification), `CVarRegistry` with autocomplete |
| `src/Magnetar.Physics` | **BepuPhysics v2** 3D simulation (`PhysicsWorld3D`) + deterministic pure-C# 2D solver (`PhysicsWorld2D` / `IPhysicsWorld2D`) |
| `src/Magnetar.Audio` | Mixing buses, 3D/2D spatial attenuation & stereo pan (`AudioEngine`), real SDL3 48 kHz F32 `AudioOutput` stream with procedural chimes |
| `src/Magnetar.Animation` | Analytic `TwoBoneIk` solver + frame-based `SpriteAnimator2D` |
| `src/Magnetar.UI` | Custom dogfooded GPU UI (`UiContext`) with embedded 5×7 ASCII `BitmapFont`, SDF rounded rects/borders, clickable buttons, selectable rows, live drag `SliderFloat`, and hardware scissor clipping |
| `src/Magnetar.Editor` | `UndoStack` (execute/undo/redo + branch truncation) & `EditorSession` built on `Magnetar.UI` |
| `tools/Magnetar.Cooker` | CLI tool packing asset folders into checksummed `.pak` archives |
| `samples/MagnetarSandbox` | Flagship interactive 3D + 2D + BepuPhysics + Audio + Save/Load + Hot-Reload + Editor demo |
| `samples/SandboxGame` | Hot-reloadable `IGameModule` assembly loaded by `HotReloadHost` |
| `samples/Phase1Demo` | Minimal SDL3 + Vulkan 1.3 animated window demo |
| `tests/Magnetar.Tests` | 51 unit, zero-alloc, Vulkan 1.3, Slang, BepuPhysics v2, ALC leak, asset loader, and UI tests |
| `tests/Magnetar.Benchmarks` | BenchmarkDotNet suite for `NativeArena` and parallel transform throughput |

---

## Engineering Standards

- `TargetFramework`: **`net11.0`** with `TieredPGO=true`, `TreatWarningsAsErrors=true`, `AnalysisLevel=latest-recommended`.
- `AllowUnsafeBlocks` is **disabled globally** and opted into only in low-level systems.
- Verified clean on Linux (`Intel(R) UHD Graphics 630`, Vulkan `1.4.363`, Mailbox swapchain, **`VK_LAYER_KHRONOS_validation`** enabled: **0 errors, 0 warnings**).

---

## Contributing

Issues and pull requests are welcome. Before opening a PR, please ensure:

```bash
dotnet test Magnetar.slnx -c Release
```

passes with **0 warnings and 0 failures**.

## License

Licensed under the **Mozilla Public License 2.0 ([MPL-2.0](LICENSE))**.

- Modifications to Magnetar's engine files must remain open under MPL-2.0.
- Games and applications built *with* Magnetar (including your own gameplay modules) may remain completely proprietary and closed-source.

Third-party dependencies remain under their respective licenses (`BepuPhysics v2`: Apache-2.0, `SDL3`: zlib, `Vulkan` / `Slang`: Apache-2.0).
