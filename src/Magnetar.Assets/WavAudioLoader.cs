using System.Buffers.Binary;
using System.Text;

namespace Magnetar.Assets;

/// <summary>Decoded PCM audio clip ready for streaming or spatialized playback.</summary>
public sealed record AudioClipData(int SampleRate, int Channels, float[] Samples);

/// <summary>
/// Clean, zero-dependency RIFF/PCM <c>.wav</c> loader (supports 8-bit unsigned and 16-bit signed PCM).
/// </summary>
public static class WavAudioLoader
{
    public static AudioClipData Parse(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < 44 ||
            Encoding.ASCII.GetString(bytes[..4]) != "RIFF" ||
            Encoding.ASCII.GetString(bytes.Slice(8, 4)) != "WAVE")
        {
            throw new InvalidDataException("Invalid RIFF/WAVE header.");
        }

        int offset = 12;
        int sampleRate = 44100;
        int channels = 1;
        int bitsPerSample = 16;
        ReadOnlySpan<byte> pcmData = ReadOnlySpan<byte>.Empty;

        while (offset + 8 <= bytes.Length)
        {
            string chunkId = Encoding.ASCII.GetString(bytes.Slice(offset, 4));
            int chunkSize = BinaryPrimitives.ReadInt32LittleEndian(bytes[(offset + 4)..]);
            offset += 8;
            if (chunkSize < 0 || chunkSize > bytes.Length - offset && chunkId != "data")
            {
                throw new InvalidDataException("WAV chunk size is out of range.");
            }

            if (chunkId == "fmt " && chunkSize >= 16)
            {
                channels = BinaryPrimitives.ReadUInt16LittleEndian(bytes[(offset + 2)..]);
                sampleRate = BinaryPrimitives.ReadInt32LittleEndian(bytes[(offset + 4)..]);
                bitsPerSample = BinaryPrimitives.ReadUInt16LittleEndian(bytes[(offset + 14)..]);
            }
            else if (chunkId == "data")
            {
                pcmData = bytes.Slice(offset, Math.Min(chunkSize, bytes.Length - offset));
                break;
            }

            offset += chunkSize + (chunkSize & 1);
        }

        if (pcmData.IsEmpty)
        {
            throw new InvalidDataException("WAV file contains no audio data chunk.");
        }

        float[] samples;
        if (bitsPerSample == 16)
        {
            int count = pcmData.Length / 2;
            samples = new float[count];
            for (int i = 0; i < count; i++)
            {
                short s = BinaryPrimitives.ReadInt16LittleEndian(pcmData[(i * 2)..]);
                samples[i] = s / 32768f;
            }
        }
        else if (bitsPerSample == 8)
        {
            samples = new float[pcmData.Length];
            for (int i = 0; i < pcmData.Length; i++)
            {
                samples[i] = (pcmData[i] - 128) / 128f;
            }
        }
        else
        {
            throw new NotSupportedException($"Unsupported WAV bit depth: {bitsPerSample}.");
        }

        return new AudioClipData(sampleRate, channels, samples);
    }

    /// <summary>Synthesizes a minimal 16-bit PCM WAV byte buffer (handy for tests &amp; procedural SFX).</summary>
    public static byte[] CreateTestToneWav(float frequencyHz = 440f, float durationSeconds = 0.1f, int sampleRate = 44100)
    {
        int sampleCount = Math.Max(1, (int)(sampleRate * durationSeconds));
        int dataBytes = sampleCount * 2;
        byte[] wav = new byte[44 + dataBytes];

        Encoding.ASCII.GetBytes("RIFF").CopyTo(wav, 0);
        BinaryPrimitives.WriteInt32LittleEndian(wav.AsSpan(4), 36 + dataBytes);
        Encoding.ASCII.GetBytes("WAVE").CopyTo(wav, 8);
        Encoding.ASCII.GetBytes("fmt ").CopyTo(wav, 12);
        BinaryPrimitives.WriteInt32LittleEndian(wav.AsSpan(16), 16);
        BinaryPrimitives.WriteUInt16LittleEndian(wav.AsSpan(20), 1); // PCM
        BinaryPrimitives.WriteUInt16LittleEndian(wav.AsSpan(22), 1); // Mono
        BinaryPrimitives.WriteInt32LittleEndian(wav.AsSpan(24), sampleRate);
        BinaryPrimitives.WriteInt32LittleEndian(wav.AsSpan(28), sampleRate * 2);
        BinaryPrimitives.WriteUInt16LittleEndian(wav.AsSpan(32), 2);
        BinaryPrimitives.WriteUInt16LittleEndian(wav.AsSpan(34), 16);
        Encoding.ASCII.GetBytes("data").CopyTo(wav, 36);
        BinaryPrimitives.WriteInt32LittleEndian(wav.AsSpan(40), dataBytes);

        for (int i = 0; i < sampleCount; i++)
        {
            float env = 1f - (i / (float)sampleCount);
            float sample = MathF.Sin(MathF.Tau * frequencyHz * i / sampleRate) * env * 0.4f;
            BinaryPrimitives.WriteInt16LittleEndian(wav.AsSpan(44 + i * 2), (short)(sample * 32767f));
        }

        return wav;
    }
}
