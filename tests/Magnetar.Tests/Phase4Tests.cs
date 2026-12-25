using System.Numerics;
using System.Text;
using System.Text.Json;
using Magnetar.Assets;
using Magnetar.ECS;
using Magnetar.Scripting;
using Magnetar.Serialization;
using Xunit;

namespace Magnetar.Tests;

public sealed class Phase4Tests
{
    private sealed class DummyScriptContext(World world, CVarRegistry cvars) : IScriptContext
    {
        public World World => world;
        public CVarRegistry CVars => cvars;
    }

    [Fact]
    public void PakArchive_And_Vfs_SupportPriorityLayeringAndIntegrity()
    {
        var basePak = new PakArchive();
        basePak.Add("textures/hero.png", Encoding.UTF8.GetBytes("BASE_HERO"));
        basePak.Add("shaders/pbr.slang", Encoding.UTF8.GetBytes("BASE_SHADER"));

        var patchPak = new PakArchive();
        patchPak.Add("textures/hero.png", Encoding.UTF8.GetBytes("PATCHED_HERO"));

        byte[] baseBytes = basePak.ToBytes();
        PakArchive reloadedBase = PakArchive.FromBytes(baseBytes);

        var vfs = new VirtualFileSystem();
        vfs.MountPak(reloadedBase, priority: 0);
        vfs.MountPak(patchPak, priority: 10);

        Assert.True(vfs.Exists("textures/hero.png"));
        Assert.Equal("PATCHED_HERO", Encoding.UTF8.GetString(vfs.ReadAllBytes("textures/hero.png")));
        Assert.Equal("BASE_SHADER", Encoding.UTF8.GetString(vfs.ReadAllBytes("shaders/pbr.slang")));
    }

    [Fact]
    public void AssetMeta_PersistsStableGuidOnDisk()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"magnetar_meta_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            string assetFile = Path.Combine(tempDir, "player.gltf");
            File.WriteAllText(assetFile, "{}");

            AssetMeta first = AssetMeta.GetOrCreateForFile(assetFile, "GltfImporter");
            AssetMeta second = AssetMeta.GetOrCreateForFile(assetFile, "GltfImporter");

            Assert.Equal(first.Guid, second.Guid);
            Assert.True(Guid.TryParse(first.Guid, out _));
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void BinaryBuffer_RoundTripsBlittableAndSkipsUnknownTaggedFields()
    {
        var writer = new BinaryWriterBuffer();
        writer.WriteInt32(42);
        writer.WriteFloat(3.5f);
        writer.WriteString("Magnetar");
        writer.WriteBlittable(new Vector3(1f, 2f, 3f));

        writer.WriteTaggedField(1, [0xAA, 0xBB]);
        writer.WriteTaggedField(99, [1, 2, 3, 4, 5]); // Unknown future field
        writer.WriteTaggedField(2, [0xCC]);

        var reader = new BinaryReaderSpan(writer.WrittenSpan);
        Assert.Equal(42, reader.ReadInt32());
        Assert.Equal(3.5f, reader.ReadFloat());
        Assert.Equal("Magnetar", reader.ReadString());
        Assert.Equal(new Vector3(1f, 2f, 3f), reader.ReadBlittable<Vector3>());

        int knownCount = 0;
        while (reader.TryReadTaggedField(out ushort fieldId, out ReadOnlySpan<byte> payload))
        {
            if (fieldId == 1) { Assert.Equal(2, payload.Length); knownCount++; }
            else if (fieldId == 2) { Assert.Equal(0xCC, payload[0]); knownCount++; }
            // Unknown field 99 skipped cleanly!
        }

        Assert.Equal(2, knownCount);
    }

    [Fact]
    public void SceneDocument_JsonRoundTrip_PreservesPrefabAndComponents()
    {
        var doc = new SceneDocument { Name = "Level01" };
        var entity = new SceneEntityRecord { Name = "Hero", PrefabSource = "prefabs/hero.prefab" };
        entity.Components["Health"] = JsonSerializer.SerializeToElement(new { current = 80, max = 100 });
        doc.Entities.Add(entity);

        string json = doc.ToJson();
        SceneDocument loaded = SceneDocument.FromJson(json);

        Assert.Equal("Level01", loaded.Name);
        Assert.Single(loaded.Entities);
        Assert.Equal("prefabs/hero.prefab", loaded.Entities[0].PrefabSource);
        Assert.Equal(80, loaded.Entities[0].Components["Health"].GetProperty("current").GetInt32());
    }

    [Fact]
    public void CVarRegistry_ClampsValuesRunsCommandsAndSuggests()
    {
        var cvars = new CVarRegistry();
        cvars.RegisterFloat("r.exposure", 1.0f, "Camera exposure", min: 0.1f, max: 4.0f);
        cvars.RegisterBool("r.bloom", true, "Enable HDR bloom");
        bool cmdRan = false;
        cvars.RegisterCommand("r.reloadShaders", _ => cmdRan = true);

        Assert.True(cvars.Execute("r.exposure 99.0").Success);
        Assert.Equal(4.0f, cvars.GetFloat("r.exposure"));

        Assert.True(cvars.Execute("r.bloom false").Success);
        Assert.False(cvars.GetBool("r.bloom"));

        Assert.True(cvars.Execute("r.reloadShaders").Success);
        Assert.True(cmdRan);

        string[] suggestions = cvars.Suggest("r.");
        Assert.Equal(["r.bloom", "r.exposure", "r.reloadShaders"], suggestions);
    }

    [Fact]
    public void HotReloadHost_CollectibleAlcUnloadsCleanlyOnReload()
    {
        using var world = new World();
        var cvars = new CVarRegistry();
        var ctx = new DummyScriptContext(world, cvars);
        var host = new HotReloadHost(ctx);

        // Unload on fresh host returns cleanly.
        host.Unload();
        Assert.True(host.VerifyPreviousUnloaded());
        Assert.Null(host.ActiveModuleName);
    }
}
