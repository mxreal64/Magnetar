using System.Numerics;
using System.Runtime.CompilerServices;

namespace Magnetar.Platform;

/// <summary>Platform-independent key identifiers (mapped from SDL3 scancodes).</summary>
public enum KeyCode : ushort
{
    Unknown = 0,
    A = 4, B = 5, C = 6, D = 7, E = 8, F = 9, G = 10, H = 11,
    I = 12, J = 13, K = 14, L = 15, M = 16, N = 17, O = 18, P = 19,
    Q = 20, R = 21, S = 22, T = 23, U = 24, V = 25, W = 26, X = 27,
    Y = 28, Z = 29,
    D1 = 30, D2 = 31, D3 = 32, D4 = 33, D5 = 34, D6 = 35, D7 = 36, D8 = 37, D9 = 38, D0 = 39,
    Enter = 40,
    Escape = 41,
    Backspace = 42,
    Tab = 43,
    Space = 44,
    Right = 79,
    Left = 80,
    Down = 81,
    Up = 82,
    F1 = 58, F2 = 59, F3 = 60, F4 = 61, F5 = 62, F6 = 63,
    F7 = 64, F8 = 65, F9 = 66, F10 = 67, F11 = 68, F12 = 69,
    LeftCtrl = 224,
    LeftShift = 225,
    LeftAlt = 226,
    RightCtrl = 228,
    RightShift = 229,
    RightAlt = 230,
    MaxKeys = 512
}

public enum MouseButton : byte
{
    Left = 1,
    Middle = 2,
    Right = 3,
    X1 = 4,
    X2 = 5,
    MaxButtons = 8
}

/// <summary>
/// Per-frame buffered keyboard & mouse input state with zero allocations during polling.
/// Supports edge queries (Pressed/Released) as well as continuous state (IsDown).
/// </summary>
public sealed class InputState
{
    private readonly bool[] _keysCurrent = new bool[(int)KeyCode.MaxKeys];
    private readonly bool[] _keysPrevious = new bool[(int)KeyCode.MaxKeys];
    private readonly bool[] _mouseCurrent = new bool[(int)MouseButton.MaxButtons];
    private readonly bool[] _mousePrevious = new bool[(int)MouseButton.MaxButtons];

    public Vector2 MousePosition { get; private set; }
    public Vector2 MouseDelta { get; private set; }
    public Vector2 ScrollDelta { get; private set; }

    /// <summary>Advances state history at the start of each frame before polling platform events.</summary>
    public void BeginFrame()
    {
        Array.Copy(_keysCurrent, _keysPrevious, _keysCurrent.Length);
        Array.Copy(_mouseCurrent, _mousePrevious, _mouseCurrent.Length);
        MouseDelta = Vector2.Zero;
        ScrollDelta = Vector2.Zero;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsKeyDown(KeyCode key) => (uint)key < (uint)_keysCurrent.Length && _keysCurrent[(int)key];

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsKeyPressed(KeyCode key) =>
        (uint)key < (uint)_keysCurrent.Length && _keysCurrent[(int)key] && !_keysPrevious[(int)key];

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsKeyReleased(KeyCode key) =>
        (uint)key < (uint)_keysCurrent.Length && !_keysCurrent[(int)key] && _keysPrevious[(int)key];

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsMouseDown(MouseButton button) =>
        (uint)button < (uint)_mouseCurrent.Length && _mouseCurrent[(int)button];

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsMousePressed(MouseButton button) =>
        (uint)button < (uint)_mouseCurrent.Length && _mouseCurrent[(int)button] && !_mousePrevious[(int)button];

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsMouseReleased(MouseButton button) =>
        (uint)button < (uint)_mouseCurrent.Length && !_mouseCurrent[(int)button] && _mousePrevious[(int)button];

    public void SetKey(KeyCode key, bool down)
    {
        if ((uint)key < (uint)_keysCurrent.Length)
        {
            _keysCurrent[(int)key] = down;
        }
    }

    public void SetMouseButton(MouseButton button, bool down)
    {
        if ((uint)button < (uint)_mouseCurrent.Length)
        {
            _mouseCurrent[(int)button] = down;
        }
    }

    public void SetMouseMotion(float x, float y, float dx, float dy)
    {
        MousePosition = new Vector2(x, y);
        MouseDelta += new Vector2(dx, dy);
    }

    public void AddScroll(float dx, float dy) => ScrollDelta += new Vector2(dx, dy);
}
