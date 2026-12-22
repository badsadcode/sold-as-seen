using Godot;
using SoldAsSeen.Combat;

namespace SoldAsSeen.Vehicles;

public enum BodyStyle { Cruiser, Pickup }

/// <summary>Everything that makes one car different from another. Tune handling here.</summary>
public sealed record VehicleSpec
{
    public required string Name { get; init; }
    public required BodyStyle Style { get; init; }
    public required Color Paint { get; init; }
    public required GunSpec Gun { get; init; }
    public required Vector3 GunMount { get; init; }

    public float Mass { get; init; } = 1600;
    public Vector3 BodySize { get; init; } = new(1.95f, 0.75f, 5.1f);
    public float WheelBase { get; init; } = 3.0f;
    public float Track { get; init; } = 1.6f;
    public float WheelRadius { get; init; } = 0.38f;

    public float SuspensionTravel { get; init; } = 0.42f;
    public float SpringStrength { get; init; } = 34000;
    public float Damping { get; init; } = 3600;

    public float TyreFriction { get; init; } = 1.25f;
    public float MaxDriveForce { get; init; } = 11500;
    public float Power { get; init; } = 210_000;     // watts, roughly
    public float TopSpeed { get; init; } = 44;       // m/s
    public float BrakeForce { get; init; } = 17000;
    public float MaxSteerDegrees { get; init; } = 34;

    public float Armour { get; init; } = 55;
    public float Part { get; init; } = 45;
    public float Hull { get; init; } = 100;

    public static VehicleSpec AuctionCruiser { get; } = new()
    {
        Name = "Hallmark Constable",
        Style = BodyStyle.Cruiser,
        Paint = new Color(0.16f, 0.24f, 0.34f),
        Gun = new GunSpec(Damage: 5, ShotsPerSecond: 9, Range: 130, SpreadDegrees: 0.8f, TraverseDegrees: 7, Ammo: 400),
        GunMount = new Vector3(0, 0.62f, -1.5f),
    };

    public static VehicleSpec SmugglersPickup { get; } = new()
    {
        Name = "Brannock Mule",
        Style = BodyStyle.Pickup,
        Paint = new Color(0.50f, 0.20f, 0.11f),
        Gun = new GunSpec(Damage: 3.2f, ShotsPerSecond: 5, Range: 110, SpreadDegrees: 1.9f, TraverseDegrees: 180, Ammo: 900),
        GunMount = new Vector3(0, 1.55f, 1.1f),
        Mass = 1850,
        BodySize = new Vector3(2.0f, 0.85f, 5.2f),
        WheelRadius = 0.44f,
        SpringStrength = 39000,
        Damping = 4200,
        TyreFriction = 1.15f,
        Power = 175_000,
        TopSpeed = 36,
        Armour = 60,
        Part = 50,
        Hull = 110,
    };
}
