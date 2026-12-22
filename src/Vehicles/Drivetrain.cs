using System;

namespace SoldAsSeen.Vehicles;

/// <param name="Torque">Peak, in newton metres.</param>
public sealed record EngineSpec(float Torque, float PeakRpm, float RedlineRpm, float[] Gears, float FinalDrive);

/// <summary>
/// Big lazy V8, torque converter and an automatic gearbox, driving the back wheels. Engine-free, as in Godot-free.
/// </summary>
public sealed class Drivetrain(EngineSpec spec)
{
    private const float IdleRpm = 700, StallRpm = 2000, ReverseRatio = 2.3f, ShiftSeconds = 0.28f;
    private const float EngineInertia = 0.22f, RpmPerRadian = 9.549f;

    private float _shifting;

    /// <summary>-1 is reverse, otherwise 1 to the number of gears.</summary>
    public int Gear { get; private set; } = 1;
    public float Rpm { get; private set; } = IdleRpm;
    public float RpmFraction => Rpm / spec.RedlineRpm;

    private float Ratio => (Gear < 0 ? -ReverseRatio : spec.Gears[Gear - 1]) * spec.FinalDrive;

    /// <summary>Extra rotating weight each driven wheel feels from the engine.</summary>
    public float InertiaPerWheel => EngineInertia * Ratio * Ratio / 2;

    /// <summary>Returns torque for each of the two driven wheels.</summary>
    /// <param name="throttle">0 to 1.</param>
    /// <param name="health">0 to 1, from engine damage.</param>
    public float Update(float throttle, bool reverse, float wheelSpin, float health, float dt)
    {
        if (reverse) Gear = -1;
        else if (Gear < 0) Gear = 1;

        float coupled = MathF.Abs(wheelSpin * Ratio) * RpmPerRadian;
        _shifting -= dt;
        if (Gear > 0 && _shifting <= 0) ChooseGear(coupled, throttle);

        // Below stall speed the converter slips, revving the engine and multiplying its torque.
        float stall = IdleRpm + (StallRpm - IdleRpm) * throttle;
        float target = MathF.Max(coupled, stall);
        Rpm += (target - Rpm) * MathF.Min(1, dt * 14);
        float multiply = 1 + 0.8f * Math.Clamp(1 - coupled / stall, 0, 1);

        float off = (target - spec.PeakRpm) / (spec.RedlineRpm * 0.85f);
        float pull = target > spec.RedlineRpm ? 0 : spec.Torque * MathF.Max(0, 1 - off * off) * throttle * multiply * health;
        float drag = 55 * (1 - throttle) * Math.Clamp(coupled / 2500, 0, 1.5f) * MathF.Sign(wheelSpin) * MathF.Sign(Ratio);
        if (_shifting > 0) pull *= 0.35f;
        return (pull - drag) * Ratio * 0.85f / 2;
    }

    private void ChooseGear(float rpm, float throttle)
    {
        float up = 2300 + (spec.RedlineRpm * 0.92f - 2300) * throttle;
        if (Gear < spec.Gears.Length && rpm > up) { Gear++; _shifting = ShiftSeconds; return; }
        if (Gear == 1) return;
        float rpmBelow = rpm * spec.Gears[Gear - 2] / spec.Gears[Gear - 1];
        if (rpmBelow < up * 0.72f) { Gear--; _shifting = ShiftSeconds; }
    }
}
