using Magnetar.Platform;
using Xunit;

namespace Magnetar.Tests;

public sealed class InputStateTests
{
    [Fact]
    public void InputState_TracksKeyPressedDownReleasedEdges()
    {
        var input = new InputState();

        input.BeginFrame();
        input.SetKey(KeyCode.Space, true);
        Assert.True(input.IsKeyDown(KeyCode.Space));
        Assert.True(input.IsKeyPressed(KeyCode.Space));
        Assert.False(input.IsKeyReleased(KeyCode.Space));

        input.BeginFrame();
        Assert.True(input.IsKeyDown(KeyCode.Space));
        Assert.False(input.IsKeyPressed(KeyCode.Space));
        Assert.False(input.IsKeyReleased(KeyCode.Space));

        input.SetKey(KeyCode.Space, false);
        Assert.False(input.IsKeyDown(KeyCode.Space));
        Assert.False(input.IsKeyPressed(KeyCode.Space));
        Assert.True(input.IsKeyReleased(KeyCode.Space));
    }

    [Fact]
    public void InputState_AccumulatesAndResetsMouseDeltaPerFrame()
    {
        var input = new InputState();
        input.BeginFrame();
        input.SetMouseMotion(10f, 20f, 2f, -3f);
        input.SetMouseMotion(15f, 18f, 5f, -2f);
        input.AddScroll(0f, 1.5f);

        Assert.Equal(7f, input.MouseDelta.X);
        Assert.Equal(-5f, input.MouseDelta.Y);
        Assert.Equal(1.5f, input.ScrollDelta.Y);

        input.BeginFrame();
        Assert.Equal(0f, input.MouseDelta.X);
        Assert.Equal(0f, input.ScrollDelta.Y);
    }
}
