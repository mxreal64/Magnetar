using Magnetar.ECS;
using Magnetar.Serialization;

namespace Magnetar.Scripting;

/// <summary>Engine services exposed to hot-reloadable gameplay modules.</summary>
public interface IScriptContext
{
    World World { get; }
    CVarRegistry CVars { get; }
}

/// <summary>
/// Entry-point contract implemented by gameplay assemblies loaded into a collectible
/// <see cref="System.Runtime.Loader.AssemblyLoadContext"/> by <see cref="HotReloadHost"/>.
/// </summary>
public interface IGameModule
{
    string Name { get; }
    void OnLoad(IScriptContext context);
    void OnUnload(IScriptContext context);
    void OnSaveState(BinaryWriterBuffer writer);
    void OnRestoreState(BinaryReaderSpan reader);
}
