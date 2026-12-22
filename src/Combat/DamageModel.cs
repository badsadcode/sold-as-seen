using System;

namespace SoldAsSeen.Combat;

public enum CarSide { Front, Rear, Left, Right }

/// <summary>
/// Damage rules, free of engine code so they are easy to read and test.
/// Each side has armour, and behind it a part. Damage goes armour -> part -> hull.
/// Front: engine. Rear: fuel tank. Left/Right: that side's tyres.
/// </summary>
public sealed class DamageModel
{
    private readonly float[] _armour = new float[4];
    private readonly float[] _parts = new float[4];

    public float MaxArmour { get; }
    public float MaxPart { get; }
    public float MaxHull { get; }
    public float Hull { get; private set; }
    public bool Wrecked => Hull <= 0;

    public event Action<CarSide>? ArmourLost;
    public event Action<CarSide>? PartLost;
    public event Action? Destroyed;

    public DamageModel(float armour, float part, float hull)
    {
        MaxArmour = armour;
        MaxPart = part;
        MaxHull = Hull = hull;
        Array.Fill(_armour, armour);
        Array.Fill(_parts, part);
    }

    public float ArmourFraction(CarSide side) => _armour[(int)side] / MaxArmour;
    public float PartFraction(CarSide side) => _parts[(int)side] / MaxPart;
    public float HullFraction => Hull / MaxHull;

    /// <summary>A dying engine still limps home at a third of its power.</summary>
    public float EnginePower => 0.33f + 0.67f * PartFraction(CarSide.Front);

    /// <summary>Grip left in the tyres on one side.</summary>
    public float TyreGrip(CarSide side) => 0.5f + 0.5f * PartFraction(side);

    public void Hit(CarSide side, float amount)
    {
        if (Wrecked || amount <= 0) return;
        int i = (int)side;
        bool hadArmour = _armour[i] > 0, hadPart = _parts[i] > 0;

        amount = Absorb(ref _armour[i], amount);
        if (hadArmour && _armour[i] <= 0) ArmourLost?.Invoke(side);

        amount = Absorb(ref _parts[i], amount);
        if (hadPart && _parts[i] <= 0)
        {
            PartLost?.Invoke(side);
            if (side == CarSide.Rear) amount += MaxHull * 0.5f; // the fuel tank goes up
        }

        Hull = Math.Max(0, Hull - amount);
        if (Wrecked) Destroyed?.Invoke();
    }

    private static float Absorb(ref float pool, float amount)
    {
        float taken = Math.Min(pool, amount);
        pool -= taken;
        return amount - taken;
    }
}
