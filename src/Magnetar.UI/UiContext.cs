using System.Numerics;
using System.Runtime.InteropServices;
using Magnetar.Foundation;
using Magnetar.Platform;

namespace Magnetar.UI;

public readonly record struct UiRect(float X, float Y, float Width, float Height)
{
    public bool Contains(Vector2 point) =>
        point.X >= X && point.X <= X + Width &&
        point.Y >= Y && point.Y <= Y + Height;
}

public enum UiDrawKind : uint
{
    RoundedRect = 0,
    MsdfGlyph = 1,
    BorderRect = 2,
    SetScissor = 3,
    ResetScissor = 4
}

/// <summary>GPU-ready SDF / bitmap-text UI primitive emitted in a single batched list per frame.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct UiDrawCommand
{
    public UiRect Rect;
    public ColorRgba Color;
    public Vector4 UvRect;
    public float CornerRadius;
    public UiDrawKind Kind;
    public float BorderThickness;
    private uint _pad;
}

/// <summary>
/// Custom dogfooded GPU-ready immediate-mode UI context with automatic layout,
/// crisp embedded bitmap text, hover/press states, borders, and panels.
/// Powers both in-game HUDs and <c>Magnetar.Editor</c>.
/// Zero heap allocations in steady state once the internal native draw list is warmed.
/// </summary>
public sealed class UiContext : IDisposable
{
    private readonly NativeList<UiDrawCommand> _commands = new(1024, "UI.DrawCommands");
    private Vector2 _mousePos;
    private bool _mousePressed;
    private bool _mouseDown;
    private float _cursorX;
    private float _cursorY;
    private float _panelWidth;
    private float _padding = 8f;

    public ReadOnlySpan<UiDrawCommand> DrawCommands => _commands.AsReadOnlySpan();

    public void BeginFrame(InputState input)
    {
        ArgumentNullException.ThrowIfNull(input);
        _commands.Clear();
        _mousePos = input.MousePosition;
        _mousePressed = input.IsMousePressed(MouseButton.Left);
        _mouseDown = input.IsMouseDown(MouseButton.Left);
        _cursorX = 0f;
        _cursorY = 0f;
        _panelWidth = 240f;
    }

    public void BeginPanel(UiRect bounds, ColorRgba background, float cornerRadius = 6f, ColorRgba? borderColor = null)
    {
        _commands.Add(new UiDrawCommand
        {
            Rect = bounds,
            Color = background,
            CornerRadius = cornerRadius,
            Kind = UiDrawKind.RoundedRect
        });

        if (borderColor is ColorRgba bc)
        {
            _commands.Add(new UiDrawCommand
            {
                Rect = bounds,
                Color = bc,
                CornerRadius = cornerRadius,
                Kind = UiDrawKind.BorderRect,
                BorderThickness = 1f
            });
        }

        _cursorX = bounds.X + _padding;
        _cursorY = bounds.Y + _padding;
        _panelWidth = MathF.Max(20f, bounds.Width - _padding * 2f);
    }

    public void PanelHeader(ReadOnlySpan<char> title, ColorRgba? accentColor = null)
    {
        Text(title, _cursorX, _cursorY + 2f, scale: 2f, accentColor ?? new ColorRgba(0.45f, 0.78f, 1f, 1f));
        _cursorY += 20f;
        Separator();
    }

    public void Separator()
    {
        _commands.Add(new UiDrawCommand
        {
            Rect = new UiRect(_cursorX, _cursorY, _panelWidth, 1f),
            Color = new ColorRgba(0.24f, 0.30f, 0.42f, 0.85f),
            CornerRadius = 0f,
            Kind = UiDrawKind.RoundedRect
        });
        _cursorY += 6f;
    }

    public void Label(float height = 18f, ColorRgba? color = null)
    {
        var rect = new UiRect(_cursorX, _cursorY, _panelWidth, height);
        _commands.Add(new UiDrawCommand
        {
            Rect = rect,
            Color = color ?? ColorRgba.White,
            UvRect = new Vector4(0f, 0f, 1f, 1f),
            CornerRadius = 2f,
            Kind = UiDrawKind.RoundedRect
        });
        _cursorY += height + 4f;
    }

    public void LabelText(ReadOnlySpan<char> text, float scale = 1.6f, ColorRgba? color = null)
    {
        Text(text, _cursorX, _cursorY + 2f, scale, color ?? new ColorRgba(0.86f, 0.90f, 0.96f, 1f));
        _cursorY += BitmapFont.CellHeight * scale + 5f;
    }

    public void Text(ReadOnlySpan<char> text, float x, float y, float scale = 2f, ColorRgba? color = null)
    {
        ColorRgba col = color ?? ColorRgba.White;
        float gw = BitmapFont.GlyphWidth * scale;
        float gh = BitmapFont.GlyphHeight * scale;
        float advance = BitmapFont.CellWidth * scale;

        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c != ' ')
            {
                _commands.Add(new UiDrawCommand
                {
                    Rect = new UiRect(x + i * advance, y, gw, gh),
                    Color = col,
                    UvRect = BitmapFont.GetGlyphUvRect(c),
                    Kind = UiDrawKind.MsdfGlyph
                });
            }
        }
    }

    public bool Button(float height = 28f, ColorRgba? baseColor = null, ColorRgba? hoverColor = null)
    {
        var rect = new UiRect(_cursorX, _cursorY, _panelWidth, height);
        bool hovered = rect.Contains(_mousePos);
        bool clicked = hovered && _mousePressed;

        _commands.Add(new UiDrawCommand
        {
            Rect = rect,
            Color = hovered
                ? (hoverColor ?? new ColorRgba(0.25f, 0.55f, 0.95f, 1f))
                : (baseColor ?? new ColorRgba(0.16f, 0.20f, 0.28f, 1f)),
            CornerRadius = 4f,
            Kind = UiDrawKind.RoundedRect
        });

        _cursorY += height + 6f;
        return clicked;
    }

    public bool ButtonAt(UiRect rect, ReadOnlySpan<char> label, bool active = false, float textScale = 1.5f)
    {
        bool hovered = rect.Contains(_mousePos);
        bool clicked = hovered && _mousePressed;

        ColorRgba bg = active
            ? new ColorRgba(0.18f, 0.48f, 0.88f, 0.96f)
            : hovered
                ? new ColorRgba(0.24f, 0.30f, 0.42f, 0.96f)
                : new ColorRgba(0.13f, 0.16f, 0.22f, 0.94f);

        _commands.Add(new UiDrawCommand
        {
            Rect = rect,
            Color = bg,
            CornerRadius = 4f,
            Kind = UiDrawKind.RoundedRect
        });
        _commands.Add(new UiDrawCommand
        {
            Rect = rect,
            Color = active
                ? new ColorRgba(0.45f, 0.78f, 1f, 0.95f)
                : new ColorRgba(0.28f, 0.34f, 0.46f, 0.8f),
            CornerRadius = 4f,
            Kind = UiDrawKind.BorderRect,
            BorderThickness = 1f
        });

        float tw = BitmapFont.MeasureWidth(label, textScale);
        float th = BitmapFont.GlyphHeight * textScale;
        float tx = rect.X + MathF.Max(6f, (rect.Width - tw) * 0.5f);
        float ty = rect.Y + (rect.Height - th) * 0.5f;
        Text(label, tx, ty, textScale, ColorRgba.White);
        return clicked;
    }

    public bool SelectableRow(ReadOnlySpan<char> label, bool selected, float height = 22f)
    {
        var rect = new UiRect(_cursorX, _cursorY, _panelWidth, height);
        bool hovered = rect.Contains(_mousePos);
        bool clicked = hovered && _mousePressed;

        if (selected || hovered)
        {
            _commands.Add(new UiDrawCommand
            {
                Rect = rect,
                Color = selected
                    ? new ColorRgba(0.18f, 0.42f, 0.78f, 0.90f)
                    : new ColorRgba(0.20f, 0.25f, 0.34f, 0.65f),
                CornerRadius = 3f,
                Kind = UiDrawKind.RoundedRect
            });
        }

        Text(
            label,
            rect.X + 6f,
            rect.Y + 5f,
            scale: 1.5f,
            selected ? ColorRgba.White : new ColorRgba(0.80f, 0.85f, 0.92f, 1f));
        _cursorY += height + 2f;
        return clicked;
    }

    public void BeginClip(UiRect bounds) =>
        _commands.Add(new UiDrawCommand { Rect = bounds, Kind = UiDrawKind.SetScissor });

    public void EndClip() =>
        _commands.Add(new UiDrawCommand { Kind = UiDrawKind.ResetScissor });

    /// <summary>Interactive horizontal drag slider returning <see langword="true"/> when the value changed.</summary>
    public bool SliderFloat(ReadOnlySpan<char> label, ref float value, float min = 0f, float max = 1f, float height = 18f)
    {
        float labelW = MathF.Min(92f, _panelWidth * 0.40f);
        Text(label, _cursorX, _cursorY + 3f, scale: 1.35f, new ColorRgba(0.78f, 0.84f, 0.94f, 1f));

        var track = new UiRect(_cursorX + labelW, _cursorY, MathF.Max(40f, _panelWidth - labelW), height);
        bool hovered = track.Contains(_mousePos);
        bool changed = false;

        if ((hovered || (_mouseDown && _mousePos.Y >= track.Y - 4f && _mousePos.Y <= track.Y + track.Height + 4f &&
            _mousePos.X >= track.X && _mousePos.X <= track.X + track.Width)) && _mouseDown)
        {
            float t = Math.Clamp((_mousePos.X - track.X) / track.Width, 0f, 1f);
            float next = min + (max - min) * t;
            if (MathF.Abs(next - value) > 0.0001f)
            {
                value = next;
                changed = true;
            }
        }

        float norm = Math.Clamp((value - min) / MathF.Max(0.0001f, max - min), 0f, 1f);
        _commands.Add(new UiDrawCommand
        {
            Rect = track,
            Color = new ColorRgba(0.11f, 0.14f, 0.20f, 0.95f),
            CornerRadius = 3f,
            Kind = UiDrawKind.RoundedRect
        });
        _commands.Add(new UiDrawCommand
        {
            Rect = new UiRect(track.X, track.Y, MathF.Max(4f, track.Width * norm), track.Height),
            Color = hovered ? new ColorRgba(0.32f, 0.68f, 1f, 0.95f) : new ColorRgba(0.20f, 0.50f, 0.90f, 0.92f),
            CornerRadius = 3f,
            Kind = UiDrawKind.RoundedRect
        });
        _commands.Add(new UiDrawCommand
        {
            Rect = track,
            Color = new ColorRgba(0.28f, 0.36f, 0.50f, 0.85f),
            CornerRadius = 3f,
            Kind = UiDrawKind.BorderRect,
            BorderThickness = 1f
        });

        _cursorY += height + 6f;
        return changed;
    }

    public void Dispose() => _commands.Dispose();
}

public static class UiShaders
{
    /// <summary>Unified Slang shader for SDF rounded rects, borders, and crisp bitmap font glyphs.</summary>
    public const string UiSdfSlang = """
        [[vk::binding(0, 0)]]
        Sampler2D fontTex;

        struct UiPush {
            float2 screenSize;
            float2 rectPos;
            float2 rectSize;
            float cornerRadius;
            float kind; // 0 = filled rect, 1 = glyph, 2 = border
            float4 uvRect;
            float4 color;
        };

        [[vk::push_constant]]
        UiPush pc;

        struct VsOut {
            float4 pos : SV_Position;
            float2 localPx : TEXCOORD0;
            float2 uv : TEXCOORD1;
        };

        [shader("vertex")]
        VsOut vsMain(uint vid : SV_VertexID) {
            static const float2 corners[6] = {
                float2(0.0, 0.0), float2(1.0, 0.0), float2(1.0, 1.0),
                float2(0.0, 0.0), float2(1.0, 1.0), float2(0.0, 1.0)
            };
            float2 c = corners[vid];
            float2 px = pc.rectPos + c * pc.rectSize;
            float2 ndc = (px / max(pc.screenSize, float2(1.0, 1.0))) * 2.0 - 1.0;

            VsOut o;
            o.pos = float4(ndc.x, ndc.y, 0.0, 1.0);
            o.localPx = c * pc.rectSize - pc.rectSize * 0.5;
            o.uv = lerp(pc.uvRect.xy, pc.uvRect.zw, c);
            return o;
        }

        [shader("fragment")]
        float4 fsMain(VsOut input) : SV_Target {
            if (pc.kind > 0.5 && pc.kind < 1.5) {
                float a = fontTex.Sample(input.uv).a;
                return float4(pc.color.rgb, pc.color.a * a);
            }

            float r = min(pc.cornerRadius, min(pc.rectSize.x, pc.rectSize.y) * 0.5);
            float2 halfSize = pc.rectSize * 0.5 - r;
            float2 q = abs(input.localPx) - halfSize;
            float dist = length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - r;

            if (pc.kind >= 1.5) {
                float border = clamp(1.0 - abs(dist + 0.5), 0.0, 1.0);
                return float4(pc.color.rgb, pc.color.a * border);
            }

            float alpha = clamp(0.5 - dist, 0.0, 1.0);
            return float4(pc.color.rgb, pc.color.a * alpha);
        }
        """;
}
