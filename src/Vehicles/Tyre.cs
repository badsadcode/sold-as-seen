using System;
using SoldAsSeen.World;

namespace SoldAsSeen.Vehicles;

/// <summary>
/// One tyre's grip, free of engine code. Grip rises as the tyre starts to slip, peaks, then
/// falls away as it slides, and it is shared between driving, braking and cornering. That one
/// curve is where wheelspin, lock-ups, drifts and the warning before a slide all come from.
/// </summary>
public sealed class Tyre
{
    private const float PeakSlipRatio = 0.12f;  // 12% faster or slower than the road
    private const float PeakSlipTangent = 0.15f; // about 8.5 degrees sideways
    private const float SlowSpeed = 3f;          // below this, treat slip as if at this speed: keeps parking calm
    private const int Substeps = 4;              // wheels react far faster than cars

    /// <summary>Wheel rotation in radians per second, positive rolling forwards.</summary>
    public float Spin { get; private set; }

    /// <summary>How hard the tyre is working: below 1 it grips, above 1 it slides.</summary>
    public float Slip { get; private set; }

    public void Reset(float speed, float radius) => (Spin, Slip) = (speed / radius, 0);

    /// <summary>Forces on the car in newtons, given how the contact patch moves over the ground.</summary>
    /// <param name="maxForce">Load times friction.</param>
    /// <param name="driveTorque">From the engine, signed.</param>
    /// <param name="brakeTorque">Always resists rotation, never reverses it.</param>
    public (float Along, float Across) Update(float speed, float sideSpeed, float maxForce, in Surface surface,
        float radius, float inertia, float driveTorque, float brakeTorque, float dt)
    {
        float reference = MathF.Max(MathF.Abs(speed), SlowSpeed);
        float peakAlong = PeakSlipRatio * surface.Looseness * reference;
        float peakAcross = PeakSlipTangent * surface.Looseness * reference;
        float step = dt / Substeps, along = 0, across = 0;

        for (int i = 0; i < Substeps; i++)
        {
            float x = (Spin * radius - speed) / peakAlong, y = -sideSpeed / peakAcross;
            Slip = MathF.Sqrt(x * x + y * y);
            float gripPerSlip = maxForce * GripPerSlip(Slip, surface.SlideGrip);

            // Implicit step: the road pushes back harder the more the wheel slips, so solve for both at once.
            float stiffness = gripPerSlip / peakAlong;
            float heavy = inertia + step * radius * radius * stiffness;
            Spin = (inertia * Spin + step * (driveTorque + radius * stiffness * speed)) / heavy;
            float brake = step * brakeTorque / heavy;
            Spin = MathF.Abs(Spin) <= brake ? 0 : Spin - MathF.Sign(Spin) * brake;

            along += stiffness * (Spin * radius - speed) / Substeps;
            across += gripPerSlip * y / Substeps;
        }

        float total = MathF.Sqrt(along * along + across * across);
        float scale = total > maxForce ? maxForce / total : 1;
        return (along * scale, across * scale);
    }

    /// <summary>Wheel in the air: nothing to push against.</summary>
    public void SpinFreely(float inertia, float driveTorque, float brakeTorque, float dt)
    {
        Slip = 0;
        Spin += driveTorque / inertia * dt;
        float brake = brakeTorque / inertia * dt;
        Spin = MathF.Abs(Spin) <= brake ? 0 : Spin - MathF.Sign(Spin) * brake;
    }

    /// <summary>Limited-slip coupling: drag two driven wheels towards the same speed.</summary>
    public static void Couple(Tyre a, Tyre b, float amount)
    {
        float middle = (a.Spin + b.Spin) / 2;
        a.Spin += (middle - a.Spin) * amount;
        b.Spin += (middle - b.Spin) * amount;
    }

    /// <summary>The grip curve divided by slip, which stays finite as slip goes to zero.</summary>
    private static float GripPerSlip(float slip, float slideGrip)
    {
        if (slip <= 1) return 2 - slip;
        float past = slip - 1;
        return (slideGrip + (1 - slideGrip) / (1 + past * past)) / slip;
    }
}
