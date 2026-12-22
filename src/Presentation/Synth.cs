using System;
using Godot;

namespace SoldAsSeen.Presentation;

/// <summary>Placeholder sounds, generated at startup so the prototype needs no audio files.</summary>
public static class Synth
{
    private const int Rate = 22050;
    private static readonly Random Noise = new(76);

    public static AudioStreamWav EngineLoop { get; } = Render(0.5f, true, t =>
    {
        // Whole cycles per half second, so the loop point is silent. Uneven beats give the V8 lope.
        double s = 0;
        for (int h = 1; h <= 9; h++) s += Math.Sin(Math.Tau * 44 * h * t + h * h) / h;
        s += 0.7 * Math.Sin(Math.Tau * 22 * t) + 0.35 * Math.Sin(Math.Tau * 66 * t);
        return Math.Tanh(s * 0.8) * 0.5 * (0.85 + 0.15 * Math.Sin(Math.Tau * 12 * t));
    });

    public static AudioStreamWav SirenLoop { get; } = RenderSiren();

    public static AudioStreamWav TyreLoop { get; } = Render(1f, true, t =>
        0.3 * (Math.Sin(Math.Tau * 820 * t + 2 * Math.Sin(Math.Tau * 31 * t)) + 0.6 * Math.Sin(Math.Tau * 1130 * t + 3 * Math.Sin(Math.Tau * 23 * t))) + 0.18 * Hiss());

    public static AudioStreamWav Gunshot { get; } = Render(0.22f, false, t =>
        (Hiss() * Math.Exp(-t * 32) + 0.8 * Math.Sin(Math.Tau * 95 * t) * Math.Exp(-t * 26)) * 0.8);

    public static AudioStreamWav Crash { get; } = Render(0.5f, false, t =>
        (Hiss() * Math.Exp(-t * 14) + Math.Sin(Math.Tau * 62 * t) * Math.Exp(-t * 11) + 0.25 * Math.Sin(Math.Tau * 713 * t) * Math.Exp(-t * 9)) * 0.6);

    public static AudioStreamWav Explosion { get; } = RenderExplosion();

    private static double Hiss() => Noise.NextDouble() * 2 - 1;

    private static AudioStreamWav RenderSiren()
    {
        // Slow wail, 2 seconds up and down; phase is accumulated because the pitch moves.
        double phase = 0;
        return Render(4f, true, t =>
        {
            double pitch = 900 - 350 * Math.Cos(Math.Tau * t / 4);
            phase += pitch / Rate;
            return Math.Tanh(Math.Sin(Math.Tau * phase) * 1.8) * 0.35;
        });
    }

    private static AudioStreamWav RenderExplosion()
    {
        double low = 0;
        return Render(1.8f, false, t =>
        {
            low += (Hiss() - low) * 0.08; // crude low-pass
            return Math.Tanh(low * 7 * Math.Exp(-t * 2.4) + Hiss() * Math.Exp(-t * 18) * 0.5);
        });
    }

    private static AudioStreamWav Render(float seconds, bool loop, Func<double, double> wave)
    {
        int count = (int)(seconds * Rate);
        var bytes = new byte[count * 2];
        for (int i = 0; i < count; i++)
        {
            short value = (short)(Math.Clamp(wave(i / (double)Rate), -1, 1) * short.MaxValue);
            BitConverter.TryWriteBytes(bytes.AsSpan(i * 2), value);
        }
        return new AudioStreamWav
        {
            Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = Rate, Data = bytes,
            LoopMode = loop ? AudioStreamWav.LoopModeEnum.Forward : AudioStreamWav.LoopModeEnum.Disabled, LoopEnd = count,
        };
    }
}
