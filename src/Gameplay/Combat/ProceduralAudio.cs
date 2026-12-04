using System;
using Godot;

namespace Peacekeeper.Gameplay.Combat;

/// <summary>
/// Placeholder sounds synthesised at startup (no audio files needed). Replaced by real
/// assets later simply by assigning AudioStreams on the weapon definitions.
/// </summary>
public static class ProceduralAudio
{
    private const int Rate = 44100;

    /// <param name="decay">Seconds for the crack to fade (bigger guns ring longer).</param>
    /// <param name="thumpHz">Low-end body of the shot.</param>
    /// <param name="brightness">0..1, how sharp/high the crack is.</param>
    public static AudioStreamWav Gunshot(int seed, float decay, float thumpHz, float brightness)
    {
        var rng = new Random(seed);
        int n = (int)(Rate * 0.6f);
        var buf = new float[n];
        float lp = 0f, tailLp = 0f;
        float a = Mathf.Lerp(0.08f, 0.7f, brightness);
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)Rate;
            float noise = (float)rng.NextDouble() * 2f - 1f;
            lp += a * (noise - lp);
            tailLp += 0.03f * (noise - tailLp);
            float crack = lp * MathF.Exp(-t / decay) * (t < 0.0015f ? t / 0.0015f : 1f);
            float freq = thumpHz * (1f + 1.5f * MathF.Exp(-t / 0.01f));
            float thump = MathF.Sin(2f * MathF.PI * freq * t) * MathF.Exp(-t / 0.05f) * 0.8f;
            float tail = tailLp * MathF.Exp(-t / 0.22f) * 2.5f;
            buf[i] = crack + thump + tail;
        }
        return ToWav(buf);
    }

    /// <summary>Short mechanical click (dry fire, magazine, slide).</summary>
    public static AudioStreamWav Click(int seed, float hz, float length)
    {
        var rng = new Random(seed);
        int n = (int)(Rate * length);
        var buf = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)Rate;
            float env = MathF.Exp(-t / (length * 0.25f));
            buf[i] = (MathF.Sin(2f * MathF.PI * hz * t) * 0.6f + ((float)rng.NextDouble() * 2f - 1f) * 0.5f) * env;
        }
        return ToWav(buf);
    }

    /// <summary>Two clicks: magazine out / in.</summary>
    public static AudioStreamWav Reload(int seed)
    {
        var a = Click(seed, 1800f, 0.06f);
        var b = Click(seed + 1, 1200f, 0.08f);
        int gap = (int)(Rate * 0.35f);
        int na = a.Data.Length / 2, nb = b.Data.Length / 2;
        var buf = new float[gap + nb];
        for (int i = 0; i < na; i++) buf[i] = BitConverter.ToInt16(a.Data, i * 2) / 32767f;
        for (int i = 0; i < nb; i++) buf[gap + i] = BitConverter.ToInt16(b.Data, i * 2) / 32767f;
        return ToWav(buf);
    }

    /// <summary>Bullet impact tick on a hard surface.</summary>
    public static AudioStreamWav Impact(int seed)
    {
        var rng = new Random(seed);
        int n = (int)(Rate * 0.12f);
        var buf = new float[n];
        float lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)Rate;
            float noise = (float)rng.NextDouble() * 2f - 1f;
            lp += 0.35f * (noise - lp);
            buf[i] = lp * MathF.Exp(-t / 0.018f) + MathF.Sin(2f * MathF.PI * 2600f * t) * MathF.Exp(-t / 0.01f) * 0.3f;
        }
        return ToWav(buf);
    }

    private static AudioStreamWav ToWav(float[] buf)
    {
        float peak = 0.0001f;
        foreach (float f in buf) peak = MathF.Max(peak, MathF.Abs(f));
        float gain = 0.9f / peak;
        var data = new byte[buf.Length * 2];
        for (int i = 0; i < buf.Length; i++)
        {
            short s = (short)Math.Clamp((int)(buf[i] * gain * 32767f), short.MinValue, short.MaxValue);
            data[i * 2] = (byte)(s & 0xFF);
            data[i * 2 + 1] = (byte)((s >> 8) & 0xFF);
        }
        return new AudioStreamWav
        {
            Format = AudioStreamWav.FormatEnum.Format16Bits,
            MixRate = Rate,
            Stereo = false,
            Data = data,
        };
    }
}
