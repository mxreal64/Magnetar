using Magnetar.Scripting;
using Magnetar.Serialization;

namespace Magnetar.SandboxGame;

/// <summary>
/// Example hot-reloadable gameplay module loaded into a collectible <see cref="System.Runtime.Loader.AssemblyLoadContext"/>.
/// Demonstrates zero-downtime live reload with binary state migration.
/// </summary>
public sealed class SandboxGameModule : IGameModule
{
    public string Name => "SandboxGame v1";
    private int _reloadCounter;
    private float _elapsed;

    public void OnLoad(IScriptContext context)
    {
        context.CVars.RegisterInt("game.reloads", _reloadCounter, "Number of live module reloads");
        context.CVars.RegisterFloat("game.elapsed", _elapsed, "Persisted game module elapsed time");
    }

    public void OnUnload(IScriptContext context)
    {
        // Cleanly release any module-owned hooks so the collectible ALC can be GC'd immediately.
    }

    public void OnSaveState(BinaryWriterBuffer writer)
    {
        writer.WriteInt32(_reloadCounter + 1);
        writer.WriteFloat(_elapsed + 1.5f);
    }

    public void OnRestoreState(BinaryReaderSpan reader)
    {
        _reloadCounter = reader.ReadInt32();
        _elapsed = reader.ReadFloat();
    }
}
