using Godot;
using SoldAsSeen.Combat;

namespace SoldAsSeen.Vehicles;

/// <summary>
/// Everything that makes one car different from another. Tune handling here, then check it
/// with the handling lab (see README). Positions are relative to the middle of the wheelbase.
/// </summary>
public sealed record VehicleSpec
{
    public required string Name { get; init; }
    /// <summary>A GLB with Body and four Wheel nodes, or null for a greybox pickup.</summary>
    public string? Model { get; init; }
    public Color Paint { get; init; } = Colors.White;
    public required GunSpec Gun { get; init; }
    public required Vector3 GunMount { get; init; }
    public required EngineSpec Engine { get; init; }

    // Shape. Y is measured from the hubs of a parked car.
    public required Vector3 BodySize { get; init; }
    public required Vector3 BodyCentre { get; init; }
    public required Vector3 CabinSize { get; init; }
    public required Vector3 CabinCentre { get; init; }
    public float WheelBase { get; init; } = 2.96f;
    public float Track { get; init; } = 1.72f;
    public float WheelRadius { get; init; } = 0.37f;

    // Weight. A higher centre leans more; further forward (negative Z) is more stable.
    public float Mass { get; init; } = 1850;
    public Vector3 CentreOfMass { get; init; } = new(0, 0.18f, -0.12f);

    // Suspension, per wheel. Softer springs mean more dive, squat and lean.
    public float SuspensionTravel { get; init; } = 0.40f;
    public float SpringStrength { get; init; } = 31000;
    public float BumpDamping { get; init; } = 2300;     // being pushed up
    public float ReboundDamping { get; init; } = 3600;  // springing back
    public float FrontAntiRoll { get; init; } = 7000;  // stiffer front than rear: safe understeer first
    public float RearAntiRoll { get; init; } = 1500;

    // Tyres. More rear than front keeps the tail in line until provoked.
    public float FrontGrip { get; init; } = 0.88f;
    public float RearGrip { get; init; } = 0.90f;

    // Controls.
    public float BrakeTorque { get; init; } = 7200;     // whole car
    public float FrontBrakeShare { get; init; } = 0.64f;
    public float MaxSteerDegrees { get; init; } = 37;
    /// <summary>0 = none, 1 = steers fully into slides for you.</summary>
    public float SlideAssist { get; init; } = 0.6f;
    /// <summary>0 = none, 1 = eases off the throttle for you in wheelspin and big slides.</summary>
    public float ThrottleAssist { get; init; } = 0.8f;

    public float Armour { get; init; } = 55;
    public float Part { get; init; } = 45;
    public float Hull { get; init; } = 100;

    /// <summary>How far the springs settle under the car's own weight.</summary>
    public float RestCompression => Mass * 12f / 4 / SpringStrength; // 12 is the project's gravity

    public static VehicleSpec AuctionCruiser { get; } = new()
    {
        Name = "Riverton Patrol",
        Model = "res://assets/cars/riverton_patrol.glb",
        Engine = new EngineSpec(Torque: 520, PeakRpm: 2900, RedlineRpm: 5000, Gears: [2.45f, 1.45f, 1f], FinalDrive: 3.4f),
        Gun = new GunSpec(Damage: 5, ShotsPerSecond: 9, Range: 130, SpreadDegrees: 0.8f, TraverseDegrees: 7, Ammo: 400),
        GunMount = new Vector3(0, 0.66f, -1.35f),
        BodySize = new Vector3(2.0f, 0.62f, 5.35f),
        BodyCentre = new Vector3(0, 0.25f, 0.29f),
        CabinSize = new Vector3(1.6f, 0.6f, 2.0f),
        CabinCentre = new Vector3(0, 0.82f, 0.75f),
    };

    public static VehicleSpec SmugglersPickup { get; } = new()
    {
        Name = "Brannock Mule",
        Paint = new Color(0.50f, 0.20f, 0.11f),
        Engine = new EngineSpec(Torque: 430, PeakRpm: 2500, RedlineRpm: 4500, Gears: [2.5f, 1.5f, 1f], FinalDrive: 3.7f),
        Gun = new GunSpec(Damage: 3.2f, ShotsPerSecond: 5, Range: 110, SpreadDegrees: 1.9f, TraverseDegrees: 180, Ammo: 900),
        GunMount = new Vector3(0, 1.67f, 1.1f),
        BodySize = new Vector3(2.0f, 0.75f, 5.2f),
        BodyCentre = new Vector3(0, 0.29f, 0),
        CabinSize = new Vector3(1.6f, 0.7f, 1.35f),
        CabinCentre = new Vector3(0, 0.95f, -0.35f),
        WheelBase = 3.1f,
        Track = 1.68f,
        WheelRadius = 0.42f,
        Mass = 1950,
        CentreOfMass = new Vector3(0, 0.24f, -0.2f),
        SpringStrength = 36000,
        FrontGrip = 0.86f,
        RearGrip = 0.90f,
        Armour = 60,
        Part = 50,
        Hull = 110,
    };
}
