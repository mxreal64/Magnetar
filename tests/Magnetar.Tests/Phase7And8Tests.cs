using Magnetar.Editor;
using Magnetar.Foundation;
using Magnetar.Graphics.RHI;
using Magnetar.Platform;
using Magnetar.Rendering;
using Magnetar.UI;
using Xunit;

namespace Magnetar.Tests;

[Collection("NativeMemory")]
public sealed class Phase7And8Tests
{
    private sealed class IncrementCommand(Action inc, Action dec) : IEditorCommand
    {
        public string Label => "Increment";
        public void Execute() => inc();
        public void Undo() => dec();
    }

    [Fact]
    public void UiContext_BuildsPanelAndButton_WithZeroSteadyStateAllocation()
    {
        using var ui = new UiContext();
        var input = new InputState();
        input.BeginFrame();
        input.SetMouseMotion(50f, 50f, 0f, 0f);
        input.SetMouseButton(MouseButton.Left, true);

        // Warm up once.
        ui.BeginFrame(input);
        ui.BeginPanel(new UiRect(0f, 0f, 300f, 200f), ColorRgba.Black);
        ui.Label();
        bool clicked = ui.Button();
        Assert.True(clicked);
        Assert.Equal(3, ui.DrawCommands.Length);

        input.BeginFrame();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++)
        {
            ui.BeginFrame(input);
            ui.BeginPanel(new UiRect(0f, 0f, 300f, 200f), ColorRgba.Black);
            ui.Label();
            _ = ui.Button();
        }
        long after = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0, after - before);
    }

    [Fact]
    public void UiSdfSlangShader_CompilesAndValidatesWithSlangc()
    {
        if (!ShaderCompiler.HasSlang)
        {
            return;
        }

        ShaderCompileResult vert = ShaderCompiler.Compile(UiShaders.UiSdfSlang, ShaderStage.Vertex, ShaderSourceLanguage.Slang, "vsMain");
        ShaderCompileResult frag = ShaderCompiler.Compile(UiShaders.UiSdfSlang, ShaderStage.Fragment, ShaderSourceLanguage.Slang, "fsMain");
        Assert.True(vert.Success, vert.Diagnostics);
        Assert.True(frag.Success, frag.Diagnostics);
    }

    [Fact]
    public void UndoStack_ExecutesUndoesRedoesAndTruncatesBranches()
    {
        int value = 0;
        var stack = new UndoStack();
        var cmd = new IncrementCommand(() => value++, () => value--);

        stack.Execute(cmd);
        stack.Execute(cmd);
        Assert.Equal(2, value);

        Assert.True(stack.Undo());
        Assert.Equal(1, value);
        Assert.True(stack.CanRedo);

        // Executing a new command after undo truncates the redo branch.
        stack.Execute(cmd);
        Assert.Equal(2, value);
        Assert.False(stack.CanRedo);
    }

    [Fact]
    public void EditorSession_BuildsDogfoodedFrameAndCapturesRenderGraphSummary()
    {
        using var editor = new EditorSession();
        var input = new InputState();
        input.BeginFrame();

        _ = editor.ActiveWorld.CreateEntity();
        var plan = FramePipeline.BuildGraph(new FramePipelineConfig(1280, 720));

        editor.BuildFrame(1280f, 720f, input, plan);
        Assert.True(editor.Ui.DrawCommands.Length >= 7);
        Assert.Contains("RenderGraph:", editor.LastRenderGraphSummary);

        editor.EnterPlayMode();
        Assert.True(editor.IsPlaying);
        editor.ExitPlayMode();
        Assert.False(editor.IsPlaying);
    }
}
