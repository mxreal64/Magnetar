using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Magnetar.Platform;

/// <summary>
/// Thin source-generated P/Invoke bindings to SDL3.
/// Handles library name resolution on Linux, Windows, and macOS.
/// </summary>
internal static unsafe partial class Sdl3Native
{
    private const string LibraryName = "SDL3";

    // SDL_InitFlags
    public const uint SDL_INIT_AUDIO = 0x00000010u;
    public const uint SDL_INIT_VIDEO = 0x00000020u;
    public const uint SDL_INIT_GAMEPAD = 0x00002000u;

    // SDL_WindowFlags (64-bit in SDL3)
    public const ulong SDL_WINDOW_RESIZABLE = 0x0000000000000020UL;
    public const ulong SDL_WINDOW_HIGH_PIXEL_DENSITY = 0x0000000000002000UL;
    public const ulong SDL_WINDOW_VULKAN = 0x0000000010000000UL;

    // SDL_EventType
    public const uint SDL_EVENT_QUIT = 0x100u;
    public const uint SDL_EVENT_WINDOW_RESIZED = 0x206u;
    public const uint SDL_EVENT_WINDOW_PIXEL_SIZE_CHANGED = 0x207u;
    public const uint SDL_EVENT_WINDOW_CLOSE_REQUESTED = 0x210u;
    public const uint SDL_EVENT_KEY_DOWN = 0x300u;
    public const uint SDL_EVENT_KEY_UP = 0x301u;
    public const uint SDL_EVENT_MOUSE_MOTION = 0x400u;
    public const uint SDL_EVENT_MOUSE_BUTTON_DOWN = 0x401u;
    public const uint SDL_EVENT_MOUSE_BUTTON_UP = 0x402u;
    public const uint SDL_EVENT_MOUSE_WHEEL = 0x403u;

    // SDL_Event union is 128 bytes in SDL3.
    [StructLayout(LayoutKind.Explicit, Size = 128)]
    public struct SdlEvent
    {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(8)] public ulong Timestamp;
        [FieldOffset(16)] public uint WindowId;
        // Window event data
        [FieldOffset(20)] public int WindowData1;
        [FieldOffset(24)] public int WindowData2;
        // Keyboard event data
        [FieldOffset(24)] public uint Scancode;
        [FieldOffset(28)] public uint Keycode;
        [FieldOffset(32)] public ushort Mod;
        [FieldOffset(35)] public byte KeyDown;
        [FieldOffset(36)] public byte KeyRepeat;
        // Mouse button event data
        [FieldOffset(24)] public byte MouseButton;
        [FieldOffset(25)] public byte MouseButtonDown;
        // Mouse motion event data
        [FieldOffset(28)] public float MouseX;
        [FieldOffset(32)] public float MouseY;
        [FieldOffset(36)] public float MouseRelX;
        [FieldOffset(40)] public float MouseRelY;
        // Mouse wheel event data
        [FieldOffset(24)] public float WheelX;
        [FieldOffset(28)] public float WheelY;
    }

    static Sdl3Native()
    {
        NativeLibrary.SetDllImportResolver(typeof(Sdl3Native).Assembly, static (name, _, _) =>
        {
            if (name != LibraryName)
            {
                return nint.Zero;
            }

            if (OperatingSystem.IsLinux())
            {
                if (NativeLibrary.TryLoad("libSDL3.so.0", out nint handle))
                {
                    return handle;
                }
                if (NativeLibrary.TryLoad("libSDL3.so", out handle))
                {
                    return handle;
                }
            }
            else if (OperatingSystem.IsWindows())
            {
                if (NativeLibrary.TryLoad("SDL3.dll", out nint handle))
                {
                    return handle;
                }
            }
            else if (OperatingSystem.IsMacOS())
            {
                if (NativeLibrary.TryLoad("libSDL3.dylib", out nint handle))
                {
                    return handle;
                }
            }

            return nint.Zero;
        });
    }

    [LibraryImport(LibraryName, EntryPoint = "SDL_Init")]
    [return: MarshalAs(UnmanagedType.I1)]
    public static partial bool Init(uint flags);

    [LibraryImport(LibraryName, EntryPoint = "SDL_Quit")]
    public static partial void Quit();

    [LibraryImport(LibraryName, EntryPoint = "SDL_GetError")]
    public static partial byte* GetError();

    [LibraryImport(LibraryName, EntryPoint = "SDL_CreateWindow", StringMarshalling = StringMarshalling.Utf8)]
    public static partial nint CreateWindow(string title, int w, int h, ulong flags);

    [LibraryImport(LibraryName, EntryPoint = "SDL_DestroyWindow")]
    public static partial void DestroyWindow(nint window);

    [LibraryImport(LibraryName, EntryPoint = "SDL_GetWindowSizeInPixels")]
    [return: MarshalAs(UnmanagedType.I1)]
    public static partial bool GetWindowSizeInPixels(nint window, out int w, out int h);

    [LibraryImport(LibraryName, EntryPoint = "SDL_GetWindowDisplayScale")]
    public static partial float GetWindowDisplayScale(nint window);

    [LibraryImport(LibraryName, EntryPoint = "SDL_PollEvent")]
    [return: MarshalAs(UnmanagedType.I1)]
    public static partial bool PollEvent(out SdlEvent e);

    [LibraryImport(LibraryName, EntryPoint = "SDL_Vulkan_GetInstanceExtensions")]
    public static partial byte** VulkanGetInstanceExtensions(out uint count);

    [LibraryImport(LibraryName, EntryPoint = "SDL_Vulkan_CreateSurface")]
    [return: MarshalAs(UnmanagedType.I1)]
    public static partial bool VulkanCreateSurface(nint window, nint instance, nint allocator, out ulong surface);

    [LibraryImport(LibraryName, EntryPoint = "SDL_Vulkan_DestroySurface")]
    public static partial void VulkanDestroySurface(nint instance, ulong surface, nint allocator);

    public static string GetErrorString()
    {
        byte* ptr = GetError();
        return ptr == null ? "Unknown SDL3 error" : Marshal.PtrToStringUTF8((nint)ptr) ?? "Unknown SDL3 error";
    }
}
