using System.Runtime.InteropServices;
using Magnetar.Foundation;

namespace Magnetar.Audio;

/// <summary>
/// Real SDL3 audio device output stream with graceful headless fallback.
/// Supports pushing float PCM buffers (SFX chimes, WAV clips, procedural synths) directly to speakers.
/// </summary>
public sealed unsafe partial class AudioOutput : IDisposable
{
    private const string LibraryName = "SDL3";
    private const uint SDL_INIT_AUDIO = 0x00000010u;
    private const uint SDL_AUDIO_DEVICE_DEFAULT_PLAYBACK = 0xFFFFFFFFu;
    private const int SDL_AUDIO_F32 = 0x8120;

    [StructLayout(LayoutKind.Sequential)]
    private struct SdlAudioSpec
    {
        public int Format;
        public int Channels;
        public int Freq;
    }

    static AudioOutput()
    {
        NativeLibrary.SetDllImportResolver(typeof(AudioOutput).Assembly, static (name, _, _) =>
        {
            if (name != LibraryName) return nint.Zero;
            if (OperatingSystem.IsLinux())
            {
                if (NativeLibrary.TryLoad("libSDL3.so.0", out nint h)) return h;
                if (NativeLibrary.TryLoad("libSDL3.so", out h)) return h;
            }
            else if (OperatingSystem.IsWindows())
            {
                if (NativeLibrary.TryLoad("SDL3.dll", out nint h)) return h;
            }
            else if (OperatingSystem.IsMacOS())
            {
                if (NativeLibrary.TryLoad("libSDL3.dylib", out nint h)) return h;
            }
            return nint.Zero;
        });
    }

    [LibraryImport(LibraryName, EntryPoint = "SDL_InitSubSystem")]
    [return: MarshalAs(UnmanagedType.I1)]
    private static partial bool InitSubSystem(uint flags);

    [LibraryImport(LibraryName, EntryPoint = "SDL_OpenAudioDeviceStream")]
    private static partial nint OpenAudioDeviceStream(uint devId, SdlAudioSpec* spec, nint callback, nint userdata);

    [LibraryImport(LibraryName, EntryPoint = "SDL_ResumeAudioStreamDevice")]
    [return: MarshalAs(UnmanagedType.I1)]
    private static partial bool ResumeAudioStreamDevice(nint stream);

    [LibraryImport(LibraryName, EntryPoint = "SDL_PutAudioStreamData")]
    [return: MarshalAs(UnmanagedType.I1)]
    private static partial bool PutAudioStreamData(nint stream, void* buf, int len);

    [LibraryImport(LibraryName, EntryPoint = "SDL_DestroyAudioStream")]
    private static partial void DestroyAudioStream(nint stream);

    private nint _stream;
    private bool _disposed;

    public bool IsAvailable => _stream != nint.Zero;
    public int SampleRate { get; }

    public AudioOutput(int sampleRate = 48000)
    {
        SampleRate = sampleRate;
        try
        {
            if (!InitSubSystem(SDL_INIT_AUDIO))
            {
                Logger.Warn("Audio", "SDL3 audio subsystem unavailable; running muted.");
                return;
            }

            var spec = new SdlAudioSpec { Format = SDL_AUDIO_F32, Channels = 1, Freq = sampleRate };
            _stream = OpenAudioDeviceStream(SDL_AUDIO_DEVICE_DEFAULT_PLAYBACK, &spec, nint.Zero, nint.Zero);
            if (_stream != nint.Zero)
            {
                ResumeAudioStreamDevice(_stream);
                Logger.Info("Audio", $"SDL3 playback stream opened ({sampleRate} Hz mono F32).");
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            Logger.Warn("Audio", $"Audio output disabled: {ex.Message}");
        }
    }

    public void PlaySamples(ReadOnlySpan<float> samples)
    {
        if (_stream == nint.Zero || samples.IsEmpty)
        {
            return;
        }

        fixed (float* ptr = samples)
        {
            PutAudioStreamData(_stream, ptr, samples.Length * sizeof(float));
        }
    }

    /// <summary>Plays a crisp procedural UI/physics chime without any external audio file.</summary>
    public void PlayChime(float frequencyHz = 580f, float durationSec = 0.08f, float volume = 0.16f)
    {
        if (_stream == nint.Zero)
        {
            return;
        }

        int count = Math.Clamp((int)(SampleRate * durationSec), 64, 48000);
        Span<float> buf = count <= 4096 ? stackalloc float[count] : new float[count];
        for (int i = 0; i < count; i++)
        {
            float t = i / (float)count;
            float env = MathF.Exp(-t * 6f);
            buf[i] = MathF.Sin(MathF.Tau * frequencyHz * i / SampleRate) * env * volume;
        }
        PlaySamples(buf);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_stream != nint.Zero)
        {
            DestroyAudioStream(_stream);
            _stream = nint.Zero;
        }
    }
}
