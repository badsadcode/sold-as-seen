using Godot;
using SoldAsSeen.Combat;

namespace SoldAsSeen.Vehicles;

/// <summary>Greybox car looks: panels, lamps, light bar, wheels and smoke. No gameplay lives here.</summary>
public partial class CarBody : Node3D
{
    private readonly Vehicle _car = null!;
    private StandardMaterial3D _paint = null!, _brakeLamp = null!;
    private OmniLight3D? _red, _blue;
    private StandardMaterial3D? _redLens, _blueLens;
    private CpuParticles3D _smoke = null!;

    public CarBody() { }
    public CarBody(Vehicle car) => _car = car;

    public override void _Ready()
    {
        Vector3 size = _car.Spec.BodySize;
        _paint = Matte(_car.Spec.Paint, 0.45f);
        var glass = Matte(new Color(0.05f, 0.07f, 0.09f), 0.15f);
        var chrome = Matte(new Color(0.5f, 0.5f, 0.5f), 0.3f);
        chrome.Metallic = 0.8f;

        Box(new Vector3(0, 0.02f, 0), new Vector3(size.X, 0.5f, size.Z), _paint);
        Box(new Vector3(0, -0.12f, -size.Z / 2 - 0.05f), new Vector3(size.X + 0.05f, 0.18f, 0.2f), chrome);
        Box(new Vector3(0, -0.12f, size.Z / 2 + 0.05f), new Vector3(size.X + 0.05f, 0.18f, 0.2f), chrome);
        Box(new Vector3(0, 0.1f, -size.Z / 2 - 0.02f), new Vector3(size.X * 0.6f, 0.2f, 0.06f), glass);

        if (_car.Spec.Style == BodyStyle.Cruiser) BuildCruiser(size, glass);
        else BuildPickup(size, glass);
        BuildLamps(size);

        _smoke = new CpuParticles3D
        {
            Emitting = false, Amount = 40, Lifetime = 1.6, LocalCoords = false,
            Position = new Vector3(0, 0.5f, -size.Z * 0.35f),
            Direction = Vector3.Up, Spread = 15, InitialVelocityMin = 1.5f, InitialVelocityMax = 3, Gravity = Vector3.Up,
            ScaleAmountMin = 0.6f, ScaleAmountMax = 1.6f,
            Mesh = new SphereMesh { Radius = 0.35f, Height = 0.7f, RadialSegments = 8, Rings = 4, Material = Presentation.Effects.Smoke(new Color(0.12f, 0.12f, 0.12f, 0.4f)) },
        };
        AddChild(_smoke);
    }

    private void BuildCruiser(Vector3 size, Material glass)
    {
        Box(new Vector3(0, 0.33f, -1.6f), new Vector3(size.X * 0.96f, 0.14f, 1.8f), _paint);
        Box(new Vector3(0, 0.33f, 1.9f), new Vector3(size.X * 0.96f, 0.14f, 1.2f), _paint);
        Cabin(new Vector3(0, 0.62f, 0.25f), new Vector3(1.65f, 0.62f, 2.4f), glass);

        // Doors still wear the old white panels, with a paler rectangle where the badge was "removed".
        var white = Matte(new Color(0.66f, 0.65f, 0.60f), 0.6f);
        var ghost = Matte(new Color(0.55f, 0.57f, 0.60f), 0.8f);
        foreach (float side in new[] { -1f, 1f })
        {
            Box(new Vector3(side * (size.X / 2 + 0.005f), 0.03f, 0.2f), new Vector3(0.02f, 0.44f, 2.1f), white);
            Box(new Vector3(side * (size.X / 2 + 0.02f), 0.05f, -0.25f), new Vector3(0.02f, 0.28f, 0.34f), ghost);
        }

        Box(new Vector3(0, 0.99f, 0.15f), new Vector3(1.25f, 0.06f, 0.3f), glass);
        (_red, _redLens) = Beacon(-0.38f, new Color(1, 0.06f, 0.04f));
        (_blue, _blueLens) = Beacon(0.38f, new Color(0.1f, 0.2f, 1));
    }

    private void BuildPickup(Vector3 size, Material glass)
    {
        Box(new Vector3(0, 0.40f, -1.75f), new Vector3(size.X * 0.96f, 0.28f, 1.6f), _paint);
        Cabin(new Vector3(0, 0.75f, -0.35f), new Vector3(1.75f, 0.85f, 1.35f), glass);
        foreach (float side in new[] { -1f, 1f })
            Box(new Vector3(side * (size.X / 2 - 0.06f), 0.42f, 1.5f), new Vector3(0.12f, 0.4f, 2.1f), _paint);
        Box(new Vector3(0, 0.42f, size.Z / 2 - 0.08f), new Vector3(size.X, 0.4f, 0.12f), _paint);
        var steel = Matte(new Color(0.15f, 0.15f, 0.16f), 0.5f);
        Box(new Vector3(0, 0.9f, 1.1f), new Vector3(0.16f, 1.3f, 0.16f), steel);
        Box(new Vector3(0, 1.42f, 1.1f), new Vector3(0.7f, 0.35f, 0.08f), steel);
    }

    private void Cabin(Vector3 at, Vector3 size, Material glass)
    {
        AddChild(new MeshInstance3D { Mesh = Taper(size, 0.78f), Position = at, MaterialOverride = glass });
        Box(at + Vector3.Up * (size.Y / 2 + 0.02f), new Vector3(size.X * 0.82f, 0.06f, size.Z * 0.74f), _paint);
    }

    /// <summary>A box whose top is smaller than its base: instant windscreen rake.</summary>
    private static Mesh Taper(Vector3 size, float top)
    {
        // A four-sided cylinder is a square frustum; rotate it 45 degrees and stretch to fit.
        var frustum = new CylinderMesh { BottomRadius = 0.7071f, TopRadius = 0.7071f * top, Height = 1, RadialSegments = 4, Rings = 1 };
        var st = new SurfaceTool();
        st.AppendFrom(frustum, 0, new Transform3D(Basis.FromScale(size) * new Basis(Vector3.Up, Mathf.Pi / 4), Vector3.Zero));
        st.Deindex();
        st.SetSmoothGroup(uint.MaxValue);
        st.GenerateNormals();
        return st.Commit();
    }

    private void BuildLamps(Vector3 size)
    {
        var lens = Glow(new Color(1, 0.9f, 0.65f), 3);
        _brakeLamp = Glow(new Color(0.9f, 0.05f, 0.03f), 0.6f);
        foreach (float side in new[] { -1f, 1f })
        {
            float x = side * size.X * 0.38f;
            Box(new Vector3(x, 0.1f, -size.Z / 2 - 0.03f), new Vector3(0.3f, 0.18f, 0.08f), lens);
            Box(new Vector3(x, 0.12f, size.Z / 2 + 0.02f), new Vector3(0.38f, 0.14f, 0.06f), _brakeLamp);
            AddChild(new SpotLight3D
            {
                Position = new Vector3(x, 0.15f, -size.Z / 2 - 0.15f), RotationDegrees = new Vector3(-4, 0, 0),
                LightColor = new Color(1, 0.88f, 0.65f), LightEnergy = 7, SpotRange = 48, SpotAngle = 27, LightVolumetricFogEnergy = 1.5f,
                ShadowEnabled = side > 0,
            });
        }
    }

    private (OmniLight3D, StandardMaterial3D) Beacon(float x, Color colour)
    {
        StandardMaterial3D lens = Glow(colour, 0.15f);
        Box(new Vector3(x, 1.09f, 0.15f), new Vector3(0.44f, 0.15f, 0.24f), lens);
        var light = new OmniLight3D { Position = new Vector3(x, 1.5f, 0.15f), LightColor = colour, LightEnergy = 7, OmniRange = 26, Visible = false, LightVolumetricFogEnergy = 2 };
        AddChild(light);
        return (light, lens);
    }

    public override void _Process(double delta)
    {
        bool wrecked = _car.Damage.Wrecked;
        bool braking = _car.Controls.Handbrake || _car.Controls.Throttle * _car.ForwardSpeed < -0.5f;
        _brakeLamp.EmissionEnergyMultiplier = wrecked ? 0 : braking ? 4 : 0.6f;
        _smoke.Emitting = wrecked || _car.Damage.PartFraction(CarSide.Front) < 0.5f;

        if (_red is null || _blue is null) return;
        bool redTurn = Time.GetTicksMsec() / 170 % 2 == 0;
        _red.Visible = _car.SirenOn && redTurn;
        _blue.Visible = _car.SirenOn && !redTurn;
        _redLens!.EmissionEnergyMultiplier = _red.Visible ? 6 : 0.15f;
        _blueLens!.EmissionEnergyMultiplier = _blue.Visible ? 6 : 0.15f;
    }

    public Node3D AddWheel(float radius)
    {
        var wheel = new Node3D();
        AddChild(wheel);
        Part(new CylinderMesh { TopRadius = radius, BottomRadius = radius, Height = 0.28f, RadialSegments = 16 }, new Color(0.05f, 0.05f, 0.05f));
        Part(new CylinderMesh { TopRadius = radius * 0.55f, BottomRadius = radius * 0.55f, Height = 0.3f, RadialSegments = 6 }, new Color(0.45f, 0.45f, 0.44f));
        return wheel;

        void Part(Mesh mesh, Color colour) =>
            wheel.AddChild(new MeshInstance3D { Mesh = mesh, RotationDegrees = new Vector3(0, 0, 90), MaterialOverride = Matte(colour, 0.8f) });
    }

    public void Char()
    {
        _paint.AlbedoColor = new Color(0.03f, 0.03f, 0.03f);
        foreach (Node child in GetChildren())
            if (child is SpotLight3D lamp) lamp.Visible = false;
    }

    private void Box(Vector3 at, Vector3 size, Material material) =>
        AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = size }, Position = at, MaterialOverride = material });

    private static StandardMaterial3D Matte(Color colour, float roughness) => new() { AlbedoColor = colour, Roughness = roughness };

    private static StandardMaterial3D Glow(Color colour, float energy) =>
        new() { AlbedoColor = colour, EmissionEnabled = true, Emission = colour, EmissionEnergyMultiplier = energy };
}
