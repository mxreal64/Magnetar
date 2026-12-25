using System.Runtime.InteropServices;
using Magnetar.Foundation;

namespace Magnetar.Platform;

/// <summary>
/// SDL3-backed OS window configured for Vulkan 1.3 rendering with high-DPI awareness.
/// </summary>
public sealed unsafe class PlatformWindow : IDisposable
{
    private nint _handle;
    private bool _disposed;

    public PlatformWindow(string title, int width, int height, bool resizable = true)
    {
        if (!Sdl3Native.Init(Sdl3Native.SDL_INIT_VIDEO))
        {
            throw new InvalidOperationException($"SDL3 video initialization failed: {Sdl3Native.GetErrorString()}");
        }

        ulong flags = Sdl3Native.SDL_WINDOW_VULKAN | Sdl3Native.SDL_WINDOW_HIGH_PIXEL_DENSITY;
        if (resizable)
        {
            flags |= Sdl3Native.SDL_WINDOW_RESIZABLE;
        }

        _handle = Sdl3Native.CreateWindow(title, width, height, flags);
        if (_handle == nint.Zero)
        {
            throw new InvalidOperationException($"SDL3 window creation failed: {Sdl3Native.GetErrorString()}");
        }

        Sdl3Native.GetWindowSizeInPixels(_handle, out int pw, out int ph);
        PixelWidth = Math.Max(1, pw);
        PixelHeight = Math.Max(1, ph);
        DpiScale = Sdl3Native.GetWindowDisplayScale(_handle);
        Logger.Info("Platform", $"Created SDL3 window '{title}' ({PixelWidth}x{PixelHeight} px, DPI scale {DpiScale:F2}).");
    }

    public nint NativeHandle => _handle;
    public int PixelWidth { get; private set; }
    public int PixelHeight { get; private set; }
    public float DpiScale { get; private set; }
    public bool ShouldClose { get; private set; }
    public bool WasResized { get; private set; }
    public InputState Input { get; } = new();

    /// <summary>Queries SDL3 for the Vulkan instance extensions required to create a surface.</summary>
    public static string[] GetRequiredVulkanInstanceExtensions()
    {
        if (!Sdl3Native.Init(Sdl3Native.SDL_INIT_VIDEO))
        {
            throw new InvalidOperationException($"SDL3 video initialization failed: {Sdl3Native.GetErrorString()}");
        }

        byte** names = Sdl3Native.VulkanGetInstanceExtensions(out uint count);
        if (names == null || count == 0)
        {
            throw new InvalidOperationException($"SDL_Vulkan_GetInstanceExtensions failed: {Sdl3Native.GetErrorString()}");
        }

        var result = new string[count];
        for (uint i = 0; i < count; i++)
        {
            result[i] = Marshal.PtrToStringUTF8((nint)names[i]) ?? string.Empty;
        }

        return result;
    }

    /// <summary>Creates a Vulkan <c>VkSurfaceKHR</c> handle bound to this window.</summary>
    public ulong CreateVulkanSurface(nint vkInstance)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!Sdl3Native.VulkanCreateSurface(_handle, vkInstance, nint.Zero, out ulong surface))
        {
            throw new InvalidOperationException($"SDL_Vulkan_CreateSurface failed: {Sdl3Native.GetErrorString()}");
        }

        return surface;
    }

    /// <summary>Destroys a Vulkan surface created via <see cref="CreateVulkanSurface"/>.</summary>
    public static void DestroyVulkanSurface(nint vkInstance, ulong surface)
    {
        if (surface != 0)
        {
            Sdl3Native.VulkanDestroySurface(vkInstance, surface, nint.Zero);
        }
    }

    /// <summary>Drains pending OS events and updates <see cref="Input"/>, size, and close flags.</summary>
    public void PumpEvents()
    {
        WasResized = false;
        Input.BeginFrame();

        while (Sdl3Native.PollEvent(out Sdl3Native.SdlEvent ev))
        {
            switch (ev.Type)
            {
                case Sdl3Native.SDL_EVENT_QUIT:
                case Sdl3Native.SDL_EVENT_WINDOW_CLOSE_REQUESTED:
                    ShouldClose = true;
                    break;
                case Sdl3Native.SDL_EVENT_WINDOW_RESIZED:
                case Sdl3Native.SDL_EVENT_WINDOW_PIXEL_SIZE_CHANGED:
                    Sdl3Native.GetWindowSizeInPixels(_handle, out int pw, out int ph);
                    PixelWidth = pw;
                    PixelHeight = ph;
                    DpiScale = Sdl3Native.GetWindowDisplayScale(_handle);
                    WasResized = true;
                    break;
                case Sdl3Native.SDL_EVENT_KEY_DOWN:
                    if (ev.KeyRepeat == 0)
                    {
                        Input.SetKey((KeyCode)ev.Scancode, true);
                    }
                    break;
                case Sdl3Native.SDL_EVENT_KEY_UP:
                    Input.SetKey((KeyCode)ev.Scancode, false);
                    break;
                case Sdl3Native.SDL_EVENT_MOUSE_MOTION:
                    Input.SetMouseMotion(ev.MouseX, ev.MouseY, ev.MouseRelX, ev.MouseRelY);
                    break;
                case Sdl3Native.SDL_EVENT_MOUSE_BUTTON_DOWN:
                    Input.SetMouseButton((MouseButton)ev.MouseButton, true);
                    break;
                case Sdl3Native.SDL_EVENT_MOUSE_BUTTON_UP:
                    Input.SetMouseButton((MouseButton)ev.MouseButton, false);
                    break;
                case Sdl3Native.SDL_EVENT_MOUSE_WHEEL:
                    Input.AddScroll(ev.WheelX, ev.WheelY);
                    break;
            }
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_handle != nint.Zero)
        {
            Sdl3Native.DestroyWindow(_handle);
            _handle = nint.Zero;
        }

        Sdl3Native.Quit();
    }
}
