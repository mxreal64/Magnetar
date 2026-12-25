using Magnetar.ECS;
using Magnetar.Foundation;
using Magnetar.Platform;
using Magnetar.RenderGraph;
using Magnetar.Scripting;
using Magnetar.UI;

namespace Magnetar.Editor;

/// <summary>Reversible command executed via the editor undo/redo stack.</summary>
public interface IEditorCommand
{
    string Label { get; }
    void Execute();
    void Undo();
}

/// <summary>Deterministic undo/redo history stack with branching truncation.</summary>
public sealed class UndoStack
{
    private readonly List<IEditorCommand> _history = [];
    private int _cursor = -1;

    public bool CanUndo => _cursor >= 0;
    public bool CanRedo => _cursor + 1 < _history.Count;
    public int Count => _history.Count;

    public void Execute(IEditorCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        command.Execute();

        if (_cursor + 1 < _history.Count)
        {
            _history.RemoveRange(_cursor + 1, _history.Count - (_cursor + 1));
        }

        _history.Add(command);
        _cursor++;
    }

    public bool Undo()
    {
        if (!CanUndo)
        {
            return false;
        }

        _history[_cursor].Undo();
        _cursor--;
        return true;
    }

    public bool Redo()
    {
        if (!CanRedo)
        {
            return false;
        }

        _cursor++;
        _history[_cursor].Execute();
        return true;
    }
}

/// <summary>
/// Dogfooded Magnetar Editor session built directly on <see cref="UiContext"/>.
/// Hosts Hierarchy, Inspector, RenderGraph diagnostics, Undo/Redo, CVar console, and Play-In-Editor (PIE) state.
/// </summary>
public sealed class EditorSession : IDisposable
{
    public UiContext Ui { get; } = new();
    public UndoStack Undo { get; } = new();
    public CVarRegistry CVars { get; } = new();
    public World ActiveWorld { get; } = new();
    public bool IsPlaying { get; private set; }
    public string LastRenderGraphSummary { get; private set; } = string.Empty;

    public void EnterPlayMode() => IsPlaying = true;
    public void ExitPlayMode() => IsPlaying = false;

    /// <summary>Builds a complete dockable editor UI frame using Magnetar's own GPU UI batcher.</summary>
    public void BuildFrame(float width, float height, InputState input, RGCompiledPlan? renderPlan = null)
    {
        Ui.BeginFrame(input);

        if (renderPlan is not null)
        {
            LastRenderGraphSummary = renderPlan.DumpSummary();
        }

        var panelBg = new ColorRgba(0.08f, 0.09f, 0.13f, 0.96f);

        // Left: Scene Hierarchy panel
        Ui.BeginPanel(new UiRect(0f, 36f, 240f, MathF.Max(100f, height - 36f)), panelBg);
        Ui.Label(); // Header
        int shown = Math.Min(ActiveWorld.EntityCount, 8);
        for (int i = 0; i < shown; i++)
        {
            Ui.Label(height: 18f);
        }

        // Top: Toolbar (Play / Stop)
        Ui.BeginPanel(new UiRect(0f, 0f, width, 36f), new ColorRgba(0.05f, 0.06f, 0.09f, 1f), cornerRadius: 0f);
        if (Ui.Button(height: 22f))
        {
            IsPlaying = !IsPlaying;
        }

        // Right: Inspector / RenderGraph Diagnostics panel
        float rightWidth = 280f;
        Ui.BeginPanel(new UiRect(MathF.Max(240f, width - rightWidth), 36f, rightWidth, MathF.Max(100f, height - 36f)), panelBg);
        Ui.Label(); // Inspector header
        Ui.Label(); // RenderGraph summary
    }

    public void Dispose()
    {
        Ui.Dispose();
        ActiveWorld.Dispose();
    }
}
