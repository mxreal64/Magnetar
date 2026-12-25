using System.Numerics;
using Magnetar.Foundation;

namespace Magnetar.Audio;

public readonly struct AudioVoiceTag;

public enum AudioBus
{
    Master = 0,
    Music = 1,
    Sfx = 2,
    UI = 3
}

public readonly record struct SpatialMix(float Gain, float Pan);

/// <summary>
/// Headless-safe audio graph &amp; spatializer supporting mixing buses and 3D/2D distance attenuation + stereo pan.
/// </summary>
public sealed class AudioEngine
{
    private sealed class VoiceState
    {
        public string ClipId = string.Empty;
        public AudioBus Bus;
        public float Volume;
        public Vector3 Position;
        public bool Playing;
    }

    private readonly float[] _busVolumes = [1f, 1f, 1f, 1f];
    private readonly SlotMap<VoiceState> _voices = new(64);

    public Vector3 ListenerPosition { get; set; }
    public Vector3 ListenerRight { get; set; } = Vector3.UnitX;

    public void SetBusVolume(AudioBus bus, float volume) =>
        _busVolumes[(int)bus] = Math.Clamp(volume, 0f, 2f);

    public float GetBusVolume(AudioBus bus) => _busVolumes[(int)bus];

    public Handle<AudioVoiceTag> Play(string clipId, AudioBus bus = AudioBus.Sfx, float volume = 1f, Vector3 position = default)
    {
        var raw = _voices.Add(new VoiceState
        {
            ClipId = clipId,
            Bus = bus,
            Volume = volume,
            Position = position,
            Playing = true
        });
        return new Handle<AudioVoiceTag>(raw.Index, raw.Generation);
    }

    public void Stop(Handle<AudioVoiceTag> voice) =>
        _voices.Remove(new Handle<VoiceState>(voice.Index, voice.Generation));

    public bool IsPlaying(Handle<AudioVoiceTag> voice) =>
        _voices.IsAlive(new Handle<VoiceState>(voice.Index, voice.Generation));

    /// <summary>Computes inverse-distance attenuation and stereo pan for a 3D or 2D sound source.</summary>
    public SpatialMix ComputeSpatialMix(Vector3 sourcePosition, AudioBus bus, float baseVolume = 1f, float refDistance = 1f, float maxDistance = 50f)
    {
        Vector3 toSource = sourcePosition - ListenerPosition;
        float dist = toSource.Length();
        float clampedDist = Math.Clamp(dist, refDistance, maxDistance);
        float attenuation = refDistance / clampedDist;
        float busGain = _busVolumes[(int)AudioBus.Master] * _busVolumes[(int)bus];
        float gain = Math.Clamp(baseVolume * busGain * attenuation, 0f, 2f);

        float pan = dist > 1e-4f
            ? Math.Clamp(Vector3.Dot(Vector3.Normalize(toSource), Vector3.Normalize(ListenerRight)), -1f, 1f)
            : 0f;

        return new SpatialMix(gain, pan);
    }
}
